using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CentralPay.Domain.Payments;

namespace CentralPay.Application.Documents;

/// <summary>Situação da leitura automática de um documento importado (fase 2, RF-031/034/035).</summary>
public enum ExtractionStatus
{
    /// <summary>Aguardando o job de extração.</summary>
    PENDENTE,

    /// <summary>Documento lido; zero ou mais campos propostos.</summary>
    CONCLUIDA,

    /// <summary>Sem camada de texto e OCR desativado ou sem resultado.</summary>
    SEM_TEXTO,

    /// <summary>PDF protegido por senha.</summary>
    PROTEGIDO,

    /// <summary>Arquivo corrompido ou ilegível.</summary>
    ILEGIVEL,

    /// <summary>Mais páginas que o limite configurado.</summary>
    LIMITE_PAGINAS,

    /// <summary>A leitura passou do tempo limite.</summary>
    TEMPO_ESGOTADO,

    /// <summary>Arquivo não encontrado no armazenamento ou tipo não suportado.</summary>
    INDISPONIVEL,
}

/// <summary>De onde veio o valor proposto.</summary>
public enum FieldSource
{
    TEXTO,
    CODIGO,
    OCR,

    /// <summary>Dado estruturado de um provedor de faturas (fase 3), não lido de documento.</summary>
    PROVEDOR,
}

/// <summary>ALTA: duas fontes concordam. MEDIA: uma fonte só (RF-032).</summary>
public enum FieldConfidence
{
    ALTA,
    MEDIA,
}

/// <summary>Nomes dos campos propostos; coincidem com os campos do formulário de revisão.</summary>
public static class ExtractedFieldNames
{
    public const string DueDate = "dueDate";
    public const string Amount = "amount";
    public const string Competence = "competence";
    public const string PaymentLine = "paymentLine";
    public const string PixPayload = "pixPayload";
    public const string ExternalDocumentNumber = "externalDocumentNumber";
    public const string IssuerCnpj = "issuerCnpj";
}

/// <summary>
/// Campo proposto. <see cref="Value"/> é o valor canônico (data ISO, "1234.56", "2026-12");
/// para códigos de pagamento vai só a forma mascarada, porque o snapshot não é criptografado.
/// </summary>
public sealed record ExtractedField(string Name, string Value, FieldSource Source, FieldConfidence Confidence, int? Page);

/// <summary>Campo proposto com o valor completo, usado só para preencher o rascunho (nunca persistido no snapshot).</summary>
public sealed record ProposedField(string Name, string Value, string DisplayValue, FieldSource Source, FieldConfidence Confidence, int? Page)
{
    public ExtractedField ToSnapshot() => new(Name, DisplayValue, Source, Confidence, Page);
}

/// <summary>Texto lido de um documento, uma entrada por página.</summary>
public sealed record DocumentText(ExtractionStatus Status, IReadOnlyList<string> Pages, bool UsedOcr)
{
    public static DocumentText Failed(ExtractionStatus status) => new(status, [], false);
}

/// <summary>Leitura de texto de PDF/imagem (infraestrutura). Conteúdo é não confiável.</summary>
public interface IDocumentTextReader
{
    Task<DocumentText> ReadAsync(byte[] content, string mimeType, CancellationToken ct);
}

/// <summary>Resultado da extração (9.4 IInvoiceExtractor): candidatos com origem e confiança, sem confirmar faturas.</summary>
public sealed record ExtractionResult(ExtractionStatus Status, IReadOnlyList<ProposedField> Fields, bool UsedOcr);

/// <summary>9.4 IInvoiceExtractor: propõe campos; nunca confirma fatura nem valida legitimidade do recebedor (RN-12).</summary>
public interface IInvoiceExtractor
{
    Task<ExtractionResult> ExtractAsync(byte[] content, string mimeType, DateOnly referenceDate, CancellationToken ct);
}

/// <summary>Extrator genérico: lê o texto e aplica o <see cref="InvoiceTextParser"/>.</summary>
public sealed class InvoiceExtractor(IDocumentTextReader reader) : IInvoiceExtractor
{
    public async Task<ExtractionResult> ExtractAsync(byte[] content, string mimeType, DateOnly referenceDate, CancellationToken ct)
    {
        var text = await reader.ReadAsync(content, mimeType, ct);
        if (text.Status != ExtractionStatus.CONCLUIDA)
        {
            return new ExtractionResult(text.Status, [], text.UsedOcr);
        }

        var fields = InvoiceTextParser.Parse(text.Pages, text.UsedOcr, referenceDate);
        return new ExtractionResult(ExtractionStatus.CONCLUIDA, fields, text.UsedOcr);
    }
}

/// <summary>Snapshot gravado em imports.extracted_fields (jsonb).</summary>
public sealed record ExtractionSnapshot(ExtractionStatus Status, bool UsedOcr, IReadOnlyList<ExtractedField> Fields, DateTimeOffset? CompletedAt)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static ExtractionSnapshot Pending() => new(ExtractionStatus.PENDENTE, false, [], null);

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public static ExtractionSnapshot? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ExtractionSnapshot>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Extração determinística de campos de fatura a partir de texto (ERS 12.2). O texto é dado não confiável:
/// nada aqui segue links, executa conteúdo ou confirma valores. Campo não encontrado fica de fora (RF-032).
/// </summary>
public static partial class InvoiceTextParser
{
    private const int RegexTimeoutMs = 1000;

    private static readonly DateOnly BoletoBase = new(1997, 10, 7);

    public static IReadOnlyList<ProposedField> Parse(IReadOnlyList<string> pages, bool usedOcr, DateOnly referenceDate)
    {
        var result = new List<ProposedField>();
        var textSource = usedOcr ? FieldSource.OCR : FieldSource.TEXTO;

        var code = FindPaymentLine(pages);
        var pix = code is null ? FindPix(pages) : null;
        if (code is not null)
        {
            result.Add(new ProposedField(ExtractedFieldNames.PaymentLine, code.Value.Validation.Normalized!, PaymentCodeValidator.Mask(code.Value.Validation.Normalized!), FieldSource.CODIGO, FieldConfidence.ALTA, code.Value.Page));
        }
        else if (pix is not null)
        {
            result.Add(new ProposedField(ExtractedFieldNames.PixPayload, pix.Value.Payload, PaymentCodeValidator.Mask(pix.Value.Payload), FieldSource.CODIGO, FieldConfidence.ALTA, pix.Value.Page));
        }

        // Valor: o embutido no código (dígitos verificados) e o impresso no texto.
        var codeAmount = code?.Validation.EmbeddedAmount ?? pix?.Validation.EmbeddedAmount;
        var codePage = code?.Page ?? pix?.Page;
        var textAmount = FindLabeled(pages, AmountRegex(), ParseBrl);
        AddReconciled(result, ExtractedFieldNames.Amount, codeAmount, codePage, textAmount, textSource, v => v.ToString("0.00", CultureInfo.InvariantCulture));

        // Vencimento: fator do boleto bancário e data impressa.
        DateOnly? factorDate = code is { } c && c.Validation.Kind == PaymentCodeKind.BOLETO_BANCARIO ? DueFromFactor(c.Validation.Normalized!, referenceDate) : null;
        var textDue = FindLabeled(pages, DueDateRegex(), ParseDate);
        AddReconciled(result, ExtractedFieldNames.DueDate, factorDate, code?.Page, textDue, textSource, v => v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var competence = FindLabeled(pages, CompetenceRegex(), ParseCompetence);
        if (competence is { } comp)
        {
            result.Add(new ProposedField(ExtractedFieldNames.Competence, comp.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture), comp.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture), textSource, FieldConfidence.MEDIA, comp.Page));
        }

        var docNumber = FindLabeled(pages, DocumentNumberRegex(), m => m.Groups["v"].Value.Trim().TrimEnd('.', '-', '/') is { Length: >= 3 } v && v.Any(char.IsAsciiDigit) ? v : null);
        if (docNumber is { } dn)
        {
            result.Add(new ProposedField(ExtractedFieldNames.ExternalDocumentNumber, dn.Value, dn.Value, textSource, FieldConfidence.MEDIA, dn.Page));
        }

        var cnpj = FindCnpj(pages);
        if (cnpj is { } cn)
        {
            result.Add(new ProposedField(ExtractedFieldNames.IssuerCnpj, cn.Value, cn.Value, textSource, FieldConfidence.MEDIA, cn.Page));
        }

        return result;
    }

    /// <summary>
    /// Data de vencimento pelo fator do boleto (posições 34–37 da linha). O fator recomeçou em 1000 em 22/02/2025;
    /// das duas datas possíveis, vale a mais próxima de <paramref name="referenceDate"/>. Fator 0000 = sem vencimento.
    /// </summary>
    public static DateOnly? DueFromFactor(string bankLine, DateOnly referenceDate)
    {
        if (bankLine.Length != 47 || !int.TryParse(bankLine.AsSpan(33, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var factor) || factor == 0)
        {
            return null;
        }

        var first = BoletoBase.AddDays(factor);
        var second = first.AddDays(9000);
        var ref0 = referenceDate.DayNumber;
        return Math.Abs(first.DayNumber - ref0) <= Math.Abs(second.DayNumber - ref0) ? first : second;
    }

    private static void AddReconciled<T>(List<ProposedField> result, string name, T? codeValue, int? codePage, (T Value, int Page)? text, FieldSource textSource, Func<T, string> format)
        where T : struct, IEquatable<T>
    {
        if (codeValue is { } cv && text is { } tv)
        {
            var agree = cv.Equals(tv.Value);
            result.Add(new ProposedField(name, format(cv), format(cv), FieldSource.CODIGO, agree ? FieldConfidence.ALTA : FieldConfidence.MEDIA, codePage));
        }
        else if (codeValue is { } only)
        {
            result.Add(new ProposedField(name, format(only), format(only), FieldSource.CODIGO, FieldConfidence.MEDIA, codePage));
        }
        else if (text is { } t)
        {
            result.Add(new ProposedField(name, format(t.Value), format(t.Value), textSource, FieldConfidence.MEDIA, t.Page));
        }
    }

    private static (PaymentCodeValidation Validation, int Page)? FindPaymentLine(IReadOnlyList<string> pages)
    {
        (PaymentCodeValidation, int)? barcodeOnly = null;
        for (var p = 0; p < pages.Count; p++)
        {
            foreach (Match m in DigitRunRegex().Matches(pages[p]))
            {
                var digits = new string(m.Value.Where(char.IsAsciiDigit).ToArray());
                foreach (var width in new[] { 48, 47 })
                {
                    for (var i = 0; i + width <= digits.Length; i++)
                    {
                        var v = PaymentCodeValidator.ValidatePaymentLine(digits.Substring(i, width));
                        if (v.IsValid)
                        {
                            return (v, p + 1);
                        }
                    }
                }

                if (barcodeOnly is null && digits.Length == 44 && PaymentCodeValidator.ValidatePaymentLine(digits) is { IsValid: true } bv)
                {
                    barcodeOnly = (bv, p + 1);
                }
            }
        }

        return barcodeOnly;
    }

    private static (string Payload, PaymentCodeValidation Validation, int Page)? FindPix(IReadOnlyList<string> pages)
    {
        for (var p = 0; p < pages.Count; p++)
        {
            // Quebras de linha do PDF podem cortar o código: tenta também sem elas.
            foreach (var text in new[] { pages[p], pages[p].Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal) })
            {
                var start = text.IndexOf("000201", StringComparison.Ordinal);
                while (start >= 0)
                {
                    var crc = text.IndexOf("6304", start + 6, StringComparison.Ordinal);
                    while (crc >= 0 && crc + 8 <= text.Length && crc - start <= 512)
                    {
                        var candidate = text[start..(crc + 8)];
                        var v = PaymentCodeValidator.ValidatePix(candidate);
                        if (v.IsValid)
                        {
                            return (candidate, v, p + 1);
                        }

                        crc = text.IndexOf("6304", crc + 4, StringComparison.Ordinal);
                    }

                    start = text.IndexOf("000201", start + 6, StringComparison.Ordinal);
                }
            }
        }

        return null;
    }

    private static (string Value, int Page)? FindCnpj(IReadOnlyList<string> pages)
    {
        for (var p = 0; p < pages.Count; p++)
        {
            foreach (Match m in CnpjRegex().Matches(pages[p]))
            {
                var digits = new string(m.Value.Where(char.IsAsciiDigit).ToArray());
                if (IsValidCnpj(digits))
                {
                    return (m.Value, p + 1);
                }
            }
        }

        return null;
    }

    private static (T Value, int Page)? FindLabeled<T>(IReadOnlyList<string> pages, Regex regex, Func<Match, T?> parse)
        where T : struct
    {
        for (var p = 0; p < pages.Count; p++)
        {
            var plain = RemoveDiacritics(pages[p]);
            foreach (Match m in regex.Matches(plain))
            {
                if (parse(m) is { } value)
                {
                    return (value, p + 1);
                }
            }
        }

        return null;
    }

    private static (string Value, int Page)? FindLabeled(IReadOnlyList<string> pages, Regex regex, Func<Match, string?> parse)
    {
        for (var p = 0; p < pages.Count; p++)
        {
            var plain = RemoveDiacritics(pages[p]);
            foreach (Match m in regex.Matches(plain))
            {
                if (parse(m) is { } value)
                {
                    return (value, p + 1);
                }
            }
        }

        return null;
    }

    private static decimal? ParseBrl(Match m)
    {
        var raw = m.Groups["v"].Value.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.');
        return decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v > 0 && v <= Domain.Common.Money.MaxAmount ? v : null;
    }

    private static DateOnly? ParseDate(Match m) =>
        DateOnly.TryParseExact(m.Groups["v"].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static readonly string[] Months = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    private static DateOnly? ParseCompetence(Match m)
    {
        if (!int.TryParse(m.Groups["y"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year < 2000 || year > 2100)
        {
            return null;
        }

        int month;
        if (m.Groups["m"].Success)
        {
            if (!int.TryParse(m.Groups["m"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out month))
            {
                return null;
            }
        }
        else
        {
            month = Array.IndexOf(Months, m.Groups["mn"].Value.ToLowerInvariant()[..3]) + 1;
        }

        return month is >= 1 and <= 12 ? new DateOnly(year, month, 1) : null;
    }

    private static bool IsValidCnpj(string d)
    {
        if (d.Length != 14 || d.Distinct().Count() == 1)
        {
            return false;
        }

        static int Dv(string s, int[] weights)
        {
            var sum = 0;
            for (var i = 0; i < weights.Length; i++)
            {
                sum += (s[i] - '0') * weights[i];
            }

            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }

        int[] w1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] w2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        return Dv(d, w1) == d[12] - '0' && Dv(d, w2) == d[13] - '0';
    }

    /// <summary>Remove acentos para casar rótulos ("Mês de referência" → "Mes de referencia").</summary>
    public static string RemoveDiacritics(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    // Sequência longa de dígitos com separadores (linha digitável quebrada em blocos).
    [GeneratedRegex(@"\d[\d \t.\-]{40,110}\d", RegexOptions.CultureInvariant, RegexTimeoutMs)]
    private static partial Regex DigitRunRegex();

    [GeneratedRegex(@"(?:total\s+a\s+pagar|valor\s+a\s+pagar|valor\s+do\s+documento|valor\s+cobrado|total\s+da\s+fatura|valor\s+total)[^\d\n]{0,30}?(?<v>\d{1,3}(?:\.\d{3})+,\d{2}|\d+,\d{2})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeoutMs)]
    private static partial Regex AmountRegex();

    [GeneratedRegex(@"(?:data\s+de\s+vencimento|vencimento|vence\s+em)[^\d\n]{0,30}?(?<v>\d{2}/\d{2}/\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeoutMs)]
    private static partial Regex DueDateRegex();

    [GeneratedRegex(@"(?:mes\s*/\s*ano\s+de\s+referencia|mes\s+de\s+referencia|mes\s+ref\.?|referencia|competencia)[^\da-z\n]{0,15}(?:(?<m>\d{2})\s*/\s*(?<y>\d{4})|(?<mn>jan|fev|mar|abr|mai|jun|jul|ago|set|out|nov|dez)[a-z]*\s*[/ de]*\s*(?<y>\d{4}))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeoutMs)]
    private static partial Regex CompetenceRegex();

    [GeneratedRegex(@"(?:n[o°º]\.?\s*(?:do\s+)?documento|numero\s+do\s+documento|n[o°º]\.?\s*da\s+fatura|numero\s+da\s+fatura)\s*[:\-]?\s*(?<v>[A-Za-z0-9][A-Za-z0-9\-/\.]{2,29})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeoutMs)]
    private static partial Regex DocumentNumberRegex();

    [GeneratedRegex(@"\b\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}\b", RegexOptions.CultureInvariant, RegexTimeoutMs)]
    private static partial Regex CnpjRegex();
}
