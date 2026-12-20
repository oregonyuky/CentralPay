using System.Globalization;

namespace CentralPay.Domain.Common;

/// <summary>
/// Regras monetárias (RN-02): decimal com duas casas, nunca float/double.
/// Valores trafegam na API como string decimal canônica ("1680.40").
/// </summary>
public static class Money
{
    public const string Currency = "BRL";

    /// <summary>Maior valor representável em numeric(14,2).</summary>
    public const decimal MaxAmount = 999_999_999_999.99m;

    /// <summary>
    /// Converte string canônica ("300.00", "300", "300.5") em decimal. Rejeita separador de milhar,
    /// vírgula, notação científica, sinais e mais de duas casas decimais.
    /// </summary>
    public static bool TryParse(string? input, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var s = input.Trim();
        var dot = s.IndexOf('.', StringComparison.Ordinal);
        var intPart = dot < 0 ? s : s[..dot];
        var fracPart = dot < 0 ? string.Empty : s[(dot + 1)..];

        if (intPart.Length == 0 || intPart.Length > 12 || fracPart.Length > 2 || (dot >= 0 && fracPart.Length == 0))
        {
            return false;
        }

        if (!intPart.All(char.IsAsciiDigit) || !fracPart.All(char.IsAsciiDigit))
        {
            return false;
        }

        value = decimal.Parse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        value = decimal.Round(value, 2, MidpointRounding.ToEven);
        return value <= MaxAmount;
    }

    public static decimal ParsePositive(string? input, string field)
    {
        if (!TryParse(input, out var value))
        {
            throw new DomainException("VALOR_INVALIDO", "Informe um valor válido com até duas casas decimais (ex.: 300.00).", field);
        }

        EnsurePositive(value, field);
        return value;
    }

    public static void EnsurePositive(decimal value, string field)
    {
        if (value <= 0m)
        {
            throw new DomainException("VALOR_NAO_POSITIVO", "O valor deve ser maior que zero.", field);
        }

        if (decimal.Round(value, 2) != value)
        {
            throw new DomainException("VALOR_INVALIDO", "O valor deve ter no máximo duas casas decimais.", field);
        }

        if (value > MaxAmount)
        {
            throw new DomainException("VALOR_INVALIDO", "O valor excede o limite suportado.", field);
        }
    }

    /// <summary>Formato canônico de transporte: ponto decimal, duas casas, sem milhar.</summary>
    public static string Format(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string? Format(decimal? value) => value is null ? null : Format(value.Value);
}
