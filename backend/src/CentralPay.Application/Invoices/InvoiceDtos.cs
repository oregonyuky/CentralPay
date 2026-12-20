using CentralPay.Domain;

namespace CentralPay.Application.Invoices;

public sealed record InvoiceListItemDto(
    Guid Id,
    string Description,
    Guid? ResidenceId,
    string? ResidenceName,
    Guid? SupplierId,
    string? SupplierName,
    Guid? CategoryId,
    string? CategoryName,
    string? CategoryColor,
    string? Competence,
    DateOnly? DueDate,
    string? Amount,
    string Currency,
    InvoiceState State,
    DueStatus DueStatus,
    InvoiceSource Source,
    bool HasPaymentLine,
    bool HasPix,
    DateTimeOffset CreatedAt);

public sealed record PaymentRecordDto(
    Guid Id,
    string Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    PaymentRecordOrigin Origin,
    PaymentRecordState State,
    string Label,
    Guid? EvidenceDocumentId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReversedAt,
    string? ReversalReason);

public sealed record DocumentDto(
    Guid Id,
    string OriginalName,
    string MimeType,
    long SizeBytes,
    DocumentPurpose Purpose,
    string Origin,
    DateTimeOffset CreatedAt);

public sealed record InvoiceDetailDto(
    Guid Id,
    string Description,
    Guid? ResidenceId,
    string? ResidenceName,
    Guid? SupplierId,
    string? SupplierName,
    string? SupplierWebsite,
    Guid? CategoryId,
    string? CategoryName,
    string? CategoryColor,
    Guid? RecurringRuleId,
    string? Competence,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Amount,
    string Currency,
    InvoiceState State,
    DueStatus DueStatus,
    InvoiceSource Source,
    string? ExternalDocumentNumber,
    string? PaymentLineMasked,
    string? PixPayloadMasked,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    uint RowVersion,
    PaymentRecordDto? ActivePayment,
    IReadOnlyList<PaymentRecordDto> Payments,
    IReadOnlyList<DocumentDto> Documents);

/// <summary>Campos editáveis enviados na criação/edição. Valores monetários como string canônica.</summary>
public sealed record InvoiceInput(
    Guid? ResidenceId,
    Guid? SupplierId,
    Guid? CategoryId,
    string? Description,
    string? Competence,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Amount,
    string? ExternalDocumentNumber,
    string? PaymentLine,
    string? PixPayload,
    string? Notes);

public sealed record CreateInvoiceRequest(
    Guid? ResidenceId,
    Guid? SupplierId,
    Guid? CategoryId,
    string? Description,
    string? Competence,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Amount,
    string? Currency,
    string? Source,
    string? State,
    string? ExternalDocumentNumber,
    string? PaymentLine,
    string? PixPayload,
    string? Notes)
{
    public InvoiceInput ToInput() => new(ResidenceId, SupplierId, CategoryId, Description, Competence, IssueDate, DueDate, Amount, ExternalDocumentNumber, PaymentLine, PixPayload, Notes);
}

/// <summary>
/// Edição: envia o conjunto completo de campos editáveis (substituição), mais rowVersion lido
/// e motivo quando o valor de uma fatura em aberto muda (RN-10).
/// </summary>
public sealed record UpdateInvoiceRequest(
    Guid? ResidenceId,
    Guid? SupplierId,
    Guid? CategoryId,
    string? Description,
    string? Competence,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    string? Amount,
    string? ExternalDocumentNumber,
    string? PaymentLine,
    string? PixPayload,
    string? Notes,
    uint? RowVersion,
    string? Reason,
    bool ClearPaymentLine = false,
    bool ClearPixPayload = false)
{
    /// <summary>
    /// Códigos não são devolvidos em claro pela API; por isso, campo vazio mantém o código atual,
    /// a menos que ClearPaymentLine/ClearPixPayload seja verdadeiro.
    /// </summary>
    public InvoiceInput ToInput(string? currentPaymentLine, string? currentPix) => new(
        ResidenceId,
        SupplierId,
        CategoryId,
        Description,
        Competence,
        IssueDate,
        DueDate,
        Amount,
        ExternalDocumentNumber,
        string.IsNullOrWhiteSpace(PaymentLine) ? (ClearPaymentLine ? null : currentPaymentLine) : PaymentLine,
        string.IsNullOrWhiteSpace(PixPayload) ? (ClearPixPayload ? null : currentPix) : PixPayload,
        Notes);
}

public sealed record ConfirmInvoiceRequest(uint? RowVersion, bool AcknowledgeDuplicates);

public sealed record CancelInvoiceRequest(string? Reason, uint? RowVersion);

public sealed record InvoiceEventDto(
    Guid Id,
    string EventType,
    ActorType ActorType,
    string? Reason,
    string Metadata,
    DateTimeOffset OccurredAt);

public sealed record DuplicateCandidateDto(Guid Id, string Description, string? Competence, DateOnly? DueDate, string? Amount, InvoiceState State, string MatchKind);

public sealed record InvoiceQuery(
    int? Page,
    int? PageSize,
    string? Sort,
    string? Direction,
    string? Search,
    string? Month,
    string? View,
    string? State,
    string? DueStatus,
    string? Source,
    Guid? ResidenceId,
    Guid? CategoryId,
    Guid? SupplierId);

public sealed record CodeOptionDto(
    bool Available,
    bool Valid,
    string? Kind,
    string? Masked,
    string? EmbeddedAmount,
    bool? AmountMatches,
    string? DeclaredPayeeName,
    string? ErrorMessage);

public sealed record PaymentOptionsDto(
    Guid InvoiceId,
    string? ExpectedAmount,
    string? SupplierName,
    string? OfficialWebsite,
    DateOnly? DueDate,
    InvoiceState State,
    CodeOptionDto PaymentLine,
    CodeOptionDto Pix,
    bool CanRegisterPayment,
    IReadOnlyList<string> Warnings);

public sealed record RevealCodeRequest(string? Kind);

public sealed record RevealCodeResponse(string Kind, string Code, string? ExpectedAmount, string? SupplierName, string Warning);

public sealed record ManualPaymentRequest(string? Amount, DateOnly? PaidOn, string? Method, Guid? EvidenceDocumentId);

public sealed record ReversePaymentRequest(string? Reason);
