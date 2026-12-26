using System.Security.Cryptography;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Invoices;
using CentralPay.Application.Organization;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CentralPay.Application.Documents;

public sealed class DocumentOptions
{
    public const string Section = "Documents";

    /// <summary>Tamanho máximo do upload em bytes (padrão 10 MB, RF-028).</summary>
    public long MaxBytes { get; set; } = 10 * 1024 * 1024;
}

public sealed record UploadedFile(string FileName, string? ContentType, long Length, Stream Content);

public sealed record ValidatedFile(string SafeName, string Extension, string MimeType, byte[] Bytes, string Sha256);

/// <summary>Erro de upload mapeado para 413/415.</summary>
public sealed class UploadRejectedException(string code, string message, int statusCode) : Exception(message)
{
    public string Code { get; } = code;

    public int StatusCode { get; } = statusCode;
}

/// <summary>Valida conteúdo real e extensão (RF-028, RNF-05). PDFs/imagens são conteúdo não confiável.</summary>
public static class FileInspector
{
    private static readonly byte[] Pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];

    public static async Task<ValidatedFile> InspectAsync(UploadedFile file, long maxBytes, CancellationToken ct)
    {
        if (file.Length <= 0)
        {
            throw new UploadRejectedException("ARQUIVO_VAZIO", "Arquivo vazio.", 400);
        }

        if (file.Length > maxBytes)
        {
            throw new UploadRejectedException("ARQUIVO_GRANDE_DEMAIS", $"O arquivo excede o limite de {maxBytes / (1024 * 1024)} MB.", 413);
        }

        var extension = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
        var (expectedSignature, mime) = extension switch
        {
            ".pdf" => (Pdf, "application/pdf"),
            ".png" => (Png, "image/png"),
            ".jpg" or ".jpeg" => (Jpeg, "image/jpeg"),
            _ => throw new UploadRejectedException("TIPO_NAO_SUPORTADO", "Tipo de arquivo não suportado. Envie PDF, JPG, JPEG ou PNG.", 415),
        };

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await file.Content.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > maxBytes)
            {
                throw new UploadRejectedException("ARQUIVO_GRANDE_DEMAIS", $"O arquivo excede o limite de {maxBytes / (1024 * 1024)} MB.", 413);
            }
        }

        var bytes = buffer.ToArray();
        if (bytes.Length < expectedSignature.Length || !bytes.AsSpan(0, expectedSignature.Length).SequenceEqual(expectedSignature))
        {
            throw new UploadRejectedException("CONTEUDO_INCOMPATIVEL", "O conteúdo do arquivo não corresponde à extensão informada.", 415);
        }

        if (extension == ".pdf" && bytes.AsSpan().IndexOf("%%EOF"u8) < 0)
        {
            throw new UploadRejectedException("PDF_INVALIDO", "PDF inválido ou corrompido.", 415);
        }

        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return new ValidatedFile(SafeName(file.FileName ?? "documento" + extension, extension), extension, mime, bytes, sha);
    }

    /// <summary>Nome exibível sem caminhos nem caracteres de controle.</summary>
    public static string SafeName(string name, string extension)
    {
        var baseName = Path.GetFileName(name.Replace('\\', '/'));
        var cleaned = new string(baseName.Where(c => !char.IsControl(c) && c is not ('/' or '"' or '<' or '>' or '|' or ':' or '*' or '?')).ToArray()).Trim();
        if (string.IsNullOrEmpty(cleaned) || cleaned == extension)
        {
            cleaned = "documento" + extension;
        }

        return cleaned.Length > 150 ? cleaned[..(150 - extension.Length)] + extension : cleaned;
    }
}

public sealed record DownloadResult(Stream Content, string FileName, string MimeType);

/// <summary>Anexos de faturas (RF-028, RF-030).</summary>
public sealed class DocumentService(IAppDbContext db, ICurrentUser user, IClock clock, IDocumentStorage storage, IOptions<DocumentOptions> options)
{
    public async Task<IReadOnlyList<DocumentDto>> ListForInvoiceAsync(Guid invoiceId, CancellationToken ct)
    {
        if (!await db.Invoices.AnyAsync(i => i.Id == invoiceId && i.OwnerUserId == user.UserId, ct))
        {
            throw new NotFoundException("Fatura não encontrada.");
        }

        var docs = await db.Documents.AsNoTracking()
            .Where(d => d.InvoiceId == invoiceId && d.OwnerUserId == user.UserId && d.DeletionAt == null)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);
        return docs.Select(InvoiceService.MapDocument).ToList();
    }

    public async Task<DocumentDto> AttachAsync(Guid invoiceId, UploadedFile file, string? purpose, CancellationToken ct)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Fatura não encontrada.");
        if (invoice.State == InvoiceState.CANCELADA)
        {
            throw new DomainException("FATURA_CANCELADA", "Não é possível anexar documentos a uma fatura cancelada.");
        }

        var docPurpose = DocumentPurpose.INVOICE;
        if (!string.IsNullOrWhiteSpace(purpose) && !EnumParsing.TryParse(purpose, out docPurpose))
        {
            throw new DomainException("FINALIDADE_INVALIDA", "Finalidade inválida (INVOICE ou RECEIPT).", "purpose");
        }

        var validated = await FileInspector.InspectAsync(file, options.Value.MaxBytes, ct);
        var existing = await db.Documents.AsNoTracking()
            .FirstOrDefaultAsync(d => d.OwnerUserId == user.UserId && d.Sha256 == validated.Sha256 && d.Purpose == docPurpose && d.DeletionAt == null, ct);
        if (existing is not null)
        {
            throw new ConflictException(
                "DOCUMENTO_DUPLICADO",
                "Este arquivo já foi enviado anteriormente.",
                new { documentId = existing.Id, invoiceId = existing.InvoiceId, importId = existing.ImportId });
        }

        var key = await storage.SaveAsync(new MemoryStream(validated.Bytes), validated.Extension, ct);
        var document = new Document(user.UserId, validated.SafeName, key, validated.MimeType, validated.Bytes.LongLength, validated.Sha256, docPurpose);
        document.AttachToInvoice(invoiceId);
        db.Documents.Add(document);
        db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.DocumentAttached, clock.UtcNow, new { documentId = document.Id, purpose = docPurpose.ToString(), sizeBytes = document.SizeBytes }));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        return InvoiceService.MapDocument(document);
    }

    /// <summary>Download somente após autorização por titular (RNF-03).</summary>
    public async Task<DownloadResult> DownloadAsync(Guid documentId, CancellationToken ct)
    {
        var doc = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerUserId == user.UserId && d.DeletionAt == null, ct)
            ?? throw new NotFoundException("Documento não encontrado.");
        var stream = await storage.OpenAsync(doc.StorageKey, ct) ?? throw new NotFoundException("Documento não encontrado.");
        return new DownloadResult(stream, doc.OriginalName, doc.MimeType);
    }

    /// <summary>Remoção autorizada (RF-030). Comprovante de quitação ativa não pode ser removido.</summary>
    public async Task DeleteAsync(Guid documentId, CancellationToken ct)
    {
        var doc = await db.Documents.FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerUserId == user.UserId && d.DeletionAt == null, ct)
            ?? throw new NotFoundException("Documento não encontrado.");
        var inUse = await db.PaymentRecords.AnyAsync(p => p.EvidenceDocumentId == documentId && p.State == PaymentRecordState.ACTIVE, ct);
        if (inUse)
        {
            throw new ConflictException("DOCUMENTO_EM_USO", "Este documento é comprovante de uma quitação ativa. Corrija o registro de pagamento antes de removê-lo.");
        }

        doc.MarkDeleted(clock.UtcNow);
        if (doc.InvoiceId is { } invoiceId)
        {
            var invoice = await db.Invoices.FirstAsync(i => i.Id == invoiceId, ct);
            db.InvoiceEvents.Add(Audit.Event(invoice, user, EventTypes.DocumentRemoved, clock.UtcNow, new { documentId = doc.Id }));
        }

        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(doc.StorageKey, ct);
    }
}

public sealed record ImportDto(
    Guid Id,
    ImportSource Source,
    ImportStatus Status,
    string? ErrorCode,
    Guid? InvoiceId,
    InvoiceState? InvoiceState,
    string? InvoiceDescription,
    DocumentDto? Document,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ExtractionSnapshot? Extraction = null,
    string? Sender = null,
    DateTimeOffset? ReceivedAt = null);

/// <summary>Monta o trio importação + documento + rascunho usado pelo upload manual e pelo Gmail.</summary>
public static class ImportDrafts
{
    public static (Document Document, Invoice Draft) Prepare(Import import, ValidatedFile file, string storageKey, InvoiceFields fields)
    {
        import.RecordExtraction(ExtractionSnapshot.Pending().Serialize());
        var document = new Document(import.OwnerUserId, file.SafeName, storageKey, file.MimeType, file.Bytes.LongLength, file.Sha256, DocumentPurpose.INVOICE);
        var draft = Invoice.CreateDraft(import.OwnerUserId, fields, InvoiceSource.IMPORTACAO);
        document.AttachToImport(import.Id);
        document.AttachToInvoice(draft.Id);
        import.MoveToReview(document.Id, draft.Id);
        return (document, draft);
    }

    public static InvoiceFields FieldsFor(string description, Guid? supplierId = null, Guid? categoryId = null) =>
        new(null, supplierId, categoryId, description, null, null, null, null, null, null, null, null);

    /// <summary>Uma chave por pedido: cada leitura é um job novo; o efeito é idempotente no processador.</summary>
    public static Task EnqueueExtractionAsync(IJobQueue jobs, Import import, DateTimeOffset now, CancellationToken ct) =>
        jobs.EnqueueAsync(Jobs.ExtractImport, new { importId = import.Id, ownerUserId = import.OwnerUserId }, $"import-extract:{import.Id}:{Guid.CreateVersion7()}", now, ct);
}

public sealed record ImportDetailDto(ImportDto Import, InvoiceDetailDto? Draft, IReadOnlyList<ForecastOptionDto> Forecasts);

public sealed record ForecastOptionDto(Guid Id, string Description, string? SupplierName, string? Competence, DateOnly? DueDate, string? Amount);

public sealed record ConfirmImportRequest(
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
    Guid? ForecastInvoiceId,
    bool AcknowledgeDuplicates,
    bool ClearPaymentLine = false,
    bool ClearPixPayload = false)
{
    /// <summary>
    /// O rascunho pode já ter códigos (lidos do documento), que a API só devolve mascarados.
    /// Campo vazio mantém o código do rascunho, a menos que ClearPaymentLine/ClearPixPayload seja verdadeiro.
    /// </summary>
    public InvoiceInput ToInput(string? draftPaymentLine, string? draftPix) => new(
        ResidenceId,
        SupplierId,
        CategoryId,
        Description,
        Competence,
        IssueDate,
        DueDate,
        Amount,
        ExternalDocumentNumber,
        string.IsNullOrWhiteSpace(PaymentLine) ? (ClearPaymentLine ? null : draftPaymentLine) : PaymentLine,
        string.IsNullOrWhiteSpace(PixPayload) ? (ClearPixPayload ? null : draftPix) : PixPayload,
        Notes);
}

/// <summary>
/// Importação manual (RF-029, UC-03): upload cria rascunho fora dos totais; o titular revisa e confirma.
/// </summary>
public sealed class ImportService(
    IAppDbContext db,
    ICurrentUser user,
    IClock clock,
    IDocumentStorage storage,
    IOptions<DocumentOptions> options,
    InvoiceService invoices,
    LinkGuard links,
    IJobQueue jobs)
{
    public async Task<PagedResult<ImportDto>> ListAsync(string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var query = db.Imports.AsNoTracking().Where(i => i.OwnerUserId == user.UserId);
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EnumParsing.TryParse<ImportStatus>(status, out var st))
            {
                throw new DomainException("STATUS_INVALIDO", "Status de importação inválido.", "status");
            }

            query = query.Where(i => i.Status == st);
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(i => i.CreatedAt).Skip((p - 1) * s).Take(s).ToListAsync(ct);
        var items = await MapAsync(rows, ct);
        return Paging.Create(items, p, s, total);
    }

    public async Task<ImportDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var import = await db.Imports.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Importação não encontrada.");
        var dto = (await MapAsync([import], ct))[0];
        InvoiceDetailDto? draft = null;
        if (import.InvoiceId is { } invoiceId && await db.Invoices.AnyAsync(i => i.Id == invoiceId && i.OwnerUserId == user.UserId, ct))
        {
            draft = await invoices.GetAsync(invoiceId, ct);
        }

        var forecastRows = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == user.UserId && i.State == InvoiceState.PREVISTA)
            .OrderBy(i => i.Competence).ThenBy(i => i.DueDate)
            .Take(50)
            .ToListAsync(ct);
        var supplierNames = await db.Suppliers.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var forecasts = forecastRows.Select(f => new ForecastOptionDto(
            f.Id,
            f.Description,
            f.SupplierId is { } sid ? supplierNames.GetValueOrDefault(sid) : null,
            f.Competence is { } c ? Competence.Format(c) : null,
            f.DueDate,
            Money.Format(f.Amount))).ToList();

        return new ImportDetailDto(dto, draft, forecasts);
    }

    public async Task<ImportDto> UploadAsync(UploadedFile file, CancellationToken ct)
    {
        var validated = await FileInspector.InspectAsync(file, options.Value.MaxBytes, ct);
        var existing = await db.Documents.AsNoTracking()
            .FirstOrDefaultAsync(d => d.OwnerUserId == user.UserId && d.Sha256 == validated.Sha256 && d.Purpose == DocumentPurpose.INVOICE && d.DeletionAt == null, ct);
        if (existing is not null)
        {
            throw new ConflictException(
                "DOCUMENTO_DUPLICADO",
                "Este documento já foi importado. Abra o registro existente.",
                new { documentId = existing.Id, invoiceId = existing.InvoiceId, importId = existing.ImportId });
        }

        var key = await storage.SaveAsync(new MemoryStream(validated.Bytes), validated.Extension, ct);
        try
        {
            var import = new Import(user.UserId, ImportSource.UPLOAD_MANUAL, "upload", validated.Sha256);
            var (document, draft) = ImportDrafts.Prepare(import, validated, key, ImportDrafts.FieldsFor(Path.GetFileNameWithoutExtension(validated.SafeName)));

            db.Imports.Add(import);
            db.Invoices.Add(draft);
            db.Documents.Add(document);
            db.InvoiceEvents.Add(Audit.Event(draft, user, EventTypes.Created, clock.UtcNow, new { source = "IMPORTACAO", importId = import.Id }));
            db.InvoiceEvents.Add(Audit.Event(draft, user, EventTypes.DocumentAttached, clock.UtcNow, new { documentId = document.Id, purpose = "INVOICE" }));
            await db.SaveChangesAsync(ct);
            await EnqueueExtractionAsync(import, ct);
            return (await MapAsync([import], ct))[0];
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Confirma após revisão. Com <see cref="ConfirmImportRequest.ForecastInvoiceId"/>, preenche a previsão
    /// correspondente em vez de criar outra fatura (RN-15), sem contar duas vezes.
    /// </summary>
    public async Task<InvoiceDetailDto> ConfirmAsync(Guid id, ConfirmImportRequest request, CancellationToken ct)
    {
        var import = await db.Imports.FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Importação não encontrada.");
        if (import.Status != ImportStatus.REVISAO || import.InvoiceId is null)
        {
            throw new ConflictException("IMPORTACAO_NAO_REVISAVEL", "Esta importação não está aguardando revisão.");
        }

        var draft = await db.Invoices.FirstOrDefaultAsync(i => i.Id == import.InvoiceId && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Rascunho da importação não encontrado.");

        var errors = new ValidationCollector();
        var fields = InvoiceService.ParseInput(request.ToInput(draft.PaymentLine, draft.PixPayload), errors);

        Invoice target = draft;
        if (request.ForecastInvoiceId is { } forecastId)
        {
            target = await db.Invoices.FirstOrDefaultAsync(i => i.Id == forecastId && i.OwnerUserId == user.UserId, ct)
                ?? throw new NotFoundException("Previsão não encontrada.");
            if (target.State != InvoiceState.PREVISTA)
            {
                errors.Add("forecastInvoiceId", "A fatura selecionada não é uma previsão pendente.");
            }
        }

        await links.EnsureAsync(fields?.ResidenceId, fields?.SupplierId, fields?.CategoryId, errors, new LinkContext(target.ResidenceId, target.SupplierId, target.CategoryId), ct);
        errors.ThrowIfAny();

        var changed = target.Update(fields!, reason: null);
        var now = clock.UtcNow;
        if (changed.Count > 0)
        {
            db.InvoiceEvents.Add(Audit.Event(target, user, EventTypes.Updated, now, new { fields = changed, importId = import.Id }));
        }

        await invoices.ConfirmTrackedAsync(target, request.AcknowledgeDuplicates, ct);

        if (!ReferenceEquals(target, draft))
        {
            var docs = await db.Documents.Where(d => d.InvoiceId == draft.Id && d.OwnerUserId == user.UserId).ToListAsync(ct);
            foreach (var d in docs)
            {
                d.AttachToInvoice(target.Id);
            }

            var draftEvents = await db.InvoiceEvents.Where(e => e.InvoiceId == draft.Id && e.OwnerUserId == user.UserId).ToListAsync(ct);
            db.InvoiceEvents.RemoveRange(draftEvents);
            db.Invoices.Remove(draft);
            db.InvoiceEvents.Add(Audit.Event(target, user, EventTypes.ImportLinked, now, new { importId = import.Id, documentIds = docs.Select(d => d.Id) }));
        }

        import.Complete(target.Id);
        await db.SaveChangesAsync(ct);
        return await invoices.GetAsync(target.Id, ct);
    }

    /// <summary>
    /// Reprocessa a leitura automática (RF-034). Idempotente: o job só preenche campos ainda vazios do rascunho.
    /// </summary>
    public async Task<ImportDto> RetryExtractionAsync(Guid id, CancellationToken ct)
    {
        var import = await db.Imports.FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Importação não encontrada.");
        if (import.Status != ImportStatus.REVISAO)
        {
            throw new ConflictException("IMPORTACAO_NAO_REVISAVEL", "Somente importações em revisão podem ser reprocessadas.");
        }

        if (import.DocumentId is null)
        {
            // Ex.: fatura de provedor só com dados estruturados: não há o que ler, e o snapshot do provedor ficaria perdido.
            throw new ConflictException("SEM_DOCUMENTO", "Esta importação não tem arquivo para ler de novo.");
        }

        import.RecordExtraction(ExtractionSnapshot.Pending().Serialize());
        await db.SaveChangesAsync(ct);
        await EnqueueExtractionAsync(import, ct);
        return (await MapAsync([import], ct))[0];
    }

    private Task EnqueueExtractionAsync(Import import, CancellationToken ct) => ImportDrafts.EnqueueExtractionAsync(jobs, import, clock.UtcNow, ct);

    /// <summary>Descarta uma importação em revisão: remove o rascunho e o arquivo.</summary>
    public async Task DiscardAsync(Guid id, CancellationToken ct)
    {
        var import = await db.Imports.FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Importação não encontrada.");
        if (import.Status != ImportStatus.REVISAO)
        {
            throw new ConflictException("IMPORTACAO_NAO_REVISAVEL", "Somente importações em revisão podem ser descartadas.");
        }

        var keys = new List<string>();
        var now = clock.UtcNow;
        var docs = await db.Documents.Where(d => d.ImportId == id && d.OwnerUserId == user.UserId && d.DeletionAt == null).ToListAsync(ct);
        foreach (var d in docs)
        {
            d.MarkDeleted(now);
            keys.Add(d.StorageKey);
        }

        if (import.InvoiceId is { } invoiceId)
        {
            var draft = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.OwnerUserId == user.UserId && i.State == InvoiceState.RASCUNHO, ct);
            if (draft is not null)
            {
                foreach (var d in docs)
                {
                    d.DetachFromInvoice();
                }

                var events = await db.InvoiceEvents.Where(e => e.InvoiceId == draft.Id).ToListAsync(ct);
                db.InvoiceEvents.RemoveRange(events);
                db.Invoices.Remove(draft);
            }
        }

        import.Fail("DESCARTADA_PELO_USUARIO");
        await db.SaveChangesAsync(ct);
        foreach (var key in keys)
        {
            await storage.DeleteAsync(key, ct);
        }
    }

    private async Task<List<ImportDto>> MapAsync(List<Import> imports, CancellationToken ct)
    {
        var invoiceIds = imports.Where(i => i.InvoiceId != null).Select(i => i.InvoiceId!.Value).ToList();
        var docIds = imports.Where(i => i.DocumentId != null).Select(i => i.DocumentId!.Value).ToList();
        var invoiceInfo = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == user.UserId && invoiceIds.Contains(i.Id))
            .Select(i => new { i.Id, i.State, i.Description })
            .ToDictionaryAsync(i => i.Id, ct);
        var docs = await db.Documents.AsNoTracking()
            .Where(d => d.OwnerUserId == user.UserId && docIds.Contains(d.Id) && d.DeletionAt == null)
            .ToDictionaryAsync(d => d.Id, ct);

        return imports.Select(i =>
        {
            var inv = i.InvoiceId is { } iid && invoiceInfo.TryGetValue(iid, out var x) ? x : null;
            var doc = i.DocumentId is { } did && docs.TryGetValue(did, out var d) ? InvoiceService.MapDocument(d) : null;
            return new ImportDto(i.Id, i.Source, i.Status, i.ErrorCode, inv?.Id, inv?.State, inv?.Description, doc, i.CreatedAt, i.UpdatedAt, ExtractionSnapshot.TryParse(i.ExtractedFields), i.ExternalSender, i.ExternalReceivedAt);
        }).ToList();
    }
}
