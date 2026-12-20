using System.Net;
using System.Text;
using System.Text.Json;
using CentralPay.Application.Common;
using CentralPay.Application.Invoices;
using CentralPay.Application.Notifications;
using CentralPay.Application.Privacy;
using CentralPay.Application.Recurrences;
using CentralPay.Domain;
using CentralPay.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.IntegrationTests;

[Collection("api")]
public class JobsAndPrivacyTests(ApiFactory factory)
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    private async Task WithClockAsync(DateTimeOffset at, Func<Task> action)
    {
        var original = factory.Clock.UtcNow;
        factory.Clock.UtcNow = at;
        try
        {
            await action();
        }
        finally
        {
            factory.Clock.UtcNow = original;
        }
    }

    // CT-08: regra dia 31 gera 28/02/2027 e 31/03/2027; repetição do job não duplica.
    [Fact]
    public async Task Recurrence_generation_is_idempotent_and_clamps_day()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s, "Imobiliária Fictícia", "Aluguel");
        var rule = await s.PostJsonAsync<RecurrenceDto>("/api/v1/recurrences", new
        {
            residenceId = setup.ResidenceId,
            supplierId = setup.SupplierId,
            categoryId = setup.CategoryId,
            description = "Aluguel",
            nominalDueDay = 31,
            amountType = "FIXO",
            fixedAmount = "1000.00",
            startMonth = "2027-02",
        });
        Assert.Equal(0, rule.GeneratedCount); // competência inicial ainda não chegou

        // 10/03/2027 em São Paulo: gera fevereiro e março, uma única vez mesmo executando o job várias vezes.
        await WithClockAsync(new DateTimeOffset(2027, 3, 10, 15, 0, 0, TimeSpan.Zero), async () =>
        {
            for (var i = 0; i < 3; i++)
            {
                await factory.Jobs.ScheduleRecurringAsync(default);
                await factory.Jobs.DrainAsync(Lease, default);
            }

            await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => factory.Resolve<RecurrenceGenerator>().GenerateForRuleAsync(rule.Id, new DateOnly(2027, 3, 10), default)));
        });

        await using var db = factory.CreateSystemContext();
        var generated = await db.Invoices.Where(i => i.RecurringRuleId == rule.Id).OrderBy(i => i.Competence).ToListAsync();
        Assert.Equal(2, generated.Count);
        Assert.Equal(new DateOnly(2027, 2, 28), generated[0].DueDate);
        Assert.Equal(new DateOnly(2027, 3, 31), generated[1].DueDate);
        Assert.All(generated, i => Assert.Equal(InvoiceState.PREVISTA, i.State));
        Assert.All(generated, i => Assert.Null(i.PaymentLine));

        // Ano bissexto: fevereiro/2028 vence dia 29.
        await WithClockAsync(new DateTimeOffset(2028, 2, 5, 15, 0, 0, TimeSpan.Zero), () => factory.Resolve<RecurrenceGenerator>().GenerateForRuleAsync(rule.Id, new DateOnly(2028, 2, 5), default));
        var feb2028 = await db.Invoices.AsNoTracking().SingleAsync(i => i.RecurringRuleId == rule.Id && i.Competence == new DateOnly(2028, 2, 1));
        Assert.Equal(new DateOnly(2028, 2, 29), feb2028.DueDate);

        // Editar o modelo afeta somente gerações futuras.
        await s.PatchAsync($"/api/v1/recurrences/{rule.Id}", new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Aluguel reajustado", nominalDueDay = 5, amountType = "FIXO", fixedAmount = "1100.00" });
        var feb2027 = await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == generated[0].Id);
        Assert.Equal(1000m, feb2027.Amount);
        Assert.Equal("Aluguel", feb2027.Description);
    }

    // CT-09: previsão variável sem valor fica fora do total; após revisão vira ABERTA.
    [Fact]
    public async Task Variable_forecast_requires_review_before_totals()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        await s.PostJsonAsync<RecurrenceDto>("/api/v1/recurrences", new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Energia", nominalDueDay = 15, amountType = "VARIAVEL", startMonth = "2026-12" });

        var forecasts = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?view=previsoes");
        var forecast = Assert.Single(forecasts.Items);
        Assert.Null(forecast.Amount);
        Assert.Equal(new DateOnly(2026, 12, 15), forecast.DueDate);
        Assert.Equal("0.00", (await s.GetJsonAsync<CentralPay.Application.Dashboard.DashboardDto>("/api/v1/dashboard?month=2026-12")).Total);

        var noValue = await (await s.PostAsync($"/api/v1/invoices/{forecast.Id}/confirm", new { })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(noValue.GetProperty("fieldErrors").TryGetProperty("amount", out _));

        var detail = await s.GetJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{forecast.Id}");
        await (await s.PatchAsync($"/api/v1/invoices/{forecast.Id}", new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Energia", competence = "2026-12", dueDate = "2026-12-15", amount = "287.33", rowVersion = detail.RowVersion })).EnsureStatusAsync(HttpStatusCode.OK);
        var open = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{forecast.Id}/confirm", new { });
        Assert.Equal(InvoiceState.ABERTA, open.State);
        Assert.Equal("287.33", (await s.GetJsonAsync<CentralPay.Application.Dashboard.DashboardDto>("/api/v1/dashboard?month=2026-12")).Total);
    }

    // RN-15: importação associada à previsão preenche a previsão, sem contar duas vezes.
    [Fact]
    public async Task Import_linked_to_forecast_fills_it_once()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        await s.PostJsonAsync<RecurrenceDto>("/api/v1/recurrences", new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Energia", nominalDueDay = 15, amountType = "VARIAVEL", startMonth = "2026-12" });
        var forecast = (await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?view=previsoes")).Items.Single();

        var pdf = Encoding.ASCII.GetBytes($"%PDF-1.4\n{Guid.NewGuid()}\n%%EOF");
        var import = await s.ReadAsync<CentralPay.Application.Documents.ImportDto>(await s.UploadAsync("/api/v1/imports", pdf, "energia.pdf"));
        var detail = await s.GetJsonAsync<CentralPay.Application.Documents.ImportDetailDto>($"/api/v1/imports/{import.Id}");
        Assert.Contains(detail.Forecasts, f => f.Id == forecast.Id);

        var confirmed = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/imports/{import.Id}/confirm", new
        {
            residenceId = setup.ResidenceId,
            supplierId = setup.SupplierId,
            categoryId = setup.CategoryId,
            description = "Energia - dezembro",
            competence = "2026-12",
            dueDate = "2026-12-15",
            amount = "301.10",
            forecastInvoiceId = forecast.Id,
        });
        Assert.Equal(forecast.Id, confirmed.Id);
        Assert.Equal(InvoiceState.ABERTA, confirmed.State);
        Assert.Single(confirmed.Documents);

        var all = await s.GetJsonAsync<PagedResult<InvoiceListItemDto>>("/api/v1/invoices?view=todas");
        Assert.Single(all.Items);
        Assert.Equal("301.10", (await s.GetJsonAsync<CentralPay.Application.Dashboard.DashboardDto>("/api/v1/dashboard?month=2026-12")).Total);
    }

    // CT-18: jobs de alerta executados duas vezes não duplicam; quitar a conta encerra alertas futuros.
    [Fact]
    public async Task Alerts_are_deduplicated_and_stop_after_payment()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(due: "2026-12-23"));
        var invoice = await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{draft.Id}/confirm", new { });
        var other = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(50m, competence: "2026-11", due: "2026-12-23", description: "Sem confirmar"));
        Assert.Equal(InvoiceState.RASCUNHO, other.State);

        var generator = factory.Resolve<AlertGenerator>();
        Assert.Equal(1, await generator.RunForUserAsync(s.UserId, "America/Sao_Paulo", default)); // 3 dias antes
        Assert.Equal(0, await generator.RunForUserAsync(s.UserId, "America/Sao_Paulo", default));

        var list = await s.GetJsonAsync<NotificationListDto>("/api/v1/notifications");
        var n = Assert.Single(list.Page.Items);
        Assert.Equal(NotificationKind.VENCIMENTO_PROXIMO, n.Kind);
        Assert.Equal(1, list.UnreadCount);
        await (await s.PostAsync($"/api/v1/notifications/{n.Id}/read")).EnsureStatusAsync(HttpStatusCode.NoContent);
        Assert.Equal(0, (await s.GetJsonAsync<NotificationListDto>("/api/v1/notifications")).UnreadCount);

        await s.PostJsonAsync<PaymentRecordDto>($"/api/v1/invoices/{invoice.Id}/payments/manual", new { amount = "300.00", paidOn = "2026-12-20", method = "PIX" });

        // Dois dias depois (vence em 1 dia) e após o vencimento: nenhum alerta para conta quitada ou rascunho.
        await WithClockAsync(new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero), async () => Assert.Equal(0, await factory.Resolve<AlertGenerator>().RunForUserAsync(s.UserId, "America/Sao_Paulo", default)));
        await WithClockAsync(new DateTimeOffset(2026, 12, 26, 15, 0, 0, TimeSpan.Zero), async () => Assert.Equal(0, await factory.Resolve<AlertGenerator>().RunForUserAsync(s.UserId, "America/Sao_Paulo", default)));
    }

    [Fact]
    public async Task Overdue_alert_is_created_once_per_due_date()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(due: "2026-12-18"));
        await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{draft.Id}/confirm", new { });
        var gen = factory.Resolve<AlertGenerator>();
        Assert.Equal(1, await gen.RunForUserAsync(s.UserId, "America/Sao_Paulo", default));
        await WithClockAsync(factory.Clock.UtcNow.AddDays(1), async () => Assert.Equal(0, await factory.Resolve<AlertGenerator>().RunForUserAsync(s.UserId, "America/Sao_Paulo", default)));
        var list = await s.GetJsonAsync<NotificationListDto>("/api/v1/notifications");
        Assert.Equal(NotificationKind.ATRASO, Assert.Single(list.Page.Items).Kind);
    }

    // CT-19: CSV respeita filtro e titular; texto iniciado por fórmula é neutralizado.
    [Fact]
    public async Task Csv_export_neutralizes_formulas()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(description: "=HYPERLINK(\"http://x\")"));
        await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{draft.Id}/confirm", new { });
        await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(10m, competence: "2026-11", description: "Novembro"));

        var response = await s.GetAsync("/api/v1/reports/invoices.csv?month=2026-12");
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        var csv = await response.Content.ReadAsStringAsync();
        var lines = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("id;fornecedor;categoria", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"'=HYPERLINK(\"\"http://x\"\")\"", lines[1], StringComparison.Ordinal);
        Assert.Contains(";300,00;BRL;ABERTA;", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain("Novembro", csv, StringComparison.Ordinal);
    }

    // CT-20: exportação/exclusão exigem reautenticação; fluxo registra estado e respeita escopo.
    [Fact]
    public async Task Privacy_export_and_delete_require_reauthentication()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(description: "Para exportar"));
        await s.UploadAsync($"/api/v1/invoices/{draft.Id}/documents", Encoding.ASCII.GetBytes($"%PDF-1.4\n{Guid.NewGuid()}\n%%EOF"), "doc.pdf");

        var wrong = await (await s.PostAsync("/api/v1/privacy/requests", new { type = "EXPORT", password = "senha-errada-123" })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("REAUTENTICACAO_FALHOU", wrong.Code());

        var export = await s.ReadAsync<PrivacyRequestDto>(await s.PostAsync("/api/v1/privacy/requests", new { type = "EXPORT", password = s.Password }));
        Assert.Equal(PrivacyRequestStatus.SOLICITADA, export.Status);
        await factory.Jobs.DrainAsync(Lease, default);
        var requests = await s.GetJsonAsync<List<PrivacyRequestDto>>("/api/v1/privacy/requests");
        Assert.True(requests.Single().DownloadAvailable);
        var json = await (await s.GetAsync($"/api/v1/privacy/requests/{export.Id}/download")).Content.ReadAsStringAsync();
        Assert.Contains("Para exportar", json, StringComparison.Ordinal);
        Assert.Contains(s.Email, json, StringComparison.Ordinal);

        // Outro titular não baixa a exportação.
        var other = await factory.RegisterAsync();
        await (await other.GetAsync($"/api/v1/privacy/requests/{export.Id}/download")).EnsureStatusAsync(HttpStatusCode.NotFound);

        // Exclusão: confirmação textual + senha; sessão encerrada e dados removidos pelo worker.
        var noConfirm = await (await s.PostAsync("/api/v1/privacy/requests", new { type = "DELETE", password = s.Password })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(noConfirm.GetProperty("fieldErrors").TryGetProperty("confirmation", out _));
        await (await s.PostAsync("/api/v1/privacy/requests", new { type = "DELETE", password = s.Password, confirmation = "EXCLUIR" })).EnsureStatusAsync(HttpStatusCode.Accepted);
        await (await s.GetAsync("/api/v1/auth/me")).EnsureStatusAsync(HttpStatusCode.Unauthorized);

        await s.RefreshCsrfAsync();
        await (await s.PostAsync("/api/v1/auth/login", new { email = s.Email, password = s.Password })).EnsureStatusAsync(HttpStatusCode.Unauthorized);

        await factory.Jobs.DrainAsync(Lease, default);
        await using var db = factory.CreateSystemContext();
        Assert.False(await db.Users.AnyAsync(u => u.Id == s.UserId));
        Assert.False(await db.Invoices.AnyAsync(i => i.OwnerUserId == s.UserId));
        Assert.False(await db.Documents.AnyAsync(d => d.OwnerUserId == s.UserId));
        Assert.False(await db.AuthSessions.AnyAsync(a => a.UserId == s.UserId));
        Assert.True(await db.Users.AnyAsync(u => u.Id == other.UserId));
    }

    [Fact]
    public async Task Job_runner_retries_with_backoff_and_fails_definitively()
    {
        await using (var db = factory.CreateSystemContext())
        {
            db.Jobs.Add(new CentralPay.Domain.Entities.Job("tipo.desconhecido", "{}", $"teste:{Guid.NewGuid()}", factory.Clock.UtcNow, maxAttempts: 2));
            await db.SaveChangesAsync();
        }

        await factory.Jobs.DrainAsync(Lease, default);
        await using (var db = factory.CreateSystemContext())
        {
            var job = await db.Jobs.AsNoTracking().SingleAsync(j => j.Type == "tipo.desconhecido");
            Assert.Equal(JobStatus.PENDENTE, job.Status);
            Assert.Equal(1, job.Attempts);
            Assert.True(job.RunAt > factory.Clock.UtcNow);
        }

        await WithClockAsync(factory.Clock.UtcNow.AddHours(2), () => factory.Jobs.DrainAsync(Lease, default));
        await using (var db = factory.CreateSystemContext())
        {
            var job = await db.Jobs.AsNoTracking().SingleAsync(j => j.Type == "tipo.desconhecido");
            Assert.Equal(JobStatus.FALHA, job.Status);
            Assert.Equal("InvalidOperationException", job.LastErrorCode);
        }
    }
}
