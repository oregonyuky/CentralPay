using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Organization;
using CentralPay.Infrastructure.Jobs;
using CentralPay.Infrastructure.Persistence;
using CentralPay.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CentralPay.IntegrationTests.Infrastructure;

/// <summary>Relógio controlável (IClock) para testes determinísticos.</summary>
public sealed class MutableClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = start;
}

/// <summary>
/// API real sobre PostgreSQL real (banco descartável recriado a cada execução).
/// Conexão: variável CENTRALPAY_TEST_DB ou padrão local (docker compose / CI).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string DefaultConnection = "Host=localhost;Port=5432;Database=centralpay_test;Username=centralpay;Password=centralpay";

    // 20/12/2026 12:00 em São Paulo.
    public MutableClock Clock { get; } = new(new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero));

    public string DataDir { get; } = Path.Combine(Path.GetTempPath(), "centralpay-tests-" + Guid.NewGuid().ToString("N"));

    public string MailDir => Path.Combine(DataDir, "mail");

    /// <summary>Caixa de e-mail falsa (CT-22): nada sai para o Google nos testes.</summary>
    public FakeEmailConnector Gmail { get; } = new();

    /// <summary>DDA simulado compartilhado pelos testes (relógio controlável).</summary>
    public SimulatedDdaProvider Dda => _dda ??= new SimulatedDdaProvider(Clock);

    private SimulatedDdaProvider? _dda;

    public ApiFactory()
    {
        // Variáveis de ambiente são lidas já em WebApplication.CreateBuilder (antes do ConfigureWebHost).
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", Environment.GetEnvironmentVariable("CENTRALPAY_TEST_DB") ?? DefaultConnection);
        Environment.SetEnvironmentVariable("DataProtection__KeysPath", Path.Combine(DataDir, "keys"));
        Environment.SetEnvironmentVariable("Storage__RootPath", Path.Combine(DataDir, "documents"));
        Environment.SetEnvironmentVariable("Email__Mode", "File");
        Environment.SetEnvironmentVariable("Email__FileDirectory", MailDir);
        Environment.SetEnvironmentVariable("Email__PublicBaseUrl", "http://localhost:3000");
        Environment.SetEnvironmentVariable("Auth__SecureCookies", "false");
        Environment.SetEnvironmentVariable("Database__MigrateOnStartup", "false");
        Environment.SetEnvironmentVariable("RateLimit__AuthPerMinute", "100000");
        Environment.SetEnvironmentVariable("RateLimit__GlobalPerMinute", "100000");
        Environment.SetEnvironmentVariable("Documents__MaxBytes", "1048576");
        Environment.SetEnvironmentVariable("Gmail__Mode", "Fake");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
            services.RemoveAll<FakeEmailConnector>();
            services.AddSingleton(Gmail);
            services.RemoveAll<SimulatedDdaProvider>();
            services.RemoveAll<CentralPay.Application.Integrations.IInvoiceProvider>();
            services.AddSingleton<CentralPay.Application.Integrations.IInvoiceProvider>(_ => Dda);

            // Em produção os jobs rodam no worker (SystemDataScope) e as requisições na API (UserDataScope).
            // Aqui os dois convivem no mesmo host: requisição HTTP => titular autenticado; fora dela
            // (JobRunner, Resolve<T>) => escopo de sistema, como no worker.
            services.RemoveAll<IDataScope>();
            services.AddScoped<IDataScope>(sp => sp.GetRequiredService<IHttpContextAccessor>().HttpContext is null
                ? new SystemDataScope()
                : ActivatorUtilities.CreateInstance<UserDataScope>(sp));
        });
    }

    public async Task InitializeAsync()
    {
        await using var db = CreateSystemContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        try
        {
            Directory.Delete(DataDir, recursive: true);
        }
        catch (IOException)
        {
            // limpeza best-effort
        }
    }

    /// <summary>Contexto em escopo de sistema (sem filtro de titular), para preparar e inspecionar dados.</summary>
    public AppDbContext CreateSystemContext()
    {
        var scope = Services.CreateScope();
        return ActivatorUtilities.CreateInstance<AppDbContext>(scope.ServiceProvider, new SystemDataScope());
    }

    public T Resolve<T>(Action<IServiceProvider>? configure = null)
        where T : notnull
    {
        var scope = Services.CreateScope();
        configure?.Invoke(scope.ServiceProvider);
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    public JobRunner Jobs => Services.GetRequiredService<JobRunner>();

    public async Task<Session> NewSessionAsync() => await Session.CreateAsync(this);

    public async Task<Session> RegisterAsync(string? email = null, string password = "senha-de-teste-123")
    {
        var session = await NewSessionAsync();
        email ??= $"user-{Guid.NewGuid():N}@teste.local";
        var response = await session.PostAsync("/api/v1/auth/register", new { name = "Pessoa Teste", email, password, acceptPolicy = true });
        await response.EnsureStatusAsync(HttpStatusCode.Created);
        await session.RefreshCsrfAsync();
        session.Email = email;
        session.Password = password;
        session.UserId = (await session.ReadAsync<JsonElement>(await session.GetAsync("/api/v1/auth/me"))).GetProperty("id").GetGuid();
        return session;
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
}

/// <summary>Cliente HTTP com cookies e cabeçalho CSRF.</summary>
public sealed class Session
{
    public static readonly JsonSerializerOptions Json = CreateJson();

    private readonly ApiFactory _factory;
    private string? _csrf;

    private Session(ApiFactory factory, HttpClient client)
    {
        _factory = factory;
        Client = client;
    }

    public HttpClient Client { get; }

    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public static async Task<Session> CreateAsync(ApiFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });
        var s = new Session(factory, client);
        await s.RefreshCsrfAsync();
        return s;
    }

    public async Task RefreshCsrfAsync()
    {
        var r = await Client.GetAsync("/api/v1/auth/csrf");
        r.EnsureSuccessStatusCode();
        _csrf = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
    }

    public Task<HttpResponseMessage> GetAsync(string path) => Client.GetAsync(path);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null, string? idempotencyKey = null, bool withCsrf = true) =>
        SendAsync(HttpMethod.Post, path, body, idempotencyKey, withCsrf);

    public Task<HttpResponseMessage> PatchAsync(string path, object body) => SendAsync(HttpMethod.Patch, path, body, null, true);

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path, null, null, true);

    public async Task<HttpResponseMessage> UploadAsync(string path, byte[] content, string fileName, string? purpose = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        if (purpose is not null)
        {
            form.Add(new StringContent(purpose), "purpose");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        request.Headers.Add("X-CSRF-TOKEN", _csrf);
        return await Client.SendAsync(request);
    }

    public async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, Json)!;
    }

    public async Task<T> PostJsonAsync<T>(string path, object? body = null, string? idempotencyKey = null) => await ReadAsync<T>(await PostAsync(path, body, idempotencyKey));

    public async Task<T> GetJsonAsync<T>(string path) => await ReadAsync<T>(await GetAsync(path));

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? idempotencyKey, bool withCsrf)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (withCsrf && _csrf is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", _csrf);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await Client.SendAsync(request);
    }

    private static JsonSerializerOptions CreateJson()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }
}

public static class HttpAssertions
{
    public static async Task EnsureStatusAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.Fail($"Esperado {(int)expected}, recebido {(int)response.StatusCode}: {body}");
        }
    }

    public static async Task<JsonElement> ProblemAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        await response.EnsureStatusAsync(expected);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static string Code(this JsonElement problem) => problem.GetProperty("code").GetString()!;
}

/// <summary>Atalhos para montar o cadastro básico de um titular via API.</summary>
public sealed record Setup(Guid ResidenceId, Guid SupplierId, Guid CategoryId)
{
    public static async Task<Setup> CreateAsync(Session s, string supplier = "Companhia de Energia Fictícia", string category = "Energia")
    {
        var residence = await s.PostJsonAsync<ResidenceDto>("/api/v1/residences", new { name = "Casa" });
        var categories = await s.GetJsonAsync<List<CategoryDto>>("/api/v1/categories");
        var cat = categories.First(c => c.Name == category);
        var sup = await s.PostJsonAsync<SupplierDto>("/api/v1/suppliers", new { name = supplier, categoryId = cat.Id });
        return new Setup(residence.Id, sup.Id, cat.Id);
    }

    public object Invoice(decimal amount = 300m, string competence = "2026-12", string due = "2026-12-23", string description = "Energia elétrica - dezembro", string? paymentLine = null, string? pix = null, string? documentNumber = null) => new
    {
        residenceId = ResidenceId,
        supplierId = SupplierId,
        categoryId = CategoryId,
        description,
        competence,
        dueDate = due,
        amount = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
        currency = "BRL",
        source = "MANUAL",
        state = "RASCUNHO",
        paymentLine,
        pixPayload = pix,
        externalDocumentNumber = documentNumber,
    };
}
