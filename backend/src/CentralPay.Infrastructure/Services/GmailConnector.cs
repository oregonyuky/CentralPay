using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CentralPay.Application.Integrations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentralPay.Infrastructure.Services;

/// <summary>
/// Conector do Gmail via REST (OAuth 2.0 com PKCE e API do Gmail v1). Só leitura: lista mensagens que
/// atendem à busca, lê cabeçalhos mínimos e baixa anexos. Tokens e corpos de resposta nunca vão para o log.
/// </summary>
public sealed partial class GmailConnector(HttpClient http, IOptions<GmailOptions> options, ILogger<GmailConnector> logger) : IEmailConnector
{
    private readonly GmailOptions _o = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_o.ClientId) && !string.IsNullOrWhiteSpace(_o.ClientSecret) && !string.IsNullOrWhiteSpace(_o.RedirectUri);

    public bool IsFake => false;

    public Uri BuildAuthorizationUrl(string state, string codeChallenge)
    {
        EnsureConfigured();
        var query = new Dictionary<string, string>
        {
            ["client_id"] = _o.ClientId!,
            ["redirect_uri"] = _o.RedirectUri!,
            ["response_type"] = "code",
            ["scope"] = _o.Scopes,
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            // offline + consent: o Google só devolve refresh token assim.
            ["access_type"] = "offline",
            ["prompt"] = "consent",
        };
        return new Uri(_o.AuthorizationEndpoint + "?" + string.Join('&', query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}")));
    }

    public async Task<EmailTokenGrant> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct)
    {
        EnsureConfigured();
        using var doc = await PostTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["client_id"] = _o.ClientId!,
                ["client_secret"] = _o.ClientSecret!,
                ["redirect_uri"] = _o.RedirectUri!,
            },
            ct);
        var root = doc.RootElement;
        return new EmailTokenGrant(
            Str(root, "refresh_token"),
            Str(root, "access_token") ?? throw new EmailProviderException("Resposta de token sem access_token."),
            Str(root, "scope"),
            EmailFromIdToken(Str(root, "id_token")));
    }

    public async Task<string> GetAccessTokenAsync(string refreshToken, CancellationToken ct)
    {
        // O worker só renova tokens: basta o client id/secret (o redirect URI é usado apenas na API).
        if (string.IsNullOrWhiteSpace(_o.ClientId) || string.IsNullOrWhiteSpace(_o.ClientSecret))
        {
            throw new EmailProviderException("Gmail:ClientId e Gmail:ClientSecret não configurados no worker.");
        }

        using var doc = await PostTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = _o.ClientId!,
                ["client_secret"] = _o.ClientSecret!,
            },
            ct);
        return Str(doc.RootElement, "access_token") ?? throw new EmailProviderException("Resposta de token sem access_token.");
    }

    public async Task<IReadOnlyList<string>> SearchAsync(string accessToken, string query, int max, CancellationToken ct)
    {
        var ids = new List<string>();
        string? pageToken = null;
        do
        {
            var url = $"messages?q={Uri.EscapeDataString(query)}&maxResults={Math.Min(100, max - ids.Count).ToString(CultureInfo.InvariantCulture)}"
                + (pageToken is null ? string.Empty : $"&pageToken={Uri.EscapeDataString(pageToken)}");
            using var doc = await GetJsonAsync(accessToken, url, ct);
            if (doc.RootElement.TryGetProperty("messages", out var messages))
            {
                ids.AddRange(messages.EnumerateArray().Select(m => Str(m, "id")).OfType<string>());
            }

            pageToken = Str(doc.RootElement, "nextPageToken");
        }
        while (pageToken is not null && ids.Count < max);

        return ids.Take(max).ToList();
    }

    public async Task<EmailMessage> GetMessageAsync(string accessToken, string messageId, CancellationToken ct)
    {
        using var doc = await GetJsonAsync(accessToken, $"messages/{Uri.EscapeDataString(messageId)}?format=full", ct);
        var root = doc.RootElement;
        string? from = null, subject = null;
        var authFailed = false;
        var sawGoogleAuth = false;
        var attachments = new List<EmailAttachment>();
        if (root.TryGetProperty("payload", out var payload))
        {
            if (payload.TryGetProperty("headers", out var headers))
            {
                foreach (var h in headers.EnumerateArray())
                {
                    var name = Str(h, "name");
                    if (string.Equals(name, "From", StringComparison.OrdinalIgnoreCase))
                    {
                        from = ParseAddress(Str(h, "value"));
                    }
                    else if (string.Equals(name, "Subject", StringComparison.OrdinalIgnoreCase))
                    {
                        // A API pode devolver o assunto ainda codificado (RFC 2047, ex.: =?UTF-8?B?...?=).
                        subject = DecodeHeader(Str(h, "value"));
                    }
                    else if (!sawGoogleAuth && string.Equals(name, "Authentication-Results", StringComparison.OrdinalIgnoreCase)
                        && Str(h, "value") is { } auth && auth.TrimStart().StartsWith("mx.google.com", StringComparison.OrdinalIgnoreCase))
                    {
                        // Só vale o resultado do próprio Gmail (o primeiro, de mx.google.com); o remetente pode forjar outros.
                        sawGoogleAuth = true;
                        authFailed = DmarcFailed(auth);
                    }
                }
            }

            CollectAttachments(payload, attachments, depth: 0);
        }

        DateTimeOffset? received = null;
        if (Str(root, "internalDate") is { } ms && long.TryParse(ms, NumberStyles.None, CultureInfo.InvariantCulture, out var epochMs))
        {
            received = DateTimeOffset.FromUnixTimeMilliseconds(epochMs);
        }

        return new EmailMessage(messageId, from, subject, received, attachments, authFailed);
    }

    public async Task<byte[]> GetAttachmentAsync(string accessToken, string messageId, string attachmentId, CancellationToken ct)
    {
        using var doc = await GetJsonAsync(accessToken, $"messages/{Uri.EscapeDataString(messageId)}/attachments/{Uri.EscapeDataString(attachmentId)}", ct);
        var data = Str(doc.RootElement, "data") ?? throw new EmailProviderException("Anexo sem conteúdo.");
        return Base64Url(data);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken ct)
    {
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = refreshToken });
            using var response = await http.PostAsync(new Uri(_o.RevocationEndpoint), content, ct);
            if (!response.IsSuccessStatusCode)
            {
                // 400 costuma significar token já revogado ou expirado: a desconexão local segue.
                logger.LogWarning("Revogação no Google respondeu {Status}.", (int)response.StatusCode);
            }
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Revogação no Google falhou: {Error}.", ex.GetType().Name);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Revogação no Google expirou.");
        }
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new EmailAuthorizationException("GMAIL_NAO_CONFIGURADO", "A conexão com o Gmail não está configurada neste servidor.");
        }
    }

    private async Task<JsonDocument> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent(form);
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsync(new Uri(_o.TokenEndpoint), content, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new EmailProviderException("Falha de rede ao falar com o Google.", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                return JsonDocument.Parse(body);
            }

            var error = TryReadError(body);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized && error is "invalid_grant" or "unauthorized_client" or "invalid_client" or "access_denied")
            {
                throw new EmailAuthorizationException(error == "invalid_grant" ? "AUTORIZACAO_REVOGADA" : "AUTORIZACAO_RECUSADA", "O Google recusou a autorização.");
            }

            throw new EmailProviderException($"Google respondeu {(int)response.StatusCode} ({error ?? "sem código"}).");
        }
    }

    private async Task<JsonDocument> GetJsonAsync(string accessToken, string relative, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(_o.ApiBaseUrl), relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new EmailProviderException("Falha de rede ao falar com o Gmail.", ex);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized)
            {
                throw new EmailAuthorizationException("AUTORIZACAO_REVOGADA", "O Gmail recusou o acesso.");
            }

            if (response.StatusCode is HttpStatusCode.Forbidden)
            {
                var error = TryReadError(await response.Content.ReadAsStringAsync(ct));
                if (error is not null && error.Contains("insufficient", StringComparison.OrdinalIgnoreCase))
                {
                    throw new EmailAuthorizationException("ESCOPO_INSUFICIENTE", "A autorização não inclui leitura de mensagens.");
                }

                throw new EmailProviderException("Gmail respondeu 403 (cota ou permissão).");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new EmailProviderException($"Gmail respondeu {(int)response.StatusCode}.");
            }

            return JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        }
    }

    private static void CollectAttachments(JsonElement part, List<EmailAttachment> into, int depth)
    {
        if (depth > 10)
        {
            return;
        }

        var fileName = Str(part, "filename");
        if (!string.IsNullOrEmpty(fileName) && part.TryGetProperty("body", out var body) && Str(body, "attachmentId") is { } attachmentId)
        {
            var size = body.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
            // O attachmentId do Gmail é temporário (muda a cada leitura); a identidade estável é o partId.
            var identity = Str(part, "partId") is { Length: > 0 } partId ? $"part:{partId}" : $"name:{fileName}:{size.ToString(CultureInfo.InvariantCulture)}";
            into.Add(new EmailAttachment(identity.Length <= 200 ? identity : identity[..200], fileName, Str(part, "mimeType"), size, attachmentId));
        }

        if (part.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in parts.EnumerateArray())
            {
                CollectAttachments(child, into, depth + 1);
            }
        }
    }

    internal static bool DmarcFailed(string authenticationResults) =>
        System.Text.RegularExpressions.Regex.IsMatch(authenticationResults, @"(^|[;\s])dmarc\s*=\s*fail\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// Decodifica "encoded-words" (RFC 2047) de um cabeçalho: =?charset?B?base64?= e =?charset?Q?texto?=.
    /// Espaço entre duas palavras codificadas seguidas é descartado, como manda a RFC. Palavra inválida fica como veio.
    /// </summary>
    internal static string? DecodeHeader(string? value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains("=?", StringComparison.Ordinal))
        {
            return value;
        }

        var joined = AdjacentEncodedWords().Replace(value, "$1$2");
        return EncodedWord().Replace(joined, m =>
        {
            try
            {
                var encoding = Encoding.GetEncoding(m.Groups["charset"].Value.Split('*')[0]);
                var text = m.Groups["text"].Value;
                byte[] bytes;
                if (m.Groups["enc"].Value is "B" or "b")
                {
                    bytes = Convert.FromBase64String(text);
                }
                else
                {
                    var buffer = new List<byte>(text.Length);
                    for (var i = 0; i < text.Length; i++)
                    {
                        var c = text[i];
                        if (c == '_')
                        {
                            buffer.Add((byte)' ');
                        }
                        else if (c == '=' && i + 2 < text.Length && byte.TryParse(text.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                        {
                            buffer.Add(b);
                            i += 2;
                        }
                        else
                        {
                            buffer.Add((byte)c);
                        }
                    }

                    bytes = [.. buffer];
                }

                return encoding.GetString(bytes);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or NotSupportedException)
            {
                return m.Value;
            }
        });
    }

    [GeneratedRegex(@"=\?(?<charset>[^?\s]+)\?(?<enc>[BbQq])\?(?<text>[^?\s]*)\?=")]
    private static partial Regex EncodedWord();

    [GeneratedRegex(@"(\?=)\s+(=\?)")]
    private static partial Regex AdjacentEncodedWords();

    internal static string? ParseAddress(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        return MailAddress.TryCreate(header, out var address) ? address.Address.ToLowerInvariant() : null;
    }

    /// <summary>
    /// Lê o e-mail do id_token. Sem conferir assinatura: o token chega direto do endpoint do Google por TLS
    /// (OpenID Connect Core 3.1.3.7) e serve só para exibir a conta mascarada.
    /// </summary>
    internal static string? EmailFromIdToken(string? idToken)
    {
        var parts = idToken?.Split('.');
        if (parts is not { Length: 3 })
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(Base64Url(parts[1]));
            return Str(doc.RootElement, "email");
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    private static byte[] Base64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '=');
        return Convert.FromBase64String(s);
    }

    private static string? TryReadError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e))
            {
                return e.ValueKind == JsonValueKind.String ? e.GetString()
                    : e.TryGetProperty("errors", out var list) && list.GetArrayLength() > 0 ? Str(list[0], "reason") : Str(e, "status");
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
