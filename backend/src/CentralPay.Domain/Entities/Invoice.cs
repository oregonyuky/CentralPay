using CentralPay.Domain.Common;
using CentralPay.Domain.Payments;

namespace CentralPay.Domain.Entities;

/// <summary>Campos editáveis da fatura. Null em um campo opcional significa "limpar".</summary>
public sealed record InvoiceFields(
    Guid? ResidenceId,
    Guid? SupplierId,
    Guid? CategoryId,
    string? Description,
    DateOnly? Competence,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    decimal? Amount,
    string? ExternalDocumentNumber,
    string? PaymentLine,
    string? PixPayload,
    string? Notes);

/// <summary>
/// Obrigação individual (fatura). Estados e transições conforme RN-06 e seção 5.1.
/// </summary>
public sealed class Invoice : OwnedEntity
{
    private Invoice()
    {
        Description = string.Empty;
        Currency = Money.Currency;
    }

    private Invoice(Guid ownerUserId, InvoiceSource source, InvoiceState state) : base(ownerUserId)
    {
        Description = string.Empty;
        Currency = Money.Currency;
        Source = source;
        State = state;
    }

    public Guid? ResidenceId { get; private set; }

    public Guid? SupplierId { get; private set; }

    public Guid? CategoryId { get; private set; }

    public Guid? RecurringRuleId { get; private set; }

    public string Description { get; private set; }

    /// <summary>Primeiro dia do mês de competência. Nulo apenas em rascunhos.</summary>
    public DateOnly? Competence { get; private set; }

    public DateOnly? IssueDate { get; private set; }

    public DateOnly? DueDate { get; private set; }

    public decimal? Amount { get; private set; }

    public string Currency { get; private set; }

    public InvoiceState State { get; private set; }

    public InvoiceSource Source { get; private set; }

    public string? ExternalDocumentNumber { get; private set; }

    /// <summary>Linha digitável normalizada (somente dígitos). Persistida criptografada.</summary>
    public string? PaymentLine { get; private set; }

    /// <summary>Pix copia e cola. Persistido criptografado.</summary>
    public string? PixPayload { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public string? CancellationReason { get; private set; }

    /// <summary>Token de concorrência otimista (RN-19), mapeado para xmin no PostgreSQL.</summary>
    public uint RowVersion { get; private set; }

    public bool IsEffective => State is InvoiceState.ABERTA or InvoiceState.QUITADA_INFORMADA or InvoiceState.QUITADA_CONFIRMADA;

    public bool IsSettled => State is InvoiceState.QUITADA_INFORMADA or InvoiceState.QUITADA_CONFIRMADA;

    public static Invoice CreateDraft(Guid ownerUserId, InvoiceFields fields, InvoiceSource source)
    {
        var invoice = new Invoice(ownerUserId, source, InvoiceState.RASCUNHO);
        invoice.ApplyFields(fields);
        return invoice;
    }

    /// <summary>Previsão gerada por recorrência (RF-023/025). Nunca inventa código de pagamento.</summary>
    public static Invoice CreateForecast(RecurringRule rule, DateOnly competence)
    {
        Common.Competence.EnsureFirstDay(competence);
        var invoice = new Invoice(rule.OwnerUserId, InvoiceSource.RECORRENCIA, InvoiceState.PREVISTA)
        {
            RecurringRuleId = rule.Id,
            ResidenceId = rule.ResidenceId,
            SupplierId = rule.SupplierId,
            CategoryId = rule.CategoryId,
            Description = rule.Description,
            Competence = competence,
            DueDate = RecurringRule.DueDateFor(competence, rule.NominalDueDay),
            Amount = rule.AmountType == AmountType.FIXO ? rule.FixedAmount : null,
        };
        return invoice;
    }

    /// <summary>
    /// Aplica alterações (RF-019). Retorna os nomes dos campos alterados para o histórico.
    /// </summary>
    public IReadOnlyList<string> Update(InvoiceFields fields, string? reason)
    {
        if (State == InvoiceState.CANCELADA)
        {
            throw new DomainException("FATURA_CANCELADA", "Faturas canceladas não podem ser editadas.");
        }

        var before = Snapshot();
        var after = Preview(fields);
        var changed = Diff(before, after);

        if (IsSettled)
        {
            var financial = changed.Except(["description", "notes"], StringComparer.Ordinal).ToList();
            if (financial.Count > 0)
            {
                throw new DomainException(
                    "FATURA_QUITADA_BLOQUEADA",
                    "Dados financeiros de uma fatura quitada ficam bloqueados. Corrija o registro de pagamento antes de alterar.");
            }
        }

        if (State == InvoiceState.ABERTA && changed.Contains("amount") && string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("MOTIVO_OBRIGATORIO", "Informe o motivo da alteração de valor de uma fatura em aberto.", "reason");
        }

        if (State == InvoiceState.ABERTA)
        {
            EnsureConfirmable(after);
        }

        ApplyFields(fields);
        return changed;
    }

    /// <summary>RASCUNHO/PREVISTA -> ABERTA quando RN-04 é atendida.</summary>
    public void Confirm(DateTimeOffset now)
    {
        if (State is not (InvoiceState.RASCUNHO or InvoiceState.PREVISTA))
        {
            throw new DomainException("TRANSICAO_INVALIDA", "Somente rascunhos e previsões podem ser confirmados.");
        }

        EnsureConfirmable(Snapshot());
        State = InvoiceState.ABERTA;
        ConfirmedAt = now;
    }

    public void Cancel(string? reason, DateTimeOffset now)
    {
        if (IsSettled)
        {
            throw new DomainException("FATURA_QUITADA", "Uma fatura quitada não pode ser cancelada sem antes corrigir o registro de pagamento (RN-11).");
        }

        if (State == InvoiceState.CANCELADA)
        {
            throw new DomainException("TRANSICAO_INVALIDA", "A fatura já está cancelada.");
        }

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 3)
        {
            throw new DomainException("MOTIVO_OBRIGATORIO", "Informe o motivo do cancelamento.", "reason");
        }

        if (trimmed.Length > 500)
        {
            throw new DomainException("CAMPO_MUITO_LONGO", "O motivo deve ter no máximo 500 caracteres.", "reason");
        }

        State = InvoiceState.CANCELADA;
        CancelledAt = now;
        CancellationReason = trimmed;
    }

    /// <summary>ABERTA -> QUITADA_INFORMADA (RF-046). Valor deve ser igual ao vigente (RN-10).</summary>
    public void RegisterInformedPayment(decimal amount)
    {
        if (State != InvoiceState.ABERTA)
        {
            throw new DomainException("FATURA_NAO_ABERTA", "Somente faturas em aberto podem receber registro de pagamento.");
        }

        if (Amount != amount)
        {
            throw new DomainException(
                "VALOR_DIVERGENTE",
                $"O valor informado deve ser igual ao valor vigente da fatura ({Money.Format(Amount)}). Se houve juros ou desconto, revise a fatura com motivo antes de registrar.",
                "amount");
        }

        State = InvoiceState.QUITADA_INFORMADA;
    }

    /// <summary>QUITADA_INFORMADA -> ABERTA (correção/estorno auditado do registro manual).</summary>
    public void RevertInformedPayment()
    {
        if (State != InvoiceState.QUITADA_INFORMADA)
        {
            throw new DomainException("TRANSICAO_INVALIDA", "Somente quitações informadas podem ser corrigidas manualmente.");
        }

        State = InvoiceState.ABERTA;
    }

    /// <summary>Situação de vencimento derivada (RN-07); nunca substitui o estado persistido.</summary>
    public DueStatus GetDueStatus(DateOnly today)
    {
        if (State != InvoiceState.ABERTA)
        {
            return DueStatus.NAO_APLICAVEL;
        }

        if (DueDate is null)
        {
            return DueStatus.SEM_VENCIMENTO;
        }

        if (DueDate.Value < today)
        {
            return DueStatus.ATRASADA;
        }

        return DueDate.Value == today ? DueStatus.VENCE_HOJE : DueStatus.EM_DIA;
    }

    private static void EnsureConfirmable(InvoiceFields f)
    {
        var errors = new ValidationCollector();
        if (f.Amount is null or <= 0m)
        {
            errors.Add("amount", "Informe um valor maior que zero.");
        }

        if (f.DueDate is null)
        {
            errors.Add("dueDate", "Informe o vencimento.");
        }

        if (f.Competence is null)
        {
            errors.Add("competence", "Informe a competência.");
        }

        if (f.ResidenceId is null)
        {
            errors.Add("residenceId", "Selecione a residência.");
        }

        if (f.SupplierId is null)
        {
            errors.Add("supplierId", "Selecione o fornecedor.");
        }

        if (f.CategoryId is null)
        {
            errors.Add("categoryId", "Selecione a categoria.");
        }

        if (string.IsNullOrWhiteSpace(f.Description))
        {
            errors.Add("description", "Informe a descrição.");
        }

        errors.ThrowIfAny();
    }

    private void ApplyFields(InvoiceFields f)
    {
        var p = Preview(f);
        ResidenceId = p.ResidenceId;
        SupplierId = p.SupplierId;
        CategoryId = p.CategoryId;
        Description = p.Description ?? string.Empty;
        Competence = p.Competence;
        IssueDate = p.IssueDate;
        DueDate = p.DueDate;
        Amount = p.Amount;
        ExternalDocumentNumber = p.ExternalDocumentNumber;
        PaymentLine = p.PaymentLine;
        PixPayload = p.PixPayload;
        Notes = p.Notes;
    }

    /// <summary>Valida e normaliza os campos sem alterar a entidade.</summary>
    private static InvoiceFields Preview(InvoiceFields f)
    {
        var errors = new ValidationCollector();

        var description = errors.Capture("description", () => Text.Optional(f.Description, "description", 200, "Descrição"));

        if (f.Competence is { } competence && competence.Day != 1)
        {
            errors.Add("competence", "A competência deve ser o primeiro dia do mês.");
        }

        if (f.Amount is { } amount)
        {
            errors.Capture<object?>("amount", () =>
            {
                Money.EnsurePositive(amount, "amount");
                return null;
            });
        }

        if (f.IssueDate is { } issue && f.DueDate is { } due && issue > due.AddYears(1))
        {
            errors.Add("issueDate", "Data de emissão incoerente com o vencimento.");
        }

        foreach (var (date, field) in new[] { (f.DueDate, "dueDate"), (f.IssueDate, "issueDate") })
        {
            if (date is { } d && (d.Year < 2000 || d.Year > 2100))
            {
                errors.Add(field, "Data fora do intervalo suportado (2000–2100).");
            }
        }

        var docNumber = errors.Capture("externalDocumentNumber", () => Text.Optional(f.ExternalDocumentNumber, "externalDocumentNumber", 60, "Número do documento"));
        var notes = errors.Capture("notes", () => Text.Optional(f.Notes, "notes", 1000, "Observações"));

        string? paymentLine = null;
        if (!string.IsNullOrWhiteSpace(f.PaymentLine))
        {
            var result = PaymentCodeValidator.ValidatePaymentLine(f.PaymentLine);
            if (result.IsValid)
            {
                paymentLine = result.Normalized;
            }
            else
            {
                errors.Add("paymentLine", result.ErrorMessage!);
            }
        }

        string? pix = null;
        if (!string.IsNullOrWhiteSpace(f.PixPayload))
        {
            var result = PaymentCodeValidator.ValidatePix(f.PixPayload);
            if (result.IsValid)
            {
                pix = result.Normalized;
            }
            else
            {
                errors.Add("pixPayload", result.ErrorMessage!);
            }
        }

        errors.ThrowIfAny();

        return f with
        {
            Description = description,
            ExternalDocumentNumber = docNumber,
            Notes = notes,
            PaymentLine = paymentLine,
            PixPayload = pix,
        };
    }

    private InvoiceFields Snapshot() => new(
        ResidenceId, SupplierId, CategoryId, Description, Competence, IssueDate, DueDate, Amount,
        ExternalDocumentNumber, PaymentLine, PixPayload, Notes);

    private static List<string> Diff(InvoiceFields a, InvoiceFields b)
    {
        var changed = new List<string>();
        if (a.ResidenceId != b.ResidenceId)
        {
            changed.Add("residenceId");
        }

        if (a.SupplierId != b.SupplierId)
        {
            changed.Add("supplierId");
        }

        if (a.CategoryId != b.CategoryId)
        {
            changed.Add("categoryId");
        }

        if (!string.Equals(a.Description ?? string.Empty, b.Description ?? string.Empty, StringComparison.Ordinal))
        {
            changed.Add("description");
        }

        if (a.Competence != b.Competence)
        {
            changed.Add("competence");
        }

        if (a.IssueDate != b.IssueDate)
        {
            changed.Add("issueDate");
        }

        if (a.DueDate != b.DueDate)
        {
            changed.Add("dueDate");
        }

        if (a.Amount != b.Amount)
        {
            changed.Add("amount");
        }

        if (!string.Equals(a.ExternalDocumentNumber, b.ExternalDocumentNumber, StringComparison.Ordinal))
        {
            changed.Add("externalDocumentNumber");
        }

        if (!string.Equals(a.PaymentLine, b.PaymentLine, StringComparison.Ordinal))
        {
            changed.Add("paymentLine");
        }

        if (!string.Equals(a.PixPayload, b.PixPayload, StringComparison.Ordinal))
        {
            changed.Add("pixPayload");
        }

        if (!string.Equals(a.Notes, b.Notes, StringComparison.Ordinal))
        {
            changed.Add("notes");
        }

        return changed;
    }
}
