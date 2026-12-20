using System.Globalization;
using System.Text;

namespace CentralPay.Domain.Payments;

public enum PaymentCodeKind
{
    BOLETO_BANCARIO,
    ARRECADACAO,
    PIX_COPIA_E_COLA,
}

/// <summary>
/// Resultado de validação estrutural (RF-044). Validação sintática NÃO garante legitimidade do credor (RN-12).
/// </summary>
public sealed record PaymentCodeValidation(
    bool IsValid,
    PaymentCodeKind? Kind,
    string? Normalized,
    decimal? EmbeddedAmount,
    string? DeclaredPayeeName,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static PaymentCodeValidation Fail(PaymentCodeKind? kind, string code, string message) =>
        new(false, kind, null, null, null, code, message);
}

/// <summary>
/// Validadores estruturais de linha digitável (boleto bancário e arrecadação FEBRABAN) e Pix copia e cola (EMV/BR Code).
/// </summary>
public static class PaymentCodeValidator
{
    /// <summary>Valida linha digitável ou código de barras (44, 47 ou 48 dígitos).</summary>
    public static PaymentCodeValidation ValidatePaymentLine(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return PaymentCodeValidation.Fail(null, "CODIGO_VAZIO", "Informe a linha digitável.");
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (char.IsAsciiDigit(ch))
            {
                sb.Append(ch);
            }
            else if (ch is not (' ' or '.' or '-' or '\t'))
            {
                return PaymentCodeValidation.Fail(null, "CODIGO_CARACTERE_INVALIDO", "A linha digitável deve conter apenas números (pontos, espaços e hífens são ignorados).");
            }
        }

        var digits = sb.ToString();
        return digits.Length switch
        {
            47 => ValidateBankLine(digits),
            48 => ValidateUtilityLine(digits),
            44 when digits[0] == '8' => ValidateUtilityBarcode(digits, digits),
            44 => ValidateBankBarcode(digits, digits),
            _ => PaymentCodeValidation.Fail(null, "CODIGO_TAMANHO_INVALIDO", "Linha digitável deve ter 47 dígitos (boleto bancário) ou 48 dígitos (contas de consumo/arrecadação)."),
        };
    }

    // ---------- Boleto bancário ----------

    private static PaymentCodeValidation ValidateBankLine(string line)
    {
        if (line[0] == '8')
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.BOLETO_BANCARIO, "CODIGO_TIPO_INCONSISTENTE", "Linha de 47 dígitos não pode iniciar com 8 (padrão de arrecadação usa 48 dígitos).");
        }

        var fields = new (int Start, int Length, int DvIndex)[] { (0, 9, 9), (10, 10, 20), (21, 10, 31) };
        foreach (var (start, length, dvIndex) in fields)
        {
            if (Mod10(line.AsSpan(start, length)) != line[dvIndex] - '0')
            {
                return PaymentCodeValidation.Fail(PaymentCodeKind.BOLETO_BANCARIO, "CODIGO_DV_CAMPO_INVALIDO", "Dígito verificador de um dos campos da linha digitável não confere.");
            }
        }

        var barcode = line[..4] + line[32] + line.Substring(33, 14) + line.Substring(4, 5) + line.Substring(10, 10) + line.Substring(21, 10);
        return ValidateBankBarcode(barcode, line);
    }

    private static PaymentCodeValidation ValidateBankBarcode(string barcode, string normalized)
    {
        if (barcode[3] != '9')
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.BOLETO_BANCARIO, "CODIGO_MOEDA_INVALIDA", "Código de moeda do boleto deve ser 9 (Real).");
        }

        var withoutDv = string.Concat(barcode.AsSpan(0, 4), barcode.AsSpan(5));
        if (BankMod11(withoutDv) != barcode[4] - '0')
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.BOLETO_BANCARIO, "CODIGO_DV_GERAL_INVALIDO", "Dígito verificador geral do boleto não confere.");
        }

        var cents = long.Parse(barcode.AsSpan(9, 10), CultureInfo.InvariantCulture);
        decimal? amount = cents == 0 ? null : cents / 100m;
        return new PaymentCodeValidation(true, PaymentCodeKind.BOLETO_BANCARIO, normalized, amount, null, null, null);
    }

    /// <summary>Módulo 11 do código de barras bancário: pesos 2..9 da direita; resultados 0, 10 e 11 viram 1.</summary>
    public static int BankMod11(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        var weight = 2;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            sum += (digits[i] - '0') * weight;
            weight = weight == 9 ? 2 : weight + 1;
        }

        var dv = 11 - (sum % 11);
        return dv is 0 or 10 or 11 ? 1 : dv;
    }

    /// <summary>Módulo 10: pesos 2,1 alternados da direita, somando os dígitos dos produtos.</summary>
    public static int Mod10(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        var weight = 2;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var product = (digits[i] - '0') * weight;
            sum += (product / 10) + (product % 10);
            weight = weight == 2 ? 1 : 2;
        }

        return (10 - (sum % 10)) % 10;
    }

    // ---------- Arrecadação (concessionárias, tributos) ----------

    private static PaymentCodeValidation ValidateUtilityLine(string line)
    {
        if (line[0] != '8')
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.ARRECADACAO, "CODIGO_TIPO_INCONSISTENTE", "Linha de arrecadação (48 dígitos) deve iniciar com 8.");
        }

        var useMod10 = UsesMod10(line[2]);
        if (useMod10 is null)
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.ARRECADACAO, "CODIGO_IDENTIFICADOR_INVALIDO", "Identificador de valor da arrecadação inválido (esperado 6, 7, 8 ou 9 na terceira posição).");
        }

        var barcode = new StringBuilder(44);
        for (var block = 0; block < 4; block++)
        {
            var data = line.AsSpan(block * 12, 11);
            var dv = line[(block * 12) + 11] - '0';
            var expected = useMod10.Value ? Mod10(data) : UtilityMod11(data);
            if (expected != dv)
            {
                return PaymentCodeValidation.Fail(PaymentCodeKind.ARRECADACAO, "CODIGO_DV_CAMPO_INVALIDO", "Dígito verificador de um dos blocos da linha de arrecadação não confere.");
            }

            barcode.Append(data);
        }

        return ValidateUtilityBarcode(barcode.ToString(), line);
    }

    private static PaymentCodeValidation ValidateUtilityBarcode(string barcode, string normalized)
    {
        var useMod10 = UsesMod10(barcode[2]);
        if (useMod10 is null)
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.ARRECADACAO, "CODIGO_IDENTIFICADOR_INVALIDO", "Identificador de valor da arrecadação inválido.");
        }

        var withoutDv = string.Concat(barcode.AsSpan(0, 3), barcode.AsSpan(4));
        var expected = useMod10.Value ? Mod10(withoutDv) : UtilityMod11(withoutDv);
        if (expected != barcode[3] - '0')
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.ARRECADACAO, "CODIGO_DV_GERAL_INVALIDO", "Dígito verificador geral da arrecadação não confere.");
        }

        decimal? amount = null;
        if (barcode[2] is '6' or '8')
        {
            var cents = long.Parse(barcode.AsSpan(4, 11), CultureInfo.InvariantCulture);
            amount = cents == 0 ? null : cents / 100m;
        }

        return new PaymentCodeValidation(true, PaymentCodeKind.ARRECADACAO, normalized, amount, null, null, null);
    }

    private static bool? UsesMod10(char identifier) => identifier switch
    {
        '6' or '7' => true,
        '8' or '9' => false,
        _ => null,
    };

    /// <summary>Módulo 11 de arrecadação: pesos 2..9 da direita; restos 0 e 1 resultam em DV 0.</summary>
    public static int UtilityMod11(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        var weight = 2;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            sum += (digits[i] - '0') * weight;
            weight = weight == 9 ? 2 : weight + 1;
        }

        var rest = sum % 11;
        return rest is 0 or 1 ? 0 : 11 - rest;
    }

    // ---------- Pix copia e cola ----------

    /// <summary>
    /// Valida estrutura TLV EMV e CRC16 de um Pix copia e cola. Não verifica autenticidade nem titularidade do recebedor.
    /// </summary>
    public static PaymentCodeValidation ValidatePix(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "CODIGO_VAZIO", "Informe o código Pix copia e cola.");
        }

        var payload = input.Trim();
        if (payload.Length > 512 || payload.Any(c => c < 0x20 || c > 0x7E))
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_FORMATO_INVALIDO", "Código Pix contém caracteres inválidos ou é longo demais.");
        }

        if (!TryParseTlv(payload, out var fields))
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_FORMATO_INVALIDO", "Estrutura do código Pix inválida.");
        }

        if (fields.Count == 0 || fields[0].Id != "00" || fields[0].Value != "01")
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_FORMATO_INVALIDO", "Código Pix deve iniciar com o indicador de formato 000201.");
        }

        var last = fields[^1];
        if (last.Id != "63" || last.Value.Length != 4)
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_CRC_AUSENTE", "Código Pix sem CRC ao final.");
        }

        var crcInput = payload[..^4];
        var expected = Crc16Ccitt(crcInput);
        if (!string.Equals(expected, last.Value, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_CRC_INVALIDO", "CRC do código Pix não confere. Copie o código novamente da fonte original.");
        }

        var hasPixKey = fields.Any(f =>
            int.TryParse(f.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id is >= 26 and <= 51
            && TryParseTlv(f.Value, out var sub)
            && sub.Any(s => s.Id == "00" && string.Equals(s.Value, "br.gov.bcb.pix", StringComparison.OrdinalIgnoreCase)));
        if (!hasPixKey)
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_SEM_ARRANJO", "Código não contém informações do arranjo Pix (br.gov.bcb.pix).");
        }

        var currency = fields.FirstOrDefault(f => f.Id == "53").Value;
        if (currency is not null && currency != "986")
        {
            return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_MOEDA_INVALIDA", "Código Pix com moeda diferente de BRL.");
        }

        decimal? amount = null;
        var amountField = fields.FirstOrDefault(f => f.Id == "54").Value;
        if (amountField is not null)
        {
            if (!decimal.TryParse(amountField, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
            {
                return PaymentCodeValidation.Fail(PaymentCodeKind.PIX_COPIA_E_COLA, "PIX_VALOR_INVALIDO", "Valor informado no código Pix é inválido.");
            }

            amount = parsed;
        }

        var name = fields.FirstOrDefault(f => f.Id == "59").Value;
        return new PaymentCodeValidation(true, PaymentCodeKind.PIX_COPIA_E_COLA, payload, amount, name, null, null);
    }

    /// <summary>CRC16/CCITT-FALSE (polinômio 0x1021, inicial 0xFFFF), hexadecimal maiúsculo com 4 caracteres.</summary>
    public static string Crc16Ccitt(string data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(data))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    private static bool TryParseTlv(string data, out List<(string Id, string Value)> fields)
    {
        fields = [];
        var i = 0;
        while (i < data.Length)
        {
            if (i + 4 > data.Length)
            {
                return false;
            }

            var id = data.Substring(i, 2);
            if (!id.All(char.IsAsciiDigit) || !int.TryParse(data.AsSpan(i + 2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var len))
            {
                return false;
            }

            if (i + 4 + len > data.Length)
            {
                return false;
            }

            fields.Add((id, data.Substring(i + 4, len)));
            i += 4 + len;
        }

        return true;
    }

    /// <summary>Mascaramento para listagens (13.1): mostra somente início e fim.</summary>
    public static string Mask(string code)
    {
        if (code.Length <= 10)
        {
            return new string('•', code.Length);
        }

        return string.Concat(code.AsSpan(0, 5), "••••••", code.AsSpan(code.Length - 4));
    }
}
