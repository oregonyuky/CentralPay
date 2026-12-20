using CentralPay.Application.Common;
using CentralPay.Application.Documents;
using CentralPay.Application.Invoices;
using CentralPay.Application.Reports;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using CentralPay.TestSupport;

namespace CentralPay.UnitTests;

public class MoneyTests
{
    [Theory]
    [InlineData("300.00", 300.00)]
    [InlineData("300", 300)]
    [InlineData("1680.4", 1680.40)]
    [InlineData("0.01", 0.01)]
    public void Parses_canonical_values(string input, double expected) =>
        Assert.True(Money.TryParse(input, out var v) && v == (decimal)expected);

    [Theory]
    [InlineData("")]
    [InlineData("1,50")]
    [InlineData("1.234.56")]
    [InlineData("1e3")]
    [InlineData("-5")]
    [InlineData("1.999")]
    [InlineData("1.")]
    [InlineData("1234567890123.00")]
    public void Rejects_invalid_values(string input) => Assert.False(Money.TryParse(input, out _));

    [Fact]
    public void Zero_and_negative_are_not_positive()
    {
        Assert.Throws<DomainException>(() => Money.EnsurePositive(0m, "amount"));
        Assert.Throws<DomainException>(() => Money.EnsurePositive(-1m, "amount"));
        Assert.Equal("1680.40", Money.Format(1680.4m));
    }
}

public class PaymentCodeTests
{
    [Fact]
    public void Official_brcode_example_has_valid_crc() =>
        Assert.True(PaymentCodeValidator.ValidatePix("00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D").IsValid);

    [Fact]
    public void Synthetic_bank_line_is_valid_and_exposes_amount()
    {
        var line = SyntheticCodes.BankLine(300m);
        var result = PaymentCodeValidator.ValidatePaymentLine(line);
        Assert.True(result.IsValid);
        Assert.Equal(PaymentCodeKind.BOLETO_BANCARIO, result.Kind);
        Assert.Equal(300m, result.EmbeddedAmount);

        // Formatação com pontos e espaços é aceita.
        var formatted = $"{line[..5]}.{line[5..10]} {line[10..15]}.{line[15..21]} {line[21..26]}.{line[26..32]} {line[32]} {line[33..]}";
        Assert.True(PaymentCodeValidator.ValidatePaymentLine(formatted).IsValid);
    }

    [Theory]
    [InlineData('8')]
    [InlineData('6')]
    public void Synthetic_utility_line_is_valid(char valueId)
    {
        var result = PaymentCodeValidator.ValidatePaymentLine(SyntheticCodes.UtilityLine(110.40m, valueId));
        Assert.True(result.IsValid, result.ErrorMessage);
        Assert.Equal(PaymentCodeKind.ARRECADACAO, result.Kind);
        Assert.Equal(110.40m, result.EmbeddedAmount);
    }

    [Fact]
    public void Tampered_digits_are_rejected()
    {
        var line = SyntheticCodes.BankLine(300m);
        for (var i = 0; i < line.Length; i++)
        {
            var d = (char)('0' + ((line[i] - '0' + 1) % 10));
            var tampered = line[..i] + d + line[(i + 1)..];
            var result = PaymentCodeValidator.ValidatePaymentLine(tampered);

            // Posição 3 é o código da moeda; demais alterações quebram algum dígito verificador.
            Assert.False(result.IsValid, $"posição {i} deveria invalidar");
        }
    }

    [Theory]
    [InlineData("123")]
    [InlineData("abc")]
    [InlineData("1234567890123456789012345678901234567890123456")]
    public void Wrong_size_or_characters_are_rejected(string input) =>
        Assert.False(PaymentCodeValidator.ValidatePaymentLine(input).IsValid);

    [Fact]
    public void Pix_with_amount_is_parsed_and_tampering_is_detected()
    {
        var pix = SyntheticCodes.Pix(150m);
        var ok = PaymentCodeValidator.ValidatePix(pix);
        Assert.True(ok.IsValid);
        Assert.Equal(150m, ok.EmbeddedAmount);
        Assert.Equal("RECEBEDOR FICTICIO", ok.DeclaredPayeeName);
        Assert.Equal("PIX_CRC_INVALIDO", PaymentCodeValidator.ValidatePix(pix.Replace("150.00", "151.00", StringComparison.Ordinal)).ErrorCode);
        Assert.False(PaymentCodeValidator.ValidatePix("000201" + "6304ABCD").IsValid);
    }

    [Fact]
    public void Mask_hides_middle_of_code()
    {
        var masked = PaymentCodeValidator.Mask(SyntheticCodes.BankLine(1m));
        Assert.Contains("••••", masked, StringComparison.Ordinal);
        Assert.True(masked.Length < 47);
    }
}

public class RecurrenceTests
{
    private static readonly Guid Owner = Guid.NewGuid();

    // CT-08: dia 31 gera 28/02/2027, 31/03/2027 e, em ano bissexto, 29/02.
    [Theory]
    [InlineData(2027, 2, 31, "2027-02-28")]
    [InlineData(2027, 3, 31, "2027-03-31")]
    [InlineData(2028, 2, 31, "2028-02-29")]
    [InlineData(2027, 4, 31, "2027-04-30")]
    [InlineData(2027, 1, 15, "2027-01-15")]
    public void Due_date_uses_last_day_when_month_is_shorter(int year, int month, int day, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), RecurringRule.DueDateFor(new DateOnly(year, month, 1), day));

    [Fact]
    public void Pending_competences_respect_end_and_mark_generated()
    {
        var rule = new RecurringRule(Owner, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Aluguel", 31, AmountType.FIXO, 1000m, new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1));
        var pending = rule.PendingCompetences(new DateOnly(2027, 6, 1)).ToList();
        Assert.Equal([new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1)], pending);

        rule.MarkGenerated(new DateOnly(2027, 2, 1));
        Assert.Equal(new DateOnly(2027, 3, 1), rule.NextGenerationMonth);
        rule.Pause();
        Assert.Empty(rule.PendingCompetences(new DateOnly(2027, 6, 1)));
    }

    [Fact]
    public void Forecast_keeps_nominal_day_and_never_invents_codes()
    {
        var rule = new RecurringRule(Owner, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Energia", 31, AmountType.VARIAVEL, null, new DateOnly(2027, 1, 1), null);
        var forecast = Invoice.CreateForecast(rule, new DateOnly(2027, 2, 1));
        Assert.Equal(InvoiceState.PREVISTA, forecast.State);
        Assert.Null(forecast.Amount);
        Assert.Null(forecast.PaymentLine);
        Assert.Null(forecast.PixPayload);
        Assert.Equal(new DateOnly(2027, 2, 28), forecast.DueDate);
        Assert.Equal(31, rule.NominalDueDay);
    }

    [Fact]
    public void Fixed_rule_requires_positive_amount()
    {
        Assert.Throws<DomainValidationException>(() =>
            new RecurringRule(Owner, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "X", 10, AmountType.FIXO, null, new DateOnly(2027, 1, 1), null));
        Assert.Throws<DomainValidationException>(() =>
            new RecurringRule(Owner, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "X", 32, AmountType.VARIAVEL, null, new DateOnly(2027, 1, 1), null));
    }
}

public class InvoiceStateTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);

    private static InvoiceFields Complete(decimal amount = 300m, DateOnly? due = null) => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Energia elétrica - dezembro", new DateOnly(2026, 12, 1), null, due ?? new DateOnly(2026, 12, 23), amount, null, null, null, null);

    [Fact]
    public void Draft_confirms_to_open_when_complete()
    {
        var invoice = Invoice.CreateDraft(Owner, Complete(), InvoiceSource.MANUAL);
        Assert.Equal(InvoiceState.RASCUNHO, invoice.State);
        invoice.Confirm(Now);
        Assert.Equal(InvoiceState.ABERTA, invoice.State);
        Assert.True(invoice.IsEffective);
    }

    [Fact]
    public void Confirm_requires_rn04_fields()
    {
        var invoice = Invoice.CreateDraft(Owner, new InvoiceFields(null, null, null, null, null, null, null, null, null, null, null, null), InvoiceSource.IMPORTACAO);
        var ex = Assert.Throws<DomainValidationException>(() => invoice.Confirm(Now));
        foreach (var field in new[] { "amount", "dueDate", "competence", "residenceId", "supplierId", "categoryId", "description" })
        {
            Assert.True(ex.Errors.ContainsKey(field), field);
        }

        Assert.Equal(InvoiceState.RASCUNHO, invoice.State);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Non_positive_amount_is_rejected(decimal amount) =>
        Assert.Throws<DomainValidationException>(() => Invoice.CreateDraft(Owner, Complete(amount), InvoiceSource.MANUAL));

    // CT-07: ontem atrasada, hoje vence hoje, amanhã em dia; quitada nunca atrasada.
    [Fact]
    public void Due_status_is_derived_from_local_date()
    {
        var today = new DateOnly(2026, 12, 20);
        Invoice Open(DateOnly due)
        {
            var i = Invoice.CreateDraft(Owner, Complete(due: due), InvoiceSource.MANUAL);
            i.Confirm(Now);
            return i;
        }

        Assert.Equal(DueStatus.ATRASADA, Open(today.AddDays(-1)).GetDueStatus(today));
        Assert.Equal(DueStatus.VENCE_HOJE, Open(today).GetDueStatus(today));
        Assert.Equal(DueStatus.EM_DIA, Open(today.AddDays(1)).GetDueStatus(today));

        var paid = Open(today.AddDays(-5));
        paid.RegisterInformedPayment(300m);
        Assert.Equal(DueStatus.NAO_APLICAVEL, paid.GetDueStatus(today));
        Assert.Equal(InvoiceState.QUITADA_INFORMADA, paid.State);
    }

    [Fact]
    public void Payment_amount_must_match_current_amount()
    {
        var invoice = Invoice.CreateDraft(Owner, Complete(), InvoiceSource.MANUAL);
        invoice.Confirm(Now);
        var ex = Assert.Throws<DomainException>(() => invoice.RegisterInformedPayment(299.99m));
        Assert.Equal("VALOR_DIVERGENTE", ex.Code);
        Assert.Equal(InvoiceState.ABERTA, invoice.State);
    }

    [Fact]
    public void Settled_invoice_locks_financial_fields_and_cannot_be_cancelled()
    {
        var fields = Complete();
        var invoice = Invoice.CreateDraft(Owner, fields, InvoiceSource.MANUAL);
        invoice.Confirm(Now);
        invoice.RegisterInformedPayment(300m);

        Assert.Equal("FATURA_QUITADA_BLOQUEADA", Assert.Throws<DomainException>(() => invoice.Update(fields with { Amount = 310m }, "juros")).Code);
        Assert.Equal("FATURA_QUITADA", Assert.Throws<DomainException>(() => invoice.Cancel("teste", Now)).Code);

        // Descrição e observações podem mudar.
        var changed = invoice.Update(fields with { Notes = "pago no app do banco" }, null);
        Assert.Equal(["notes"], changed);

        invoice.RevertInformedPayment();
        Assert.Equal(InvoiceState.ABERTA, invoice.State);
    }

    [Fact]
    public void Amount_change_on_open_invoice_requires_reason()
    {
        var fields = Complete();
        var invoice = Invoice.CreateDraft(Owner, fields, InvoiceSource.MANUAL);
        invoice.Confirm(Now);
        Assert.Equal("MOTIVO_OBRIGATORIO", Assert.Throws<DomainException>(() => invoice.Update(fields with { Amount = 320m }, null)).Code);
        Assert.Equal(300m, invoice.Amount);
        invoice.Update(fields with { Amount = 320m }, "juros por atraso");
        Assert.Equal(320m, invoice.Amount);
    }

    [Fact]
    public void Cancel_requires_reason_and_is_terminal()
    {
        var invoice = Invoice.CreateDraft(Owner, Complete(), InvoiceSource.MANUAL);
        Assert.Throws<DomainException>(() => invoice.Cancel("  ", Now));
        invoice.Cancel("Cobrança indevida", Now);
        Assert.Equal(InvoiceState.CANCELADA, invoice.State);
        Assert.Throws<DomainException>(() => invoice.Confirm(Now));
        Assert.Throws<DomainException>(() => invoice.Update(Complete(), null));
    }

    [Fact]
    public void Invalid_payment_codes_are_field_errors()
    {
        var ex = Assert.Throws<DomainValidationException>(() =>
            Invoice.CreateDraft(Owner, Complete() with { PaymentLine = "1234", PixPayload = "000201" }, InvoiceSource.MANUAL));
        Assert.True(ex.Errors.ContainsKey("paymentLine"));
        Assert.True(ex.Errors.ContainsKey("pixPayload"));
    }

    [Fact]
    public void Reversal_needs_reason_and_happens_once()
    {
        var record = new PaymentRecord(Owner, Guid.NewGuid(), 300m, new DateOnly(2026, 12, 20), PaymentMethod.PIX, null, Owner);
        Assert.Throws<DomainException>(() => record.Reverse("", Now));
        record.Reverse("Registrei na conta errada", Now);
        Assert.Equal(PaymentRecordState.REVERSED, record.State);
        Assert.Throws<DomainException>(() => record.Reverse("de novo", Now));
    }
}

public class SupportTests
{
    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+SUM(A1)", "'+SUM(A1)")]
    [InlineData("-2", "'-2")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("Água; esgoto", "\"Água; esgoto\"")]
    [InlineData("Diz \"oi\"", "\"Diz \"\"oi\"\"\"")]
    [InlineData("Energia", "Energia")]
    public void Csv_text_cells_are_neutralized(string input, string expected) => Assert.Equal(expected, CsvExportService.Text(input));

    [Fact]
    public void Today_respects_user_time_zone()
    {
        var utc = new DateTimeOffset(2027, 1, 1, 1, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 31), TimeZones.Today(utc, "America/Sao_Paulo"));
        Assert.Equal(new DateOnly(2027, 1, 1), TimeZones.Today(utc, "UTC"));
    }

    [Fact]
    public void Paging_is_normalized()
    {
        Assert.Equal((1, 20), Paging.Normalize(null, null));
        Assert.Equal((3, 100), Paging.Normalize(3, 1000));
        Assert.Equal(3, Paging.Create(new List<int>(), 1, 20, 45).TotalPages);
    }

    // CT-11: PDF válido aceito; executável renomeado, arquivo grande e imagem inválida rejeitados.
    [Fact]
    public async Task File_inspector_validates_signature_extension_and_size()
    {
        var pdf = "%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF"u8.ToArray();
        var ok = await FileInspector.InspectAsync(new UploadedFile("fatura.pdf", "application/pdf", pdf.Length, new MemoryStream(pdf)), 1024, default);
        Assert.Equal("application/pdf", ok.MimeType);
        Assert.Equal(64, ok.Sha256.Length);

        var exe = "MZ\x90\0fake executable"u8.ToArray();
        var renamed = await Assert.ThrowsAsync<UploadRejectedException>(() => FileInspector.InspectAsync(new UploadedFile("fatura.pdf", "application/pdf", exe.Length, new MemoryStream(exe)), 1024, default));
        Assert.Equal(415, renamed.StatusCode);

        var big = new byte[2048];
        "%PDF-"u8.CopyTo(big);
        var tooBig = await Assert.ThrowsAsync<UploadRejectedException>(() => FileInspector.InspectAsync(new UploadedFile("a.pdf", null, big.Length, new MemoryStream(big)), 1024, default));
        Assert.Equal(413, tooBig.StatusCode);

        var notPng = await Assert.ThrowsAsync<UploadRejectedException>(() => FileInspector.InspectAsync(new UploadedFile("foto.png", "image/png", 4, new MemoryStream([1, 2, 3, 4])), 1024, default));
        Assert.Equal(415, notPng.StatusCode);

        var script = await Assert.ThrowsAsync<UploadRejectedException>(() => FileInspector.InspectAsync(new UploadedFile("x.html", "text/html", 4, new MemoryStream([1, 2, 3, 4])), 1024, default));
        Assert.Equal("TIPO_NAO_SUPORTADO", script.Code);
    }

    [Fact]
    public void Safe_name_strips_paths()
    {
        Assert.Equal("passwd.pdf", FileInspector.SafeName("../../etc/passwd.pdf", ".pdf"));
        Assert.Equal("documento.pdf", FileInspector.SafeName("", ".pdf"));
    }

    [Fact]
    public void Parse_input_collects_errors()
    {
        var errors = new ValidationCollector();
        InvoiceService.ParseInput(new InvoiceInput(null, null, null, "x", "2026-13", null, null, "abc", null, null, null, null), errors);
        Assert.True(errors.HasErrors);
        var ex = Assert.Throws<DomainValidationException>(errors.ThrowIfAny);
        Assert.True(ex.Errors.ContainsKey("competence"));
        Assert.True(ex.Errors.ContainsKey("amount"));
    }
}
