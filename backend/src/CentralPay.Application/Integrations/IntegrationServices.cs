using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Documents;
using CentralPay.Application.Organization;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentralPay.Application.Integrations;

public sealed record IntegrationRuleDto(Guid Id, string SenderPattern, string? SubjectTerms, Guid SupplierId, string? SupplierName, bool Active);

/// <summary>Estado de uma integração para a tela (RF-041). Nunca inclui tokens.</summary>
public sealed record IntegrationDto(
    Guid? Id,
    IntegrationType Type,
    string Status,
    bool Available,
    bool TestMode,
    string? AccountReference,
    DateTimeOffset? ConsentAt,
    DateTimeOffset? LastSyncAt,
    int? LastSyncFound,
    int? LastSyncSubjectRejected,
    int? LastSyncMessages,
    int? LastSyncImported,
    DateTimeOffset? SearchSince,
    string? LastErrorCode,
    bool SyncEnabled,
    int InitialDays,
    int SyncIntervalHours,
    int ImportedCount,
    int PendingReviewCount,
    IReadOnlyList<IntegrationRuleDto> Rules);

public sealed record ConnectResponse(string AuthorizationUrl);

public sealed record RuleRequest(string? SenderPattern, string? SubjectTerms, Guid? SupplierId, bool? Active);

public sealed record IntegrationPatchRequest(bool? SyncEnabled, int? InitialDays);

public sealed record DisconnectRequest(bool DiscardPendingImports);

/// <summary>Conexão do Gmail, regras de remetente e comandos (RF-037, RF-038, RF-041, RF-042).</summary>
public sealed class IntegrationService(
    IAppDbContext db,
    ICurrentUser user,
    IClock clock,
    IEmailConnector connector,
    IJobQueue jobs,
    LinkGuard links,
    ImportService imports,
    IOptions<GmailOptions> options,
    ILogger<IntegrationService> logger)
{
    public const string NotConnected = "NAO_CONECTADA";

    public async Task<IReadOnlyList<IntegrationDto>> ListAsync(CancellationToken ct)
    {
        var gmail = await db.Integrations.AsNoTracking().FirstOrDefaultAsync(i => i.OwnerUserId == user.UserId && i.Type == IntegrationType.GMAIL, ct);
        return [await MapAsync(gmail, ct)];
    }

    /// <summary>Gera state e PKCE e devolve a URL do Google. O state é de uso único e expira em 10 minutos.</summary>
    public async Task<ConnectResponse> StartGmailAsync(CancellationToken ct)
    {
        if (!connector.IsConfigured)
        {
            throw new ConflictException("GMAIL_NAO_CONFIGURADO", "A conexão com o Gmail ainda não foi configurada neste servidor (veja o README).");
        }

        var integration = await db.Integrations.FirstOrDefaultAsync(i => i.OwnerUserId == user.UserId && i.Type == IntegrationType.GMAIL, ct);
        if (integration is null)
        {
            integration = new Integration(user.UserId, IntegrationType.GMAIL);
            db.Integrations.Add(integration);
        }

        var state = RandomToken();
        var verifier = RandomToken();
        integration.BeginAuthorization(Hash(state), verifier, clock.UtcNow.AddMinutes(10));
        await db.SaveChangesAsync(ct);
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return new ConnectResponse(connector.BuildAuthorizationUrl(state, challenge).ToString());
    }

    /// <summary>
    /// Retorno do Google. Confere o state (mesmo titular, não expirado, uso único), troca o código e ativa.
    /// Devolve sempre um caminho interno para redirecionar.
    /// </summary>
    public async Task<string> CompleteGmailAsync(string? state, string? code, string? error, CancellationToken ct)
    {
        const string Back = "/app/integracoes";
        if (string.IsNullOrEmpty(state))
        {
            return $"{Back}?gmail=erro&motivo=STATE_INVALIDO";
        }

        var hash = Hash(state);
        var integration = await db.Integrations.FirstOrDefaultAsync(i => i.OwnerUserId == user.UserId && i.PendingStateHash == hash, ct);
        if (integration is null || integration.PendingExpiresAt is null || integration.PendingExpiresAt < clock.UtcNow)
        {
            if (integration is not null)
            {
                integration.ClearPendingAuthorization();
                await db.SaveChangesAsync(ct);
            }

            return $"{Back}?gmail=erro&motivo=STATE_INVALIDO";
        }

        var verifier = integration.PendingVerifier;
        integration.ClearPendingAuthorization();
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code) || string.IsNullOrEmpty(verifier))
        {
            // Negado na tela do Google: nada é criado; uma conexão anterior segue como estava.
            if (integration.RefreshToken is null && integration.Status is IntegrationStatus.PENDENTE)
            {
                integration.Disconnect(clock.UtcNow);
            }

            await db.SaveChangesAsync(ct);
            return $"{Back}?gmail=erro&motivo=AUTORIZACAO_NEGADA";
        }

        EmailTokenGrant grant;
        try
        {
            grant = await connector.ExchangeCodeAsync(code, verifier, ct);
        }
        catch (Exception ex) when (ex is EmailAuthorizationException or EmailProviderException)
        {
            logger.LogWarning("Troca do código do Gmail falhou: {Error}.", ex.GetType().Name);
            if (integration.RefreshToken is null && integration.Status is IntegrationStatus.PENDENTE)
            {
                integration.Disconnect(clock.UtcNow);
            }

            await db.SaveChangesAsync(ct);
            return $"{Back}?gmail=erro&motivo={(ex is EmailAuthorizationException a ? a.Code : "GOOGLE_INDISPONIVEL")}";
        }

        if (string.IsNullOrEmpty(grant.RefreshToken))
        {
            await db.SaveChangesAsync(ct);
            return $"{Back}?gmail=erro&motivo=SEM_ACESSO_OFFLINE";
        }

        var previous = integration.RefreshToken;
        integration.Activate(grant.RefreshToken, grant.Scopes, Integration.MaskAddress(grant.AccountEmail), clock.UtcNow);
        await db.SaveChangesAsync(ct);
        if (previous is not null && previous != grant.RefreshToken)
        {
            await connector.RevokeAsync(previous, ct);
        }

        return $"{Back}?gmail=conectado";
    }

    public async Task<IntegrationDto> UpdateAsync(Guid id, IntegrationPatchRequest request, CancellationToken ct)
    {
        var integration = await LoadAsync(id, ct);
        integration.Configure(request.SyncEnabled, request.InitialDays);
        await db.SaveChangesAsync(ct);
        return await MapAsync(integration, ct);
    }

    public async Task<IntegrationDto> AddRuleAsync(Guid id, RuleRequest request, CancellationToken ct)
    {
        var integration = await LoadAsync(id, ct);
        var errors = new ValidationCollector();
        if (request.SupplierId is null)
        {
            errors.Add("supplierId", "Escolha o fornecedor.");
        }

        await links.EnsureAsync(null, request.SupplierId, null, errors, null, ct);
        var rule = errors.Capture("senderPattern", () => new IntegrationRule(user.UserId, integration.Id, request.SenderPattern, request.SubjectTerms, request.SupplierId ?? Guid.Empty));
        errors.ThrowIfAny();
        db.IntegrationRules.Add(rule!);
        integration.ResetCursor();
        await SaveRulesAsync(ct);
        return await MapAsync(integration, ct);
    }

    public async Task<IntegrationDto> UpdateRuleAsync(Guid id, Guid ruleId, RuleRequest request, CancellationToken ct)
    {
        var integration = await LoadAsync(id, ct);
        var rule = await db.IntegrationRules.FirstOrDefaultAsync(r => r.Id == ruleId && r.IntegrationId == id && r.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Regra não encontrada.");
        var errors = new ValidationCollector();
        await links.EnsureAsync(null, request.SupplierId, null, errors, new LinkContext(null, rule.SupplierId, null), ct);
        errors.Capture("senderPattern", () =>
        {
            rule.Update(request.SenderPattern, request.SubjectTerms, request.SupplierId, request.Active);
            return true;
        });
        errors.ThrowIfAny();
        if (request.SenderPattern is not null || request.SubjectTerms is not null || request.Active == true)
        {
            integration.ResetCursor();
        }

        await SaveRulesAsync(ct);
        return await MapAsync(integration, ct);
    }

    public async Task<IntegrationDto> DeleteRuleAsync(Guid id, Guid ruleId, CancellationToken ct)
    {
        var integration = await LoadAsync(id, ct);
        var rule = await db.IntegrationRules.FirstOrDefaultAsync(r => r.Id == ruleId && r.IntegrationId == id && r.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Regra não encontrada.");
        db.IntegrationRules.Remove(rule);
        await db.SaveChangesAsync(ct);
        return await MapAsync(integration, ct);
    }

    /// <summary>Sincronizar agora: enfileira email.sync e responde na hora (202).</summary>
    /// <param name="full">Busca de novo o período inicial inteiro, em vez de só os e-mails novos desde a última sincronização.</param>
    public async Task<IntegrationDto> SyncNowAsync(Guid id, CancellationToken ct, bool full = false)
    {
        var integration = await LoadAsync(id, ct);
        if (integration.Status is not IntegrationStatus.ATIVA)
        {
            throw new ConflictException("INTEGRACAO_INATIVA", "Conecte o Gmail antes de sincronizar.");
        }

        if (!await db.IntegrationRules.AnyAsync(r => r.IntegrationId == id && r.OwnerUserId == user.UserId && r.Active, ct))
        {
            throw new ConflictException("SEM_REGRAS", "Cadastre ao menos um remetente antes de sincronizar.");
        }

        if (full)
        {
            integration.ResetCursor();
            await db.SaveChangesAsync(ct);
        }

        await EmailSync.EnqueueAsync(jobs, integration, $"manual:{Guid.CreateVersion7()}", clock.UtcNow, ct);
        return await MapAsync(integration, ct);
    }

    /// <summary>
    /// Desconecta (RF-042): revoga no Google, apaga o token, cancela sincronizações pendentes e, se pedido,
    /// descarta as importações ainda em revisão. Faturas confirmadas continuam.
    /// </summary>
    public async Task<IntegrationDto> DisconnectAsync(Guid id, DisconnectRequest request, CancellationToken ct)
    {
        var integration = await LoadAsync(id, ct);
        var token = integration.RefreshToken;
        integration.Disconnect(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await EmailSync.CancelPendingAsync(jobs, integration.Id, ct);
        if (token is not null)
        {
            await connector.RevokeAsync(token, ct);
        }

        if (request.DiscardPendingImports)
        {
            var pending = await db.Imports.AsNoTracking()
                .Where(i => i.OwnerUserId == user.UserId && i.IntegrationId == id && i.Status == ImportStatus.REVISAO)
                .Select(i => i.Id)
                .ToListAsync(ct);
            foreach (var importId in pending)
            {
                await imports.DiscardAsync(importId, ct);
            }
        }

        return await MapAsync(integration, ct);
    }

    private async Task SaveRulesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException ex) when (ex.ConstraintName == "ux_integration_rules_sender")
        {
            throw new ConflictException("REGRA_DUPLICADA", "Já existe uma regra para este remetente com os mesmos termos.");
        }
    }

    private async Task<Integration> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Integrations.FirstOrDefaultAsync(i => i.Id == id && i.OwnerUserId == user.UserId && i.Type == IntegrationType.GMAIL, ct)
        ?? throw new NotFoundException("Integração não encontrada.");

    private async Task<IntegrationDto> MapAsync(Integration? i, CancellationToken ct)
    {
        var o = options.Value;
        if (i is null)
        {
            return new IntegrationDto(null, IntegrationType.GMAIL, NotConnected, connector.IsConfigured, connector.IsFake, null, null, null, null, null, null, null, null, null, false, 90, o.SyncIntervalHours, 0, 0, []);
        }

        var rules = await db.IntegrationRules.AsNoTracking()
            .Where(r => r.IntegrationId == i.Id && r.OwnerUserId == user.UserId)
            .OrderBy(r => r.SenderPattern)
            .ToListAsync(ct);
        var supplierIds = rules.Select(r => r.SupplierId).Distinct().ToList();
        var names = await db.Suppliers.AsNoTracking().Where(s => s.OwnerUserId == user.UserId && supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var counts = await db.Imports.AsNoTracking()
            .Where(x => x.OwnerUserId == user.UserId && x.IntegrationId == i.Id)
            .GroupBy(x => x.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var status = i.Status is IntegrationStatus.PENDENTE ? NotConnected : i.Status.ToString();
        return new IntegrationDto(
            i.Id,
            i.Type,
            status,
            connector.IsConfigured,
            connector.IsFake,
            i.AccountReference,
            i.ConsentAt,
            i.LastSyncAt,
            i.LastSyncFound,
            i.LastSyncSubjectRejected,
            i.LastSyncMessages,
            i.LastSyncImported,
            EmailSync.Since(i, clock.UtcNow),
            i.LastErrorCode,
            i.SyncEnabled,
            i.InitialDays,
            o.SyncIntervalHours,
            counts.Where(c => c.Key is not ImportStatus.DUPLICADO and not ImportStatus.FALHA).Sum(c => c.Count),
            counts.Where(c => c.Key is ImportStatus.REVISAO).Sum(c => c.Count),
            rules.Select(r => new IntegrationRuleDto(r.Id, r.SenderPattern, r.SubjectTerms, r.SupplierId, names.GetValueOrDefault(r.SupplierId), r.Active)).ToList());
    }

    private static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    internal static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Constantes e utilitários do job email.sync.</summary>
public static class EmailSync
{
    /// <summary>Início da próxima busca: 1 dia antes da última sincronização (a identidade evita duplicata) ou o período inicial.</summary>
    public static DateTimeOffset Since(Integration integration, DateTimeOffset now) =>
        integration.SyncedThrough?.AddDays(-1) ?? now.AddDays(-integration.InitialDays);

    public static Task EnqueueAsync(IJobQueue jobs, Integration integration, string discriminator, DateTimeOffset now, CancellationToken ct) =>
        jobs.EnqueueAsync(Jobs.SyncEmail, new { integrationId = integration.Id, ownerUserId = integration.OwnerUserId }, $"email-sync:{integration.Id}:{discriminator}", now, ct);

    public static Task<int> CancelPendingAsync(IJobQueue jobs, Guid integrationId, CancellationToken ct) =>
        jobs.CancelPendingAsync(Jobs.SyncEmail, "integrationId", integrationId.ToString(), ct);

    /// <summary>Busca do Gmail a partir das regras ativas: só remetentes cadastrados, só com anexo, só no período.</summary>
    public static string BuildQuery(IEnumerable<IntegrationRule> rules, DateTimeOffset since)
    {
        var senders = rules.Select(r => r.SenderPattern).Distinct(StringComparer.Ordinal).ToList();
        return $"from:({string.Join(" OR ", senders)}) has:attachment after:{since.UtcDateTime.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)}";
    }
}

/// <summary>
/// Job email.sync (worker): lê a caixa pelas regras e cria uma importação por anexo (RF-038 a RF-040).
/// Do e-mail ficam só identificador, data, remetente e anexo; o corpo nunca é lido nem guardado.
/// </summary>
public sealed class EmailSyncProcessor(
    IAppDbContext db,
    IEmailConnector connector,
    IDocumentStorage storage,
    IJobQueue jobs,
    IClock clock,
    IOptions<GmailOptions> gmailOptions,
    IOptions<DocumentOptions> documentOptions,
    ILogger<EmailSyncProcessor> logger)
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".png", ".jpg", ".jpeg" };

    public async Task<int> ProcessAsync(Guid integrationId, Guid ownerUserId, CancellationToken ct)
    {
        var integration = await db.Integrations.FirstOrDefaultAsync(i => i.Id == integrationId && i.OwnerUserId == ownerUserId && i.Type == IntegrationType.GMAIL, ct);
        if (integration is null || integration.Status is not IntegrationStatus.ATIVA || integration.RefreshToken is null)
        {
            return 0;
        }

        var rules = await db.IntegrationRules.AsNoTracking()
            .Where(r => r.IntegrationId == integrationId && r.OwnerUserId == ownerUserId && r.Active)
            .ToListAsync(ct);
        var startedAt = clock.UtcNow;
        if (rules.Count == 0)
        {
            return 0; // sem regras ativas não há o que buscar; o cursor não avança
        }

        string accessToken;
        try
        {
            accessToken = await connector.GetAccessTokenAsync(integration.RefreshToken, ct);
        }
        catch (EmailAuthorizationException ex)
        {
            await RequireReconnectionAsync(integration, ex.Code, ct);
            return 0;
        }

        var since = EmailSync.Since(integration, startedAt);
        var created = 0;
        var matched = 0;
        var found = 0;
        var bySender = 0;
        var bySubject = 0;
        try
        {
            var ids = await connector.SearchAsync(accessToken, EmailSync.BuildQuery(rules, since), Math.Max(1, gmailOptions.Value.MaxMessagesPerSync), ct);
            found = ids.Count;
            logger.LogInformation(
                "Gmail: a busca devolveu {Found} mensagem(ns) com anexo de {Rules} remetente(s) cadastrado(s), desde {Since:yyyy-MM-dd}.",
                ids.Count, rules.Count, since);
            var scope = Import.ScopeFor(integrationId);
            foreach (var messageId in ids)
            {
                var (result, count) = await ProcessMessageAsync(integration, rules, scope, accessToken, messageId, ct);
                matched += result == RuleMatch.Ok ? 1 : 0;
                bySender += result == RuleMatch.Sender ? 1 : 0;
                bySubject += result == RuleMatch.Subject ? 1 : 0;
                created += count;
            }
        }
        catch (EmailAuthorizationException ex)
        {
            await RequireReconnectionAsync(integration, ex.Code, ct);
            return created;
        }
        catch (EmailProviderException)
        {
            integration.RecordSyncError("GMAIL_INDISPONIVEL");
            await db.SaveChangesAsync(ct);
            throw; // o job tenta de novo com backoff
        }

        if (bySender + bySubject > 0)
        {
            logger.LogInformation(
                "Gmail: {Rejected} mensagem(ns) recusada(s) pelas regras: {BySender} pelo remetente exato, {BySubject} pelos termos do assunto.",
                bySender + bySubject, bySender, bySubject);
        }

        integration.RecordSyncSuccess(startedAt, clock.UtcNow, matched, created, found, bySubject);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Sincronização do Gmail concluída: {Matched} e-mail(s) dos remetentes cadastrados, {Created} importação(ões) nova(s) (busca desde {Since:yyyy-MM-dd}).", matched, created, since);
        return created;
    }

    private async Task<(RuleMatch Result, int Created)> ProcessMessageAsync(Integration integration, List<IntegrationRule> rules, string scope, string accessToken, string messageId, CancellationToken ct)
    {
        var owner = integration.OwnerUserId;
        var known = await db.Imports.AsNoTracking()
            .Where(i => i.OwnerUserId == owner && i.SourceScope == scope && i.ExternalMessageId == messageId)
            .Select(i => i.ExternalAttachmentId!)
            .ToListAsync(ct);
        var message = await connector.GetMessageAsync(accessToken, messageId, ct);

        // A busca do Gmail é ampla; a regra é conferida aqui, com comparação exata do remetente (RF-038).
        var checks = rules.Select(r => (Rule: r, Result: r.Check(message.FromAddress, message.Subject))).ToList();
        var rule = checks.FirstOrDefault(c => c.Result == RuleMatch.Ok).Rule;
        if (rule is null)
        {
            if (checks.Any(c => c.Result == RuleMatch.Subject))
            {
                // Diagnóstico sem conteúdo: só o formato do assunto (vazio, ainda codificado ou texto), nunca o texto.
                logger.LogInformation(
                    "Gmail: mensagem recusada pelo assunto (assunto {Shape}, {Length} caractere(s)).",
                    string.IsNullOrWhiteSpace(message.Subject) ? "vazio" : message.Subject.Contains("=?", StringComparison.Ordinal) ? "ainda codificado" : "em texto",
                    message.Subject?.Length ?? 0);
            }

            // Remetente certo e assunto errado é o caso que a pessoa consegue corrigir na regra.
            return (checks.Any(c => c.Result == RuleMatch.Subject) ? RuleMatch.Subject : RuleMatch.Sender, 0);
        }

        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == rule.SupplierId && s.OwnerUserId == owner, ct);
        var created = 0;
        foreach (var attachment in message.Attachments)
        {
            if (known.Contains(attachment.AttachmentId) || !AllowedExtensions.Contains(Path.GetExtension(attachment.FileName)))
            {
                continue;
            }

            var import = Import.FromEmail(owner, integration.Id, messageId, attachment.AttachmentId, message.FromAddress!, message.ReceivedAt, null);
            if (message.SenderAuthenticationFailed)
            {
                // Remetente forjado (o Gmail reprovou o DMARC): registra para o titular ver, sem baixar o anexo.
                import.Fail("REMETENTE_NAO_AUTENTICADO");
                db.Imports.Add(import);
                await db.SaveChangesAsync(ct);
                continue;
            }

            var maxBytes = documentOptions.Value.MaxBytes;
            if (attachment.Size > maxBytes)
            {
                import.Fail("ARQUIVO_GRANDE_DEMAIS");
                db.Imports.Add(import);
                await db.SaveChangesAsync(ct);
                continue;
            }

            var bytes = await connector.GetAttachmentAsync(accessToken, messageId, attachment.DownloadId, ct);
            ValidatedFile file;
            try
            {
                file = await FileInspector.InspectAsync(new UploadedFile(attachment.FileName, attachment.MimeType, bytes.LongLength, new MemoryStream(bytes)), maxBytes, ct);
            }
            catch (UploadRejectedException ex)
            {
                import.Fail(ex.Code);
                db.Imports.Add(import);
                await db.SaveChangesAsync(ct);
                continue;
            }

            // Mesmo arquivo já importado (por upload ou por outra mensagem): marca duplicado, sem novo rascunho (RN-13).
            var existing = await db.Documents.AsNoTracking()
                .FirstOrDefaultAsync(d => d.OwnerUserId == owner && d.Sha256 == file.Sha256 && d.Purpose == DocumentPurpose.INVOICE && d.DeletionAt == null, ct);
            import = Import.FromEmail(owner, integration.Id, messageId, attachment.AttachmentId, message.FromAddress!, message.ReceivedAt, file.Sha256);
            if (existing is not null)
            {
                import.MarkDuplicate(existing.InvoiceId);
                db.Imports.Add(import);
                await db.SaveChangesAsync(ct);
                continue;
            }

            var key = await storage.SaveAsync(new MemoryStream(file.Bytes), file.Extension, ct);
            try
            {
                var description = supplier?.Name ?? Path.GetFileNameWithoutExtension(file.SafeName);
                var (document, draft) = ImportDrafts.Prepare(import, file, key, ImportDrafts.FieldsFor(description, supplier?.Id, supplier?.CategoryId));
                var now = clock.UtcNow;
                db.Imports.Add(import);
                db.Invoices.Add(draft);
                db.Documents.Add(document);
                db.InvoiceEvents.Add(Audit.WorkerEvent(draft, EventTypes.Created, now, new { source = "IMPORTACAO", origin = "GMAIL", importId = import.Id }));
                db.InvoiceEvents.Add(Audit.WorkerEvent(draft, EventTypes.DocumentAttached, now, new { documentId = document.Id, purpose = "INVOICE" }));
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                await storage.DeleteAsync(key, CancellationToken.None);
                throw;
            }

            await ImportDrafts.EnqueueExtractionAsync(jobs, import, clock.UtcNow, ct);
            created++;
        }

        return (RuleMatch.Ok, created);
    }

    private async Task RequireReconnectionAsync(Integration integration, string code, CancellationToken ct)
    {
        integration.RequireReconnection(code);
        await EmailSync.CancelPendingAsync(jobs, integration.Id, ct);
        var now = clock.UtcNow;
        var dedupe = $"integracao-reconexao:{integration.Id}:{now:yyyyMMdd}";
        if (!await db.Notifications.AnyAsync(n => n.OwnerUserId == integration.OwnerUserId && n.DedupeKey == dedupe, ct))
        {
            db.Notifications.Add(new Notification(
                integration.OwnerUserId,
                null,
                NotificationKind.INTEGRACAO,
                "Reconecte o Gmail",
                "O acesso ao Gmail foi revogado ou expirou. As faturas por e-mail param de chegar até você conectar de novo em Integrações.",
                now,
                dedupe));
        }

        await db.SaveChangesAsync(ct);
        logger.LogWarning("Integração do Gmail requer reconexão ({Code}).", code);
    }
}

/// <summary>Agenda a sincronização periódica opt-in (por padrão a cada 6 horas).</summary>
public sealed class EmailSyncScheduler(IAppDbContext db, IJobQueue jobs, IClock clock, IOptions<GmailOptions> options)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var interval = TimeSpan.FromHours(Math.Max(1, options.Value.SyncIntervalHours));
        var due = now - interval;
        var integrations = await db.Integrations.AsNoTracking()
            .Where(i => i.Type == IntegrationType.GMAIL && i.Status == IntegrationStatus.ATIVA && i.SyncEnabled && (i.LastSyncAt == null || i.LastSyncAt <= due))
            .ToListAsync(ct);
        var slot = now.UtcTicks / interval.Ticks;
        foreach (var i in integrations)
        {
            await EmailSync.EnqueueAsync(jobs, i, $"agenda:{slot.ToString(CultureInfo.InvariantCulture)}", now, ct);
        }

        return integrations.Count;
    }
}
