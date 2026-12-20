using System.Globalization;
using System.Text;
using CentralPay.Domain.Payments;

namespace CentralPay.TestSupport;

/// <summary>
/// Gera códigos de pagamento estruturalmente válidos e FICTÍCIOS para testes (banco 999, recebedor fictício).
/// Não usar em seeds ou ambientes públicos.
/// </summary>
public static class SyntheticCodes
{
    /// <summary>Linha digitável de boleto bancário (47 dígitos) com valor embutido.</summary>
    public static string BankLine(decimal amount, string freeField = "1234567890123456789012345", string bank = "999", string dueFactor = "1000")
    {
        var cents = ((long)(amount * 100)).ToString("D10", CultureInfo.InvariantCulture);
        var without = bank + "9" + dueFactor + cents + freeField; // 43 dígitos (sem DV geral)
        var dv = PaymentCodeValidator.BankMod11(without);
        var barcode = without[..4] + dv.ToString(CultureInfo.InvariantCulture) + without[4..];

        var f1 = barcode[..4] + barcode.Substring(19, 5);
        var f2 = barcode.Substring(24, 10);
        var f3 = barcode.Substring(34, 10);
        return f1 + PaymentCodeValidator.Mod10(f1) + f2 + PaymentCodeValidator.Mod10(f2) + f3 + PaymentCodeValidator.Mod10(f3) + barcode[4] + barcode.Substring(5, 14);
    }

    /// <summary>Linha de arrecadação (48 dígitos), identificador 8 (módulo 11) ou 6 (módulo 10).</summary>
    public static string UtilityLine(decimal amount, char valueId = '8', string company = "99990000000000000000000000000")
    {
        var cents = ((long)(amount * 100)).ToString("D11", CultureInfo.InvariantCulture);
        var head = "82" + valueId; // 8 = arrecadação, 2 = saneamento
        var without = head + cents + company; // 3 + 11 + 29 = 43
        var mod10 = valueId is '6' or '7';
        var dv = mod10 ? PaymentCodeValidator.Mod10(without) : PaymentCodeValidator.UtilityMod11(without);
        var barcode = head + dv.ToString(CultureInfo.InvariantCulture) + cents + company;
        var sb = new StringBuilder(48);
        for (var i = 0; i < 4; i++)
        {
            var block = barcode.Substring(i * 11, 11);
            sb.Append(block).Append(mod10 ? PaymentCodeValidator.Mod10(block) : PaymentCodeValidator.UtilityMod11(block));
        }

        return sb.ToString();
    }

    /// <summary>Pix copia e cola estático com chave aleatória fictícia.</summary>
    public static string Pix(decimal? amount, string name = "RECEBEDOR FICTICIO", string city = "SAO PAULO", string key = "00000000-0000-4000-8000-000000000000")
    {
        static string Tlv(string id, string value) => id + value.Length.ToString("D2", CultureInfo.InvariantCulture) + value;
        var merchant = Tlv("00", "br.gov.bcb.pix") + Tlv("01", key);
        var payload = Tlv("00", "01") + Tlv("26", merchant) + Tlv("52", "0000") + Tlv("53", "986")
            + (amount is { } a ? Tlv("54", a.ToString("0.00", CultureInfo.InvariantCulture)) : string.Empty)
            + Tlv("58", "BR") + Tlv("59", name) + Tlv("60", city) + Tlv("62", Tlv("05", "***")) + "6304";
        return payload + PaymentCodeValidator.Crc16Ccitt(payload);
    }
}
