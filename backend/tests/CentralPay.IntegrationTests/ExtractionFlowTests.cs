using System.Net;
using CentralPay.Application.Common;
using CentralPay.Application.Dashboard;
using CentralPay.Application.Documents;
using CentralPay.Application.Invoices;
using CentralPay.Domain;
using CentralPay.IntegrationTests.Infrastructure;
using CentralPay.TestSupport;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CentralPay.IntegrationTests;

/// <summary>CT-23 (fase 2, etapa 2): extração automática no upload manual, sempre com revisão.</summary>
[Collection("api")]
public class ExtractionFlowTests(ApiFactory factory)
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>PDF FICTÍCIO com camada de texto, gerado no teste (nunca uma fatura real).</summary>
    private static byte[] FictitiousPdf(params string[] lines)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        var y = 780.0;
        foreach (var line in lines)
        {
            page.AddText(line, 10, new PdfPoint(40, y), font);
            y -= 18;
        }

        return builder.Build();
    }

    private static byte[] UtilityBill(string line, string docNumber = "000123456") => FictitiousPdf(
        "COMPANHIA DE AGUA FICTICIA - CNPJ 11.222.333/0001-81",
        "Mes de referencia: 12/2026",
        $"No do documento: {docNumber}",
        "Vencimento: 15/01/2027",
        "TOTAL A PAGAR R$ 110,40",
        $"{line[..12]} {line[12..24]} {line[24..36]} {line[36..]}");

    private static async Task<IReadOnlyList<InvoiceEventDto>> EventsAsync(Session s, Guid invoiceId) =>
        await s.GetJsonAsync<List<InvoiceEventDto>>($"/api/v1/invoices/{invoiceId}/events");

    private async Task<ImportDetailDto> DetailAsync(Session s, Guid id) => await s.GetJsonAsync<ImportDetailDto>($"/api/v1/imports/{id}");

    [Fact]
    public async Task Upload_proposes_fields_in_the_draft_without_confirming()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var line = SyntheticCodes.UtilityLine(110.40m);

        var import = await s.ReadAsync<ImportDto>(await s.UploadAsync("/api/v1/imports", UtilityBill(line), "agua-dezembro.pdf"));
        Assert.Equal(ImportStatus.REVISAO, import.Status);
        Assert.Equal(ExtractionStatus.PENDENTE, import.Extraction?.Status);

        await factory.Jobs.DrainAsync(Lease, default);

        var detail = await DetailAsync(s, import.Id);
        var extraction = detail.Import.Extraction!;
        Assert.Equal(ExtractionStatus.CONCLUIDA, extraction.Status);
        Assert.False(extraction.UsedOcr);
        var amount = extraction.Fields.Single(f => f.Name == ExtractedFieldNames.Amount);
        Assert.Equal(("110.40", FieldConfidence.ALTA), (amount.Value, amount.Confidence));

        var draft = detail.Draft!;
        Assert.Equal(InvoiceState.RASCUNHO, draft.State);
        Assert.Equal("110.40", draft.Amount);
        Assert.Equal(new DateOnly(2027, 1, 15), draft.DueDate);
        Assert.Equal("2026-12", draft.Competence);
        Assert.Equal("000123456", draft.ExternalDocumentNumber);
        Assert.NotNull(draft.PaymentLineMasked);
        Assert.Contains(await EventsAsync(s, draft.Id), e => e.EventType == EventTypes.FieldsExtracted);

        // Nada entra no total antes da revisão (CT-23d), e o snapshot não guarda o código em claro.
        Assert.Equal("0.00", (await s.GetJsonAsync<DashboardDto>("/api/v1/dashboard?month=2026-12")).Total);
        await using (var db = factory.CreateSystemContext())
        {
            var stored = await db.Imports.AsNoTracking().SingleAsync(i => i.Id == import.Id);
            Assert.DoesNotContain(line, stored.ExtractedFields!, StringComparison.Ordinal);
        }

        // O titular confirma com os campos revisados. Como a tela, deixa o código em branco:
        // o código lido do documento (só visível mascarado) é mantido.
        var confirmed = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/imports/{import.Id}/confirm", new
        {
            residenceId = setup.ResidenceId,
            supplierId = setup.SupplierId,
            categoryId = setup.CategoryId,
            description = "Água dezembro",
            competence = draft.Competence,
            dueDate = draft.DueDate,
            amount = draft.Amount,
            externalDocumentNumber = draft.ExternalDocumentNumber,
        });
        Assert.Equal(InvoiceState.ABERTA, confirmed.State);
        Assert.Equal("110.40", confirmed.Amount);
        Assert.Equal(draft.PaymentLineMasked, confirmed.PaymentLineMasked);
    }

    [Fact]
    public async Task Values_typed_by_the_owner_are_kept_and_retry_is_idempotent()
    {
        var s = await factory.RegisterAsync();
        var import = await s.ReadAsync<ImportDto>(await s.UploadAsync("/api/v1/imports", UtilityBill(SyntheticCodes.UtilityLine(110.40m), "000777"), "agua.pdf"));

        // O titular digita um valor antes do job rodar: a extração não sobrescreve.
        var before = (await DetailAsync(s, import.Id)).Draft!;
        await (await s.PatchAsync($"/api/v1/invoices/{before.Id}", new { description = "Água", amount = "999.00", rowVersion = before.RowVersion })).EnsureStatusAsync(HttpStatusCode.OK);

        await factory.Jobs.DrainAsync(Lease, default);
        var after = (await DetailAsync(s, import.Id)).Draft!;
        Assert.Equal("999.00", after.Amount);
        Assert.Equal(new DateOnly(2027, 1, 15), after.DueDate);

        // Reprocessar não muda nada nem registra novo evento.
        var retryResponse = await s.PostAsync($"/api/v1/imports/{import.Id}/retry");
        Assert.Equal(HttpStatusCode.Accepted, retryResponse.StatusCode);
        var retried = await s.ReadAsync<ImportDto>(retryResponse);
        Assert.Equal(ExtractionStatus.PENDENTE, retried.Extraction?.Status);
        await factory.Jobs.DrainAsync(Lease, default);
        var detail = await DetailAsync(s, import.Id);
        Assert.Equal(ExtractionStatus.CONCLUIDA, detail.Import.Extraction?.Status);
        Assert.Single(await EventsAsync(s, detail.Draft!.Id), e => e.EventType == EventTypes.FieldsExtracted);
        Assert.Equal("999.00", detail.Draft.Amount);

        // Pedir para remover o código lido o descarta na confirmação.
        var setup = await Setup.CreateAsync(s);
        var confirmed = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/imports/{import.Id}/confirm", new
        {
            residenceId = setup.ResidenceId,
            supplierId = setup.SupplierId,
            categoryId = setup.CategoryId,
            description = "Água",
            competence = "2026-12",
            dueDate = new DateOnly(2027, 1, 15),
            amount = "999.00",
            clearPaymentLine = true,
        });
        Assert.Null(confirmed.PaymentLineMasked);

        // Outro titular não reprocessa importação alheia.
        var other = await factory.RegisterAsync();
        await (await other.PostAsync($"/api/v1/imports/{import.Id}/retry")).EnsureStatusAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Unreadable_pdf_stays_in_review_with_a_reason_and_does_not_block_the_queue()
    {
        var s = await factory.RegisterAsync();
        var broken = await s.ReadAsync<ImportDto>(await s.UploadAsync("/api/v1/imports", "%PDF-1.7\nisto nao e um pdf valido\n%%EOF"u8.ToArray(), "quebrado.pdf"));
        var good = await s.ReadAsync<ImportDto>(await s.UploadAsync("/api/v1/imports", UtilityBill(SyntheticCodes.UtilityLine(55.10m), "000888"), "boa.pdf"));
        var empty = await s.ReadAsync<ImportDto>(await s.UploadAsync("/api/v1/imports", FictitiousPdf(" "), "vazio.pdf"));

        await factory.Jobs.DrainAsync(Lease, default);

        var brokenDetail = await DetailAsync(s, broken.Id);
        Assert.Equal(ImportStatus.REVISAO, brokenDetail.Import.Status);
        Assert.Equal(ExtractionStatus.ILEGIVEL, brokenDetail.Import.Extraction?.Status);
        Assert.Empty(brokenDetail.Import.Extraction!.Fields);

        // Sem camada de texto e OCR desligado (padrão): segue para preenchimento manual.
        Assert.Equal(ExtractionStatus.SEM_TEXTO, (await DetailAsync(s, empty.Id)).Import.Extraction?.Status);

        Assert.Equal("55.10", (await DetailAsync(s, good.Id)).Draft!.Amount);
    }
}
