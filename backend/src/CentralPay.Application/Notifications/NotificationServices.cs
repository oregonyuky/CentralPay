using System.Globalization;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CentralPay.Application.Notifications;

public sealed record NotificationDto(
    Guid Id,
    Guid? InvoiceId,
    NotificationKind Kind,
    string Title,
    string Message,
    DateTimeOffset ScheduledFor,
    DateTimeOffset? ReadAt);

public sealed record NotificationListDto(PagedResult<NotificationDto> Page, int UnreadCount);

public sealed record NotificationPreferenceDto(int[] DaysBefore, bool InAppEnabled, bool EmailEnabled, bool EmailAvailable);

public sealed record NotificationPreferenceRequest(int[]? DaysBefore, bool? InAppEnabled);

/// <summary>Central de notificações internas (RF-064).</summary>
public sealed class NotificationService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    public async Task<NotificationListDto> ListAsync(bool unreadOnly, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var query = db.Notifications.AsNoTracking().Where(n => n.OwnerUserId == user.UserId && n.ScheduledFor <= clock.UtcNow);
        if (unreadOnly)
        {
            query = query.Where(n => n.ReadAt == null);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(n => n.ScheduledFor).ThenByDescending(n => n.Id)
            .Skip((p - 1) * s).Take(s)
            .Select(n => new NotificationDto(n.Id, n.InvoiceId, n.Kind, n.Title, n.Message, n.ScheduledFor, n.ReadAt))
            .ToListAsync(ct);
        var unread = await db.Notifications.CountAsync(n => n.OwnerUserId == user.UserId && n.ReadAt == null && n.ScheduledFor <= clock.UtcNow, ct);
        return new NotificationListDto(Paging.Create(items, p, s, total), unread);
    }

    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Notificação não encontrada.");
        n.MarkRead(clock.UtcNow);
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken ct)
    {
        var unread = await db.Notifications.Where(x => x.OwnerUserId == user.UserId && x.ReadAt == null).ToListAsync(ct);
        foreach (var n in unread)
        {
            n.MarkRead(clock.UtcNow);
        }

        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    public async Task<NotificationPreferenceDto> GetPreferencesAsync(CancellationToken ct)
    {
        var pref = await LoadOrCreateAsync(ct);
        return Map(pref);
    }

    public async Task<NotificationPreferenceDto> UpdatePreferencesAsync(NotificationPreferenceRequest request, CancellationToken ct)
    {
        var pref = await LoadOrCreateAsync(ct);
        pref.Update(request.DaysBefore ?? pref.DaysBefore, request.InAppEnabled ?? pref.InAppEnabled);
        await db.SaveChangesAsync(ct);
        return Map(pref);
    }

    private async Task<NotificationPreference> LoadOrCreateAsync(CancellationToken ct)
    {
        var pref = await db.NotificationPreferences.FirstOrDefaultAsync(p => p.OwnerUserId == user.UserId, ct);
        if (pref is null)
        {
            pref = new NotificationPreference(user.UserId);
            db.NotificationPreferences.Add(pref);
            await db.SaveChangesAsync(ct);
        }

        return pref;
    }

    private static NotificationPreferenceDto Map(NotificationPreference p) => new(p.DaysBefore, p.InAppEnabled, p.EmailEnabled, EmailAvailable: false);
}

/// <summary>
/// Gera lembretes diários segundo o fuso do titular (12.1, RF-064/065).
/// Idempotente pela chave de deduplicação (titular, dedupe_key).
/// Somente faturas ABERTAS com vencimento confirmado geram avisos de vencimento.
/// </summary>
public sealed class AlertGenerator(IAppDbContext db, IClock clock, IUserDirectory users, ILogger<AlertGenerator> logger)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var created = 0;
        foreach (var u in await users.ListActiveAsync(ct))
        {
            created += await RunForUserAsync(u.Id, u.TimeZoneId, ct);
        }

        return created;
    }

    public async Task<int> RunForUserAsync(Guid userId, string timeZoneId, CancellationToken ct)
    {
        var pref = await db.NotificationPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.OwnerUserId == userId, ct)
            ?? new NotificationPreference(userId);
        if (!pref.InAppEnabled)
        {
            return 0;
        }

        var now = clock.UtcNow;
        var today = TimeZones.Today(now, timeZoneId);
        var maxDays = pref.DaysBefore.DefaultIfEmpty(0).Max();
        var horizon = today.AddDays(maxDays);
        var currentCompetence = Competence.Of(today);

        var open = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == userId && i.State == InvoiceState.ABERTA && i.DueDate != null && i.DueDate <= horizon)
            .Select(i => new { i.Id, i.Description, i.DueDate, i.Amount })
            .ToListAsync(ct);
        var forecasts = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == userId && i.State == InvoiceState.PREVISTA && i.Competence <= currentCompetence)
            .Select(i => new { i.Id, i.Description, i.Competence })
            .ToListAsync(ct);

        var candidates = new List<Notification>();
        foreach (var i in open)
        {
            var due = i.DueDate!.Value;
            var dueText = due.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var amount = i.Amount is { } a ? $" de R$ {a.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}" : string.Empty;
            var days = due.DayNumber - today.DayNumber;
            if (days < 0)
            {
                candidates.Add(new Notification(userId, i.Id, NotificationKind.ATRASO, "Conta em atraso", $"{i.Description}{amount} venceu em {dueText}.", now, $"overdue:{i.Id}:{due:yyyyMMdd}"));
            }
            else if (days == 0)
            {
                candidates.Add(new Notification(userId, i.Id, NotificationKind.VENCE_HOJE, "Vence hoje", $"{i.Description}{amount} vence hoje ({dueText}).", now, $"today:{i.Id}:{due:yyyyMMdd}"));
            }
            else if (pref.DaysBefore.Contains(days))
            {
                var label = days == 1 ? "amanhã" : $"em {days} dias";
                candidates.Add(new Notification(userId, i.Id, NotificationKind.VENCIMENTO_PROXIMO, $"Vence {label}", $"{i.Description}{amount} vence em {dueText}.", now, $"due:{i.Id}:{due:yyyyMMdd}:{days}"));
            }
        }

        foreach (var f in forecasts)
        {
            candidates.Add(new Notification(userId, f.Id, NotificationKind.REVISAO_PENDENTE, "Previsão aguardando revisão", $"{f.Description} ({Competence.Format(f.Competence!.Value)}) precisa de revisão para entrar nos totais.", now, $"review:{f.Id}"));
        }

        if (candidates.Count == 0)
        {
            return 0;
        }

        var keys = candidates.Select(c => c.DedupeKey).ToList();
        var existing = await db.Notifications.AsNoTracking()
            .Where(n => n.OwnerUserId == userId && keys.Contains(n.DedupeKey))
            .Select(n => n.DedupeKey)
            .ToListAsync(ct);
        var toCreate = candidates.Where(c => !existing.Contains(c.DedupeKey)).ToList();
        if (toCreate.Count == 0)
        {
            return 0;
        }

        db.Notifications.AddRange(toCreate);
        try
        {
            await db.SaveChangesAsync(ct);
            return toCreate.Count;
        }
        catch (UniqueConstraintException)
        {
            // Execução concorrente: a restrição única garante que não haja duplicatas.
            db.ResetTracking();
            logger.LogInformation("Notificações já geradas por outra execução para um titular; ignorando.");
            return 0;
        }
    }
}
