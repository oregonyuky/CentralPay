using System.Net;
using System.Text.Json;
using CentralPay.Application.Dashboard;
using CentralPay.Application.Documents;
using CentralPay.Application.Invoices;
using CentralPay.Application.Common;
using CentralPay.Domain;
using CentralPay.IntegrationTests.Infrastructure;
using CentralPay.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.IntegrationTests;

[Collection("api")]
public class InvoiceFlowTests(ApiFactory factory)
{
    private static async Task<InvoiceDetailDto> CreateOpenAsync(Session s, Setup setup, decimal amount = 300m, string due = "2026-12-23", string? paymentLine = null, string? pix = null, string? doc = null, string description = "Energia elétrica - dezembro")
    {
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(amount, due: due, paymentLine: paymentLine, pix: pix, documentNumber: doc, description: description));
        return await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{draft.Id}/confirm", new { acknowledgeDuplicates = true });
    }

    private static async Task<DashboardDto> DashboardAsync(Session s, string month = "2026-12") => await s.GetJsonAsync<DashboardDto>($"/api/v1/dashboard?month={month}");

    // CT-03: R$ 300,00 válido vira ABERTA; zero, negativo ou data inválida geram erro de campo sem efeito.
    [Fact]
    public async Task Confirm_valid_invoice_and_reject_invalid_fields()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice());
        Assert.Equal(InvoiceState.RASCUNHO, draft.State);
        Assert.Equal("0.00", (await DashboardAsync(s)).Total);

        var open = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{draft.Id}/confirm", new { });
        Assert.Equal(InvoiceState.ABERTA, open.State);
        Assert.Equal("300.00", open.Amount);
        Assert.Equal("300.00", (await DashboardAsync(s)).Total);

        foreach (var amount in new[] { "0", "-10.00", "abc" })
        {
            var body = new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "x", competence = "2026-12", dueDate = "2026-12-23", amount };
            var p = await (await s.PostAsync("/api/v1/invoices", body)).ProblemAsync(HttpStatusCode.BadRequest);
            Assert.True(p.GetProperty("fieldErrors").TryGetProperty("amount", out _), amount);
        }

        var badDate = await s.PostAsync("/api/v1/invoices", new { residenceId = setup.ResidenceId, description = "x", competence = "2026-12", dueDate = "2026-02-30", amount = "10.00" });
        Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
        var badCompetence = await (await s.PostAsync("/api/v1/invoices", new { description = "x", competence = "2026-13" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(badCompetence.GetProperty("fieldErrors").TryGetProperty("competence", out _));

        // Cliente não define estado quitado, titular nem origem externa.
        var forged = await (await s.PostAsync("/api/v1/invoices", new { description = "x", state = "QUITADA_INFORMADA", source = "PROVIDER" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(forged.GetProperty("fieldErrors").TryGetProperty("state", out _));

        // Confirmar rascunho incompleto: 400 com campos faltantes, continua rascunho.
        var incomplete = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", new { description = "Incompleta" });
        var missing = await (await s.PostAsync($"/api/v1/invoices/{incomplete.Id}/confirm", new { })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(missing.GetProperty("fieldErrors").TryGetProperty("dueDate", out _));
        Assert.Equal(InvoiceState.RASCUNHO, (await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{incomplete.Id}")).State);
        Assert.Equal("300.00", (await DashboardAsync(s)).Total);
    }

    // CT-04: 45 contas, 20 por página, filtros consistentes.
    [Fact]
    public async Task List_paginates_and_filters_on_server()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        await using (var db = factory.CreateSystemContext())
        {
            for (var i = 0; i < 45; i++)
            {
                var inv = CentralPay.Domain.Entities.Invoice.CreateDraft(
                    s.UserId,
                    new CentralPay.Domain.Entities.InvoiceFields(setup.ResidenceId, setup.SupplierId, setup.CategoryId, $"Conta {i:D2}", new DateOnly(2026, i < 30 ? 12 : 11, 1), null, new DateOnly(2026, i < 30 ? 12 : 11, 10), 10m + i, null, null, null, null),
                    InvoiceSource.MANUAL);
                inv.Confirm(factory.Clock.UtcNow);
                db.Invoices.Add(inv);
            }

            await db.SaveChangesAsync();
        }

        var page1 = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices");
        Assert.Equal(20, page1.Items.Count);
        Assert.Equal(45, page1.TotalItems);
        Assert.Equal(3, page1.TotalPages);
        var page3 = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?page=3");
        Assert.Equal(5, page3.Items.Count);

        var dec = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>($"/api/v1/invoices?month=2026-12&residenceId={setup.ResidenceId}&state=ABERTA&pageSize=100");
        Assert.Equal(30, dec.TotalItems);
        Assert.Equal(30, dec.Items.Count);

        var capped = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?pageSize=1000");
        Assert.Equal(100, capped.PageSize);

        var byAmount = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?sort=amount&direction=desc&pageSize=1");
        Assert.Equal("54.00", byAmount.Items[0].Amount);

        var search = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?q=conta%2007");
        Assert.Single(search.Items);
        var bySupplier = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?q=energia&pageSize=1");
        Assert.Equal(45, bySupplier.TotalItems);

        await (await s.GetAsync("/api/v1/invoices?view=invalida")).EnsureStatusAsync(HttpStatusCode.BadRequest);
    }

    // CT-05: dois editores leem a mesma versão; o segundo recebe conflito.
    [Fact]
    public async Task Concurrent_edit_returns_conflict()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var invoice = await CreateOpenAsync(s, setup);
        var body = new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Primeira edição", competence = "2026-12", dueDate = "2026-12-23", amount = "300.00", rowVersion = invoice.RowVersion };
        await (await s.PatchAsync($"/api/v1/invoices/{invoice.Id}", body)).EnsureStatusAsync(HttpStatusCode.OK);
        var conflict = await (await s.PatchAsync($"/api/v1/invoices/{invoice.Id}", body with { description = "Segunda edição" })).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("CONFLITO_CONCORRENCIA", conflict.Code());
        Assert.Equal("Primeira edição", (await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}")).Description);

        // Alterar valor de fatura aberta exige motivo e gera evento com valores (RN-10, CT-29).
        var current = await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}");
        var noReason = await (await s.PatchAsync($"/api/v1/invoices/{invoice.Id}", body with { amount = "315.00", rowVersion = current.RowVersion, description = "Primeira edição" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(noReason.GetProperty("fieldErrors").TryGetProperty("reason", out _));
        var withReason = new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Primeira edição", competence = "2026-12", dueDate = "2026-12-23", amount = "315.00", rowVersion = current.RowVersion, reason = "Juros de atraso" };
        await (await s.PatchAsync($"/api/v1/invoices/{invoice.Id}", withReason)).EnsureStatusAsync(HttpStatusCode.OK);
        var events = await s.GetJsonAsync<List<InvoiceEventDto>>($"/api/v1/invoices/{invoice.Id}/events");
        var change = events.Last(e => e.EventType == EventTypes.Updated);
        Assert.Equal("Juros de atraso", change.Reason);
        Assert.Contains("315.00", change.Metadata, StringComparison.Ordinal);
    }

    // CT-06: cancelar com motivo preserva histórico e reduz total; sem motivo rejeita.
    [Fact]
    public async Task Cancel_requires_reason_and_removes_from_totals()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var invoice = await CreateOpenAsync(s, setup);
        Assert.Equal("300.00", (await DashboardAsync(s)).Total);

        var noReason = await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/cancel", new { reason = "" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("MOTIVO_OBRIGATORIO", noReason.Code());

        var cancelled = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}/cancel", new { reason = "Cobrança indevida" });
        Assert.Equal(InvoiceState.CANCELADA, cancelled.State);
        Assert.Equal("0.00", (await DashboardAsync(s)).Total);
        var events = await s.GetJsonAsync<List<InvoiceEventDto>>($"/api/v1/invoices/{invoice.Id}/events");
        Assert.Equal(new[] { EventTypes.Created, EventTypes.Confirmed, EventTypes.Cancelled }, events.Select(e => e.EventType).Where(e => e != EventTypes.DuplicateAcknowledged).ToArray());
        var canceledList = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?view=canceladas");
        Assert.Single(canceledList.Items);
    }

    // CT-07 via API: situação derivada da data local; quitada nunca atrasada.
    [Fact]
    public async Task Due_status_reflects_local_date()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var yesterday = await CreateOpenAsync(s, setup, 10m, "2026-12-19", description: "Ontem");
        var today = await CreateOpenAsync(s, setup, 11m, "2026-12-20", description: "Hoje");
        var tomorrow = await CreateOpenAsync(s, setup, 12m, "2026-12-21", description: "Amanhã");
        Assert.Equal(DueStatus.ATRASADA, yesterday.DueStatus);
        Assert.Equal(DueStatus.VENCE_HOJE, today.DueStatus);
        Assert.Equal(DueStatus.EM_DIA, tomorrow.DueStatus);

        await s.PostJsonAsync<PaymentRecordDto>($"/api/v1/invoices/{yesterday.Id}/payments/manual", new { amount = "10.00", paidOn = "2026-12-20", method = "PIX" });
        Assert.Equal(DueStatus.NAO_APLICAVEL, (await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{yesterday.Id}")).DueStatus);

        var d = await DashboardAsync(s);
        Assert.Equal(0, d.OverdueCount);
        Assert.Equal(1, d.DueTodayCount);
        var overdue = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?dueStatus=ATRASADA");
        Assert.Empty(overdue.Items);
    }

    // CT-10: mesmo documento/origem é duplicado; semelhante não é eliminado e pode ser confirmado após revisão.
    [Fact]
    public async Task Duplicate_detection_blocks_exact_and_warns_similar()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var line = SyntheticCodes.UtilityLine(300m);
        await CreateOpenAsync(s, setup, paymentLine: line, doc: "NF-123");

        var similar = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice());
        var warn = await (await s.PostAsync($"/api/v1/invoices/{similar.Id}/confirm", new { })).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("POSSIVEL_DUPLICIDADE", warn.Code());
        Assert.Equal(1, warn.GetProperty("details").GetArrayLength());
        Assert.Equal(InvoiceState.RASCUNHO, (await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{similar.Id}")).State);
        var acknowledged = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{similar.Id}/confirm", new { acknowledgeDuplicates = true });
        Assert.Equal(InvoiceState.ABERTA, acknowledged.State);

        var exact = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(paymentLine: line));
        var block = await (await s.PostAsync($"/api/v1/invoices/{exact.Id}/confirm", new { acknowledgeDuplicates = true })).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("DUPLICIDADE_EXATA", block.Code());

        var sameDoc = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(500m, due: "2026-12-28", documentNumber: "NF-123"));
        Assert.Equal("DUPLICIDADE_EXATA", (await (await s.PostAsync($"/api/v1/invoices/{sameDoc.Id}/confirm", new { acknowledgeDuplicates = true })).ProblemAsync(HttpStatusCode.Conflict)).Code());

        // Nada foi apagado ou mesclado.
        var all = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?view=todas");
        Assert.Equal(4, all.TotalItems);
    }

    // CT-11/12: upload inválido rejeitado; upload cria rascunho fora do total; confirmação soma uma vez; repetido é detectado.
    [Fact]
    public async Task Import_creates_draft_and_confirmation_counts_once()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var pdf = "%PDF-1.4\nfatura ficticia\n%%EOF"u8.ToArray();

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await s.UploadAsync("/api/v1/imports", "MZfake"u8.ToArray(), "fatura.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await s.UploadAsync("/api/v1/imports", pdf, "fatura.exe")).StatusCode);
        var big = new byte[1_100_000];
        "%PDF-"u8.CopyTo(big);
        var tooBig = await s.UploadAsync("/api/v1/imports", big, "grande.pdf");
        Assert.True(tooBig.StatusCode is HttpStatusCode.RequestEntityTooLarge, $"recebido {(int)tooBig.StatusCode}");

        var import = await s.ReadAsync<ImportDto>(await s.UploadAsync("/api/v1/imports", pdf, "fatura-dezembro.pdf"));
        Assert.Equal(ImportStatus.REVISAO, import.Status);
        Assert.Equal(InvoiceState.RASCUNHO, import.InvoiceState);
        Assert.Equal("0.00", (await DashboardAsync(s)).Total);

        var again = await (await s.UploadAsync("/api/v1/imports", pdf, "copia.pdf")).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("DOCUMENTO_DUPLICADO", again.Code());

        var confirm = new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Energia importada", competence = "2026-12", dueDate = "2026-12-23", amount = "300.00" };
        var invoice = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/imports/{import.Id}/confirm", confirm);
        Assert.Equal(InvoiceState.ABERTA, invoice.State);
        Assert.Single(invoice.Documents);
        Assert.Equal("300.00", (await DashboardAsync(s)).Total);

        await (await s.PostAsync($"/api/v1/imports/{import.Id}/confirm", confirm)).EnsureStatusAsync(HttpStatusCode.Conflict);
        Assert.Equal("300.00", (await DashboardAsync(s)).Total);

        // Download autorizado devolve o mesmo conteúdo.
        var bytes = await (await s.GetAsync($"/api/v1/documents/{invoice.Documents[0].Id}/download")).Content.ReadAsByteArrayAsync();
        Assert.Equal(pdf, bytes);
    }

    // CT-13: código inválido não pode ser copiado; válido mostra aviso de conferência.
    [Fact]
    public async Task Payment_options_validate_codes_before_copy()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var line = SyntheticCodes.BankLine(300m);
        var pix = SyntheticCodes.Pix(310m);
        var invoice = await CreateOpenAsync(s, setup, paymentLine: line, pix: pix);
        Assert.DoesNotContain(line, JsonSerializer.Serialize(invoice), StringComparison.Ordinal);

        var options = await s.GetJsonAsync<PaymentOptionsDto>($"/api/v1/invoices/{invoice.Id}/payment-options");
        Assert.True(options.PaymentLine.Valid);
        Assert.True(options.PaymentLine.AmountMatches);
        Assert.False(options.Pix.AmountMatches);
        Assert.NotEmpty(options.Warnings);

        var revealed = await s.PostJsonAsync<RevealCodeResponse>($"/api/v1/invoices/{invoice.Id}/payment-code/reveal", new { kind = "BOLETO" });
        Assert.Equal(line, revealed.Code);
        Assert.Equal("300.00", revealed.ExpectedAmount);
        Assert.NotEmpty(revealed.Warning);

        // Código inválido inserido diretamente no banco (ex.: dado legado) é bloqueado na cópia.
        await using (var db = factory.CreateSystemContext())
        {
            var entity = await db.Invoices.FirstAsync(i => i.Id == invoice.Id);
            db.Entry(entity).Property(i => i.PaymentLine).CurrentValue = line[..^1] + (line[^1] == '0' ? '1' : '0');
            await db.SaveChangesAsync();
        }

        var blocked = await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payment-code/reveal", new { kind = "BOLETO" })).ProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("CODIGO_INVALIDO", blocked.Code());
        Assert.False((await s.GetJsonAsync<PaymentOptionsDto>($"/api/v1/invoices/{invoice.Id}/payment-options")).PaymentLine.Valid);

        // Evento de cópia não expõe o código (CT-29).
        var events = await s.GetJsonAsync<List<InvoiceEventDto>>($"/api/v1/invoices/{invoice.Id}/events");
        Assert.Contains(events, e => e.EventType == EventTypes.PaymentCodeCopied);
        Assert.DoesNotContain(events, e => e.Metadata.Contains(line[..20], StringComparison.Ordinal));

        // Persistido criptografado: a coluna não contém o texto em claro.
        await using var check = factory.CreateSystemContext();
        var rawColumn = await check.Database.SqlQueryRaw<string>("SELECT pix_payload AS \"Value\" FROM invoices WHERE id = {0}", invoice.Id).SingleAsync();
        Assert.DoesNotContain("br.gov.bcb.pix", rawColumn, StringComparison.Ordinal);
    }

    // CT-14/15/16: pagamento informado, proteção contra duplicidade, correção com histórico.
    [Fact]
    public async Task Manual_payment_lifecycle_with_idempotency_and_concurrency()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var invoice = await CreateOpenAsync(s, setup);

        var divergent = await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/manual", new { amount = "299.00", paidOn = "2026-12-20", method = "PIX" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("VALOR_DIVERGENTE", divergent.Code());
        var future = await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/manual", new { amount = "300.00", paidOn = "2026-12-25", method = "PIX" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(future.GetProperty("fieldErrors").TryGetProperty("paidOn", out _));

        // Duas requisições concorrentes: no máximo um registro ativo.
        var body = new { amount = "300.00", paidOn = "2026-12-20", method = "BOLETO" };
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/manual", body)));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        var paid = await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}");
        Assert.Equal(InvoiceState.QUITADA_INFORMADA, paid.State);
        Assert.Equal("Pagamento informado", paid.ActivePayment!.Label);
        var d = await DashboardAsync(s);
        Assert.Equal(("300.00", "300.00", "0.00"), (d.Total, d.Paid, d.Pending));

        // Correção exige motivo; volta a ABERTA e reverte totais, preservando o registro anterior.
        var noReason = await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/{paid.ActivePayment.Id}/reverse-record", new { reason = "" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("MOTIVO_OBRIGATORIO", noReason.Code());
        await s.PostJsonAsync<PaymentRecordDto>($"/api/v1/invoices/{invoice.Id}/payments/{paid.ActivePayment.Id}/reverse-record", new { reason = "Pagamento não foi concluído" });
        var reopened = await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}");
        Assert.Equal(InvoiceState.ABERTA, reopened.State);
        Assert.Null(reopened.ActivePayment);
        Assert.Single(reopened.Payments);
        Assert.Equal(PaymentRecordState.REVERSED, reopened.Payments[0].State);
        d = await DashboardAsync(s);
        Assert.Equal(("300.00", "0.00", "300.00"), (d.Total, d.Paid, d.Pending));

        // Idempotency-Key: mesma chave e conteúdo devolvem o mesmo resultado; conteúdo diferente gera conflito.
        var key = Guid.NewGuid().ToString();
        var first = await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/manual", body, key);
        await first.EnsureStatusAsync(HttpStatusCode.Created);
        var replay = await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/manual", body, key);
        await replay.EnsureStatusAsync(HttpStatusCode.Created);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var other = await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/payments/manual", body with { method = "PIX" }, key)).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("IDEMPOTENCIA_CONFLITO", other.Code());

        await using var db = factory.CreateSystemContext();
        Assert.Equal(1, await db.PaymentRecords.CountAsync(p => p.InvoiceId == invoice.Id && p.State == PaymentRecordState.ACTIVE));

        // Quitada não pode ser cancelada sem reverter (RN-11).
        Assert.Equal("FATURA_QUITADA", (await (await s.PostAsync($"/api/v1/invoices/{invoice.Id}/cancel", new { reason = "teste" })).ProblemAsync(HttpStatusCode.UnprocessableEntity)).Code());
    }

    // CT-17: cenário 7.3 → total 1.680,40; pago 150,00; pendente 1.530,40; previsões/canceladas não alteram.
    [Fact]
    public async Task Dashboard_matches_reference_scenario()
    {
        var s = await factory.RegisterAsync();
        await using (var db = factory.CreateSystemContext())
        {
            // O cadastro já criou categorias; o seed usa um titular novo para reproduzir o cenário exatamente.
            await db.Categories.Where(c => c.OwnerUserId == s.UserId).ExecuteDeleteAsync();
            await db.NotificationPreferences.Where(c => c.OwnerUserId == s.UserId).ExecuteDeleteAsync();
            await CentralPay.Api.DemoSeeder.SeedDataAsync(db, s.UserId, new DateOnly(2026, 12, 20), factory.Clock.UtcNow);
        }

        var d = await DashboardAsync(s);
        Assert.Equal("1680.40", d.Total);
        Assert.Equal("150.00", d.Paid);
        Assert.Equal("1530.40", d.Pending);
        Assert.Equal(5, d.EffectiveCount);
        Assert.Contains(d.ByCategory, c => c.Name == "Aluguel" && c.Total == "1000.00");

        // Previsão e cancelada não alteram os totais.
        var setup = await Setup.CreateAsync(s, "Gás Fictício", "Gás");
        await s.PostJsonAsync<JsonElement>("/api/v1/recurrences", new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Gás", nominalDueDay = 12, amountType = "FIXO", fixedAmount = "80.00", startMonth = "2026-12" });
        var toCancel = await CreateOpenAsync(s, setup, 999m, description: "Cancelar");
        await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{toCancel.Id}/cancel", new { reason = "Teste de totais" });

        d = await DashboardAsync(s);
        Assert.Equal(("1680.40", "150.00", "1530.40"), (d.Total, d.Paid, d.Pending));
        Assert.Equal(1, d.Forecasts.Count);
        Assert.Equal("80.00", d.Forecasts.KnownTotal);
        Assert.Equal(6, d.Evolution.Count);
        Assert.Equal("1680.40", d.Evolution[^1].Total);

        var calendar = await s.GetJsonAsync<CalendarDto>("/api/v1/calendar?month=2026-12");
        Assert.Contains(calendar.Days, day => day.Date == new DateOnly(2026, 12, 5) && day.Total == "1000.00");
    }

    // CT-21: arquivados não aceitam novos vínculos, mas o histórico permanece legível.
    [Fact]
    public async Task Archived_supplier_and_category_keep_history()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var invoice = await CreateOpenAsync(s, setup);
        await s.PostJsonAsync<JsonElement>($"/api/v1/suppliers/{setup.SupplierId}/archive");
        await s.PostJsonAsync<JsonElement>($"/api/v1/categories/{setup.CategoryId}/archive");

        var activeSuppliers = await s.GetJsonAsync<List<JsonElement>>("/api/v1/suppliers");
        Assert.DoesNotContain(activeSuppliers, x => x.GetProperty("id").GetGuid() == setup.SupplierId);
        var p = await (await s.PostAsync("/api/v1/invoices", setup.Invoice())).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(p.GetProperty("fieldErrors").TryGetProperty("supplierId", out _));
        Assert.True(p.GetProperty("fieldErrors").TryGetProperty("categoryId", out _));

        var detail = await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{invoice.Id}");
        Assert.Equal("Companhia de Energia Fictícia", detail.SupplierName);
        var filtered = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>($"/api/v1/invoices?supplierId={setup.SupplierId}");
        Assert.Single(filtered.Items);

        // Edição da fatura existente continua possível com o vínculo antigo.
        var body = new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Editada", competence = "2026-12", dueDate = "2026-12-23", amount = "300.00", rowVersion = detail.RowVersion };
        await (await s.PatchAsync($"/api/v1/invoices/{invoice.Id}", body)).EnsureStatusAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Documents_attach_download_and_protect_evidence()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var invoice = await CreateOpenAsync(s, setup);
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
        var receipt = await s.ReadAsync<DocumentDto>(await s.UploadAsync($"/api/v1/invoices/{invoice.Id}/documents", png, "comprovante.png", "RECEIPT"));
        await s.PostJsonAsync<PaymentRecordDto>($"/api/v1/invoices/{invoice.Id}/payments/manual", new { amount = "300.00", paidOn = "2026-12-20", method = "PIX", evidenceDocumentId = receipt.Id });

        var inUse = await (await s.DeleteAsync($"/api/v1/documents/{receipt.Id}")).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("DOCUMENTO_EM_USO", inUse.Code());

        var download = await s.GetAsync($"/api/v1/documents/{receipt.Id}/download");
        Assert.Equal("image/png", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
    }
}
