using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Organization;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CentralPay.Application.Recurrences;

public sealed record RecurrenceDto(
    Guid Id,
    Guid ResidenceId,
    string? ResidenceName,
    Guid SupplierId,
    string? SupplierName,
    Guid CategoryId,
    string? CategoryName,
    string Description,
    int NominalDueDay,
    AmountType AmountType,
    string? FixedAmount,
    string StartMonth,
    string? EndMonth,
    bool Active,
    string NextGenerationMonth,
    int GeneratedCount);

public sealed record RecurrenceRequest(
    Guid? ResidenceId,
    Guid? SupplierId,
    Guid? CategoryId,
    string? Description,
    int? NominalDueDay,
    string? AmountType,
    string? FixedAmount,
    string? StartMonth,
    string? EndMonth);

/// <summary>Modelos de recorrência (RF-022..025).</summary>
public sealed class RecurrenceService(IAppDbContext db, ICurrentUser user, IClock clock, LinkGuard links, RecurrenceGenerator generator)
{
    public async Task<IReadOnlyList<RecurrenceDto>> ListAsync(CancellationToken ct)
    {
        var rules = await db.RecurringRules.AsNoTracking().Where(r => r.OwnerUserId == user.UserId).OrderBy(r => r.Description).ToListAsync(ct);
        return await MapAsync(rules, ct);
    }

    public async Task<RecurrenceDto> GetAsync(Guid id, CancellationToken ct)
    {
        var rule = await LoadAsync(id, track: false, ct);
        return (await MapAsync([rule], ct))[0];
    }

    public async Task<RecurrenceDto> CreateAsync(RecurrenceRequest request, CancellationToken ct)
    {
        var errors = new ValidationCollector();
        var parsed = Parse(request, errors, requireStart: true);
        await links.EnsureAsync(request.ResidenceId, request.SupplierId, request.CategoryId, errors, null, ct);
        var rule = parsed is null
            ? null
            : errors.Capture("description", () => new RecurringRule(
                user.UserId,
                request.ResidenceId ?? Guid.Empty,
                request.SupplierId ?? Guid.Empty,
                request.CategoryId ?? Guid.Empty,
                request.Description,
                request.NominalDueDay ?? 0,
                parsed.Value.AmountType,
                parsed.Value.FixedAmount,
                parsed.Value.Start!.Value,
                parsed.Value.End));
        errors.ThrowIfAny();

        db.RecurringRules.Add(rule!);
        await db.SaveChangesAsync(ct);

        // Gera imediatamente a previsão da competência corrente, de forma idempotente.
        await generator.GenerateForRuleAsync(rule!.Id, TimeZones.Today(clock.UtcNow, user.TimeZoneId), ct);
        return await GetAsync(rule.Id, ct);
    }

    /// <summary>Editar o modelo afeta somente gerações futuras (RF-024).</summary>
    public async Task<RecurrenceDto> UpdateAsync(Guid id, RecurrenceRequest request, CancellationToken ct)
    {
        var rule = await LoadAsync(id, track: true, ct);
        var errors = new ValidationCollector();
        var parsed = Parse(request, errors, requireStart: false);
        await links.EnsureAsync(request.ResidenceId, request.SupplierId, request.CategoryId, errors, new LinkContext(rule.ResidenceId, rule.SupplierId, rule.CategoryId), ct);
        if (parsed is not null)
        {
            errors.Capture<object?>("description", () =>
            {
                rule.Update(
                    request.ResidenceId ?? Guid.Empty,
                    request.SupplierId ?? Guid.Empty,
                    request.CategoryId ?? Guid.Empty,
                    request.Description,
                    request.NominalDueDay ?? 0,
                    parsed.Value.AmountType,
                    parsed.Value.FixedAmount,
                    parsed.Value.End);
                return null;
            });
        }

        errors.ThrowIfAny();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<RecurrenceDto> PauseAsync(Guid id, CancellationToken ct)
    {
        var rule = await LoadAsync(id, track: true, ct);
        rule.Pause();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Retoma sem apagar faturas existentes. Competências puladas durante a pausa não são geradas retroativamente.</summary>
    public async Task<RecurrenceDto> ResumeAsync(Guid id, CancellationToken ct)
    {
        var rule = await LoadAsync(id, track: true, ct);
        rule.Resume();
        var today = TimeZones.Today(clock.UtcNow, user.TimeZoneId);
        var current = Competence.Of(today);
        if (rule.NextGenerationMonth < current)
        {
            rule.MarkGenerated(current.AddMonths(-1));
        }

        await db.SaveChangesAsync(ct);
        await generator.GenerateForRuleAsync(id, today, ct);
        return await GetAsync(id, ct);
    }

    private static (AmountType AmountType, decimal? FixedAmount, DateOnly? Start, DateOnly? End)? Parse(RecurrenceRequest r, ValidationCollector errors, bool requireStart)
    {
        if (!EnumParsing.TryParse<AmountType>(r.AmountType, out var amountType))
        {
            errors.Add("amountType", "Selecione FIXO ou VARIAVEL.");
        }

        decimal? fixedAmount = null;
        if (amountType == AmountType.FIXO && !string.IsNullOrWhiteSpace(r.FixedAmount))
        {
            if (Money.TryParse(r.FixedAmount, out var v))
            {
                fixedAmount = v;
            }
            else
            {
                errors.Add("fixedAmount", "Informe um valor válido (ex.: 1000.00).");
            }
        }

        DateOnly? start = null;
        if (requireStart)
        {
            if (Competence.TryParse(r.StartMonth, out var s))
            {
                start = s;
            }
            else
            {
                errors.Add("startMonth", "Informe a competência inicial (AAAA-MM).");
            }
        }

        DateOnly? end = null;
        if (!string.IsNullOrWhiteSpace(r.EndMonth))
        {
            if (Competence.TryParse(r.EndMonth, out var e))
            {
                end = e;
            }
            else
            {
                errors.Add("endMonth", "Use o formato AAAA-MM.");
            }
        }

        if (r.NominalDueDay is null)
        {
            errors.Add("nominalDueDay", "Informe o dia de vencimento.");
        }

        if (errors.HasErrors)
        {
            return null;
        }

        return (amountType, fixedAmount, start, end);
    }

    private async Task<RecurringRule> LoadAsync(Guid id, bool track, CancellationToken ct)
    {
        var query = track ? db.RecurringRules : db.RecurringRules.AsNoTracking();
        return await query.FirstOrDefaultAsync(r => r.Id == id && r.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Recorrência não encontrada.");
    }

    private async Task<List<RecurrenceDto>> MapAsync(List<RecurringRule> rules, CancellationToken ct)
    {
        var ids = rules.Select(r => r.Id).ToList();
        var counts = await db.Invoices.AsNoTracking()
            .Where(i => i.OwnerUserId == user.UserId && i.RecurringRuleId != null && ids.Contains(i.RecurringRuleId.Value))
            .GroupBy(i => i.RecurringRuleId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var residences = await db.Residences.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var suppliers = await db.Suppliers.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var categories = await db.Categories.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);

        return rules.Select(r => new RecurrenceDto(
            r.Id,
            r.ResidenceId,
            residences.GetValueOrDefault(r.ResidenceId),
            r.SupplierId,
            suppliers.GetValueOrDefault(r.SupplierId),
            r.CategoryId,
            categories.GetValueOrDefault(r.CategoryId),
            r.Description,
            r.NominalDueDay,
            r.AmountType,
            Money.Format(r.FixedAmount),
            Competence.Format(r.StartMonth),
            r.EndMonth is { } e ? Competence.Format(e) : null,
            r.Active,
            Competence.Format(r.NextGenerationMonth),
            counts.GetValueOrDefault(r.Id))).ToList();
    }
}

/// <summary>
/// Geração idempotente de previsões (RF-023, RN-14). Executada pelo worker e após criar/retomar modelos.
/// A unicidade (titular, modelo, competência) no banco é a garantia final contra duplicidade.
/// </summary>
public sealed class RecurrenceGenerator(IAppDbContext db, IClock clock, IUserDirectory users, ILogger<RecurrenceGenerator> logger)
{
    /// <summary>Executa para todos os titulares, usando a data local de cada um. Retorna quantas previsões criou.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var created = 0;
        var tzByUser = (await users.ListActiveAsync(ct)).ToDictionary(u => u.Id, u => u.TimeZoneId);
        var ruleIds = await db.RecurringRules.AsNoTracking().Where(r => r.Active).Select(r => new { r.Id, r.OwnerUserId }).ToListAsync(ct);
        foreach (var r in ruleIds)
        {
            if (!tzByUser.TryGetValue(r.OwnerUserId, out var tz))
            {
                continue;
            }

            created += await GenerateForRuleAsync(r.Id, TimeZones.Today(clock.UtcNow, tz), ct);
        }

        return created;
    }

    public async Task<int> GenerateForRuleAsync(Guid ruleId, DateOnly today, CancellationToken ct)
    {
        var rule = await db.RecurringRules.FirstOrDefaultAsync(r => r.Id == ruleId, ct);
        if (rule is null || !rule.Active)
        {
            return 0;
        }

        var created = 0;
        var current = Competence.Of(today);
        foreach (var competence in rule.PendingCompetences(current).ToList())
        {
            var exists = await db.Invoices.AnyAsync(i => i.OwnerUserId == rule.OwnerUserId && i.RecurringRuleId == rule.Id && i.Competence == competence, ct);
            if (!exists)
            {
                var forecast = Invoice.CreateForecast(rule, competence);
                db.Invoices.Add(forecast);
                db.InvoiceEvents.Add(Audit.WorkerEvent(forecast, EventTypes.ForecastGenerated, clock.UtcNow, new { recurringRuleId = rule.Id, competence = Competence.Format(competence), amountType = rule.AmountType.ToString() }));
                created++;
            }

            rule.MarkGenerated(competence);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (UniqueConstraintException)
            {
                // Outra execução concorrente gerou a mesma competência: idempotente.
                db.ResetTracking();
                logger.LogInformation("Previsão já existente para recorrência {RuleId}; ignorando.", rule.Id);
                return created - 1;
            }
        }

        return created;
    }
}
