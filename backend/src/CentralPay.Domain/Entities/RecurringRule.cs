using CentralPay.Domain.Common;

namespace CentralPay.Domain.Entities;

/// <summary>Modelo de recorrência mensal (RF-022..025, RN-14).</summary>
public sealed class RecurringRule : OwnedEntity
{
    private RecurringRule()
    {
        Description = string.Empty;
    }

    public RecurringRule(
        Guid ownerUserId,
        Guid residenceId,
        Guid supplierId,
        Guid categoryId,
        string? description,
        int nominalDueDay,
        AmountType amountType,
        decimal? fixedAmount,
        DateOnly startMonth,
        DateOnly? endMonth)
        : base(ownerUserId)
    {
        Description = string.Empty;
        Apply(residenceId, supplierId, categoryId, description, nominalDueDay, amountType, fixedAmount, startMonth, endMonth);
        NextGenerationMonth = StartMonth;
        Active = true;
    }

    public Guid ResidenceId { get; private set; }

    public Guid SupplierId { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Description { get; private set; }

    /// <summary>Dia nominal 1–31, preservado mesmo quando o mês é mais curto.</summary>
    public int NominalDueDay { get; private set; }

    public AmountType AmountType { get; private set; }

    public decimal? FixedAmount { get; private set; }

    public DateOnly StartMonth { get; private set; }

    public DateOnly? EndMonth { get; private set; }

    public bool Active { get; private set; }

    /// <summary>Próxima competência ainda não gerada.</summary>
    public DateOnly NextGenerationMonth { get; private set; }

    /// <summary>Vencimento na competência: dia nominal ou último dia do mês (RN-14).</summary>
    public static DateOnly DueDateFor(DateOnly competence, int nominalDay)
    {
        var lastDay = DateTime.DaysInMonth(competence.Year, competence.Month);
        return new DateOnly(competence.Year, competence.Month, Math.Min(nominalDay, lastDay));
    }

    /// <summary>Editar o modelo afeta somente gerações futuras (RF-024).</summary>
    public void Update(
        Guid residenceId,
        Guid supplierId,
        Guid categoryId,
        string? description,
        int nominalDueDay,
        AmountType amountType,
        decimal? fixedAmount,
        DateOnly? endMonth)
    {
        Apply(residenceId, supplierId, categoryId, description, nominalDueDay, amountType, fixedAmount, StartMonth, endMonth);
    }

    public void Pause() => Active = false;

    public void Resume() => Active = true;

    /// <summary>Competências pendentes de geração até <paramref name="upTo"/> inclusive.</summary>
    public IEnumerable<DateOnly> PendingCompetences(DateOnly upTo)
    {
        if (!Active)
        {
            yield break;
        }

        var limit = EndMonth is { } end && end < upTo ? end : upTo;
        for (var c = NextGenerationMonth; c <= limit; c = c.AddMonths(1))
        {
            yield return c;
        }
    }

    public void MarkGenerated(DateOnly competence)
    {
        if (competence >= NextGenerationMonth)
        {
            NextGenerationMonth = competence.AddMonths(1);
        }
    }

    private void Apply(
        Guid residenceId,
        Guid supplierId,
        Guid categoryId,
        string? description,
        int nominalDueDay,
        AmountType amountType,
        decimal? fixedAmount,
        DateOnly startMonth,
        DateOnly? endMonth)
    {
        var errors = new ValidationCollector();
        var desc = errors.Capture("description", () => Text.Required(description, "description", 200, "Descrição"));

        if (nominalDueDay is < 1 or > 31)
        {
            errors.Add("nominalDueDay", "O dia de vencimento deve estar entre 1 e 31.");
        }

        if (amountType == AmountType.FIXO)
        {
            if (fixedAmount is null)
            {
                errors.Add("fixedAmount", "Informe o valor fixo.");
            }
            else
            {
                errors.Capture<object?>("fixedAmount", () =>
                {
                    Money.EnsurePositive(fixedAmount.Value, "fixedAmount");
                    return null;
                });
            }
        }

        if (startMonth.Day != 1)
        {
            errors.Add("startMonth", "Competência inicial inválida.");
        }

        if (endMonth is { } end && (end.Day != 1 || end < startMonth))
        {
            errors.Add("endMonth", "A competência final deve ser posterior à inicial.");
        }

        if (residenceId == Guid.Empty)
        {
            errors.Add("residenceId", "Selecione a residência.");
        }

        if (supplierId == Guid.Empty)
        {
            errors.Add("supplierId", "Selecione o fornecedor.");
        }

        if (categoryId == Guid.Empty)
        {
            errors.Add("categoryId", "Selecione a categoria.");
        }

        errors.ThrowIfAny();

        ResidenceId = residenceId;
        SupplierId = supplierId;
        CategoryId = categoryId;
        Description = desc!;
        NominalDueDay = nominalDueDay;
        AmountType = amountType;
        FixedAmount = amountType == AmountType.FIXO ? fixedAmount : null;
        StartMonth = startMonth;
        EndMonth = endMonth;
    }
}
