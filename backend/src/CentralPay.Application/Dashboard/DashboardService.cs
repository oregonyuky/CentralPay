using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Invoices;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.Application.Dashboard;

public sealed record DashboardFilter(string? Month, Guid? ResidenceId, Guid? CategoryId, Guid? SupplierId);

public sealed record CategoryTotalDto(Guid? CategoryId, string Name, string? Color, string Total, int Count);

public sealed record MonthTotalDto(string Month, string Total, string Paid, string Pending);

public sealed record DueItemDto(Guid Id, string Description, string? SupplierName, DateOnly? DueDate, string? Amount, DueStatus DueStatus);

public sealed record ForecastSummaryDto(int Count, int WithoutAmount, string KnownTotal, int Drafts);

public sealed record DashboardDto(
    string Month,
    DateOnly Today,
    string Total,
    string Paid,
    string PaidInformed,
    string PaidConfirmed,
    string Pending,
    int EffectiveCount,
    int PaidCount,
    int OpenCount,
    int OverdueCount,
    int DueTodayCount,
    IReadOnlyList<DueItemDto> Upcoming,
    IReadOnlyList<DueItemDto> Overdue,
    IReadOnlyList<CategoryTotalDto> ByCategory,
    IReadOnlyList<MonthTotalDto> Evolution,
    ForecastSummaryDto Forecasts);

public sealed record CalendarItemDto(Guid Id, string Description, string? SupplierName, string? Amount, InvoiceState State, DueStatus DueStatus);

public sealed record CalendarDayDto(DateOnly Date, string Total, IReadOnlyList<CalendarItemDto> Items);

public sealed record CalendarDto(string Month, DateOnly Today, IReadOnlyList<CalendarDayDto> Days);

/// <summary>Indicadores do mês (RF-060..063, RN-08/09).</summary>
public sealed class DashboardService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    private static readonly InvoiceState[] Effective = [InvoiceState.ABERTA, InvoiceState.QUITADA_INFORMADA, InvoiceState.QUITADA_CONFIRMADA];

    public async Task<DashboardDto> GetAsync(DashboardFilter filter, CancellationToken ct)
    {
        var today = TimeZones.Today(clock.UtcNow, user.TimeZoneId);
        var month = ResolveMonth(filter.Month, today);
        var scoped = Scope(filter);

        // RN-09: total = ABERTA + QUITADA_INFORMADA + QUITADA_CONFIRMADA da competência e filtros ativos.
        var byState = await scoped
            .Where(i => i.Competence == month && Effective.Contains(i.State))
            .GroupBy(i => i.State)
            .Select(g => new { State = g.Key, Total = g.Sum(i => i.Amount ?? 0m), Count = g.Count() })
            .ToListAsync(ct);

        decimal Sum(InvoiceState s) => byState.Where(x => x.State == s).Sum(x => x.Total);
        int Count(InvoiceState s) => byState.Where(x => x.State == s).Sum(x => x.Count);

        var total = byState.Sum(x => x.Total);
        var paidInformed = Sum(InvoiceState.QUITADA_INFORMADA);
        var paidConfirmed = Sum(InvoiceState.QUITADA_CONFIRMADA);
        var paid = paidInformed + paidConfirmed;

        var overdueCount = await scoped.CountAsync(i => i.State == InvoiceState.ABERTA && i.DueDate < today, ct);
        var dueTodayCount = await scoped.CountAsync(i => i.State == InvoiceState.ABERTA && i.DueDate == today, ct);

        var horizon = today.AddDays(7);
        var upcomingRows = await scoped
            .Where(i => i.State == InvoiceState.ABERTA && i.DueDate >= today && i.DueDate <= horizon)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Id)
            .Take(20)
            .Select(i => new { i.Id, i.Description, i.SupplierId, i.DueDate, i.Amount })
            .ToListAsync(ct);
        var overdueRows = await scoped
            .Where(i => i.State == InvoiceState.ABERTA && i.DueDate < today)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Id)
            .Take(20)
            .Select(i => new { i.Id, i.Description, i.SupplierId, i.DueDate, i.Amount })
            .ToListAsync(ct);

        var supplierIds = upcomingRows.Select(r => r.SupplierId).Concat(overdueRows.Select(r => r.SupplierId)).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var suppliers = await db.Suppliers.AsNoTracking()
            .Where(s => s.OwnerUserId == user.UserId && supplierIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        DueItemDto MapDue(Guid id, string description, Guid? supplierId, DateOnly? due, decimal? amount) => new(
            id,
            description,
            supplierId is { } sid ? suppliers.GetValueOrDefault(sid) : null,
            due,
            Money.Format(amount),
            InvoiceService.DueStatusFor(InvoiceState.ABERTA, due, today));

        var byCategoryRows = await scoped
            .Where(i => i.Competence == month && Effective.Contains(i.State))
            .GroupBy(i => i.CategoryId)
            .Select(g => new { CategoryId = g.Key, Total = g.Sum(i => i.Amount ?? 0m), Count = g.Count() })
            .ToListAsync(ct);
        var categories = await db.Categories.AsNoTracking()
            .Where(c => c.OwnerUserId == user.UserId)
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.Color }, ct);
        var byCategory = byCategoryRows
            .OrderByDescending(x => x.Total)
            .Select(x =>
            {
                var cat = x.CategoryId is { } cid ? categories.GetValueOrDefault(cid) : null;
                return new CategoryTotalDto(x.CategoryId, cat?.Name ?? "Sem categoria", cat?.Color, Money.Format(x.Total), x.Count);
            })
            .ToList();

        var firstMonth = month.AddMonths(-5);
        var evolutionRows = await scoped
            .Where(i => i.Competence >= firstMonth && i.Competence <= month && Effective.Contains(i.State))
            .GroupBy(i => i.Competence)
            .Select(g => new
            {
                Month = g.Key,
                Total = g.Sum(i => i.Amount ?? 0m),
                Paid = g.Sum(i => i.State != InvoiceState.ABERTA ? (i.Amount ?? 0m) : 0m),
            })
            .ToListAsync(ct);
        var evolution = Competence.Range(firstMonth, month)
            .Select(m =>
            {
                var row = evolutionRows.FirstOrDefault(r => r.Month == m);
                var t = row?.Total ?? 0m;
                var p = row?.Paid ?? 0m;
                return new MonthTotalDto(Competence.Format(m), Money.Format(t), Money.Format(p), Money.Format(t - p));
            })
            .ToList();

        var forecastRows = await scoped
            .Where(i => i.Competence == month && i.State == InvoiceState.PREVISTA)
            .Select(i => i.Amount)
            .ToListAsync(ct);
        var drafts = await scoped.CountAsync(i => i.State == InvoiceState.RASCUNHO, ct);

        return new DashboardDto(
            Competence.Format(month),
            today,
            Money.Format(total),
            Money.Format(paid),
            Money.Format(paidInformed),
            Money.Format(paidConfirmed),
            Money.Format(total - paid),
            byState.Sum(x => x.Count),
            Count(InvoiceState.QUITADA_INFORMADA) + Count(InvoiceState.QUITADA_CONFIRMADA),
            Count(InvoiceState.ABERTA),
            overdueCount,
            dueTodayCount,
            upcomingRows.Select(r => MapDue(r.Id, r.Description, r.SupplierId, r.DueDate, r.Amount)).ToList(),
            overdueRows.Select(r => MapDue(r.Id, r.Description, r.SupplierId, r.DueDate, r.Amount)).ToList(),
            byCategory,
            evolution,
            new ForecastSummaryDto(forecastRows.Count, forecastRows.Count(a => a is null), Money.Format(forecastRows.Sum(a => a ?? 0m)), drafts));
    }

    /// <summary>Calendário mensal por data de vencimento (RF-063).</summary>
    public async Task<CalendarDto> CalendarAsync(DashboardFilter filter, CancellationToken ct)
    {
        var today = TimeZones.Today(clock.UtcNow, user.TimeZoneId);
        var month = ResolveMonth(filter.Month, today);
        var end = month.AddMonths(1);
        var states = new[] { InvoiceState.ABERTA, InvoiceState.QUITADA_INFORMADA, InvoiceState.QUITADA_CONFIRMADA, InvoiceState.PREVISTA };

        var rows = await Scope(filter)
            .Where(i => i.DueDate >= month && i.DueDate < end && states.Contains(i.State))
            .OrderBy(i => i.DueDate).ThenBy(i => i.Description)
            .Select(i => new { i.Id, i.Description, i.SupplierId, i.DueDate, i.Amount, i.State })
            .ToListAsync(ct);
        var supplierIds = rows.Where(r => r.SupplierId != null).Select(r => r.SupplierId!.Value).Distinct().ToList();
        var suppliers = await db.Suppliers.AsNoTracking()
            .Where(s => s.OwnerUserId == user.UserId && supplierIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        var days = rows
            .GroupBy(r => r.DueDate!.Value)
            .Select(g => new CalendarDayDto(
                g.Key,
                Money.Format(g.Where(x => x.State != InvoiceState.PREVISTA).Sum(x => x.Amount ?? 0m)),
                g.Select(x => new CalendarItemDto(
                    x.Id,
                    x.Description,
                    x.SupplierId is { } sid ? suppliers.GetValueOrDefault(sid) : null,
                    Money.Format(x.Amount),
                    x.State,
                    InvoiceService.DueStatusFor(x.State, x.DueDate, today))).ToList()))
            .ToList();

        return new CalendarDto(Competence.Format(month), today, days);
    }

    private IQueryable<Domain.Entities.Invoice> Scope(DashboardFilter f)
    {
        var q = db.Invoices.AsNoTracking().Where(i => i.OwnerUserId == user.UserId);
        if (f.ResidenceId is { } r)
        {
            q = q.Where(i => i.ResidenceId == r);
        }

        if (f.CategoryId is { } c)
        {
            q = q.Where(i => i.CategoryId == c);
        }

        if (f.SupplierId is { } s)
        {
            q = q.Where(i => i.SupplierId == s);
        }

        return q;
    }

    private static DateOnly ResolveMonth(string? month, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(month))
        {
            return Competence.Of(today);
        }

        return Competence.Parse(month, "month");
    }
}
