using CentralPay.Domain.Payments;

namespace CentralPay.UnitTests;

/// <summary>Comparação de boletos entre a linha digitável guardada na conta e o que o banco informa no extrato.</summary>
public class BoletoCodesTests
{
    private static int Mod10(string digits)
    {
        var sum = 0;
        var weight = 2;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var p = (digits[i] - '0') * weight;
            sum += p > 9 ? p - 9 : p;
            weight = weight == 2 ? 1 : 2;
        }

        return (10 - (sum % 10)) % 10;
    }

    /// <summary>Linha digitável bancária montada a partir do código de barras (FEBRABAN), independente da implementação.</summary>
    private static string LineFromBarcode(string b)
    {
        var f1 = b[..4] + b[19..24];
        var f2 = b[24..34];
        var f3 = b[34..44];
        return $"{f1}{Mod10(f1)}{f2}{Mod10(f2)}{f3}{Mod10(f3)}{b[4]}{b[5..19]}";
    }

    private const string Barcode = "99991123400000650000000000000000000000000001";

    [Fact]
    public void Bank_line_and_barcode_are_the_same_boleto()
    {
        var line = LineFromBarcode(Barcode);
        Assert.Equal(47, line.Length);
        Assert.Equal(Barcode, BoletoCodes.ToBarcode(line));
        Assert.Equal(Barcode, BoletoCodes.ToBarcode(Barcode));
        var formatted = $"{line[..5]}.{line[5..10]} {line[10..15]}.{line[15..21]} {line[21..26]}.{line[26..32]} {line[32]} {line[33..]}";
        Assert.True(BoletoCodes.SameBoleto(formatted, Barcode));
    }

    [Fact]
    public void Collection_line_drops_the_block_check_digits()
    {
        const string barcode = "83650000001234500001112223334445556667778889";
        var blocks = Enumerable.Range(0, 4).Select(i => barcode.Substring(i * 11, 11)).ToList();
        var line = string.Concat(blocks.Select(bl => bl + Mod10(bl)));
        Assert.Equal(48, line.Length);
        Assert.Equal(barcode, BoletoCodes.ToBarcode(line));
        Assert.True(BoletoCodes.SameBoleto(line, barcode));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234")]
    [InlineData("123456789012345678901234567890123456789012345")]
    public void Anything_else_is_not_a_boleto(string? code)
    {
        Assert.Null(BoletoCodes.ToBarcode(code));
        Assert.False(BoletoCodes.SameBoleto(code, code));
    }

    [Fact]
    public void Different_boletos_do_not_match()
    {
        var other = Barcode[..^1] + "2";
        Assert.False(BoletoCodes.SameBoleto(LineFromBarcode(Barcode), other));
    }
}
