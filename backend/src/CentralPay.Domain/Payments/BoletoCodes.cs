namespace CentralPay.Domain.Payments;

/// <summary>
/// Forma canônica de um código de boleto ou de arrecadação: os 44 dígitos do código de barras. Serve para comparar
/// a linha digitável guardada numa conta com o que o banco informa no extrato (às vezes linha, às vezes barras).
/// </summary>
public static class BoletoCodes
{
    /// <summary>
    /// 44 dígitos do código de barras, ou nulo se a entrada não tiver 44 (barras), 47 (linha bancária) ou
    /// 48 (linha de arrecadação) dígitos. Não valida dígitos verificadores: isso é papel de <see cref="PaymentCodeValidator"/>.
    /// </summary>
    public static string? ToBarcode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 120)
        {
            return null;
        }

        var d = new string(code.Where(char.IsAsciiDigit).ToArray());
        return d.Length switch
        {
            44 => d,
            // Linha bancária: campo 1 (banco, moeda, 5 do campo livre, DV), campo 2 (10 + DV), campo 3 (10 + DV), DV geral, fator + valor.
            47 => d[..4] + d[32] + d[33..47] + d[4..9] + d[10..20] + d[21..31],
            // Arrecadação: 4 blocos de 11 dígitos, cada um seguido do seu DV.
            48 => d[..11] + d[12..23] + d[24..35] + d[36..47],
            _ => null,
        };
    }

    /// <summary>Os dois códigos representam o mesmo boleto (comparando os códigos de barras).</summary>
    public static bool SameBoleto(string? a, string? b) => ToBarcode(a) is { } x && ToBarcode(b) is { } y && x == y;
}
