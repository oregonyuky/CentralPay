namespace CentralPay.Application.Integrations;

/// <summary>
/// Porta do conector de e-mail (ERS 9.4 IEmailConnector). A implementação real fala com o Gmail;
/// a falsa serve aos testes e ao ambiente de desenvolvimento. Nada aqui lê o corpo do e-mail.
/// </summary>
public interface IEmailConnector
{
    /// <summary>Se há credenciais configuradas para conectar.</summary>
    bool IsConfigured { get; }

    /// <summary>Se é o conector de teste (só em Development e nos testes automatizados).</summary>
    bool IsFake { get; }

    /// <summary>URL de autorização do provedor, com state e desafio PKCE (S256).</summary>
    Uri BuildAuthorizationUrl(string state, string codeChallenge);

    /// <summary>Troca o código de autorização por tokens. Lança <see cref="EmailAuthorizationException"/> se o provedor recusar.</summary>
    Task<EmailTokenGrant> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct);

    /// <summary>Obtém um access token novo. Lança <see cref="EmailAuthorizationException"/> se o refresh token foi revogado.</summary>
    Task<string> GetAccessTokenAsync(string refreshToken, CancellationToken ct);

    /// <summary>Ids das mensagens que atendem à busca, das mais novas para as mais antigas, até <paramref name="max"/>.</summary>
    Task<IReadOnlyList<string>> SearchAsync(string accessToken, string query, int max, CancellationToken ct);

    /// <summary>Cabeçalhos mínimos e lista de anexos de uma mensagem (sem o corpo).</summary>
    Task<EmailMessage> GetMessageAsync(string accessToken, string messageId, CancellationToken ct);

    Task<byte[]> GetAttachmentAsync(string accessToken, string messageId, string attachmentId, CancellationToken ct);

    /// <summary>Revoga a autorização no provedor. Melhor esforço: falha de rede não impede a desconexão local.</summary>
    Task RevokeAsync(string refreshToken, CancellationToken ct);
}

public sealed record EmailTokenGrant(string? RefreshToken, string AccessToken, string? Scopes, string? AccountEmail);

/// <summary>Remetente já extraído do cabeçalho From (só o endereço, em minúsculas).</summary>
/// <param name="SenderAuthenticationFailed">O próprio Gmail marcou o remetente como falso (DMARC fail): não importar.</param>
public sealed record EmailMessage(string Id, string? FromAddress, string? Subject, DateTimeOffset? ReceivedAt, IReadOnlyList<EmailAttachment> Attachments, bool SenderAuthenticationFailed = false);

/// <param name="AttachmentId">Identidade estável do anexo dentro da mensagem (no Gmail, o partId); é o que evita importar duas vezes.</param>
/// <param name="DownloadId">Token para baixar o conteúdo. No Gmail ele muda a cada leitura e passa de 400 caracteres: nunca é guardado.</param>
public sealed record EmailAttachment(string AttachmentId, string FileName, string? MimeType, long Size, string DownloadId);

/// <summary>Autorização recusada, revogada ou expirada (invalid_grant). Leva a integração a REQUER_RECONEXAO.</summary>
public sealed class EmailAuthorizationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Falha temporária do provedor (rede, 5xx, limite de cota). O job tenta de novo com backoff.</summary>
public sealed class EmailProviderException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class GmailOptions
{
    public const string Section = "Gmail";

    /// <summary>"Google" (padrão) ou "Fake" (só Development e testes).</summary>
    public string Mode { get; set; } = "Google";

    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>Precisa coincidir com a URI cadastrada no Google Cloud, ex.: http://localhost:3000/api/v1/integrations/gmail/callback.</summary>
    public string? RedirectUri { get; set; }

    /// <summary>
    /// Escopos pedidos. gmail.messages.readonly é o menor que lê mensagens e anexos (conferido no documento de descoberta
    /// da API do Gmail em 20/12/2026); "openid email" só traz o endereço da conta. Se o projeto no Google não aceitar o
    /// escopo novo, use https://www.googleapis.com/auth/gmail.readonly.
    /// </summary>
    public string Scopes { get; set; } = "openid email https://www.googleapis.com/auth/gmail.messages.readonly";

    public string AuthorizationEndpoint { get; set; } = "https://accounts.google.com/o/oauth2/v2/auth";

    public string TokenEndpoint { get; set; } = "https://oauth2.googleapis.com/token";

    public string RevocationEndpoint { get; set; } = "https://oauth2.googleapis.com/revoke";

    public string ApiBaseUrl { get; set; } = "https://gmail.googleapis.com/gmail/v1/users/me/";

    /// <summary>Limite de mensagens lidas por sincronização.</summary>
    public int MaxMessagesPerSync { get; set; } = 50;

    /// <summary>Intervalo da sincronização periódica (opt-in).</summary>
    public int SyncIntervalHours { get; set; } = 6;

    public int TimeoutSeconds { get; set; } = 30;
}

/// <summary>Linha de diagnóstico na inicialização: diz o modo e o que falta, nunca os valores.</summary>
public static class GmailStartup
{
    public static void Log(GmailOptions o, Microsoft.Extensions.Logging.ILogger logger, bool needsRedirect)
    {
        if (string.Equals(o.Mode, "Fake", StringComparison.OrdinalIgnoreCase))
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(logger, "Gmail: caixa simulada (Gmail:Mode=Fake).");
            return;
        }

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(o.ClientId))
        {
            missing.Add("Gmail:ClientId");
        }

        if (string.IsNullOrWhiteSpace(o.ClientSecret))
        {
            missing.Add("Gmail:ClientSecret");
        }

        if (needsRedirect && string.IsNullOrWhiteSpace(o.RedirectUri))
        {
            missing.Add("Gmail:RedirectUri");
        }

        if (missing.Count == 0)
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(logger, "Gmail: Google real configurado (redirect {RedirectUri}).", needsRedirect ? o.RedirectUri : "não usado no worker");
        }
        else
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(logger, "Gmail: indisponível; faltam {Missing}.", string.Join(", ", missing));
        }
    }
}
