using System.Text;
using System.Text.Json;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CentralPay.Application.Privacy;

public sealed record PrivacyRequestDto(
    Guid Id,
    PrivacyRequestType Type,
    PrivacyRequestStatus Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? ResolvedAt,
    string? ReasonCode,
    bool DownloadAvailable,
    DateTimeOffset? ResultExpiresAt);

public sealed record CreatePrivacyRequest(string? Type, string? Password, string? Confirmation);

/// <summary>Exportação e exclusão de dados com reautenticação (RF-006, RNF-08).</summary>
public sealed class PrivacyService(IAppDbContext db, ICurrentUser user, IClock clock, IPasswordVerifier passwords, IJobQueue jobs, IDocumentStorage storage)
{
    public const string DeleteConfirmationText = "EXCLUIR";

    public async Task<IReadOnlyList<PrivacyRequestDto>> ListAsync(CancellationToken ct)
    {
        var rows = await db.PrivacyRequests.AsNoTracking()
            .Where(p => p.OwnerUserId == user.UserId)
            .OrderByDescending(p => p.RequestedAt)
            .ToListAsync(ct);
        return rows.Select(r => Map(r, clock.UtcNow)).ToList();
    }

    public async Task<PrivacyRequestDto> CreateAsync(CreatePrivacyRequest request, CancellationToken ct)
    {
        var errors = new ValidationCollector();
        if (!EnumParsing.TryParse<PrivacyRequestType>(request.Type, out var type))
        {
            errors.Add("type", "Tipo inválido (EXPORT ou DELETE).");
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors.Add("password", "Confirme sua senha.");
        }

        if (type == PrivacyRequestType.DELETE && !string.Equals(request.Confirmation?.Trim(), DeleteConfirmationText, StringComparison.Ordinal))
        {
            errors.Add("confirmation", $"Digite {DeleteConfirmationText} para confirmar a exclusão.");
        }

        errors.ThrowIfAny();

        if (!await passwords.VerifyAsync(user.UserId, request.Password!, ct))
        {
            throw new DomainException("REAUTENTICACAO_FALHOU", "Senha incorreta.", "password");
        }

        var pending = await db.PrivacyRequests.AnyAsync(
            p => p.OwnerUserId == user.UserId && p.Type == type && (p.Status == PrivacyRequestStatus.SOLICITADA || p.Status == PrivacyRequestStatus.PROCESSANDO),
            ct);
        if (pending)
        {
            throw new ConflictException("SOLICITACAO_EM_ANDAMENTO", "Já existe uma solicitação desse tipo em andamento.");
        }

        var now = clock.UtcNow;
        var privacyRequest = new PrivacyRequest(user.UserId, type, now);
        db.PrivacyRequests.Add(privacyRequest);
        await db.SaveChangesAsync(ct);
        await jobs.EnqueueAsync(Jobs.ProcessPrivacyRequest, new { requestId = privacyRequest.Id }, $"privacy:{privacyRequest.Id}", now, ct);
        return Map(privacyRequest, now);
    }

    public async Task<(Stream Content, string FileName)> DownloadAsync(Guid id, CancellationToken ct)
    {
        var request = await db.PrivacyRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Solicitação não encontrada.");
        if (request.Type != PrivacyRequestType.EXPORT || request.ResultStorageKey is null || request.ResultExpiresAt < clock.UtcNow)
        {
            throw new NotFoundException("Arquivo de exportação indisponível ou expirado.");
        }

        var stream = await storage.OpenAsync(request.ResultStorageKey, ct) ?? throw new NotFoundException("Arquivo de exportação indisponível.");
        return (stream, $"centralpay-dados-{request.RequestedAt:yyyyMMdd}.json");
    }

    private static PrivacyRequestDto Map(PrivacyRequest r, DateTimeOffset now) => new(
        r.Id,
        r.Type,
        r.Status,
        r.RequestedAt,
        r.ResolvedAt,
        r.ReasonCode,
        r.Type == PrivacyRequestType.EXPORT && r.ResultStorageKey is not null && r.ResultExpiresAt > now,
        r.ResultExpiresAt);
}

/// <summary>Processamento assíncrono das solicitações de privacidade (worker).</summary>
public sealed class PrivacyProcessor(
    IAppDbContext db,
    IClock clock,
    IDocumentStorage storage,
    IUserDirectory users,
    IAccountEraser eraser,
    ILogger<PrivacyProcessor> logger)
{
    public static readonly TimeSpan ExportRetention = TimeSpan.FromDays(7);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task ProcessAsync(Guid requestId, CancellationToken ct)
    {
        var request = await db.PrivacyRequests.FirstOrDefaultAsync(p => p.Id == requestId, ct);
        if (request is null || request.Status is PrivacyRequestStatus.CONCLUIDA or PrivacyRequestStatus.FALHA)
        {
            return;
        }

        request.Start();
        await db.SaveChangesAsync(ct);

        if (request.Type == PrivacyRequestType.EXPORT)
        {
            var payload = await BuildExportAsync(request.OwnerUserId, ct);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, Json));
            var key = await storage.SaveAsync(new MemoryStream(bytes), ".json", ct);
            request.CompleteExport(key, clock.UtcNow, ExportRetention);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Exportação de dados concluída para solicitação {RequestId}.", requestId);
            return;
        }

        // Exclusão: remove dados, arquivos e a conta. Não mantém registro com dados pessoais (RN-17).
        await eraser.EraseAsync(request.OwnerUserId, ct);
        logger.LogInformation("Exclusão de conta concluída para solicitação {RequestId}.", requestId);
    }

    /// <summary>Remove exportações expiradas e documentos marcados para exclusão (retenção, 13.1).</summary>
    public async Task CleanupAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var expired = await db.PrivacyRequests.Where(p => p.ResultStorageKey != null && p.ResultExpiresAt < now).ToListAsync(ct);
        foreach (var e in expired)
        {
            await storage.DeleteAsync(e.ResultStorageKey!, ct);
            e.ExpireResult();
        }

        var cutoff = now.AddDays(-1);
        var stale = await db.IdempotencyRecords.Where(r => r.CreatedAt < cutoff).ToListAsync(ct);
        db.IdempotencyRecords.RemoveRange(stale);
        await db.SaveChangesAsync(ct);
    }

    private async Task<object> BuildExportAsync(Guid ownerId, CancellationToken ct)
    {
        var profile = await users.FindAsync(ownerId, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.OwnerUserId == ownerId).ToListAsync(ct);
        return new
        {
            generatedAt = clock.UtcNow,
            notice = "Exportação de dados pessoais da CentralPay. Códigos de pagamento aparecem mascarados por segurança.",
            profile = profile is null ? null : new { profile.Name, profile.Email, profile.TimeZoneId },
            residences = await db.Residences.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, x.Name, x.Address, x.IsDefault, x.ArchivedAt }).ToListAsync(ct),
            categories = await db.Categories.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, x.Name, x.Color, x.ArchivedAt }).ToListAsync(ct),
            suppliers = await db.Suppliers.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, x.Name, x.CategoryId, x.CustomerReference, x.OfficialWebsite, x.ArchivedAt }).ToListAsync(ct),
            recurrences = await db.RecurringRules.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, x.Description, x.ResidenceId, x.SupplierId, x.CategoryId, x.NominalDueDay, AmountType = x.AmountType.ToString(), x.FixedAmount, x.StartMonth, x.EndMonth, x.Active }).ToListAsync(ct),
            invoices = invoices.Select(i => new
            {
                i.Id,
                i.Description,
                i.ResidenceId,
                i.SupplierId,
                i.CategoryId,
                Competence = i.Competence is { } c ? Competence.Format(c) : null,
                i.IssueDate,
                i.DueDate,
                Amount = Money.Format(i.Amount),
                i.Currency,
                State = i.State.ToString(),
                Source = i.Source.ToString(),
                i.ExternalDocumentNumber,
                PaymentLine = i.PaymentLine is null ? null : PaymentCodeValidator.Mask(i.PaymentLine),
                PixPayload = i.PixPayload is null ? null : PaymentCodeValidator.Mask(i.PixPayload),
                i.Notes,
                i.CreatedAt,
                i.CancellationReason,
            }),
            payments = await db.PaymentRecords.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, x.InvoiceId, x.Amount, x.PaidOn, Method = x.Method.ToString(), State = x.State.ToString(), x.ReversalReason, x.CreatedAt }).ToListAsync(ct),
            events = await db.InvoiceEvents.AsNoTracking().Where(x => x.OwnerUserId == ownerId).OrderBy(x => x.OccurredAt).Select(x => new { x.InvoiceId, x.EventType, x.Reason, x.Metadata, x.OccurredAt }).ToListAsync(ct),
            documents = await db.Documents.AsNoTracking().Where(x => x.OwnerUserId == ownerId && x.DeletionAt == null).Select(x => new { x.Id, x.InvoiceId, x.OriginalName, x.MimeType, x.SizeBytes, Purpose = x.Purpose.ToString(), x.CreatedAt }).ToListAsync(ct),
            notifications = await db.Notifications.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Kind, x.Title, x.Message, x.ScheduledFor, x.ReadAt }).ToListAsync(ct),
            imports = await db.Imports.AsNoTracking().Where(x => x.OwnerUserId == ownerId).OrderBy(x => x.CreatedAt).Select(x => new { x.Id, Source = x.Source.ToString(), Status = x.Status.ToString(), x.InvoiceId, x.ErrorCode, x.ExternalSender, x.ExternalReceivedAt, x.CreatedAt }).ToListAsync(ct),

            // Projeção explícita: tokens e dados de autorização pendente nunca saem na exportação.
            integrations = await db.Integrations.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, Type = x.Type.ToString(), x.ProviderKey, Status = x.Status.ToString(), x.AccountReference, x.Scopes, x.ConsentAt, x.DisconnectedAt, x.LastSyncAt, x.SyncEnabled, x.InitialDays }).ToListAsync(ct),
            integrationRules = await db.IntegrationRules.AsNoTracking().Where(x => x.OwnerUserId == ownerId).Select(x => new { x.Id, x.IntegrationId, x.SenderPattern, x.SubjectTerms, x.SupplierId, x.Active }).ToListAsync(ct),
        };
    }
}
