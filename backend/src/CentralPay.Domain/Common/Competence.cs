using System.Globalization;

namespace CentralPay.Domain.Common;

/// <summary>
/// Competência (mês/ano) persistida como DATE no primeiro dia do mês (RN-03, 10.1).
/// Na API trafega como "YYYY-MM".
/// </summary>
public static class Competence
{
    public static DateOnly FromYearMonth(int year, int month) => new(year, month, 1);

    public static DateOnly Of(DateOnly date) => new(date.Year, date.Month, 1);

    public static bool TryParse(string? value, out DateOnly competence)
    {
        competence = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!DateOnly.TryParseExact(value.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        if (parsed.Year < 2000 || parsed.Year > 2100)
        {
            return false;
        }

        competence = parsed;
        return true;
    }

    public static DateOnly Parse(string? value, string field)
    {
        if (!TryParse(value, out var competence))
        {
            throw new DomainException("COMPETENCIA_INVALIDA", "Informe a competência no formato AAAA-MM.", field);
        }

        return competence;
    }

    public static string Format(DateOnly competence) => competence.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static void EnsureFirstDay(DateOnly competence)
    {
        if (competence.Day != 1)
        {
            throw new DomainException("COMPETENCIA_INVALIDA", "A competência deve ser representada pelo primeiro dia do mês.", "competence");
        }
    }

    public static IEnumerable<DateOnly> Range(DateOnly fromInclusive, DateOnly toInclusive)
    {
        for (var c = Of(fromInclusive); c <= toInclusive; c = c.AddMonths(1))
        {
            yield return c;
        }
    }
}
