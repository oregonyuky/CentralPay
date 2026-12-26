using System.Net;
using System.Text;
using System.Text.Json;
using CentralPay.Application.Integrations;
using CentralPay.Infrastructure.Services;
using CentralPay.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CentralPay.IntegrationTests;

/// <summary>
/// Provedor Pluggy (acesso pessoal do Passport) sem rede: respostas gravadas no formato da OpenAPI oficial
/// (docs.pluggy.ai/openapi/pluggy-api.json). Nenhuma chamada sai do processo; os dados são fictícios.
/// </summary>
public class PluggyProviderTests
{
    private const string Item = "item-ficticio-1";
    private const string Secret = "pluggy_sk_segredo-de-teste";

    private sealed class ScriptedHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? ApiKey, string? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request.Method, request.RequestUri!.PathAndQuery, request.Headers.TryGetValues("X-API-KEY", out var k) ? k.Single() : null, body));
            return respond(request, body);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

    private static object Page(params object[] results) => new { page = 1, total = results.Length, totalPages = 1, results };

    private static readonly object CreditAccount = new { id = "conta-cartao-1", type = "CREDIT", subtype = "CREDIT_CARD", name = "Cartão Fictício", marketingName = "Fictício Platinum", number = "5555 •••• •••• 1234", itemId = Item };
    private static readonly object BankAccount = new { id = "conta-corrente-1", type = "BANK", subtype = "CHECKING_ACCOUNT", name = "Conta Fictícia", number = "0001/12345-6", itemId = Item };

    private static (PluggyProvider Provider, ScriptedHandler Handler, MutableClock Clock) Create(
        Func<HttpRequestMessage, string?, HttpResponseMessage>? respond = null,
        PluggyOptions? options = null)
    {
        var handler = new ScriptedHandler(respond ?? Default);
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        var o = options ?? new PluggyOptions { ClientId = "cliente-teste", ClientSecret = Secret, ItemIds = Item, OwnerEmail = "Titular@Teste.Local" };
        return (new PluggyProvider(new Factory(handler), Options.Create(o), clock, NullLogger<PluggyProvider>.Instance), handler, clock);
    }

    /// <summary>Um titular com um cartão (3 faturas) e uma conta corrente (boleto pago, Pix e um crédito).</summary>
    private static HttpResponseMessage Default(HttpRequestMessage req, string? body)
    {
        var path = req.RequestUri!.AbsolutePath;
        var query = req.RequestUri.Query;
        return path switch
        {
            "/auth" => Json(new { apiKey = "chave-api-temporaria" }),
            "/items/" + Item => Json(new { id = Item, status = "UPDATED", executionStatus = "SUCCESS", connector = new { id = 601, name = "Banco Fictício" } }),
            "/accounts" when query.Contains("type=CREDIT", StringComparison.Ordinal) => Json(Page(CreditAccount)),
            "/accounts" => Json(Page(BankAccount)),
            "/bills" when query.Contains("page=1", StringComparison.Ordinal) => Json(new
            {
                page = 1,
                total = 3,
                totalPages = 2,
                results = new object[]
                {
                    new { id = "fatura-nov", dueDate = "2026-11-15T00:00:00.000Z", totalAmount = 1200.50m, totalAmountCurrencyCode = "BRL", payments = new[] { new { amount = 1200.50m } }, financeCharges = Array.Empty<object>() },
                    new { id = "fatura-dez", dueDate = "2026-12-15T00:00:00.000Z", totalAmount = 980.10m, totalAmountCurrencyCode = "BRL", payments = new[] { new { amount = 100m } }, financeCharges = Array.Empty<object>() },
                },
            }),
            "/bills" => Json(new
            {
                page = 2,
                total = 3,
                totalPages = 2,
                results = new object[]
                {
                    new { id = "fatura-usd", dueDate = "2026-12-20T00:00:00.000Z", totalAmount = 50m, totalAmountCurrencyCode = "USD", payments = Array.Empty<object>(), financeCharges = Array.Empty<object>() },
                },
            }),
            "/transactions" => Json(Page(
                new { id = "tx-boleto", date = "2026-12-08T10:00:00.000Z", amount = -650.00m, type = "DEBIT", description = "PAGAMENTO DE BOLETO", accountId = "conta-corrente-1", paymentData = new { boletoMetadata = new { digitableLine = "99990.00009 00000.000000 00000.000000 1 12340000065000", barcode = (string?)null } } },
                new { id = "tx-pix", date = "2026-12-09T10:00:00.000Z", amount = -30m, type = "DEBIT", description = "PIX ENVIADO", accountId = "conta-corrente-1", paymentData = new { boletoMetadata = (object?)null } },
                new { id = "tx-credito", date = "2026-12-10T10:00:00.000Z", amount = 5000m, type = "CREDIT", description = "SALARIO", accountId = "conta-corrente-1", paymentData = (object?)null })),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    [Fact]
    public async Task Connect_checks_each_item_and_keeps_the_secret_only_in_auth()
    {
        var (provider, handler, _) = Create();
        var grant = await provider.ConnectAsync(Guid.NewGuid(), default);

        Assert.Equal("Banco Fictício (Open Finance)", grant.AccountReference);
        Assert.Equal("pluggy-items:" + Item, grant.Credential);
        var auth = handler.Calls.Single(c => c.Url == "/auth");
        Assert.Equal(HttpMethod.Post, auth.Method);
        Assert.Contains(Secret, auth.Body, StringComparison.Ordinal);
        Assert.All(handler.Calls.Where(c => c.Url != "/auth"), c =>
        {
            Assert.Equal("chave-api-temporaria", c.ApiKey);
            Assert.DoesNotContain(Secret, c.Url, StringComparison.Ordinal);
            Assert.Null(c.Body);
        });
        Assert.Equal(PluggyProvider.ProviderKey, provider.Info.Key);
        Assert.False(provider.Info.RevokesRemotely);
    }

    [Fact]
    public async Task Card_bills_are_read_across_pages_with_paid_and_foreign_ones_marked()
    {
        var (provider, handler, _) = Create();
        var bills = await provider.ListBillsAsync("pluggy-items:" + Item, new DateOnly(2026, 11, 1), default);

        Assert.Equal(["cartao:fatura-nov", "cartao:fatura-dez"], bills.Select(b => b.Id));
        var nov = bills[0];
        var dec = bills[1];
        Assert.Equal(ProviderBillStatus.PAGO, nov.Status);
        Assert.Equal((ProviderBillStatus.ABERTO, 980.10m, new DateOnly(2026, 12, 15), "2026-12"), (dec.Status, dec.Amount, dec.DueDate, dec.Competence));
        Assert.Equal("Fatura Fictício Platinum final 1234", dec.Issuer);
        Assert.Null(dec.PaymentLine);
        Assert.False(dec.HasDocument);
        Assert.Contains(handler.Calls, c => c.Url.StartsWith("/bills?accountId=conta-cartao-1", StringComparison.Ordinal) && c.Url.EndsWith("page=2", StringComparison.Ordinal));

        // A apiKey é reaproveitada: um único POST /auth para todas as chamadas.
        Assert.Single(handler.Calls, c => c.Url == "/auth");

        var later = await provider.ListBillsAsync("pluggy-items:" + Item, new DateOnly(2026, 12, 1), default);
        Assert.Equal(["cartao:fatura-dez"], later.Select(b => b.Id));
    }

    [Fact]
    public async Task Only_boleto_debits_become_payments()
    {
        var (provider, handler, _) = Create();
        var payments = await provider.ListPaymentsAsync("pluggy-items:" + Item, new DateOnly(2026, 11, 1), default);

        var p = Assert.Single(payments);
        Assert.Equal(("tx-boleto", new DateOnly(2026, 12, 8), 650.00m), (p.Id, p.Date, p.Amount));
        Assert.Contains("99990.00009", p.PaymentCode, StringComparison.Ordinal);
        Assert.Contains(handler.Calls, c => c.Url.Contains("/transactions?accountId=conta-corrente-1&from=2026-11-01", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Expired_api_key_is_renewed_once()
    {
        var first = true;
        var (provider, handler, _) = Create((req, body) =>
        {
            if (req.RequestUri!.AbsolutePath.StartsWith("/items/", StringComparison.Ordinal) && first)
            {
                first = false;
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            return Default(req, body);
        });

        await provider.ConnectAsync(Guid.NewGuid(), default);
        Assert.Equal(2, handler.Calls.Count(c => c.Url == "/auth"));
    }

    [Theory]
    [InlineData("auth401", "CREDENCIAL_INVALIDA")]
    [InlineData("item403", "AUTORIZACAO_REVOGADA")]
    [InlineData("item404", "AUTORIZACAO_REVOGADA")]
    [InlineData("loginError", "AUTORIZACAO_REVOGADA")]
    public async Task Authorization_problems_require_reconnection(string scenario, string code)
    {
        var (provider, _, _) = Create((req, body) => (scenario, req.RequestUri!.AbsolutePath) switch
        {
            ("auth401", "/auth") => Json(new { code = 401, codeDescription = "CLIENT_KEYS_UNAUTHORIZED" }, HttpStatusCode.Unauthorized),
            ("item403", "/items/" + Item) => new HttpResponseMessage(HttpStatusCode.Forbidden),
            ("item404", "/items/" + Item) => new HttpResponseMessage(HttpStatusCode.NotFound),
            ("loginError", "/items/" + Item) => Json(new { id = Item, status = "LOGIN_ERROR", executionStatus = "USER_AUTHORIZATION_REVOKED" }),
            _ => Default(req, body),
        });

        var ex = await Assert.ThrowsAsync<ProviderAuthorizationException>(() => provider.ListBillsAsync("pluggy-items:" + Item, new DateOnly(2026, 11, 1), default));
        Assert.Equal(code, ex.Code);
        Assert.DoesNotContain(Secret, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Temporary_failures_are_retried_later(HttpStatusCode status)
    {
        var (provider, _, _) = Create((req, body) => req.RequestUri!.AbsolutePath == "/accounts" ? new HttpResponseMessage(status) : Default(req, body));
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => provider.ListBillsAsync("pluggy-items:" + Item, new DateOnly(2026, 11, 1), default));
    }

    [Fact]
    public async Task Malformed_responses_are_not_trusted()
    {
        var (provider, _, _) = Create((req, body) => req.RequestUri!.AbsolutePath == "/accounts"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>não é json</html>", Encoding.UTF8, "text/html") }
            : Default(req, body));
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => provider.ListBillsAsync("pluggy-items:" + Item, new DateOnly(2026, 11, 1), default));

        // Ids com caracteres estranhos não viram caminho de URL.
        var (odd, handler, _) = Create((req, body) => req.RequestUri!.AbsolutePath == "/accounts" && req.RequestUri.Query.Contains("CREDIT", StringComparison.Ordinal)
            ? Json(Page(new { id = "../../auth", type = "CREDIT", subtype = "CREDIT_CARD", name = "X", number = "1", itemId = Item }))
            : Default(req, body));
        Assert.Empty(await odd.ListBillsAsync("pluggy-items:" + Item, new DateOnly(2026, 11, 1), default));
        Assert.DoesNotContain(handler.Calls, c => c.Url.Contains("..", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_configured_owner_can_use_a_personal_access()
    {
        var (provider, _, _) = Create();
        Assert.True(provider.IsAvailableFor("titular@teste.local"));
        Assert.False(provider.IsAvailableFor("outra.pessoa@teste.local"));

        var (incomplete, _, _) = Create(options: new PluggyOptions { ClientId = "cliente-teste", ClientSecret = Secret, OwnerEmail = "titular@teste.local" });
        Assert.False(incomplete.IsAvailableFor("titular@teste.local"));
        Assert.Equal(["Pluggy:ItemIds"], new PluggyOptions { ClientId = "c", ClientSecret = "s", OwnerEmail = "x@y" }.Missing());
        Assert.Equal(["a", "b-2"], new PluggyOptions { ItemIds = " a , b-2;a, ../x " }.ParsedItemIds());
    }
}
