using System.Net;
using System.Text;
using System.Text.Json;
using CentralPay.Application.Integrations;
using CentralPay.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CentralPay.IntegrationTests;

/// <summary>
/// CT-22 (conector real): leitura das respostas do Google sem rede, com respostas gravadas no formato
/// documentado da Gmail API (v1). Nenhuma chamada sai do processo.
/// </summary>
public class GmailConnectorTests
{
    private sealed class ScriptedHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request, body));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

    private static (GmailConnector Connector, ScriptedHandler Handler) Create(Func<HttpRequestMessage, string?, HttpResponseMessage> respond)
    {
        var handler = new ScriptedHandler(respond);
        var options = Options.Create(new GmailOptions { ClientId = "cliente-teste", ClientSecret = "segredo-teste", RedirectUri = "http://localhost:3000/api/v1/integrations/gmail/callback" });
        return (new GmailConnector(new HttpClient(handler), options, NullLogger<GmailConnector>.Instance), handler);
    }

    private static string B64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [Fact]
    public void Authorization_url_requests_offline_minimal_scope_with_pkce()
    {
        var (connector, _) = Create((_, _) => throw new InvalidOperationException());
        var url = connector.BuildAuthorizationUrl("estado-1", "desafio-1").ToString();

        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge=desafio-1", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", url, StringComparison.Ordinal);
        Assert.Contains("access_type=offline", url, StringComparison.Ordinal);
        Assert.Contains("state=estado-1", url, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("https://www.googleapis.com/auth/gmail.messages.readonly"), url, StringComparison.Ordinal);
        Assert.DoesNotContain("gmail.modify", url, StringComparison.Ordinal);
        Assert.DoesNotContain("mail.google.com", url, StringComparison.Ordinal);
        Assert.False(new GmailConnector(new HttpClient(), Options.Create(new GmailOptions()), NullLogger<GmailConnector>.Instance).IsConfigured);
    }

    [Fact]
    public async Task Code_exchange_sends_verifier_and_reads_email_from_id_token()
    {
        var claims = B64Url(Encoding.UTF8.GetBytes("""{"email":"pessoa.ficticia@gmail.com","email_verified":true}"""));
        var (connector, handler) = Create((_, _) => Json(new { access_token = "a-1", refresh_token = "r-1", scope = "openid email", id_token = $"e30.{claims}.assinatura" }));

        var grant = await connector.ExchangeCodeAsync("codigo", "verificador", default);

        Assert.Equal(("r-1", "a-1", "pessoa.ficticia@gmail.com"), (grant.RefreshToken, grant.AccessToken, grant.AccountEmail));
        var body = handler.Calls.Single().Body!;
        Assert.Contains("code_verifier=verificador", body, StringComparison.Ordinal);
        Assert.Contains("grant_type=authorization_code", body, StringComparison.Ordinal);
        Assert.Equal("https://oauth2.googleapis.com/token", handler.Calls.Single().Request.RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "invalid_grant", "AUTORIZACAO_REVOGADA")]
    [InlineData(HttpStatusCode.Unauthorized, "invalid_client", "AUTORIZACAO_RECUSADA")]
    public async Task Refresh_errors_map_to_reconnection_codes(HttpStatusCode status, string error, string code)
    {
        var (connector, _) = Create((_, _) => Json(new { error }, status));
        var ex = await Assert.ThrowsAsync<EmailAuthorizationException>(() => connector.GetAccessTokenAsync("r-1", default));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public async Task Transient_failures_are_provider_errors_for_retry()
    {
        var (connector, _) = Create((_, _) => Json(new { error = "backendError" }, HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<EmailProviderException>(() => connector.GetAccessTokenAsync("r-1", default));
        await Assert.ThrowsAsync<EmailProviderException>(() => connector.SearchAsync("a-1", "q", 10, default));
    }

    [Fact]
    public async Task Api_401_and_insufficient_scope_require_reconnection()
    {
        var (revoked, _) = Create((_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        Assert.Equal("AUTORIZACAO_REVOGADA", (await Assert.ThrowsAsync<EmailAuthorizationException>(() => revoked.SearchAsync("a", "q", 5, default))).Code);

        var (scope, _) = Create((_, _) => Json(new { error = new { code = 403, errors = new[] { new { reason = "insufficientPermissions" } }, status = "PERMISSION_DENIED" } }, HttpStatusCode.Forbidden));
        Assert.Equal("ESCOPO_INSUFICIENTE", (await Assert.ThrowsAsync<EmailAuthorizationException>(() => scope.GetMessageAsync("a", "m", default))).Code);
    }

    [Fact]
    public async Task Search_pages_until_the_limit_with_bearer_token()
    {
        var (connector, handler) = Create((request, _) => request.RequestUri!.Query.Contains("pageToken=p2", StringComparison.Ordinal)
            ? Json(new { messages = new[] { new { id = "m3" }, new { id = "m4" } } })
            : Json(new { messages = new[] { new { id = "m1" }, new { id = "m2" } }, nextPageToken = "p2" }));

        var ids = await connector.SearchAsync("a-1", "from:(x@y.example) has:attachment", 3, default);

        Assert.Equal(["m1", "m2", "m3"], ids);
        Assert.Equal(2, handler.Calls.Count);
        Assert.All(handler.Calls, c => Assert.Equal("Bearer a-1", c.Request.Headers.Authorization!.ToString()));
        Assert.StartsWith("https://gmail.googleapis.com/gmail/v1/users/me/messages?q=from%3A%28x%40y.example%29", handler.Calls[0].Request.RequestUri!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Message_reads_only_sender_subject_date_and_nested_attachments()
    {
        var message = new
        {
            id = "m1",
            internalDate = "1766232000000",
            payload = new
            {
                mimeType = "multipart/mixed",
                headers = new[]
                {
                    new { name = "Authentication-Results", value = "mx.google.com; dkim=pass header.i=@agua-ficticia.example; spf=pass; dmarc=pass (p=REJECT) header.from=agua-ficticia.example" },
                    new { name = "From", value = "\"Água Fictícia\" <Faturas@Agua-Ficticia.example>" },
                    new { name = "Subject", value = "Fatura de dezembro" },
                },
                parts = new object[]
                {
                    new { mimeType = "text/plain", filename = "", body = new { size = 10, data = B64Url("corpo do e-mail"u8.ToArray()) } },
                    new
                    {
                        mimeType = "multipart/related",
                        filename = "",
                        body = new { size = 0 },
                        parts = new object[] { new { partId = "1.1", mimeType = "application/pdf", filename = "fatura.pdf", body = new { attachmentId = "att-1", size = 2048 } } },
                    },
                },
            },
        };
        var pdf = "%PDF-1.4 fictício"u8.ToArray();
        var (connector, _) = Create((request, _) => request.RequestUri!.AbsolutePath.EndsWith("/attachments/att-1", StringComparison.Ordinal)
            ? Json(new { size = pdf.Length, data = B64Url(pdf) })
            : Json(message));

        var read = await connector.GetMessageAsync("a", "m1", default);

        Assert.Equal("faturas@agua-ficticia.example", read.FromAddress);
        Assert.Equal("Fatura de dezembro", read.Subject);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1766232000000), read.ReceivedAt);
        Assert.False(read.SenderAuthenticationFailed);
        var attachment = Assert.Single(read.Attachments);
        // Identidade estável = partId; o attachmentId (temporário no Gmail) só serve para baixar.
        Assert.Equal(("part:1.1", "att-1", "fatura.pdf", "application/pdf", 2048L), (attachment.AttachmentId, attachment.DownloadId, attachment.FileName, attachment.MimeType, attachment.Size));
        Assert.Equal(pdf, await connector.GetAttachmentAsync("a", "m1", "att-1", default));
    }

    [Theory]
    [InlineData("mx.google.com; dkim=none; spf=softfail; dmarc=fail (p=NONE) header.from=agua-ficticia.example", true)]
    [InlineData("mx.google.com; spf=pass; dmarc=pass header.from=agua-ficticia.example", false)]
    [InlineData("mx.google.com; spf=neutral", false)]
    public void Dmarc_failure_is_detected(string header, bool failed) => Assert.Equal(failed, GmailConnector.DmarcFailed(header));

    [Fact]
    public async Task Forged_authentication_results_from_the_sender_are_ignored()
    {
        // O remetente pode incluir o próprio cabeçalho; só o primeiro de mx.google.com conta.
        var message = new
        {
            id = "m1",
            payload = new
            {
                headers = new[]
                {
                    new { name = "Authentication-Results", value = "mx.google.com; spf=fail; dmarc=fail (p=REJECT) header.from=agua-ficticia.example" },
                    new { name = "Authentication-Results", value = "mx.google.com; dmarc=pass" },
                    new { name = "From", value = "faturas@agua-ficticia.example" },
                },
            },
        };
        var (connector, _) = Create((_, _) => Json(message));
        Assert.True((await connector.GetMessageAsync("a", "m1", default)).SenderAuthenticationFailed);
    }

    [Theory]
    [InlineData("Nome <a@b.example>", "a@b.example")]
    [InlineData("A@B.Example", "a@b.example")]
    [InlineData("sem endereço", null)]
    [InlineData(null, null)]
    public void Address_parsing_is_strict(string? header, string? expected) => Assert.Equal(expected, GmailConnector.ParseAddress(header));

    [Fact]
    public async Task Revocation_failures_never_throw()
    {
        var (connector, handler) = Create((_, _) => throw new HttpRequestException("rede"));
        await connector.RevokeAsync("r-1", default);
        Assert.Equal("https://oauth2.googleapis.com/revoke", handler.Calls.Single().Request.RequestUri!.ToString());
    }

    [Theory]
    [InlineData("IMOBILIARIA SISTEMA - ALUGUEL VENCTO 08/12/2026", "IMOBILIARIA SISTEMA - ALUGUEL VENCTO 08/12/2026")]
    [InlineData("=?UTF-8?B?SU1PQklMSUFSSUEgU0lTVEVNQSAtIEFMVUdVRUwgVkVOQ1RPIDA4LzEyLzIwMjY=?=", "IMOBILIARIA SISTEMA - ALUGUEL VENCTO 08/12/2026")]
    [InlineData("=?ISO-8859-1?Q?IMOBILI=C1RIA_SISTEMA_-_ALUGUEL?=", "IMOBILIÁRIA SISTEMA - ALUGUEL")]
    [InlineData("=?utf-8?q?Fatura_de?= =?utf-8?q?_=C3=A1gua?=", "Fatura de água")]
    [InlineData("Aviso: =?UTF-8?B?QUxVR1VFTA==?= vence", "Aviso: ALUGUEL vence")]
    [InlineData("=?x-desconhecido?B?QUxVR1VFTA==?=", "=?x-desconhecido?B?QUxVR1VFTA==?=")]
    public void Decodes_encoded_subjects(string raw, string expected) => Assert.Equal(expected, GmailConnector.DecodeHeader(raw));
}
