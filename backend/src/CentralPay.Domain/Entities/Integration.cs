using System.Globalization;
using System.Net.Mail;
using System.Text;
using CentralPay.Domain.Common;

namespace CentralPay.Domain.Entities;

/// <summary>Resultado da conferência de uma mensagem contra uma regra.</summary>
public enum RuleMatch
{
    Ok,
    Sender,
    Subject,
}

public enum IntegrationType
{
    GMAIL,

    /// <summary>Provedor de faturas (fase 3, RF-051): DDA por parceiro ou API oficial de fornecedor. Ver <see cref="Integration.ProviderKey"/>.</summary>
    PROVEDOR,
}

public enum IntegrationStatus
{
    /// <summary>Autorização iniciada, aguardando o retorno do provedor.</summary>
    PENDENTE,

    ATIVA,

    /// <summary>Token revogado ou expirado: a sincronização para até o titular reconectar (RF-041).</summary>
    REQUER_RECONEXAO,

    DESCONECTADA,
}

/// <summary>
/// Conexão de uma caixa de e-mail do titular (fase 2, RF-037 a RF-042). O refresh token é gravado
/// criptografado (Data Protection, propósito próprio) e nunca sai da aplicação.
/// </summary>
public sealed class Integration : OwnedEntity
{
    private Integration()
    {
    }

    public Integration(Guid ownerUserId, IntegrationType type) : base(ownerUserId)
    {
        if (type is IntegrationType.PROVEDOR)
        {
            throw new ArgumentException("Use Integration.ForProvider para provedores de faturas.", nameof(type));
        }

        Type = type;
        Status = IntegrationStatus.PENDENTE;
        InitialDays = 90;
    }

    /// <summary>Conexão com um provedor de faturas (fase 3). O consentimento é registrado em <see cref="Activate"/>.</summary>
    public static Integration ForProvider(Guid ownerUserId, string providerKey, int initialDays)
    {
        var key = providerKey?.Trim().ToLowerInvariant() ?? string.Empty;
        if (key.Length is 0 or > 60 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new ArgumentException("Chave de provedor inválida.", nameof(providerKey));
        }

        return new Integration(ownerUserId, key, Math.Clamp(initialDays, 1, 365));
    }

    private Integration(Guid ownerUserId, string providerKey, int initialDays) : base(ownerUserId)
    {
        Type = IntegrationType.PROVEDOR;
        ProviderKey = providerKey;
        Status = IntegrationStatus.PENDENTE;
        InitialDays = initialDays;
    }

    public IntegrationType Type { get; private set; }

    /// <summary>Qual provedor de faturas (ex.: "simulado-dda"). Nulo no Gmail.</summary>
    public string? ProviderKey { get; private set; }

    public IntegrationStatus Status { get; private set; }

    /// <summary>Conta conectada, já mascarada (ex.: "fe•••@gmail.com").</summary>
    public string? AccountReference { get; private set; }

    /// <summary>Refresh token. Criptografado no banco pelo conversor do EF.</summary>
    public string? RefreshToken { get; private set; }

    public string? Scopes { get; private set; }

    public DateTimeOffset? ConsentAt { get; private set; }

    public DateTimeOffset? DisconnectedAt { get; private set; }

    public DateTimeOffset? LastSyncAt { get; private set; }

    /// <summary>Até quando as mensagens já foram buscadas (início da última sincronização concluída).</summary>
    public DateTimeOffset? SyncedThrough { get; private set; }

    /// <summary>Mensagens que a busca do Gmail devolveu na última sincronização bem-sucedida (antes da conferência das regras).</summary>
    public int? LastSyncFound { get; private set; }

    /// <summary>Das encontradas, quantas foram recusadas só pelos termos do assunto.</summary>
    public int? LastSyncSubjectRejected { get; private set; }

    /// <summary>Mensagens dos remetentes cadastrados encontradas na última sincronização bem-sucedida.</summary>
    public int? LastSyncMessages { get; private set; }

    /// <summary>Importações novas criadas na última sincronização bem-sucedida.</summary>
    public int? LastSyncImported { get; private set; }

    public string? LastErrorCode { get; private set; }

    /// <summary>Sincronização periódica opt-in.</summary>
    public bool SyncEnabled { get; private set; }

    /// <summary>Quantos dias para trás a primeira sincronização cobre.</summary>
    public int InitialDays { get; private set; }

    /// <summary>Hash do state OAuth pendente (uso único).</summary>
    public string? PendingStateHash { get; private set; }

    /// <summary>Code verifier PKCE pendente. Criptografado no banco.</summary>
    public string? PendingVerifier { get; private set; }

    public DateTimeOffset? PendingExpiresAt { get; private set; }

    public void BeginAuthorization(string stateHash, string verifier, DateTimeOffset expiresAt)
    {
        PendingStateHash = stateHash;
        PendingVerifier = verifier;
        PendingExpiresAt = expiresAt;
        if (Status is IntegrationStatus.DESCONECTADA)
        {
            Status = IntegrationStatus.PENDENTE;
        }
    }

    public void ClearPendingAuthorization()
    {
        PendingStateHash = null;
        PendingVerifier = null;
        PendingExpiresAt = null;
    }

    public void Activate(string refreshToken, string? scopes, string? accountReference, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new DomainException("TOKEN_AUSENTE", "O provedor não devolveu uma autorização permanente. Tente conectar de novo.");
        }

        RefreshToken = refreshToken;
        Scopes = scopes;
        AccountReference = accountReference ?? AccountReference;
        ConsentAt = now;
        DisconnectedAt = null;
        LastErrorCode = null;
        Status = IntegrationStatus.ATIVA;
        ClearPendingAuthorization();
    }

    public void RequireReconnection(string errorCode)
    {
        Status = IntegrationStatus.REQUER_RECONEXAO;
        LastErrorCode = errorCode;
        RefreshToken = null;
    }

    public void RecordSyncSuccess(DateTimeOffset startedAt, DateTimeOffset finishedAt, int messages = 0, int imported = 0, int found = 0, int subjectRejected = 0)
    {
        LastSyncFound = found;
        LastSyncSubjectRejected = subjectRejected;
        SyncedThrough = startedAt;
        LastSyncAt = finishedAt;
        LastErrorCode = null;
        LastSyncMessages = messages;
        LastSyncImported = imported;
    }

    /// <summary>
    /// Volta a buscar o período inicial inteiro na próxima sincronização. Usado quando as regras ou o período
    /// mudam: uma regra nova ou corrigida precisa ver os e-mails antigos, não só os do último dia.
    /// A identidade (mensagem, anexo) impede duplicatas.
    /// </summary>
    public void ResetCursor()
    {
        SyncedThrough = null;
    }

    /// <summary>Falha transitória: guarda o motivo; cursor e última sincronização bem-sucedida não mudam.</summary>
    public void RecordSyncError(string errorCode)
    {
        LastErrorCode = errorCode;
    }

    public void Configure(bool? syncEnabled, int? initialDays)
    {
        if (initialDays is { } days)
        {
            if (days is < 1 or > 365)
            {
                throw new DomainException("PERIODO_INVALIDO", "O período inicial deve ficar entre 1 e 365 dias.", "initialDays");
            }

            if (days != InitialDays)
            {
                InitialDays = days;
                ResetCursor();
            }
        }

        if (syncEnabled is { } enabled)
        {
            SyncEnabled = enabled;
        }
    }

    public void Disconnect(DateTimeOffset now)
    {
        Status = IntegrationStatus.DESCONECTADA;
        RefreshToken = null;
        SyncEnabled = false;
        DisconnectedAt = now;
        SyncedThrough = null;
        ClearPendingAuthorization();
    }

    /// <summary>"fulano@gmail.com" → "fu•••@gmail.com".</summary>
    public static string? MaskAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var at = address.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0)
        {
            return "•••";
        }

        var local = address[..at];
        return string.Concat(local.AsSpan(0, Math.Min(2, local.Length)), "•••", address.AsSpan(at));
    }
}

/// <summary>
/// Regra de remetente: só mensagens deste endereço exato (ou deste domínio exato) entram, ligadas a um fornecedor (RF-038).
/// </summary>
public sealed class IntegrationRule : OwnedEntity
{
    private IntegrationRule()
    {
        SenderPattern = string.Empty;
    }

    public IntegrationRule(Guid ownerUserId, Guid integrationId, string? senderPattern, string? subjectTerms, Guid supplierId)
        : base(ownerUserId)
    {
        IntegrationId = integrationId;
        SenderPattern = NormalizeSender(senderPattern);
        SubjectTerms = NormalizeTerms(subjectTerms);
        SupplierId = supplierId;
        Active = true;
    }

    public Guid IntegrationId { get; private set; }

    /// <summary>"faturas@empresa.com.br" (endereço) ou "@empresa.com.br" (domínio).</summary>
    public string SenderPattern { get; private set; }

    /// <summary>Termos que precisam aparecer no assunto (todos), separados por espaço. Opcional.</summary>
    public string? SubjectTerms { get; private set; }

    public Guid SupplierId { get; private set; }

    public bool Active { get; private set; }

    public bool IsDomain => SenderPattern.StartsWith('@');

    public void Update(string? senderPattern, string? subjectTerms, Guid? supplierId, bool? active)
    {
        if (senderPattern is not null)
        {
            SenderPattern = NormalizeSender(senderPattern);
        }

        if (subjectTerms is not null)
        {
            SubjectTerms = NormalizeTerms(subjectTerms);
        }

        if (supplierId is { } s)
        {
            SupplierId = s;
        }

        if (active is { } a)
        {
            Active = a;
        }
    }

    /// <summary>Confere o remetente e o assunto de uma mensagem. Comparação exata, sem subdomínios.</summary>
    public bool Matches(string? fromAddress, string? subject) => Check(fromAddress, subject) == RuleMatch.Ok;

    /// <summary>Como <see cref="Matches"/>, mas diz o que falhou: remetente ou assunto.</summary>
    public RuleMatch Check(string? fromAddress, string? subject)
    {
        if (!Active || string.IsNullOrWhiteSpace(fromAddress))
        {
            return RuleMatch.Sender;
        }

        var from = fromAddress.Trim().ToLowerInvariant();
        var senderOk = IsDomain
            ? from.EndsWith(SenderPattern, StringComparison.Ordinal) && from.IndexOf('@', StringComparison.Ordinal) == from.Length - SenderPattern.Length
            : string.Equals(from, SenderPattern, StringComparison.Ordinal);
        if (!senderOk)
        {
            return RuleMatch.Sender;
        }

        if (SubjectTerms is null)
        {
            return RuleMatch.Ok;
        }

        // Sem diferença de maiúsculas nem de acentos: "Aluguél" encontra "ALUGUEL".
        var normalizedSubject = Fold(subject ?? string.Empty);
        return SubjectTerms.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(t => normalizedSubject.Contains(Fold(t), StringComparison.Ordinal))
            ? RuleMatch.Ok
            : RuleMatch.Subject;
    }

    private static string Fold(string value)
    {
        var decomposed = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string NormalizeSender(string? value)
    {
        var v = value?.Trim().ToLowerInvariant() ?? string.Empty;
        if (v.Length is 0 or > 200)
        {
            throw new DomainException("REMETENTE_INVALIDO", "Informe o e-mail do remetente ou o domínio (ex.: @empresa.com.br).", "senderPattern");
        }

        if (!v.Contains('@', StringComparison.Ordinal))
        {
            v = "@" + v;
        }

        var at = v.IndexOf('@', StringComparison.Ordinal);
        var labels = v[(at + 1)..].Split('.');
        var validDomain = labels.Length >= 2 && labels.All(l => l.Length is > 0 and <= 63 && l.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && l[0] != '-' && l[^1] != '-');
        if (!validDomain)
        {
            throw new DomainException("REMETENTE_INVALIDO", "Domínio inválido. Use, por exemplo, @empresa.com.br.", "senderPattern");
        }

        if (at == 0)
        {
            return v;
        }

        // Caracteres restritos: o padrão entra na busca do Gmail e não pode carregar operadores.
        var local = v[..at];
        if (!local.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '%' or '+' or '-')
            || !MailAddress.TryCreate(v, out var address) || !string.Equals(address.Address, v, StringComparison.Ordinal))
        {
            throw new DomainException("REMETENTE_INVALIDO", "E-mail do remetente inválido.", "senderPattern");
        }

        return v;
    }

    private static string? NormalizeTerms(string? value)
    {
        var v = value?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(v))
        {
            return null;
        }

        if (v.Length > 120)
        {
            throw new DomainException("ASSUNTO_INVALIDO", "Use no máximo 120 caracteres nos termos do assunto.", "subjectTerms");
        }

        // Só letras, números e espaços: os termos entram na busca do Gmail e não podem virar operadores.
        if (!v.All(c => char.IsLetterOrDigit(c) || c == ' '))
        {
            throw new DomainException("ASSUNTO_INVALIDO", "Use só letras, números e espaços nos termos do assunto.", "subjectTerms");
        }

        return string.Join(' ', v.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
