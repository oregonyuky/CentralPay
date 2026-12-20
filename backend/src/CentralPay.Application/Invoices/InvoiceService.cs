using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Organization;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.Application.Invoices;

/// <summary>Casos de uso de faturas (RF-014..021, RF-026/027, RF-043..045, RF-070).</summary>
public sealed class InvoiceService(IAppDbContext db, ICurrentUser user, IClock clock, LinkGuard links)
{
    private static readonly InvoiceState[] EffectiveStates = [InvoiceState.ABERTA, InvoiceState.QUITADA_INFORMADA, InvoiceState.QUITADA_CONFIRMADA];

    private DateOnly Today => TimeZones.Today(clock.UtcNow, user.TimeZoneId);

    // ---------- Consulta ----------

    public async Task<PagedResult<InvoiceListItemDto>> ListAsync(InvoiceQuery q, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(q.Page, q.PageSize);
        var query = Filter(q);
        var total = await query.CountAsync(ct);

        var descending = !string.Equals(q.Direction, "asc", StringComparison.OrdinalIgnoreCase);
        query = (q.Sort?.ToLowerInvariant()) switch
        {
            "amount" => descending ? query.OrderByDescending(i => i.Amount).ThenBy(i => i.Id) : query.OrderBy(i => i.Amount).ThenBy(i => i.Id),
            "createdat" => descending ? query.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id) : query.OrderBy(i => i.CreatedAt).ThenBy(i => i.Id),
            _ => string.IsNullOrEmpty(q.Direction) || !descending
                ? query.OrderBy(i => i.DueDate == null).ThenBy(i => i.DueDate).ThenBy(i => i.Id)
                : query.OrderBy(i => i.DueDate == null).ThenByDescending(i => i.DueDate).ThenBy(i => i.Id),
        };

        var rows = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => new
            {
                i.Id,
                i.Description,
                i.ResidenceId,
                i.SupplierId,
                i.CategoryId,
                i.Competence,
                i.DueDate,
                i.Amount,
                i.Currency,
                i.State,
                i.Source,
                HasPaymentLine = i.PaymentLine != null,
                HasPix = i.PixPayload != null,
                i.CreatedAt,
            })
            .ToListAsync(ct);

        var names = await NameLookup.LoadAsync(
            db,
            user.UserId,
            rows.Select(r => r.ResidenceId),
            rows.Select(r => r.SupplierId),
            rows.Select(r => r.CategoryId),
            ct);
        var today = Today;

        var items = rows.Select(r => new InvoiceListItemDto(
            r.Id,
            r.Description,
            r.ResidenceId,
            names.Residence(r.ResidenceId),
            r.SupplierId,
            names.Supplier(r.SupplierId),
            r.CategoryId,
            names.Category(r.CategoryId),
            names.CategoryColor(r.CategoryId),
            r.Competence is { } c ? Competence.Format(c) : null,
            r.DueDate,
            Money.Format(r.Amount),
            r.Currency,
            r.State,
            DueStatusFor(r.State, r.DueDate, today),
            r.Source,
            r.HasPaymentLine,
            r.HasPix,
            r.CreatedAt)).ToList();

        return Paging.Create(items, page, pageSize, total);
    }

    /// <summary>Consulta filtrada reutilizada por listagem e exportação CSV (RF-017, RF-066).</summary>
    public IQueryable<Invoice> Filter(InvoiceQuery q)
    {
        var errors = new ValidationCollector();
        var query = db.Invoices.AsNoTracking().Where(i => i.OwnerUserId == user.UserId);

        switch (q.View?.ToLowerInvariant())
        {
            case null or "" or "efetivas":
                query = query.Where(i => EffectiveStates.Contains(i.State));
                break;
            case "rascunhos":
                query = query.Where(i => i.State == InvoiceState.RASCUNHO);
                break;
            case "previsoes":
                query = query.Where(i => i.State == InvoiceState.PREVISTA);
                break;
            case "canceladas":
                query = query.Where(i => i.State == InvoiceState.CANCELADA);
                break;
            case "todas":
                break;
            default:
                errors.Add("view", "Visão inválida. Use efetivas, rascunhos, previsoes, canceladas ou todas.");
                break;
        }

        if (!string.IsNullOrWhiteSpace(q.State))
        {
            var states = new List<InvoiceState>();
            foreach (var part in q.State.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (EnumParsing.TryParse<InvoiceState>(part, out var s))
                {
                    states.Add(s);
                }
                else
                {
                    errors.Add("state", $"Estado inválido: {part}.");
                }
            }

            query = query.Where(i => states.Contains(i.State));
        }

        if (!string.IsNullOrWhiteSpace(q.Month))
        {
            if (Competence.TryParse(q.Month, out var month))
            {
                query = query.Where(i => i.Competence == month);
            }
            else
            {
                errors.Add("month", "Use o formato AAAA-MM.");
            }
        }

        if (!string.IsNullOrWhiteSpace(q.Source))
        {
            if (EnumParsing.TryParse<InvoiceSource>(q.Source, out var source))
            {
                query = query.Where(i => i.Source == source);
            }
            else
            {
                errors.Add("source", "Origem inválida.");
            }
        }

        if (!string.IsNullOrWhiteSpace(q.DueStatus))
        {
            var today = Today;
            if (!EnumParsing.TryParse<DueStatus>(q.DueStatus, out var dueStatus))
            {
                errors.Add("dueStatus", "Situação de vencimento inválida.");
            }
            else
            {
                query = dueStatus switch
                {
                    DueStatus.ATRASADA => query.Where(i => i.State == InvoiceState.ABERTA && i.DueDate < today),
                    DueStatus.VENCE_HOJE => query.Where(i => i.State == InvoiceState.ABERTA && i.DueDate == today),
                    DueStatus.EM_DIA => query.Where(i => i.State == InvoiceState.ABERTA && i.DueDate > today),
                    DueStatus.SEM_VENCIMENTO => query.Where(i => i.State == InvoiceState.ABERTA && i.DueDate == null),
                    _ => query.Where(i => i.State != InvoiceState.ABERTA),
                };
            }
        }

        if (q.ResidenceId is { } residenceId)
        {
            query = query.Where(i => i.ResidenceId == residenceId);
        }

        if (q.CategoryId is { } categoryId)
        {
            query = query.Where(i => i.CategoryId == categoryId);
        }

        if (q.SupplierId is { } supplierId)
        {
            query = query.Where(i => i.SupplierId == supplierId);
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            if (term.Length > 100)
            {
                errors.Add("search", "Busca muito longa.");
            }

            query = query.Where(i =>
                i.Description.ToLower().Contains(term)
                || db.Suppliers.Any(s => s.Id == i.SupplierId && s.OwnerUserId == user.UserId && s.Name.ToLower().Contains(term)));
        }

        errors.ThrowIfAny();
        return query;
    }

    public async Task<InvoiceDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Fatura não encontrada.");
        return await MapDetailAsync(invoice, ct);
    }

    public async Task<IReadOnlyList<InvoiceEventDto>> EventsAsync(Guid id, CancellationToken ct)
    {
        await EnsureExistsAsync(id, ct);
        return await db.InvoiceEvents.AsNoTracking()
            .Where(e => e.InvoiceId == id && e.OwnerUserId == user.UserId)
            .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new InvoiceEventDto(e.Id, e.EventType, e.ActorType, e.Reason, e.Metadata, e.OccurredAt))
            .ToListAsync(ct);
    }

    // ---------- Escrita ----------

    /// <summary>Cria fatura manual em RASCUNHO (RF-014/015). Confirmação é feita por endpoint específico.</summary>
    public async Task<InvoiceDetailDto> CreateAsync(CreateInvoiceRequest request, CancellationToken ct)
    {
        var errors = new ValidationCollector();
        if (request.Currency is not null && !string.Equals(request.Currency, Money.Currency, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("currency", "A moeda suportada é BRL.");
        }

        if (request.State is not null && !string.Equals(request.State, nameof(InvoiceState.RASCUNHO), StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("state", "Faturas são criadas como RASCUNHO. Use o endpoint de confirmação para torná-las efetivas.");
        }

        if (request.Source is not null && !string.Equals(request.Source, nameof(InvoiceSource.MANUAL), StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("source", "Origem definida pelo servidor; somente MANUAL é aceita neste endpoint.");
        }

        var fields = ParseInput(request.ToInput(), errors);
        await links.EnsureAsync(fields?.ResidenceId, fields?.SupplierId, fields?.CategoryId, errors, null, ct);
        errors.ThrowIfAny();

        var invoice = Invoice.CreateDraft(user.UserId, fields!, InvoiceSource.MANUAL);
        db.Invoices.Add(invoice);
        db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.Created, clock.UtcNow, new { source = invoice.Source.ToString(), state = invoice.State.ToString() }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(invoice.Id, ct);
    }

    public async Task<InvoiceDetailDto> UpdateAsync(Guid id, UpdateInvoiceRequest request, CancellationToken ct)
    {
        var invoice = await LoadTrackedAsync(id, ct);
        var errors = new ValidationCollector();
        if (request.RowVersion is null)
        {
            errors.Add("rowVersion", "Informe a versão lida (rowVersion) para evitar sobrescrever alterações.");
        }

        var fields = ParseInput(request.ToInput(invoice.PaymentLine, invoice.PixPayload), errors);
        await links.EnsureAsync(fields?.ResidenceId, fields?.SupplierId, fields?.CategoryId, errors, new LinkContext(invoice.ResidenceId, invoice.SupplierId, invoice.CategoryId), ct);
        errors.ThrowIfAny();

        db.ExpectRowVersion(invoice, request.RowVersion!.Value);
        var previousAmount = invoice.Amount;
        var changed = invoice.Update(fields!, request.Reason);
        if (changed.Count == 0)
        {
            return await MapDetailAsync(invoice, ct);
        }

        var metadata = changed.Contains("amount")
            ? (object)new { fields = changed, previousAmount = Money.Format(previousAmount), newAmount = Money.Format(invoice.Amount) }
            : new { fields = changed };
        db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.Updated, clock.UtcNow, metadata, request.Reason?.Trim()));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Confirma rascunho/previsão (RN-04), com detecção de duplicidade (RF-026, RN-13).</summary>
    public async Task<InvoiceDetailDto> ConfirmAsync(Guid id, ConfirmInvoiceRequest request, CancellationToken ct)
    {
        var invoice = await LoadTrackedAsync(id, ct);
        if (request.RowVersion is { } version)
        {
            db.ExpectRowVersion(invoice, version);
        }

        await ConfirmTrackedAsync(invoice, request.AcknowledgeDuplicates, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Confirma uma fatura já rastreada (reutilizado pela importação). Não salva.</summary>
    internal async Task ConfirmTrackedAsync(Invoice invoice, bool acknowledgeDuplicates, CancellationToken ct)
    {
        invoice.Confirm(clock.UtcNow);
        var duplicates = await FindDuplicatesAsync(invoice, ct);
        var exact = duplicates.Where(d => d.MatchKind == "EXATA").ToList();
        if (exact.Count > 0)
        {
            throw new ConflictException(
                "DUPLICIDADE_EXATA",
                "Já existe uma fatura efetiva com o mesmo código de pagamento ou número de documento deste fornecedor.",
                exact);
        }

        if (duplicates.Count > 0 && !acknowledgeDuplicates)
        {
            throw new ConflictException(
                "POSSIVEL_DUPLICIDADE",
                "Encontramos faturas semelhantes. Revise e confirme se esta é uma cobrança distinta.",
                duplicates);
        }

        var now = clock.UtcNow;
        if (duplicates.Count > 0)
        {
            db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.DuplicateAcknowledged, now, new { similarInvoiceIds = duplicates.Select(d => d.Id) }));
        }

        db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.Confirmed, now, new { amount = Money.Format(invoice.Amount) }));
    }

    public async Task<InvoiceDetailDto> CancelAsync(Guid id, CancelInvoiceRequest request, CancellationToken ct)
    {
        var invoice = await LoadTrackedAsync(id, ct);
        if (request.RowVersion is { } version)
        {
            db.ExpectRowVersion(invoice, version);
        }

        var previous = invoice.State;
        invoice.Cancel(request.Reason, clock.UtcNow);
        db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.Cancelled, clock.UtcNow, new { previousState = previous.ToString() }, invoice.CancellationReason));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Duplica como novo rascunho sem códigos, evidências ou identidade externa (RF-027).</summary>
    public async Task<InvoiceDetailDto> DuplicateAsDraftAsync(Guid id, CancellationToken ct)
    {
        var source = await LoadTrackedAsync(id, ct);
        if (source.State == InvoiceState.CANCELADA)
        {
            throw new DomainException("FATURA_CANCELADA", "Faturas canceladas não podem ser duplicadas.");
        }

        var copy = Invoice.CreateDraft(
            user.UserId,
            new InvoiceFields(source.ResidenceId, source.SupplierId, source.CategoryId, source.Description, source.Competence, null, source.DueDate, source.Amount, null, null, null, source.Notes),
            InvoiceSource.MANUAL);
        var now = clock.UtcNow;
        db.Invoices.Add(copy);
        db.InvoiceEvents.Add(Audit.Event(copy, user, EventTypes.Created, now, new { duplicatedFrom = source.Id }));
        db.InvoiceEvents.Add(Audit.Event(source, user, EventTypes.DuplicatedAsDraft, now, new { newInvoiceId = copy.Id }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(copy.Id, ct);
    }

    // ---------- Pagamento (MVP, sem movimentação) ----------

    /// <summary>Opções compatíveis com os dados existentes (RF-043/044).</summary>
    public async Task<PaymentOptionsDto> PaymentOptionsAsync(Guid id, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Fatura não encontrada.");
        var supplier = invoice.SupplierId is { } sid
            ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && s.OwnerUserId == user.UserId, ct)
            : null;

        var line = Describe(invoice.PaymentLine is null ? null : PaymentCodeValidator.ValidatePaymentLine(invoice.PaymentLine), invoice.PaymentLine, invoice.Amount);
        var pix = Describe(invoice.PixPayload is null ? null : PaymentCodeValidator.ValidatePix(invoice.PixPayload), invoice.PixPayload, invoice.Amount);

        var warnings = new List<string>
        {
            "A CentralPay não realiza pagamentos. Pague pelo aplicativo ou site oficial do seu banco.",
            "Antes de pagar, confira no banco o valor, o vencimento e o nome do beneficiário. Validação estrutural não garante que o credor seja legítimo.",
        };
        if (line.AmountMatches == false || pix.AmountMatches == false)
        {
            warnings.Add("O valor embutido no código difere do valor cadastrado na fatura. Revise antes de prosseguir.");
        }

        return new PaymentOptionsDto(
            invoice.Id,
            Money.Format(invoice.Amount),
            supplier?.Name,
            supplier?.OfficialWebsite,
            invoice.DueDate,
            invoice.State,
            line,
            pix,
            invoice.State == InvoiceState.ABERTA,
            warnings);
    }

    /// <summary>Revela código válido para cópia consciente (RF-045). Códigos inválidos são bloqueados.</summary>
    public async Task<RevealCodeResponse> RevealCodeAsync(Guid id, RevealCodeRequest request, CancellationToken ct)
    {
        var invoice = await LoadTrackedAsync(id, ct);
        if (invoice.State != InvoiceState.ABERTA)
        {
            throw new DomainException("FATURA_NAO_ABERTA", "Somente faturas em aberto permitem copiar o código de pagamento.");
        }

        var kind = request.Kind?.Trim().ToUpperInvariant();
        var (code, validation) = kind switch
        {
            "BOLETO" or "LINHA_DIGITAVEL" => (invoice.PaymentLine, invoice.PaymentLine is null ? null : PaymentCodeValidator.ValidatePaymentLine(invoice.PaymentLine)),
            "PIX" => (invoice.PixPayload, invoice.PixPayload is null ? null : PaymentCodeValidator.ValidatePix(invoice.PixPayload)),
            _ => throw new DomainException("TIPO_CODIGO_INVALIDO", "Informe o tipo BOLETO ou PIX.", "kind"),
        };

        if (code is null || validation is null)
        {
            throw new DomainException("CODIGO_AUSENTE", "Esta fatura não possui esse tipo de código.");
        }

        if (!validation.IsValid)
        {
            throw new DomainException("CODIGO_INVALIDO", $"Código inválido: {validation.ErrorMessage} Corrija a fatura antes de copiar.");
        }

        var supplierName = invoice.SupplierId is { } sid
            ? await db.Suppliers.Where(s => s.Id == sid && s.OwnerUserId == user.UserId).Select(s => s.Name).FirstOrDefaultAsync(ct)
            : null;
        db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.PaymentCodeCopied, clock.UtcNow, new { kind = validation.Kind?.ToString() }));
        await db.SaveChangesAsync(ct);

        return new RevealCodeResponse(
            validation.Kind!.Value.ToString(),
            code,
            Money.Format(invoice.Amount),
            supplierName,
            "Confira no seu banco se o valor e o beneficiário correspondem a esta fatura antes de confirmar o pagamento.");
    }

    // ---------- Apoio ----------

    public async Task<List<DuplicateCandidateDto>> FindDuplicatesAsync(Invoice invoice, CancellationToken ct)
    {
        if (invoice.SupplierId is null)
        {
            return [];
        }

        var candidates = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == invoice.OwnerUserId
                && i.Id != invoice.Id
                && EffectiveStates.Contains(i.State)
                && i.SupplierId == invoice.SupplierId
                && ((i.ResidenceId == invoice.ResidenceId && i.Competence == invoice.Competence)
                    || (i.Amount == invoice.Amount && i.DueDate == invoice.DueDate)
                    || (invoice.ExternalDocumentNumber != null && i.ExternalDocumentNumber == invoice.ExternalDocumentNumber)))
            .Take(20)
            .ToListAsync(ct);

        return candidates.Select(c =>
        {
            var exact = (invoice.ExternalDocumentNumber is not null && c.ExternalDocumentNumber == invoice.ExternalDocumentNumber)
                || (invoice.PaymentLine is not null && c.PaymentLine == invoice.PaymentLine)
                || (invoice.PixPayload is not null && c.PixPayload == invoice.PixPayload);
            return new DuplicateCandidateDto(
                c.Id,
                c.Description,
                c.Competence is { } comp ? Competence.Format(comp) : null,
                c.DueDate,
                Money.Format(c.Amount),
                c.State,
                exact ? "EXATA" : "SEMELHANTE");
        }).ToList();
    }

    public static DueStatus DueStatusFor(InvoiceState state, DateOnly? dueDate, DateOnly today)
    {
        if (state != InvoiceState.ABERTA)
        {
            return DueStatus.NAO_APLICAVEL;
        }

        if (dueDate is null)
        {
            return DueStatus.SEM_VENCIMENTO;
        }

        return dueDate.Value < today ? DueStatus.ATRASADA : dueDate.Value == today ? DueStatus.VENCE_HOJE : DueStatus.EM_DIA;
    }

    /// <summary>Converte a entrada textual em campos de domínio, acumulando erros.</summary>
    public static InvoiceFields? ParseInput(InvoiceInput input, ValidationCollector errors)
    {
        DateOnly? competence = null;
        if (!string.IsNullOrWhiteSpace(input.Competence))
        {
            if (Competence.TryParse(input.Competence, out var c))
            {
                competence = c;
            }
            else
            {
                errors.Add("competence", "Use o formato AAAA-MM.");
            }
        }

        decimal? amount = null;
        if (!string.IsNullOrWhiteSpace(input.Amount))
        {
            if (Money.TryParse(input.Amount, out var a))
            {
                if (a <= 0m)
                {
                    errors.Add("amount", "O valor deve ser maior que zero.");
                }
                else
                {
                    amount = a;
                }
            }
            else
            {
                errors.Add("amount", "Informe um valor válido com até duas casas decimais (ex.: 300.00).");
            }
        }

        var fields = new InvoiceFields(
            input.ResidenceId,
            input.SupplierId,
            input.CategoryId,
            input.Description,
            competence,
            input.IssueDate,
            input.DueDate,
            amount,
            input.ExternalDocumentNumber,
            input.PaymentLine,
            input.PixPayload,
            input.Notes);

        // Valida regras de campo do domínio sem persistir (rascunho descartável).
        errors.Capture("description", () => Invoice.CreateDraft(Guid.CreateVersion7(), fields, InvoiceSource.MANUAL));
        return fields;
    }

    private static CodeOptionDto Describe(PaymentCodeValidation? validation, string? code, decimal? expected)
    {
        if (validation is null || code is null)
        {
            return new CodeOptionDto(false, false, null, null, null, null, null, null);
        }

        bool? matches = validation.EmbeddedAmount is { } embedded && expected is { } exp ? embedded == exp : null;
        return new CodeOptionDto(
            true,
            validation.IsValid,
            validation.Kind?.ToString(),
            PaymentCodeValidator.Mask(code),
            Money.Format(validation.EmbeddedAmount),
            matches,
            validation.DeclaredPayeeName,
            validation.ErrorMessage);
    }

    private async Task EnsureExistsAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Invoices.AnyAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct))
        {
            throw new NotFoundException("Fatura não encontrada.");
        }
    }

    internal async Task<Invoice> LoadTrackedAsync(Guid id, CancellationToken ct) =>
        await db.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
        ?? throw new NotFoundException("Fatura não encontrada.");

    private async Task<InvoiceDetailDto> MapDetailAsync(Invoice i, CancellationToken ct)
    {
        var names = await NameLookup.LoadAsync(db, user.UserId, [i.ResidenceId], [i.SupplierId], [i.CategoryId], ct);
        var website = i.SupplierId is { } sid
            ? await db.Suppliers.AsNoTracking().Where(s => s.Id == sid && s.OwnerUserId == user.UserId).Select(s => s.OfficialWebsite).FirstOrDefaultAsync(ct)
            : null;
        var payments = await db.PaymentRecords.AsNoTracking()
            .Where(p => p.InvoiceId == i.Id && p.OwnerUserId == user.UserId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);
        var documents = await db.Documents.AsNoTracking()
            .Where(d => d.InvoiceId == i.Id && d.OwnerUserId == user.UserId && d.DeletionAt == null)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);
        var paymentDtos = payments.Select(MapPayment).ToList();

        return new InvoiceDetailDto(
            i.Id,
            i.Description,
            i.ResidenceId,
            names.Residence(i.ResidenceId),
            i.SupplierId,
            names.Supplier(i.SupplierId),
            website,
            i.CategoryId,
            names.Category(i.CategoryId),
            names.CategoryColor(i.CategoryId),
            i.RecurringRuleId,
            i.Competence is { } c ? Competence.Format(c) : null,
            i.IssueDate,
            i.DueDate,
            Money.Format(i.Amount),
            i.Currency,
            i.State,
            i.GetDueStatus(Today),
            i.Source,
            i.ExternalDocumentNumber,
            i.PaymentLine is null ? null : PaymentCodeValidator.Mask(i.PaymentLine),
            i.PixPayload is null ? null : PaymentCodeValidator.Mask(i.PixPayload),
            i.Notes,
            i.CreatedAt,
            i.UpdatedAt,
            i.ConfirmedAt,
            i.CancelledAt,
            i.CancellationReason,
            i.RowVersion,
            paymentDtos.FirstOrDefault(p => p.State == PaymentRecordState.ACTIVE),
            paymentDtos,
            documents.Select(MapDocument).ToList());
    }

    public static PaymentRecordDto MapPayment(PaymentRecord p) => new(
        p.Id,
        Money.Format(p.Amount),
        p.PaidOn,
        p.Method,
        p.Origin,
        p.State,
        p.Origin == PaymentRecordOrigin.MANUAL ? "Pagamento informado" : "Confirmado pelo provedor",
        p.EvidenceDocumentId,
        p.CreatedAt,
        p.ReversedAt,
        p.ReversalReason);

    public static DocumentDto MapDocument(Document d) => new(
        d.Id,
        d.OriginalName,
        d.MimeType,
        d.SizeBytes,
        d.Purpose,
        d.ImportId is null ? "ANEXO_MANUAL" : "IMPORTACAO_MANUAL",
        d.CreatedAt);
}

/// <summary>Carrega nomes de residências, fornecedores e categorias em lote (evita N+1).</summary>
internal sealed class NameLookup
{
    private readonly Dictionary<Guid, string> _residences;
    private readonly Dictionary<Guid, string> _suppliers;
    private readonly Dictionary<Guid, (string Name, string? Color)> _categories;

    private NameLookup(Dictionary<Guid, string> residences, Dictionary<Guid, string> suppliers, Dictionary<Guid, (string, string?)> categories)
    {
        _residences = residences;
        _suppliers = suppliers;
        _categories = categories;
    }

    public static async Task<NameLookup> LoadAsync(
        IAppDbContext db,
        Guid ownerId,
        IEnumerable<Guid?> residenceIds,
        IEnumerable<Guid?> supplierIds,
        IEnumerable<Guid?> categoryIds,
        CancellationToken ct)
    {
        var r = residenceIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        var s = supplierIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        var c = categoryIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();

        var residences = r.Count == 0
            ? []
            : await db.Residences.AsNoTracking().Where(x => x.OwnerUserId == ownerId && r.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var suppliers = s.Count == 0
            ? []
            : await db.Suppliers.AsNoTracking().Where(x => x.OwnerUserId == ownerId && s.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var categories = c.Count == 0
            ? []
            : (await db.Categories.AsNoTracking().Where(x => x.OwnerUserId == ownerId && c.Contains(x.Id)).Select(x => new { x.Id, x.Name, x.Color }).ToListAsync(ct))
                .ToDictionary(x => x.Id, x => (x.Name, x.Color));

        return new NameLookup(residences, suppliers, categories);
    }

    public string? Residence(Guid? id) => id is { } v && _residences.TryGetValue(v, out var n) ? n : null;

    public string? Supplier(Guid? id) => id is { } v && _suppliers.TryGetValue(v, out var n) ? n : null;

    public string? Category(Guid? id) => id is { } v && _categories.TryGetValue(v, out var n) ? n.Name : null;

    public string? CategoryColor(Guid? id) => id is { } v && _categories.TryGetValue(v, out var n) ? n.Color : null;
}
