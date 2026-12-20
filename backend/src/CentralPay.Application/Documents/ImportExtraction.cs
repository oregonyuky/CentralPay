using System.Globalization;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CentralPay.Application.Documents;

/// <summary>
/// Job import.extract (fase 2, RF-031–035): lê o documento de uma importação em revisão e preenche
/// SOMENTE os campos vazios do rascunho. Nunca confirma a fatura (RF-033). Roda no worker em escopo de
/// sistema, por isso todo acesso filtra explicitamente pelo titular do payload.
/// </summary>
public sealed class ImportExtractionProcessor(
    IAppDbContext db,
    IDocumentStorage storage,
    IInvoiceExtractor extractor,
    IUserDirectory users,
    IClock clock,
    ILogger<ImportExtractionProcessor> logger)
{
    public async Task ProcessAsync(Guid importId, Guid ownerUserId, CancellationToken ct)
    {
        var import = await db.Imports.FirstOrDefaultAsync(i => i.Id == importId && i.OwnerUserId == ownerUserId, ct);
        if (import is null || import.Status != ImportStatus.REVISAO)
        {
            // Confirmada, descartada ou removida antes do job: nada a fazer (idempotente).
            return;
        }

        var now = clock.UtcNow;
        var document = import.DocumentId is { } docId
            ? await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == docId && d.OwnerUserId == ownerUserId && d.DeletionAt == null, ct)
            : null;
        byte[]? content = null;
        if (document is not null)
        {
            await using var stream = await storage.OpenAsync(document.StorageKey, ct);
            if (stream is not null)
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);
                content = buffer.ToArray();
            }
        }

        if (document is null || content is null)
        {
            import.RecordExtraction(new ExtractionSnapshot(ExtractionStatus.INDISPONIVEL, false, [], now).Serialize());
            await db.SaveChangesAsync(ct);
            return;
        }

        var owner = await users.FindAsync(ownerUserId, ct);
        var today = TimeZones.Today(now, owner?.TimeZoneId);
        var result = await extractor.ExtractAsync(content, document.MimeType, today, ct);

        var draft = import.InvoiceId is { } invoiceId
            ? await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.OwnerUserId == ownerUserId && i.State == InvoiceState.RASCUNHO, ct)
            : null;
        if (draft is not null && result.Fields.Count > 0)
        {
            IReadOnlyList<string> changed;
            try
            {
                changed = FillEmpty(draft, result.Fields);
            }
            catch (DomainException ex)
            {
                // Valor proposto rejeitado pelas regras da fatura: fica só como sugestão na revisão.
                logger.LogInformation("Campos extraídos não aplicados à importação {ImportId}: {Code}.", import.Id, ex.Code);
                changed = [];
            }

            if (changed.Count > 0)
            {
                db.InvoiceEvents.Add(Audit.WorkerEvent(draft, EventTypes.FieldsExtracted, now, new { importId = import.Id, fields = changed, usedOcr = result.UsedOcr }));
            }
        }

        import.RecordExtraction(new ExtractionSnapshot(result.Status, result.UsedOcr, result.Fields.Select(f => f.ToSnapshot()).ToList(), now).Serialize());
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Extração da importação {ImportId}: {Status}, {Count} campos.", import.Id, result.Status, result.Fields.Count);
    }

    /// <summary>Preenche apenas campos vazios; o que o titular já digitou nunca é sobrescrito.</summary>
    private static IReadOnlyList<string> FillEmpty(Invoice draft, IReadOnlyList<ProposedField> proposed)
    {
        string? Get(string name) => proposed.FirstOrDefault(f => f.Name == name)?.Value;

        var due = draft.DueDate ?? (Get(ExtractedFieldNames.DueDate) is { } d && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd) ? dd : null);
        var amount = draft.Amount ?? (Get(ExtractedFieldNames.Amount) is { } a && decimal.TryParse(a, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var av) ? av : null);
        var competence = draft.Competence ?? (Get(ExtractedFieldNames.Competence) is { } c && DateOnly.TryParseExact(c + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cv) ? cv : null);
        var hasCode = draft.PaymentLine is not null || draft.PixPayload is not null;
        var paymentLine = draft.PaymentLine ?? (hasCode ? null : Get(ExtractedFieldNames.PaymentLine));
        var pix = draft.PixPayload ?? (hasCode ? null : Get(ExtractedFieldNames.PixPayload));
        var docNumber = draft.ExternalDocumentNumber ?? Get(ExtractedFieldNames.ExternalDocumentNumber);

        var fields = new InvoiceFields(
            draft.ResidenceId,
            draft.SupplierId,
            draft.CategoryId,
            draft.Description,
            competence,
            draft.IssueDate,
            due,
            amount,
            docNumber,
            paymentLine,
            pix,
            draft.Notes);
        return draft.Update(fields, reason: null);
    }
}
