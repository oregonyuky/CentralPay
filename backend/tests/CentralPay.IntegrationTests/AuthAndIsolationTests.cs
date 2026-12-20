using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CentralPay.Application.Invoices;
using CentralPay.IntegrationTests.Infrastructure;

namespace CentralPay.IntegrationTests;

[Collection("api")]
public partial class AuthAndIsolationTests(ApiFactory factory)
{
    // CT-01: cadastrar, entrar, sair e recuperar senha; token reutilizado rejeitado; sessão encerrada não acessa API.
    [Fact]
    public async Task Register_login_logout_and_password_reset()
    {
        var s = await factory.RegisterAsync();
        await (await s.GetAsync("/api/v1/auth/me")).EnsureStatusAsync(HttpStatusCode.OK);

        // Categorias iniciais (RF-009) criadas no cadastro.
        var categories = await s.GetJsonAsync<List<JsonElement>>("/api/v1/categories");
        Assert.Equal(9, categories.Count);

        await (await s.PostAsync("/api/v1/auth/logout")).EnsureStatusAsync(HttpStatusCode.NoContent);
        await (await s.GetAsync("/api/v1/auth/me")).EnsureStatusAsync(HttpStatusCode.Unauthorized);

        // Credenciais inválidas: erro genérico.
        await s.RefreshCsrfAsync();
        var bad = await (await s.PostAsync("/api/v1/auth/login", new { email = s.Email, password = "errada-errada" })).ProblemAsync(HttpStatusCode.Unauthorized);
        var unknown = await (await s.PostAsync("/api/v1/auth/login", new { email = "naoexiste@teste.local", password = "errada-errada" })).ProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Equal(bad.GetProperty("message").GetString(), unknown.GetProperty("message").GetString());

        // Recuperação: resposta neutra para e-mail inexistente.
        await (await s.PostAsync("/api/v1/auth/forgot-password", new { email = "naoexiste@teste.local" })).EnsureStatusAsync(HttpStatusCode.Accepted);
        await (await s.PostAsync("/api/v1/auth/forgot-password", new { email = s.Email })).EnsureStatusAsync(HttpStatusCode.Accepted);
        var mail = Directory.GetFiles(factory.MailDir).Select(File.ReadAllText).Last(m => m.Contains(s.Email, StringComparison.Ordinal));
        var token = TokenRegex().Match(mail).Groups[1].Value;
        Assert.NotEmpty(token);

        await (await s.PostAsync("/api/v1/auth/reset-password", new { email = s.Email, token, newPassword = "nova-senha-segura-1" })).EnsureStatusAsync(HttpStatusCode.NoContent);
        var reused = await (await s.PostAsync("/api/v1/auth/reset-password", new { email = s.Email, token, newPassword = "outra-senha-segura-2" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("TOKEN_INVALIDO", reused.Code());

        // Token expirado (validade de 1 hora).
        await (await s.PostAsync("/api/v1/auth/forgot-password", new { email = s.Email })).EnsureStatusAsync(HttpStatusCode.Accepted);
        var mail2 = Directory.GetFiles(factory.MailDir).OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText).Last(m => m.Contains(s.Email, StringComparison.Ordinal));
        var token2 = TokenRegex().Match(mail2).Groups[1].Value;
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddHours(2);
        try
        {
            var expired = await (await s.PostAsync("/api/v1/auth/reset-password", new { email = s.Email, token = token2, newPassword = "outra-senha-segura-3" })).ProblemAsync(HttpStatusCode.BadRequest);
            Assert.Equal("TOKEN_INVALIDO", expired.Code());
        }
        finally
        {
            factory.Clock.UtcNow = factory.Clock.UtcNow.AddHours(-2);
        }

        // Ainda dentro da hora de validade: o token funciona (a expiração segue o IClock da aplicação).
        await (await s.PostAsync("/api/v1/auth/forgot-password", new { email = s.Email })).EnsureStatusAsync(HttpStatusCode.Accepted);
        var mail3 = Directory.GetFiles(factory.MailDir).OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText).Last(m => m.Contains(s.Email, StringComparison.Ordinal));
        var token3 = TokenRegex().Match(mail3).Groups[1].Value;
        Assert.NotEqual(token2, token3);
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(59);
        try
        {
            await (await s.PostAsync("/api/v1/auth/reset-password", new { email = s.Email, token = token3, newPassword = "nova-senha-segura-1" })).EnsureStatusAsync(HttpStatusCode.NoContent);
        }
        finally
        {
            factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(-59);
        }

        await (await s.PostAsync("/api/v1/auth/login", new { email = s.Email, password = "nova-senha-segura-1" })).EnsureStatusAsync(HttpStatusCode.OK);
        await s.RefreshCsrfAsync();
        await (await s.GetAsync("/api/v1/auth/me")).EnsureStatusAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Registration_validates_input_and_requires_policy()
    {
        var s = await factory.NewSessionAsync();
        var p = await (await s.PostAsync("/api/v1/auth/register", new { name = "", email = "invalido", password = "curta", acceptPolicy = false })).ProblemAsync(HttpStatusCode.BadRequest);
        var fields = p.GetProperty("fieldErrors");
        Assert.True(fields.TryGetProperty("name", out _));
        Assert.True(fields.TryGetProperty("email", out _));
        Assert.True(fields.TryGetProperty("acceptPolicy", out _));

        var weak = await (await s.PostAsync("/api/v1/auth/register", new { name = "A", email = $"w{Guid.NewGuid():N}@teste.local", password = "curta", acceptPolicy = true })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(weak.GetProperty("fieldErrors").TryGetProperty("password", out _));
    }

    // CT-30 (parcial): sem token CSRF a escrita é recusada; rotas privadas exigem sessão.
    [Fact]
    public async Task Unsafe_requests_require_csrf_and_private_routes_require_session()
    {
        var anonymous = await factory.NewSessionAsync();
        await (await anonymous.GetAsync("/api/v1/invoices")).EnsureStatusAsync(HttpStatusCode.Unauthorized);
        await (await anonymous.GetAsync("/api/v1/dashboard")).EnsureStatusAsync(HttpStatusCode.Unauthorized);

        var s = await factory.RegisterAsync();
        var p = await (await s.PostAsync("/api/v1/residences", new { name = "Sem CSRF" }, withCsrf: false)).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("CSRF_INVALIDO", p.Code());

        var health = await factory.CreateClient().GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("nosniff", (await s.GetAsync("/api/v1/auth/me")).Headers.GetValues("X-Content-Type-Options").Single());
    }

    // CT-02: usuário B com IDs de A não lê, altera, baixa nem exporta dados de A.
    [Fact]
    public async Task Other_user_cannot_access_resources_by_id()
    {
        var a = await factory.RegisterAsync();
        var setupA = await Setup.CreateAsync(a);
        var invoice = await a.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setupA.Invoice(description: "Segredo de A"));
        var pdf = "%PDF-1.4\nA\n%%EOF"u8.ToArray();
        var doc = await a.ReadAsync<DocumentDto>(await a.UploadAsync($"/api/v1/invoices/{invoice.Id}/documents", pdf, "a.pdf"));

        var b = await factory.RegisterAsync();
        var setupB = await Setup.CreateAsync(b);

        await (await b.GetAsync($"/api/v1/invoices/{invoice.Id}")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.GetAsync($"/api/v1/invoices/{invoice.Id}/events")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.PatchAsync($"/api/v1/invoices/{invoice.Id}", new { description = "x", rowVersion = invoice.RowVersion })).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.PostAsync($"/api/v1/invoices/{invoice.Id}/confirm", new { })).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.PostAsync($"/api/v1/invoices/{invoice.Id}/cancel", new { reason = "xyz" })).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.GetAsync($"/api/v1/documents/{doc.Id}/download")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.DeleteAsync($"/api/v1/documents/{doc.Id}")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.GetAsync($"/api/v1/residences/{setupA.ResidenceId}")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.GetAsync($"/api/v1/suppliers/{setupA.SupplierId}")).EnsureStatusAsync(HttpStatusCode.NotFound);

        // B não consegue vincular recursos de A à própria fatura (validação + FK composta no banco).
        var link = await (await b.PostAsync("/api/v1/invoices", new { residenceId = setupA.ResidenceId, supplierId = setupB.SupplierId, categoryId = setupB.CategoryId, description = "x" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(link.GetProperty("fieldErrors").TryGetProperty("residenceId", out _));

        // Listagens e CSV contêm somente dados próprios.
        var list = await b.GetJsonAsync<JsonElement>("/api/v1/invoices?view=todas");
        Assert.DoesNotContain("Segredo de A", list.ToString(), StringComparison.Ordinal);
        var csv = await (await b.GetAsync("/api/v1/reports/invoices.csv?view=todas")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Segredo de A", csv, StringComparison.Ordinal);

        // E A continua íntegro.
        var still = await a.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}");
        Assert.Equal("Segredo de A", still.Description);
    }

    // RF-003: o cookie de uma sessão encerrada não volta a funcionar (ticket removido do servidor).
    [Fact]
    public async Task Logout_invalidates_session_on_server()
    {
        var registered = await factory.RegisterAsync();
        using var raw = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });

        var csrfResponse = await raw.GetAsync("/api/v1/auth/csrf");
        var csrfCookie = CookiePair(csrfResponse, "cp.csrf");
        var csrfToken = (await csrfResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email = registered.Email, password = registered.Password }) };
        login.Headers.Add("Cookie", csrfCookie);
        login.Headers.Add("X-CSRF-TOKEN", csrfToken);
        var loginResponse = await raw.SendAsync(login);
        await loginResponse.EnsureStatusAsync(HttpStatusCode.OK);
        var session = CookiePair(loginResponse, "cp.session");

        async Task<HttpStatusCode> Me()
        {
            using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
            me.Headers.Add("Cookie", session);
            return (await raw.SendAsync(me)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Me());

        // Token CSRF vinculado à identidade autenticada.
        using var csrf2 = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/csrf");
        csrf2.Headers.Add("Cookie", $"{session}; {csrfCookie}");
        var csrf2Response = await raw.SendAsync(csrf2);
        var token2 = (await csrf2Response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        var csrfCookie2 = csrf2Response.Headers.TryGetValues("Set-Cookie", out _) ? CookiePair(csrf2Response, "cp.csrf") : csrfCookie;

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        logout.Headers.Add("Cookie", $"{session}; {csrfCookie2}");
        logout.Headers.Add("X-CSRF-TOKEN", token2);
        await (await raw.SendAsync(logout)).EnsureStatusAsync(HttpStatusCode.NoContent);

        // Reaproveitar o mesmo cookie após o logout não funciona.
        Assert.Equal(HttpStatusCode.Unauthorized, await Me());
    }

    private static string CookiePair(HttpResponseMessage response, string name) =>
        response.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]).Last(c => c.StartsWith(name + "=", StringComparison.Ordinal));

    [GeneratedRegex("token=([A-Za-z0-9_-]+)")]
    private static partial Regex TokenRegex();
}
