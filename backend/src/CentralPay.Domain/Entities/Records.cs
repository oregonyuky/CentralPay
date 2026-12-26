using CentralPay.Domain.Common;

namespace CentralPay.Domain.Entities;

/// <summary>Registro de quitação (RF-046..048). No MVP somente MANUAL e integral.</summary>
public sealed class PaymentRecord : OwnedEntity
{
    private PaymentRecord()
    {
    }

    public PaymentRecord(Guid ownerUserId, Guid invoiceId, decimal amount, DateOnly paidOn, PaymentMethod method, Guid? evidenceDocumentId, Guid declaredBy)
        : base(ownerUserId)
    {
        Money.EnsurePositive(amount, "amount");
        InvoiceId = invoiceId;
        Amount = amount;
        PaidOn = paidOn;
        Method = method;
        EvidenceDocumentId = evidenceDocumentId;
        DeclaredBy = declaredBy;
        Origin = PaymentRecordOrigin.MANUAL;
        State = PaymentRecordState.ACTIVE;
    }

    public Guid InvoiceId { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly PaidOn { get; private set; }

    public PaymentMethod Method { get; private set; }

    public Guid? EvidenceDocumentId { get; private set; }

    public PaymentRecordOrigin Origin { get; private set; }

    public PaymentRecordState State { get; private set; }

    public Guid DeclaredBy { get; private set; }

    public DateTimeOffset? ReversedAt { get; private set; }

    public string? ReversalReason { get; private set; }

    /// <summary>Corrige/estorna o registro declarado. Não reverte transação bancária (RF-047).</summary>
    public void Reverse(string? reason, DateTimeOffset now)
    {
        if (State != PaymentRecordState.ACTIVE)
        {
            throw new DomainException("REGISTRO_JA_ESTORNADO", "Este registro de pagamento já foi corrigido.");
        }

        if (Origin != PaymentRecordOrigin.MANUAL)
        {
            throw new DomainException("REGISTRO_NAO_MANUAL", "Somente registros manuais podem ser corrigidos pelo titular.");
        }

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 3)
        {
            throw new DomainException("MOTIVO_OBRIGATORIO", "Informe o motivo da correção.", "reason");
        }

        if (trimmed.Length > 500)
        {
            throw new DomainException("CAMPO_MUITO_LONGO", "O motivo deve ter no máximo 500 caracteres.", "reason");
        }

        State = PaymentRecordState.REVERSED;
        ReversedAt = now;
        ReversalReason = trimmed;
    }
}

/// <summary>Evento append-only do histórico da fatura (RF-018, RF-070). Metadados sempre redigidos.</summary>
public sealed class InvoiceEvent : IOwned
{
    private InvoiceEvent()
    {
        EventType = string.Empty;
        Metadata = "{}";
    }

    public InvoiceEvent(Guid ownerUserId, Guid invoiceId, ActorType actorType, Guid? actorId, string eventType, string? reason, string metadataJson, DateTimeOffset occurredAt)
    {
        OwnerUserId = ownerUserId;
        InvoiceId = invoiceId;
        ActorType = actorType;
        ActorId = actorId;
        EventType = eventType;
        Reason = reason;
        Metadata = metadataJson;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid OwnerUserId { get; private set; }

    public Guid InvoiceId { get; private set; }

    public ActorType ActorType { get; private set; }

    public Guid? ActorId { get; private set; }

    public string EventType { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>JSON com metadados redigidos (nunca códigos de pagamento).</summary>
    public string Metadata { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }
}

/// <summary>Arquivo armazenado em storage privado (RF-028..030).</summary>
public sealed class Document : OwnedEntity
{
    private Document()
    {
        OriginalName = string.Empty;
        StorageKey = string.Empty;
        MimeType = string.Empty;
        Sha256 = string.Empty;
    }

    public Document(Guid ownerUserId, string originalName, string storageKey, string mimeType, long sizeBytes, string sha256, DocumentPurpose purpose)
        : base(ownerUserId)
    {
        OriginalName = originalName;
        StorageKey = storageKey;
        MimeType = mimeType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        Purpose = purpose;
        ScanState = DocumentScanState.ASSINATURA_VALIDADA;
    }

    public Guid? InvoiceId { get; private set; }

    public Guid? ImportId { get; private set; }

    public string OriginalName { get; private set; }

    public string StorageKey { get; private set; }

    public string MimeType { get; private set; }

    public long SizeBytes { get; private set; }

    public string Sha256 { get; private set; }

    public DocumentPurpose Purpose { get; private set; }

    public DocumentScanState ScanState { get; private set; }

    public DateTimeOffset? DeletionAt { get; private set; }

    public bool IsDeleted => DeletionAt is not null;

    public void AttachToInvoice(Guid invoiceId) => InvoiceId = invoiceId;

    public void DetachFromInvoice() => InvoiceId = null;

    public void AttachToImport(Guid importId) => ImportId = importId;

    public void MarkDeleted(DateTimeOffset now) => DeletionAt ??= now;
}

/// <summary>Item da fila de importação (RF-029, RF-034).</summary>
public sealed class Import : OwnedEntity
{
    private Import()
    {
        SourceScope = string.Empty;
    }

    public Import(Guid ownerUserId, ImportSource source, string sourceScope, string? sha256) : base(ownerUserId)
    {
        Source = source;
        SourceScope = sourceScope;
        Sha256 = sha256;
        Status = ImportStatus.RECEBIDO;
    }

    public ImportSource Source { get; private set; }

    /// <summary>Integração de origem (Gmail). Nulo no upload manual.</summary>
    public Guid? IntegrationId { get; private set; }

    /// <summary>Remetente da mensagem de origem (só o endereço; o corpo do e-mail nunca é guardado).</summary>
    public string? ExternalSender { get; private set; }

    /// <summary>Data da mensagem de origem.</summary>
    public DateTimeOffset? ExternalReceivedAt { get; private set; }

    public ImportStatus Status { get; private set; }

    public string? ExternalMessageId { get; private set; }

    public string? ExternalAttachmentId { get; private set; }

    public string SourceScope { get; private set; }

    public string? Sha256 { get; private set; }

    public string? ErrorCode { get; private set; }

    public Guid? InvoiceId { get; private set; }

    public Guid? DocumentId { get; private set; }

    /// <summary>Importação de um anexo de e-mail (RF-039). A identidade externa evita duplicata (RF-040).</summary>
    public static Import FromEmail(Guid ownerUserId, Guid integrationId, string messageId, string attachmentId, string sender, DateTimeOffset? receivedAt, string? sha256)
    {
        var import = new Import(ownerUserId, ImportSource.GMAIL, ScopeFor(integrationId), sha256)
        {
            IntegrationId = integrationId,
            ExternalMessageId = messageId,
            ExternalAttachmentId = attachmentId,
            ExternalSender = sender,
            ExternalReceivedAt = receivedAt,
        };
        return import;
    }

    public static string ScopeFor(Guid integrationId) => $"gmail:{integrationId:N}";

    /// <summary>Constante gravada em <see cref="ExternalAttachmentId"/> das importações de provedor: um boleto por item.</summary>
    public const string ProviderItem = "fatura";

    /// <summary>
    /// Fatura de um provedor (fase 3, RF-051). A identidade (integração, id externo) evita duplicata entre sincronizações;
    /// <paramref name="issuer"/> é só o nome do beneficiário ou fornecedor, nunca documento de pessoa física.
    /// </summary>
    public static Import FromProvider(Guid ownerUserId, Guid integrationId, ImportSource source, string externalId, string issuer, DateTimeOffset? receivedAt)
    {
        if (source is not (ImportSource.DDA or ImportSource.API_FORNECEDOR))
        {
            throw new ArgumentException("Origem de provedor inválida.", nameof(source));
        }

        return new Import(ownerUserId, source, ProviderScopeFor(integrationId), null)
        {
            IntegrationId = integrationId,
            ExternalMessageId = externalId,
            ExternalAttachmentId = ProviderItem,
            ExternalSender = issuer.Length <= 200 ? issuer : issuer[..200],
            ExternalReceivedAt = receivedAt,
        };
    }

    public static string ProviderScopeFor(Guid integrationId) => $"provider:{integrationId:N}";

    /// <summary>Campos extraídos (fase 2). Nulo no MVP.</summary>
    public string? ExtractedFields { get; private set; }

    /// <summary>Grava o snapshot da extração automática (fase 2), sem códigos de pagamento em claro.</summary>
    public void RecordExtraction(string snapshotJson) => ExtractedFields = snapshotJson;

    /// <param name="documentId">Nulo quando a origem traz só dados estruturados (provedor sem PDF).</param>
    public void MoveToReview(Guid? documentId, Guid draftInvoiceId)
    {
        DocumentId = documentId;
        InvoiceId = draftInvoiceId;
        Status = ImportStatus.REVISAO;
    }

    public void Complete(Guid invoiceId)
    {
        if (Status is ImportStatus.CONCLUIDO)
        {
            throw new DomainException("IMPORTACAO_CONCLUIDA", "Esta importação já foi concluída.");
        }

        InvoiceId = invoiceId;
        Status = ImportStatus.CONCLUIDO;
    }

    public void MarkDuplicate(Guid? existingInvoiceId)
    {
        Status = ImportStatus.DUPLICADO;
        InvoiceId = existingInvoiceId;
    }

    public void Fail(string errorCode)
    {
        Status = ImportStatus.FALHA;
        ErrorCode = errorCode;
    }
}

/// <summary>Notificação interna (RF-064/065). <see cref="DedupeKey"/> impede repetição.</summary>
public sealed class Notification : OwnedEntity
{
    private Notification()
    {
        Title = string.Empty;
        Message = string.Empty;
        DedupeKey = string.Empty;
    }

    public Notification(Guid ownerUserId, Guid? invoiceId, NotificationKind kind, string title, string message, DateTimeOffset scheduledFor, string dedupeKey)
        : base(ownerUserId)
    {
        InvoiceId = invoiceId;
        Kind = kind;
        Title = title;
        Message = message;
        ScheduledFor = scheduledFor;
        DedupeKey = dedupeKey;
    }

    public Guid? InvoiceId { get; private set; }

    public NotificationKind Kind { get; private set; }

    public string Title { get; private set; }

    public string Message { get; private set; }

    public DateTimeOffset ScheduledFor { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public string DedupeKey { get; private set; }

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;

    public void MarkDelivered(DateTimeOffset now) => DeliveredAt ??= now;
}

/// <summary>Preferências de notificação do titular (padrão 7, 3 e 1 dias).</summary>
public sealed class NotificationPreference : IOwned, ITimestamped
{
    public static readonly int[] DefaultDaysBefore = [7, 3, 1];

    private NotificationPreference()
    {
        DaysBefore = DefaultDaysBefore.ToArray();
    }

    public NotificationPreference(Guid ownerUserId)
    {
        OwnerUserId = ownerUserId;
        DaysBefore = DefaultDaysBefore.ToArray();
        InAppEnabled = true;
        EmailEnabled = false;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid OwnerUserId { get; private set; }

    public int[] DaysBefore { get; private set; }

    public bool InAppEnabled { get; private set; }

    /// <summary>Envio por e-mail é fase 2 (RF-067); persistido mas desabilitado na UI do MVP.</summary>
    public bool EmailEnabled { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public void Update(IEnumerable<int> daysBefore, bool inAppEnabled)
    {
        var days = daysBefore.Distinct().OrderByDescending(d => d).ToArray();
        if (days.Length > 5 || days.Any(d => d is < 1 or > 30))
        {
            throw new DomainException("ANTECEDENCIA_INVALIDA", "Informe até 5 antecedências entre 1 e 30 dias.", "daysBefore");
        }

        DaysBefore = days;
        InAppEnabled = inAppEnabled;
    }
}

/// <summary>Solicitação de exportação ou exclusão de dados (RF-006, RNF-08).</summary>
public sealed class PrivacyRequest : OwnedEntity
{
    private PrivacyRequest()
    {
    }

    public PrivacyRequest(Guid ownerUserId, PrivacyRequestType type, DateTimeOffset requestedAt) : base(ownerUserId)
    {
        Type = type;
        Status = PrivacyRequestStatus.SOLICITADA;
        RequestedAt = requestedAt;
    }

    public PrivacyRequestType Type { get; private set; }

    public PrivacyRequestStatus Status { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public string? ReasonCode { get; private set; }

    /// <summary>Arquivo de exportação no storage privado (expira).</summary>
    public string? ResultStorageKey { get; private set; }

    public DateTimeOffset? ResultExpiresAt { get; private set; }

    public void Start() => Status = PrivacyRequestStatus.PROCESSANDO;

    public void CompleteExport(string storageKey, DateTimeOffset now, TimeSpan retention)
    {
        Status = PrivacyRequestStatus.CONCLUIDA;
        ResolvedAt = now;
        ResultStorageKey = storageKey;
        ResultExpiresAt = now + retention;
    }

    public void Complete(DateTimeOffset now)
    {
        Status = PrivacyRequestStatus.CONCLUIDA;
        ResolvedAt = now;
    }

    public void Fail(string reasonCode, DateTimeOffset now)
    {
        Status = PrivacyRequestStatus.FALHA;
        ReasonCode = reasonCode;
        ResolvedAt = now;
    }

    public void ExpireResult()
    {
        ResultStorageKey = null;
    }
}

/// <summary>Job persistente (12.1). Payload contém somente IDs.</summary>
public sealed class Job
{
    private Job()
    {
        Type = string.Empty;
        Payload = "{}";
        UniqueKey = string.Empty;
    }

    public Job(string type, string payload, string uniqueKey, DateTimeOffset runAt, int maxAttempts = 5)
    {
        Type = type;
        Payload = payload;
        UniqueKey = uniqueKey;
        RunAt = runAt;
        MaxAttempts = maxAttempts;
        Status = JobStatus.PENDENTE;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public string Type { get; private set; }

    public string Payload { get; private set; }

    public JobStatus Status { get; private set; }

    public DateTimeOffset RunAt { get; private set; }

    public int Attempts { get; private set; }

    public int MaxAttempts { get; private set; }

    public DateTimeOffset? LeaseUntil { get; private set; }

    public string? LastErrorCode { get; private set; }

    public string UniqueKey { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public void Claim(DateTimeOffset now, TimeSpan lease)
    {
        Status = JobStatus.EXECUTANDO;
        Attempts++;
        LeaseUntil = now + lease;
    }

    public void Succeed(DateTimeOffset now)
    {
        Status = JobStatus.CONCLUIDO;
        CompletedAt = now;
        LeaseUntil = null;
    }

    /// <summary>Falha com backoff exponencial limitado; após o máximo, falha definitiva.</summary>
    public void FailAttempt(string errorCode, DateTimeOffset now)
    {
        LastErrorCode = errorCode;
        LeaseUntil = null;
        if (Attempts >= MaxAttempts)
        {
            Status = JobStatus.FALHA;
            CompletedAt = now;
            return;
        }

        Status = JobStatus.PENDENTE;
        RunAt = now + TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Attempts - 1)));
    }
}

/// <summary>Registro de chave de idempotência por titular (11.4).</summary>
public sealed class IdempotencyRecord : IOwned
{
    private IdempotencyRecord()
    {
        Key = string.Empty;
        Scope = string.Empty;
        RequestHash = string.Empty;
    }

    public IdempotencyRecord(Guid ownerUserId, string key, string scope, string requestHash, DateTimeOffset now)
    {
        OwnerUserId = ownerUserId;
        Key = key;
        Scope = scope;
        RequestHash = requestHash;
        CreatedAt = now;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid OwnerUserId { get; private set; }

    public string Key { get; private set; }

    public string Scope { get; private set; }

    public string RequestHash { get; private set; }

    public int? ResponseStatus { get; private set; }

    public string? ResponseBody { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public void Complete(int status, string? body, DateTimeOffset now)
    {
        ResponseStatus = status;
        ResponseBody = body;
        CompletedAt = now;
    }
}

/// <summary>Sessão de autenticação armazenada no servidor (permite invalidação no logout, RF-003).</summary>
public sealed class AuthSession
{
    private AuthSession()
    {
        Ticket = [];
    }

    public AuthSession(Guid userId, byte[] ticket, DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        UserId = userId;
        Ticket = ticket;
        ExpiresAt = expiresAt;
        CreatedAt = now;
        LastSeenAt = now;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    /// <summary>Ticket serializado e protegido via Data Protection.</summary>
    public byte[] Ticket { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    public void Renew(byte[] ticket, DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        Ticket = ticket;
        ExpiresAt = expiresAt;
        LastSeenAt = now;
    }
}
