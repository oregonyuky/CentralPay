using System.Globalization;
using System.Text;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Documents;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentralPay.Application.Integrations;

/// <summary>Estado da conexão de um provedor. Nunca inclui a credencial.</summary>
public sealed record ProviderConnectionDto(
    Guid Id,
    string Status,
    string? AccountReference,
    DateTimeOffset? ConsentAt,
    DateTimeOffset? LastSyncAt,
    int? LastSyncFound,
    int? LastSyncOpen,
    int? LastSyncImported,
    DateOnly? SearchSince,
    string? LastErrorCode,
    bool SyncEnabled,
    int InitialDays,
    int ImportedCount,
    int PendingReviewCount);

public sealed record ProviderDto(
    string Key,
    string Name,
    ProviderKind Kind,
    IReadOnlyList<ProviderCapability> Capabilities,
    string Coverage,
    string ConsentText,
    bool IsSimulated,
    int SyncIntervalHours,
    ProviderConnectionDto? Connection,
    bool RevokesRemotely = true);

public sealed record ProviderConnectRequest(bool Consent);

public sealed record ProviderPatchRequest(bool? SyncEnabled, int? InitialDays);

/// <summary>
/// Provedores de faturas (fase 3, RF-051): DDA por parceiro e APIs oficiais de fornecedores, só quando houver um
/// provedor contratado e registrado. Só consulta: nada aqui paga ou altera cobranças. Toda fatura entra na fila de
/// revisão como rascunho; o titular confirma.
/// </summary>
public sealed class ProviderService(
    IAppDbContext db,
    ICurrentUser user,
    IClock clock,
    IEnumerable<IInvoiceProvider> providers,
    IUserDirectory directory,
    IJobQueue jobs,
    ImportService imports,
    IOptions<ProviderOptions> options,
    ILogger<ProviderService> logger)
{
    public async Task<IReadOnlyList<ProviderDto>> ListAsync(CancellationToken ct)
    {
        var connections = await db.Integrations.AsNoTracking()
            .Where(i => i.OwnerUserId == user.UserId && i.Type == IntegrationType.PROVEDOR)
            .ToListAsync(ct);
        var result = new List<ProviderDto>();
        foreach (var provider in (await AvailableAsync(ct)).OrderBy(p => p.Info.Name, StringComparer.Ordinal))
        {
            result.Add(await MapAsync(provider, connections.FirstOrDefault(c => c.ProviderKey == provider.Info.Key), ct));
        }

        return result;
    }

    /// <summary>Conecta depois do consentimento explícito (LGPD: finalidade e escopo mostrados antes).</summary>
    public async Task<ProviderDto> ConnectAsync(string key, ProviderConnectRequest request, CancellationToken ct)
    {
        var provider = await FindAsync(key, ct);
        if (!request.Consent)
        {
            throw new DomainValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["consent"] = ["Leia e aceite o consentimento para conectar."],
            });
        }

        var integration = await LoadAsync(provider.Info.Key, ct);
        if (integration?.Status is IntegrationStatus.ATIVA)
        {
            return await MapAsync(provider, integration, ct);
        }

        ProviderGrant grant;
        try
        {
            grant = await provider.ConnectAsync(user.UserId, ct);
        }
        catch (ProviderAuthorizationException ex)
        {
            // A mensagem é escrita pelo provedor do CentralPay (nunca o texto da resposta do parceiro).
            throw new ConflictException(ex.Code, ex.Message);
        }
        catch (ProviderUnavailableException)
        {
            throw new ConflictException("PROVEDOR_INDISPONIVEL", $"{provider.Info.Name} não respondeu. Tente de novo em alguns minutos.");
        }

        if (integration is null)
        {
            integration = Integration.ForProvider(user.UserId, provider.Info.Key, options.Value.InitialDays);
            db.Integrations.Add(integration);
        }

        integration.Activate(grant.Credential, string.Join(' ', provider.Info.Capabilities), grant.AccountReference, clock.UtcNow);
        integration.ResetCursor();
        await db.SaveChangesAsync(ct);
        await ProviderSync.EnqueueAsync(jobs, integration, "conexao:" + Guid.CreateVersion7(), clock.UtcNow, ct);
        logger.LogInformation("Provedor {Provider} conectado.", provider.Info.Key);
        return await MapAsync(provider, integration, ct);
    }

    public async Task<ProviderDto> UpdateAsync(string key, ProviderPatchRequest request, CancellationToken ct)
    {
        var provider = await FindAsync(key, ct);
        var integration = await LoadAsync(provider.Info.Key, ct) ?? throw new NotFoundException("Provedor não conectado.");
        try
        {
            integration.Configure(request.SyncEnabled, request.InitialDays);
        }
        catch (DomainException ex) when (ex is not DomainValidationException)
        {
            throw new DomainValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["initialDays"] = [ex.Message] });
        }

        await db.SaveChangesAsync(ct);
        return await MapAsync(provider, integration, ct);
    }

    /// <param name="full">Consulta de novo o período inicial inteiro; a identidade (integração, id externo) evita duplicata.</param>
    public async Task<ProviderDto> SyncNowAsync(string key, bool full, CancellationToken ct)
    {
        var provider = await FindAsync(key, ct);
        var integration = await LoadAsync(provider.Info.Key, ct) ?? throw new NotFoundException("Provedor não conectado.");
        if (integration.Status is not IntegrationStatus.ATIVA)
        {
            throw new ConflictException("INTEGRACAO_INATIVA", "Conecte o provedor antes de consultar.");
        }

        if (full)
        {
            integration.ResetCursor();
            await db.SaveChangesAsync(ct);
        }

        await ProviderSync.EnqueueAsync(jobs, integration, "manual:" + Guid.CreateVersion7(), clock.UtcNow, ct);
        return await MapAsync(provider, integration, ct);
    }

    /// <summary>Revoga no provedor, apaga a credencial, cancela consultas pendentes e, se pedido, descarta o que está em revisão.</summary>
    public async Task<ProviderDto> DisconnectAsync(string key, DisconnectRequest request, CancellationToken ct)
    {
        var provider = await FindAsync(key, ct, requireAvailable: false);
        var integration = await LoadAsync(provider.Info.Key, ct) ?? throw new NotFoundException("Provedor não conectado.");
        var credential = integration.RefreshToken;
        integration.Disconnect(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await ProviderSync.CancelPendingAsync(jobs, integration.Id, ct);
        if (credential is not null)
        {
            await ProviderCalls.RevokeQuietlyAsync(provider, credential, logger, ct);
        }

        if (request.DiscardPendingImports)
        {
            var pending = await db.Imports.AsNoTracking()
                .Where(i => i.OwnerUserId == user.UserId && i.IntegrationId == integration.Id && i.Status == ImportStatus.REVISAO)
                .Select(i => i.Id)
                .ToListAsync(ct);
            foreach (var importId in pending)
            {
                await imports.DiscardAsync(importId, ct);
            }
        }

        return await MapAsync(provider, integration, ct);
    }

    /// <summary>Provedores que este titular pode usar (acessos pessoais ficam restritos à conta configurada).</summary>
    private async Task<List<IInvoiceProvider>> AvailableAsync(CancellationToken ct)
    {
        var email = (await directory.FindAsync(user.UserId, ct))?.Email;
        return email is null ? [] : providers.Where(p => p.IsAvailableFor(email)).ToList();
    }

    /// <summary>
    /// Desconectar não exige disponibilidade: quem perdeu o acesso (ex.: trocou o e-mail) ainda consegue
    /// encerrar a conexão e descartar o que ficou na revisão.
    /// </summary>
    private async Task<IInvoiceProvider> FindAsync(string key, CancellationToken ct, bool requireAvailable = true) =>
        (requireAvailable ? await AvailableAsync(ct) : providers).FirstOrDefault(p => string.Equals(p.Info.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? throw new NotFoundException("Provedor não disponível nesta instalação.");

    private Task<Integration?> LoadAsync(string key, CancellationToken ct) =>
        db.Integrations.FirstOrDefaultAsync(i => i.OwnerUserId == user.UserId && i.Type == IntegrationType.PROVEDOR && i.ProviderKey == key, ct);

    private async Task<ProviderDto> MapAsync(IInvoiceProvider provider, Integration? i, CancellationToken ct)
    {
        var info = provider.Info;
        ProviderConnectionDto? connection = null;
        if (i is not null)
        {
            var counts = await db.Imports.AsNoTracking()
                .Where(x => x.OwnerUserId == user.UserId && x.IntegrationId == i.Id)
                .GroupBy(x => x.Status)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToListAsync(ct);
            connection = new ProviderConnectionDto(
                i.Id,
                i.Status == IntegrationStatus.PENDENTE ? IntegrationService.NotConnected : i.Status.ToString(),
                i.AccountReference,
                i.ConsentAt,
                i.LastSyncAt,
                i.LastSyncFound,
                i.LastSyncMessages,
                i.LastSyncImported,
                ProviderSync.Since(i, clock.UtcNow),
                i.LastErrorCode,
                i.SyncEnabled,
                i.InitialDays,
                counts.Where(c => c.Key != ImportStatus.FALHA).Sum(c => c.Count),
                counts.Where(c => c.Key == ImportStatus.REVISAO).Sum(c => c.Count));
        }

        return new ProviderDto(info.Key, info.Name, info.Kind, info.Capabilities, info.Coverage, info.ConsentText, info.IsSimulated, Math.Max(1, options.Value.SyncIntervalHours), connection, info.RevokesRemotely);
    }
}

/// <summary>Constantes e utilitários do job provider.sync.</summary>
public static class ProviderSync
{
    /// <summary>Vencimentos a partir de: 1 dia antes da última consulta concluída ou o período inicial.</summary>
    public static DateOnly Since(Integration integration, DateTimeOffset now) =>
        DateOnly.FromDateTime((integration.SyncedThrough?.AddDays(-1) ?? now.AddDays(-integration.InitialDays)).UtcDateTime);

    public static Task EnqueueAsync(IJobQueue jobs, Integration integration, string discriminator, DateTimeOffset now, CancellationToken ct) =>
        jobs.EnqueueAsync(Jobs.SyncProvider, new { integrationId = integration.Id, ownerUserId = integration.OwnerUserId }, $"provider-sync:{integration.Id}:{discriminator}", now, ct);

    public static Task<int> CancelPendingAsync(IJobQueue jobs, Guid integrationId, CancellationToken ct) =>
        jobs.CancelPendingAsync(Jobs.SyncProvider, "integrationId", integrationId.ToString(), ct);
}

public static class ProviderCalls
{
    /// <summary>Revogação de melhor esforço: a desconexão local segue mesmo se o provedor falhar.</summary>
    public static async Task RevokeQuietlyAsync(IInvoiceProvider provider, string credential, ILogger logger, CancellationToken ct)
    {
        try
        {
            await provider.RevokeAsync(credential, ct);
        }
        catch (Exception ex) when (ex is ProviderUnavailableException or ProviderAuthorizationException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Revogação no provedor {Provider} falhou: {Error}.", provider.Info.Key, ex.GetType().Name);
        }
    }
}

/// <summary>
/// Job provider.sync (worker): consulta o provedor e cria uma importação em revisão por fatura em aberto, com os
/// campos estruturados já no rascunho. Dados do provedor são não confiáveis: código de pagamento só entra se for
/// estruturalmente válido, e nada é confirmado sem o titular (RN-12).
/// </summary>
public sealed class ProviderSyncProcessor(
    IAppDbContext db,
    IEnumerable<IInvoiceProvider> providers,
    IUserDirectory directory,
    IDocumentStorage storage,
    IJobQueue jobs,
    IClock clock,
    IOptions<ProviderOptions> options,
    IOptions<DocumentOptions> documentOptions,
    ILogger<ProviderSyncProcessor> logger)
{
    public async Task<int> ProcessAsync(Guid integrationId, Guid ownerUserId, CancellationToken ct)
    {
        var integration = await db.Integrations.FirstOrDefaultAsync(i => i.Id == integrationId && i.OwnerUserId == ownerUserId && i.Type == IntegrationType.PROVEDOR, ct);
        if (integration is null || integration.Status is not IntegrationStatus.ATIVA || integration.RefreshToken is null)
        {
            return 0;
        }

        var owner = await directory.FindAsync(ownerUserId, ct);
        var provider = providers.FirstOrDefault(p => p.Info.Key == integration.ProviderKey);
        if (provider is null || owner is null || !provider.IsAvailableFor(owner.Email))
        {
            // Provedor removido da instalação (contrato encerrado): não adianta tentar de novo.
            integration.RecordSyncError("PROVEDOR_INDISPONIVEL");
            await db.SaveChangesAsync(ct);
            return 0;
        }

        var startedAt = clock.UtcNow;
        var since = ProviderSync.Since(integration, startedAt);
        IReadOnlyList<ProviderBill> bills;
        IReadOnlyList<ProviderPayment> payments = [];
        try
        {
            bills = await provider.ListBillsAsync(integration.RefreshToken, since, ct);
            if (provider.Info.Capabilities.Contains(ProviderCapability.PAGAMENTOS_REALIZADOS))
            {
                payments = await provider.ListPaymentsAsync(integration.RefreshToken, since, ct);
            }
        }
        catch (ProviderAuthorizationException ex)
        {
            await RequireReconnectionAsync(integration, provider, ex.Code, ct);
            return 0;
        }
        catch (ProviderUnavailableException)
        {
            integration.RecordSyncError("PROVEDOR_INDISPONIVEL");
            await db.SaveChangesAsync(ct);
            throw; // backoff do job
        }

        var batch = bills.Take(Math.Max(1, options.Value.MaxBillsPerSync)).ToList();
        var scope = Import.ProviderScopeFor(integration.Id);
        var ids = batch.Select(b => b.Id).ToList();
        var known = (await db.Imports.AsNoTracking()
            .Where(i => i.OwnerUserId == ownerUserId && i.SourceScope == scope && i.ExternalMessageId != null && ids.Contains(i.ExternalMessageId))
            .Select(i => i.ExternalMessageId!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var suppliers = await db.Suppliers.AsNoTracking()
            .Where(s => s.OwnerUserId == ownerUserId && s.ArchivedAt == null)
            .Select(s => new { s.Id, s.Name, s.CategoryId })
            .ToListAsync(ct);
        var source = provider.Info.Kind switch
        {
            ProviderKind.DDA => ImportSource.DDA,
            ProviderKind.OPEN_FINANCE => ImportSource.OPEN_FINANCE,
            _ => ImportSource.API_FORNECEDOR,
        };
        var canDownload = provider.Info.Capabilities.Contains(ProviderCapability.DOCUMENTO_PDF);

        int open = 0, created = 0, invalid = 0;
        foreach (var bill in batch)
        {
            if (bill.Status is not ProviderBillStatus.ABERTO)
            {
                continue; // paga ou cancelada: nada a revisar
            }

            open++;
            if (known.Contains(bill.Id))
            {
                continue;
            }

            var issuer = bill.Issuer?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(bill.Id) || bill.Id.Length > 200 || issuer.Length is 0 or > 120 || bill.Amount is <= 0 or > 10_000_000m)
            {
                invalid++;
                continue;
            }

            var supplier = suppliers.FirstOrDefault(s => Names.Fold(s.Name) == Names.Fold(issuer));
            var code = PaymentCodeValidator.ValidatePaymentLine(bill.PaymentLine) is { IsValid: true } v ? v.Normalized : null;
            var competence = bill.Competence is { } c && DateOnly.TryParseExact(c + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cv) ? cv : (DateOnly?)null;
            var docNumber = bill.DocumentNumber is { Length: > 0 and <= 80 } d ? d.Trim() : null;
            var fields = new InvoiceFields(null, supplier?.Id, supplier?.CategoryId, issuer, competence, bill.IssueDate, bill.DueDate, bill.Amount, docNumber, code, null, null);

            Invoice draft;
            try
            {
                draft = Invoice.CreateDraft(ownerUserId, fields, InvoiceSource.IMPORTACAO);
            }
            catch (DomainException)
            {
                // Algum campo do provedor não passa nas regras da fatura: fica só o essencial para o titular revisar.
                try
                {
                    draft = Invoice.CreateDraft(ownerUserId, fields with { Competence = null, IssueDate = null, ExternalDocumentNumber = null, PaymentLine = null }, InvoiceSource.IMPORTACAO);
                }
                catch (DomainException)
                {
                    invalid++;
                    continue;
                }
            }

            var import = Import.FromProvider(ownerUserId, integration.Id, source, bill.Id, issuer, startedAt);
            var document = canDownload && bill.HasDocument ? await TryStoreDocumentAsync(provider, integration.RefreshToken, bill, ownerUserId, ct) : null;
            import.MoveToReview(document?.Id, draft.Id);
            import.RecordExtraction(Snapshot(draft, startedAt).Serialize());
            document?.AttachToImport(import.Id);
            document?.AttachToInvoice(draft.Id);

            var now = clock.UtcNow;
            db.Imports.Add(import);
            db.Invoices.Add(draft);
            db.InvoiceEvents.Add(Audit.WorkerEvent(draft, EventTypes.Created, now, new { source = "IMPORTACAO", origin = source.ToString(), provider = provider.Info.Key, importId = import.Id }));
            if (document is not null)
            {
                db.Documents.Add(document);
                db.InvoiceEvents.Add(Audit.WorkerEvent(draft, EventTypes.DocumentAttached, now, new { documentId = document.Id, purpose = "INVOICE" }));
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                if (document is not null)
                {
                    await storage.DeleteAsync(document.StorageKey, CancellationToken.None);
                }

                throw;
            }

            created++;
        }

        // Boletos que o próprio provedor informa como pagos também servem para o aviso (ex.: DDA com situação).
        var paidBills = batch
            .Where(b => b.Status == ProviderBillStatus.PAGO && b.PaymentLine is not null)
            .Select(b => new ProviderPayment(b.Id, null, b.Amount, b.PaymentLine));
        var paid = await SuggestPaidAsync(provider, ownerUserId, payments.Concat(paidBills).ToList(), ct);
        integration.RecordSyncSuccess(startedAt, clock.UtcNow, open, created, batch.Count);
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Provedor {Provider}: {Found} fatura(s) desde {Since:yyyy-MM-dd}, {Open} em aberto, {Created} nova(s) para revisão, {Invalid} com dados inválidos; {Payments} pagamento(s) de boleto no extrato, {Paid} conta(s) avisada(s) como possivelmente paga(s).",
            provider.Info.Key, batch.Count, since, open, created, invalid, payments.Count, paid);
        return created;
    }

    /// <summary>
    /// Compara os boletos pagos no extrato com as contas em aberto que têm o mesmo código e avisa o titular.
    /// Não muda a conta: o pagamento continua sendo registrado por ele ("Pagamento informado", RN-20).
    /// </summary>
    private async Task<int> SuggestPaidAsync(IInvoiceProvider provider, Guid ownerUserId, IReadOnlyList<ProviderPayment> payments, CancellationToken ct)
    {
        var byCode = new Dictionary<string, ProviderPayment>(StringComparer.Ordinal);
        foreach (var p in payments.Take(1000))
        {
            if (p.Amount > 0 && BoletoCodes.ToBarcode(p.PaymentCode) is { } barcode)
            {
                byCode.TryAdd(barcode, p);
            }
        }

        if (byCode.Count == 0)
        {
            return 0;
        }

        // A linha digitável é cifrada no banco: a comparação é feita em memória, só nas contas em aberto com código.
        var open = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == ownerUserId && i.State == InvoiceState.ABERTA && i.PaymentLine != null)
            .Select(i => new { i.Id, i.Description, i.PaymentLine })
            .ToListAsync(ct);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var now = clock.UtcNow;
        var suggested = 0;
        foreach (var invoice in open)
        {
            if (BoletoCodes.ToBarcode(invoice.PaymentLine) is not { } code || !byCode.TryGetValue(code, out var payment))
            {
                continue;
            }

            var dedupe = $"pagamento-encontrado:{invoice.Id:N}";
            if (await db.Notifications.AnyAsync(n => n.OwnerUserId == ownerUserId && n.DedupeKey == dedupe, ct))
            {
                continue;
            }

            var description = invoice.Description.Length > 60 ? invoice.Description[..60] + "…" : invoice.Description;
            db.Notifications.Add(new Notification(
                ownerUserId,
                invoice.Id,
                NotificationKind.INTEGRACAO,
                $"Pagamento encontrado: {description}",
                payment.Date is { } day
                    ? $"O extrato ({provider.Info.Name}) mostra um boleto com o mesmo código pago em {day.ToString("dd/MM/yyyy", pt)}, no valor de {payment.Amount.ToString("C", pt)}. Se foi esta conta, registre o pagamento nela."
                    : $"{provider.Info.Name} informa que o boleto com o mesmo código desta conta já foi pago ({payment.Amount.ToString("C", pt)}). Confira e registre o pagamento na conta.",
                now,
                dedupe));
            suggested++;
        }

        return suggested;
    }

    /// <summary>Campos que vieram do provedor, para a tela de revisão mostrar a origem. Código só mascarado.</summary>
    private static ExtractionSnapshot Snapshot(Invoice draft, DateTimeOffset at)
    {
        var fields = new List<ExtractedField>();
        void Add(string name, string? value)
        {
            if (value is not null)
            {
                fields.Add(new ExtractedField(name, value, FieldSource.PROVEDOR, FieldConfidence.ALTA, null));
            }
        }

        Add(ExtractedFieldNames.Amount, draft.Amount?.ToString("0.00", CultureInfo.InvariantCulture));
        Add(ExtractedFieldNames.DueDate, draft.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(ExtractedFieldNames.Competence, draft.Competence?.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        Add(ExtractedFieldNames.ExternalDocumentNumber, draft.ExternalDocumentNumber);
        Add(ExtractedFieldNames.PaymentLine, draft.PaymentLine is { } line ? PaymentCodeValidator.Mask(line) : null);
        return new ExtractionSnapshot(ExtractionStatus.CONCLUIDA, false, fields, at);
    }

    private async Task<Document?> TryStoreDocumentAsync(IInvoiceProvider provider, string credential, ProviderBill bill, Guid ownerUserId, CancellationToken ct)
    {
        byte[]? bytes;
        try
        {
            bytes = await provider.GetDocumentAsync(credential, bill.Id, ct);
        }
        catch (ProviderUnavailableException)
        {
            return null; // o rascunho segue sem PDF; dá para anexar na revisão
        }

        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        ValidatedFile file;
        try
        {
            file = await FileInspector.InspectAsync(new UploadedFile("fatura.pdf", "application/pdf", bytes.LongLength, new MemoryStream(bytes)), documentOptions.Value.MaxBytes, ct);
        }
        catch (UploadRejectedException ex)
        {
            logger.LogInformation("PDF do provedor {Provider} recusado: {Code}.", provider.Info.Key, ex.Code);
            return null;
        }

        var key = await storage.SaveAsync(new MemoryStream(file.Bytes), file.Extension, ct);
        return new Document(ownerUserId, file.SafeName, key, file.MimeType, file.Bytes.LongLength, file.Sha256, DocumentPurpose.INVOICE);
    }

    private async Task RequireReconnectionAsync(Integration integration, IInvoiceProvider provider, string code, CancellationToken ct)
    {
        integration.RequireReconnection(code);
        await ProviderSync.CancelPendingAsync(jobs, integration.Id, ct);
        var now = clock.UtcNow;
        var dedupe = $"provedor-reconexao:{integration.Id}:{now:yyyyMMdd}";
        if (!await db.Notifications.AnyAsync(n => n.OwnerUserId == integration.OwnerUserId && n.DedupeKey == dedupe, ct))
        {
            db.Notifications.Add(new Notification(
                integration.OwnerUserId,
                null,
                NotificationKind.INTEGRACAO,
                $"Reconecte {provider.Info.Name}",
                $"O acesso a {provider.Info.Name} foi revogado ou expirou. As faturas desse provedor param de chegar até você conectar de novo em Integrações.",
                now,
                dedupe));
        }

        await db.SaveChangesAsync(ct);
        logger.LogWarning("Provedor {Provider} requer reconexão ({Code}).", provider.Info.Key, code);
    }
}

/// <summary>Agenda a consulta periódica opt-in dos provedores (por padrão a cada 24 horas).</summary>
public sealed class ProviderSyncScheduler(IAppDbContext db, IJobQueue jobs, IClock clock, IOptions<ProviderOptions> options)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var interval = TimeSpan.FromHours(Math.Max(1, options.Value.SyncIntervalHours));
        var due = now - interval;
        var integrations = await db.Integrations.AsNoTracking()
            .Where(i => i.Type == IntegrationType.PROVEDOR && i.Status == IntegrationStatus.ATIVA && i.SyncEnabled && (i.LastSyncAt == null || i.LastSyncAt <= due))
            .ToListAsync(ct);
        var slot = now.UtcTicks / interval.Ticks;
        foreach (var i in integrations)
        {
            await ProviderSync.EnqueueAsync(jobs, i, $"agenda:{slot.ToString(CultureInfo.InvariantCulture)}", now, ct);
        }

        return integrations.Count;
    }
}

/// <summary>Comparação de nomes sem diferença de maiúsculas, acentos e espaços repetidos.</summary>
public static class Names
{
    public static string Fold(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastSpace = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!lastSpace)
                {
                    sb.Append(' ');
                }

                lastSpace = true;
                continue;
            }

            sb.Append(ch);
            lastSpace = false;
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
