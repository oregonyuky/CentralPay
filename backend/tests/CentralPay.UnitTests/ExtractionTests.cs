using CentralPay.Application.Documents;
using CentralPay.TestSupport;

namespace CentralPay.UnitTests;

/// <summary>CT-23 (parte unitária): extração determinística com textos e códigos FICTÍCIOS.</summary>
public class ExtractionTests
{
    private static readonly DateOnly Reference = new(2026, 12, 20);

    private static Dictionary<string, ProposedField> Parse(string text, bool ocr = false) =>
        InvoiceTextParser.Parse([text], ocr, Reference).ToDictionary(f => f.Name);

    private static string Spaced(string digits) =>
        string.Join(' ', Enumerable.Range(0, (digits.Length + 11) / 12).Select(i => digits.Substring(i * 12, Math.Min(12, digits.Length - (i * 12)))));

    [Fact]
    public void Utility_bill_proposes_line_amount_due_date_competence_and_issuer()
    {
        var line = SyntheticCodes.UtilityLine(110.40m);
        var text = $"""
            COMPANHIA DE ÁGUA FICTÍCIA  CNPJ 11.222.333/0001-81
            Mês de referência: 12/2026
            Nº do documento: 000123456
            Vencimento: 15/01/2027
            TOTAL A PAGAR R$ 110,40
            {Spaced(line)}
            """;

        var f = Parse(text);

        Assert.Equal(line, f[ExtractedFieldNames.PaymentLine].Value);
        Assert.Equal(FieldSource.CODIGO, f[ExtractedFieldNames.PaymentLine].Source);
        Assert.Equal("110.40", f[ExtractedFieldNames.Amount].Value);
        Assert.Equal(FieldConfidence.ALTA, f[ExtractedFieldNames.Amount].Confidence); // código e texto concordam
        Assert.Equal("2027-01-15", f[ExtractedFieldNames.DueDate].Value);
        Assert.Equal(FieldConfidence.MEDIA, f[ExtractedFieldNames.DueDate].Confidence); // arrecadação não traz vencimento
        Assert.Equal("2026-12", f[ExtractedFieldNames.Competence].Value);
        Assert.Equal("000123456", f[ExtractedFieldNames.ExternalDocumentNumber].Value);
        Assert.Equal("11.222.333/0001-81", f[ExtractedFieldNames.IssuerCnpj].Value);
    }

    [Fact]
    public void Bank_boleto_due_date_is_confirmed_by_the_due_factor()
    {
        var line = SyntheticCodes.BankLine(300m, dueFactor: "1669"); // 23/12/2026
        var text = $"Data de vencimento 23/12/2026\nValor do documento 300,00\nLinha digitável: {line[..5]}.{line[5..10]} {line[10..15]}.{line[15..21]} {line[21..26]}.{line[26..32]} {line[32]} {line[33..]}";

        var f = Parse(text);

        Assert.Equal(line, f[ExtractedFieldNames.PaymentLine].Value);
        Assert.Equal("2026-12-23", f[ExtractedFieldNames.DueDate].Value);
        Assert.Equal(FieldConfidence.ALTA, f[ExtractedFieldNames.DueDate].Confidence);
        Assert.Equal(FieldConfidence.ALTA, f[ExtractedFieldNames.Amount].Confidence);
    }

    [Fact]
    public void Pix_split_across_lines_is_found_and_its_amount_used()
    {
        var pix = SyntheticCodes.Pix(99.90m);
        var text = $"Pague com Pix copia e cola:\n{pix[..40]}\n{pix[40..]}\n";

        var f = Parse(text);

        Assert.Equal(pix, f[ExtractedFieldNames.PixPayload].Value);
        Assert.False(f.ContainsKey(ExtractedFieldNames.PaymentLine));
        Assert.Equal("99.90", f[ExtractedFieldNames.Amount].Value);
        Assert.Equal(FieldConfidence.MEDIA, f[ExtractedFieldNames.Amount].Confidence);
    }

    [Fact]
    public void Divergent_amount_keeps_the_verified_code_value_with_medium_confidence()
    {
        var line = SyntheticCodes.UtilityLine(110.40m);
        var f = Parse($"Total a pagar: R$ 120,00\n{line}");

        Assert.Equal("110.40", f[ExtractedFieldNames.Amount].Value);
        Assert.Equal(FieldSource.CODIGO, f[ExtractedFieldNames.Amount].Source);
        Assert.Equal(FieldConfidence.MEDIA, f[ExtractedFieldNames.Amount].Confidence);
    }

    [Fact]
    public void Tampered_line_is_not_proposed()
    {
        var line = SyntheticCodes.UtilityLine(110.40m);
        var tampered = line[..20] + (line[20] == '9' ? '0' : (char)(line[20] + 1)) + line[21..];

        var f = Parse($"Valor a pagar 110,40\n{tampered}");

        Assert.False(f.ContainsKey(ExtractedFieldNames.PaymentLine));
        Assert.Equal(FieldSource.TEXTO, f[ExtractedFieldNames.Amount].Source);
    }

    [Fact]
    public void Unknown_fields_stay_out_and_ocr_marks_the_source()
    {
        Assert.Empty(Parse("Obrigado por ser nosso cliente."));

        var f = Parse("Vencimento 10/01/2027", ocr: true);
        Assert.Equal(FieldSource.OCR, f[ExtractedFieldNames.DueDate].Source);
        Assert.Single(f);
    }

    [Theory]
    [InlineData("Referência: DEZ/2026", "2026-12")]
    [InlineData("Mês/Ano de referência 01/2027", "2027-01")]
    [InlineData("Competência: março de 2027", "2027-03")]
    public void Competence_accepts_numbers_and_month_names(string text, string expected) =>
        Assert.Equal(expected, Parse(text)[ExtractedFieldNames.Competence].Value);

    [Theory]
    [InlineData("9999", "2001-01-01", "2025-02-21")]
    [InlineData("1000", "2026-12-20", "2025-02-22")]
    [InlineData("1000", "2000-06-01", "2000-07-03")]
    public void Due_factor_handles_the_2025_restart(string factor, string reference, string expected)
    {
        var line = SyntheticCodes.BankLine(10m, dueFactor: factor);
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), InvoiceTextParser.DueFromFactor(line, DateOnly.Parse(reference, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Snapshot_masks_payment_codes_and_round_trips()
    {
        var line = SyntheticCodes.UtilityLine(50m);
        var fields = InvoiceTextParser.Parse([line], false, Reference);
        var snapshot = new ExtractionSnapshot(ExtractionStatus.CONCLUIDA, false, fields.Select(f => f.ToSnapshot()).ToList(), DateTimeOffset.UnixEpoch);

        var json = snapshot.Serialize();
        Assert.DoesNotContain(line, json, StringComparison.Ordinal);
        Assert.Contains("CONCLUIDA", json, StringComparison.Ordinal);

        var back = ExtractionSnapshot.TryParse(json)!;
        Assert.Equal(ExtractionStatus.CONCLUIDA, back.Status);
        Assert.Equal(PaymentCodeValidatorMask(line), back.Fields.Single(f => f.Name == ExtractedFieldNames.PaymentLine).Value);
        Assert.Null(ExtractionSnapshot.TryParse("não é json"));
    }

    private static string PaymentCodeValidatorMask(string code) => Domain.Payments.PaymentCodeValidator.Mask(code);
}
