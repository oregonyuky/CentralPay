using System.Net;
using System.Text.Json;
using CentralPay.Application.Documents;
using CentralPay.Application.Integrations;
using CentralPay.Application.Invoices;
using CentralPay.Application.Privacy;
using CentralPay.Domain;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using CentralPay.Infrastructure.Services;
using CentralPay.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.IntegrationTests;

/// <summary>
/// Fase 3 (RF-051): provedor de faturas com consentimento, consulta só de leitura para a fila de revisão,
/// deduplicação, falhas do provedor, revogação, desconexão, isolamento e LGPD. Usa o DDA simulado (dados fictícios).
/// </summary>
[Collection("api")]
public class ProviderIntegrationTests(ApiFactory factory)
{
    private const string Key = SimulatedDdaProvider.ProviderKey;
    private const string Base = "/api/v1/integrations/providers";
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    private static async Task<ProviderDto> ProviderAsync(Session s) =>
        (await s.GetJsonAsync<List<ProviderDto>>(Base)).Single(p => p.Key == Key);

    private async Task<ProviderDto> ConnectAndSyncAsync(Session s)
    {
        var connected = await s.ReadAsync<ProviderDto>(await s.PostAsync($"{Base}/{Key}/connect", new { consent = true }));
        await factory.Jobs.DrainAsync(Lease, default);
        return connected;
    }

    private async Task<List<Import>> ImportsOfAsync(Guid owner)
    {
        await using var db = factory.CreateSystemContext();
        return await db.Imports.AsNoTracking().Where(i => i.OwnerUserId == owner).OrderBy(i => i.ExternalMessageId).ToListAsync();
    }

    [Fact]
    public async Task Connecting_requires_consent_and_never_exposes_the_credential()
    {
        var s = await factory.RegisterAsync();
        var before = await ProviderAsync(s);
        Assert.Null(before.Connection);
        Assert.True(before.IsSimulated);
        Assert.Equal(ProviderKind.DDA, before.Kind);
        Assert.Contains(ProviderCapability.BOLETOS_REGISTRADOS, before.Capabilities);
        Assert.Contains("Não inclui contas de consumo", before.Coverage, StringComparison.Ordinal);

        var refused = await (await s.PostAsync($"{Base}/{Key}/connect", new { consent = false })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(refused.GetProperty("fieldErrors").TryGetProperty("consent", out _));

        var response = await s.PostAsync($"{Base}/{Key}/connect", new { consent = true });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("sim-dda:", raw, StringComparison.Ordinal);
        var connected = JsonSerializer.Deserialize<ProviderDto>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        Assert.Equal("ATIVA", connected.Connection!.Status);
        Assert.NotNull(connected.Connection.ConsentAt);

        // Credencial gravada criptografada: o valor em claro não aparece na coluna.
        await using var db = factory.CreateSystemContext();
        var stored = await db.Database.SqlQuery<string>($"SELECT encrypted_tokens AS \"Value\" FROM integrations WHERE id = {connected.Connection.Id}").SingleAsync();
        Assert.DoesNotContain("sim-dda:", stored, StringComparison.Ordinal);
        Assert.StartsWith("sim-dda:", (await db.Integrations.SingleAsync(i => i.Id == connected.Connection.Id)).RefreshToken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sync_creates_one_review_import_per_open_bill_without_duplicates()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s, supplier: "condominio residencial ficticio", category: "Condomínio");
        await ConnectAndSyncAsync(s);

        // Relógio em 20/12/2026: nov (pagos), dez e jan (em aberto) e um cancelado. Só os 4 em aberto viram revisão.
        var imports = await ImportsOfAsync(s.UserId);
        Assert.Equal(4, imports.Count);
        Assert.All(imports, i => Assert.Equal((ImportSource.DDA, ImportStatus.REVISAO), (i.Source, i.Status)));
        Assert.Equal(["condominio-2026-12", "condominio-2027-01", "escola-2026-12", "escola-2027-01"], imports.Select(i => i.ExternalMessageId));

        var provider = await ProviderAsync(s);
        Assert.Equal((7, 4, 4, 4), (provider.Connection!.LastSyncFound, provider.Connection.LastSyncOpen, provider.Connection.LastSyncImported, provider.Connection.PendingReviewCount));

        await using (var db = factory.CreateSystemContext())
        {
            var condo = imports.Single(i => i.ExternalMessageId == "condominio-2026-12");
            var draft = await db.Invoices.SingleAsync(i => i.Id == condo.InvoiceId);
            Assert.Equal(InvoiceState.RASCUNHO, draft.State);
            Assert.Equal((650.00m, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1)), (draft.Amount, draft.DueDate, draft.Competence));
            Assert.True(PaymentCodeValidator.ValidatePaymentLine(draft.PaymentLine).IsValid);
            Assert.Equal((setup.SupplierId, setup.CategoryId), (draft.SupplierId, draft.CategoryId)); // nome sem acento casa com o fornecedor
            Assert.NotNull(condo.DocumentId); // o condomínio traz PDF

            var school = imports.Single(i => i.ExternalMessageId == "escola-2026-12");
            Assert.Null(school.DocumentId); // a escola traz só dados
            Assert.Null((await db.Invoices.SingleAsync(i => i.Id == school.InvoiceId)).SupplierId);
        }

        var detail = await s.GetJsonAsync<ImportDetailDto>($"/api/v1/imports/{imports[0].Id}");
        Assert.Equal("Condomínio Residencial Fictício", detail.Import.Sender);
        Assert.All(detail.Import.Extraction!.Fields, f => Assert.Equal(FieldSource.PROVEDOR, f.Source));
        Assert.DoesNotContain(detail.Import.Extraction.Fields, f => f.Name == ExtractedFieldNames.PaymentLine && f.Value.Length == 47);

        // Consultar de novo (e até o período inteiro) não duplica.
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        await (await s.PostAsync($"{Base}/{Key}/sync?full=true")).EnsureStatusAsync(HttpStatusCode.Accepted);
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Equal(4, (await ImportsOfAsync(s.UserId)).Count);
        Assert.Equal(0, (await ProviderAsync(s)).Connection!.LastSyncImported);

        // Sem PDF não há o que ler de novo: a origem do provedor é preservada.
        var noDoc = imports.Single(i => i.ExternalMessageId == "escola-2026-12");
        var retry = await (await s.PostAsync($"/api/v1/imports/{noDoc.Id}/retry")).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("SEM_DOCUMENTO", retry.GetProperty("code").GetString());

        // A revisão confirma como qualquer importação; o código veio do provedor.
        var confirmed = await s.ReadAsync<InvoiceDetailDto>(await s.PostAsync(
            $"/api/v1/imports/{noDoc.Id}/confirm",
            new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Escola", dueDate = "2026-12-05", amount = "389.90", competence = "2026-12" },
            idempotencyKey: Guid.NewGuid().ToString()));
        Assert.Equal(InvoiceState.ABERTA, confirmed.State);
        Assert.NotNull(confirmed.PaymentLineMasked);
    }

    [Fact]
    public async Task Invalid_provider_data_never_becomes_a_payment_code()
    {
        var s = await factory.RegisterAsync();
        factory.Dda.AddBill(new ProviderBill("extra-invalido", "Beneficiário Fictício", 10m, new DateOnly(2026, 12, 28), null, "2026-13", "X", "1234", ProviderBillStatus.ABERTO, HasDocument: false));
        factory.Dda.AddBill(new ProviderBill("extra-sem-valor", "Outro Fictício", 0m, new DateOnly(2026, 12, 28), null, null, null, null, ProviderBillStatus.ABERTO, HasDocument: false));
        await ConnectAndSyncAsync(s);

        var imports = await ImportsOfAsync(s.UserId);
        Assert.DoesNotContain(imports, i => i.ExternalMessageId == "extra-sem-valor"); // valor inválido: descartado
        var odd = imports.Single(i => i.ExternalMessageId == "extra-invalido");
        await using var db = factory.CreateSystemContext();
        var draft = await db.Invoices.SingleAsync(i => i.Id == odd.InvoiceId);
        Assert.Null(draft.PaymentLine); // linha estruturalmente inválida não entra
        Assert.Null(draft.Competence); // competência impossível também não
        Assert.Equal(10m, draft.Amount);
    }

    [Fact]
    public async Task Outage_keeps_the_cursor_and_revocation_requires_reconnection()
    {
        var s = await factory.RegisterAsync();
        await s.PostAsync($"{Base}/{Key}/connect", new { consent = true });
        factory.Dda.FailList = true;
        try
        {
            await factory.Jobs.DrainAsync(Lease, default);
        }
        finally
        {
            factory.Dda.FailList = false;
        }

        var failed = (await ProviderAsync(s)).Connection!;
        Assert.Equal("PROVEDOR_INDISPONIVEL", failed.LastErrorCode);
        Assert.Null(failed.LastSyncAt);
        Assert.Empty(await ImportsOfAsync(s.UserId));

        // O job volta depois do backoff e conclui.
        var now = factory.Clock.UtcNow;
        factory.Clock.UtcNow = now.AddHours(1);
        try
        {
            await factory.Jobs.DrainAsync(Lease, default);
        }
        finally
        {
            factory.Clock.UtcNow = now;
        }

        var recovered = (await ProviderAsync(s)).Connection!;
        Assert.Null(recovered.LastErrorCode);
        Assert.Equal(4, (await ImportsOfAsync(s.UserId)).Count);

        // O titular revoga no banco: a conexão pede reconexão e avisa.
        factory.Dda.RevokeAllAccess();
        await s.PostAsync($"{Base}/{Key}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        var revoked = (await ProviderAsync(s)).Connection!;
        Assert.Equal(("REQUER_RECONEXAO", "AUTORIZACAO_REVOGADA"), (revoked.Status, revoked.LastErrorCode));
        await using (var db = factory.CreateSystemContext())
        {
            Assert.True(await db.Notifications.AnyAsync(n => n.OwnerUserId == s.UserId && n.Kind == NotificationKind.INTEGRACAO));
            Assert.Null((await db.Integrations.SingleAsync(i => i.Id == revoked.Id)).RefreshToken);
        }

        var again = await s.ReadAsync<ProviderDto>(await s.PostAsync($"{Base}/{Key}/connect", new { consent = true }));
        Assert.Equal("ATIVA", again.Connection!.Status);
    }

    [Fact]
    public async Task Disconnect_revokes_and_discards_pending_reviews_but_keeps_confirmed_invoices()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        await ConnectAndSyncAsync(s);
        var imports = await ImportsOfAsync(s.UserId);
        var keep = imports.First();
        await s.ReadAsync<InvoiceDetailDto>(await s.PostAsync(
            $"/api/v1/imports/{keep.Id}/confirm",
            new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Condomínio", dueDate = "2026-12-10", amount = "650.00", competence = "2026-12" },
            idempotencyKey: Guid.NewGuid().ToString()));

        string credential;
        await using (var db = factory.CreateSystemContext())
        {
            credential = (await db.Integrations.SingleAsync(i => i.OwnerUserId == s.UserId && i.Type == IntegrationType.PROVEDOR)).RefreshToken!;
        }

        var result = await s.ReadAsync<ProviderDto>(await s.PostAsync($"{Base}/{Key}/disconnect", new { discardPendingImports = true }));
        Assert.Equal("DESCONECTADA", result.Connection!.Status);
        Assert.Contains(credential, factory.Dda.RevokedCredentials);
        await (await s.PostAsync($"{Base}/{Key}/sync")).EnsureStatusAsync(HttpStatusCode.Conflict);

        await using (var db = factory.CreateSystemContext())
        {
            var after = await db.Imports.AsNoTracking().Where(i => i.OwnerUserId == s.UserId).ToListAsync();
            Assert.Equal(ImportStatus.CONCLUIDO, after.Single(i => i.Id == keep.Id).Status);
            Assert.DoesNotContain(after, i => i.Status == ImportStatus.REVISAO);
            Assert.True(await db.Invoices.AnyAsync(i => i.Id == keep.InvoiceId && i.State == InvoiceState.ABERTA));
        }
    }

    [Fact]
    public async Task Connections_are_isolated_between_users_and_gmail_endpoints_ignore_providers()
    {
        var a = await factory.RegisterAsync();
        var b = await factory.RegisterAsync();
        var connected = await ConnectAndSyncAsync(a);

        Assert.Null((await ProviderAsync(b)).Connection);
        await (await b.PostAsync($"{Base}/{Key}/sync")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await b.PostAsync($"{Base}/{Key}/disconnect", new { discardPendingImports = true })).EnsureStatusAsync(HttpStatusCode.NotFound);
        Assert.Equal(0, (await b.GetJsonAsync<JsonElement>("/api/v1/imports")).GetProperty("items").GetArrayLength());
        await (await a.PostAsync($"{Base}/nao-existe/connect", new { consent = true })).EnsureStatusAsync(HttpStatusCode.NotFound);

        // O id da conexão de provedor não serve nas rotas do Gmail.
        await (await a.PostAsync($"/api/v1/integrations/{connected.Connection!.Id}/sync")).EnsureStatusAsync(HttpStatusCode.NotFound);
        Assert.DoesNotContain(await a.GetJsonAsync<List<IntegrationDto>>("/api/v1/integrations"), i => i.Id == connected.Connection.Id);
    }

    [Fact]
    public async Task Export_omits_the_credential_and_account_deletion_revokes_it()
    {
        var s = await factory.RegisterAsync();
        await ConnectAndSyncAsync(s);
        string credential;
        await using (var db = factory.CreateSystemContext())
        {
            credential = (await db.Integrations.SingleAsync(i => i.OwnerUserId == s.UserId && i.Type == IntegrationType.PROVEDOR)).RefreshToken!;
        }

        var export = await s.ReadAsync<PrivacyRequestDto>(await s.PostAsync("/api/v1/privacy/requests", new { type = "EXPORT", password = s.Password }));
        await factory.Jobs.DrainAsync(Lease, default);
        var json = await (await s.GetAsync($"/api/v1/privacy/requests/{export.Id}/download")).Content.ReadAsStringAsync();
        Assert.Contains(Key, json, StringComparison.Ordinal);
        Assert.DoesNotContain(credential, json, StringComparison.Ordinal);
        Assert.DoesNotContain("sim-dda:", json, StringComparison.Ordinal);

        await (await s.PostAsync("/api/v1/privacy/requests", new { type = "DELETE", password = s.Password, confirmation = "EXCLUIR" })).EnsureStatusAsync(HttpStatusCode.Accepted);
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Contains(credential, factory.Dda.RevokedCredentials);
        await using (var db = factory.CreateSystemContext())
        {
            Assert.False(await db.Integrations.AnyAsync(i => i.OwnerUserId == s.UserId));
            Assert.False(await db.Imports.AnyAsync(i => i.OwnerUserId == s.UserId));
        }
    }

    private static async Task<InvoiceDetailDto> CreateOpenAsync(Session s, Setup setup, decimal amount, string due, string line)
    {
        var draft = await s.PostJsonAsync<InvoiceDetailDto>("/api/v1/invoices", setup.Invoice(amount, due: due, paymentLine: line, description: "Aluguel dezembro"));
        return await s.PostJsonAsync<InvoiceDetailDto>($"/api/v1/invoices/{draft.Id}/confirm", new { acknowledgeDuplicates = true });
    }

    [Fact]
    public async Task Paid_boleto_in_the_statement_only_suggests_the_payment()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);
        var line = SimulatedDdaProvider.FictitiousBankLine(1234.56m, new DateOnly(2026, 12, 18));
        var invoice = await CreateOpenAsync(s, setup, 1234.56m, "2026-12-18", line);
        var untouched = await CreateOpenAsync(s, setup, 777.77m, "2026-12-19", SimulatedDdaProvider.FictitiousBankLine(777.77m, new DateOnly(2026, 12, 19)));

        // O extrato traz o mesmo boleto, mas como código de barras e formatado de outro jeito.
        var barcode = Domain.Payments.BoletoCodes.ToBarcode(line)!;
        factory.Dda.AddPayment(new ProviderPayment("tx-pago-" + Guid.NewGuid().ToString("N"), new DateOnly(2026, 12, 18), 1234.56m, barcode));
        await ConnectAndSyncAsync(s);

        await using (var db = factory.CreateSystemContext())
        {
            var notes = await db.Notifications.AsNoTracking().Where(n => n.OwnerUserId == s.UserId && n.DedupeKey.StartsWith("pagamento-encontrado:")).ToListAsync();
            var note = Assert.Single(notes);
            Assert.Equal((invoice.Id, NotificationKind.INTEGRACAO), (note.InvoiceId, note.Kind));
            Assert.StartsWith("Pagamento encontrado: Aluguel dezembro", note.Title, StringComparison.Ordinal);
            Assert.Contains("18/12/2026", note.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(line, note.Message, StringComparison.Ordinal); // o código não vai para a notificação

            // Nada muda sozinho: as duas contas continuam em aberto e sem pagamento registrado.
            Assert.All(await db.Invoices.AsNoTracking().Where(i => i.Id == invoice.Id || i.Id == untouched.Id).ToListAsync(), i => Assert.Equal(InvoiceState.ABERTA, i.State));
            Assert.False(await db.PaymentRecords.AnyAsync(p => p.InvoiceId == invoice.Id));
        }

        // Consultar de novo não repete o aviso.
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        await s.PostAsync($"{Base}/{Key}/sync?full=true");
        await factory.Jobs.DrainAsync(Lease, default);
        await using (var db = factory.CreateSystemContext())
        {
            Assert.Equal(1, await db.Notifications.CountAsync(n => n.OwnerUserId == s.UserId && n.DedupeKey.StartsWith("pagamento-encontrado:")));
        }
    }

    [Fact]
    public async Task Boleto_the_provider_reports_as_paid_also_suggests_the_payment()
    {
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s);

        // O DDA simulado informa o condomínio de novembro como pago (relógio em 20/12/2026).
        var novDue = new DateOnly(2026, 11, 10);
        var invoice = await CreateOpenAsync(s, setup, 650.00m, "2026-11-10", SimulatedDdaProvider.FictitiousBankLine(650.00m, novDue));
        await ConnectAndSyncAsync(s);

        await using var db = factory.CreateSystemContext();
        var note = await db.Notifications.AsNoTracking().SingleAsync(n => n.OwnerUserId == s.UserId && n.InvoiceId == invoice.Id);
        Assert.Contains("já foi pago", note.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Personal_access_is_offered_only_to_its_owner()
    {
        var owner = await factory.RegisterAsync();
        var other = await factory.RegisterAsync();
        factory.Dda.OnlyFor = owner.Email;
        try
        {
            Assert.Single(await owner.GetJsonAsync<List<ProviderDto>>(Base));
            Assert.Empty(await other.GetJsonAsync<List<ProviderDto>>(Base));
            await (await other.PostAsync($"{Base}/{Key}/connect", new { consent = true })).EnsureStatusAsync(HttpStatusCode.NotFound);

            // Quem já estava conectado e perdeu o acesso ainda consegue desconectar; a consulta não roda.
            await ConnectAndSyncAsync(owner);
            factory.Dda.OnlyFor = "mais.ninguem@teste.local";
            await (await owner.PostAsync($"{Base}/{Key}/sync")).EnsureStatusAsync(HttpStatusCode.NotFound);
            var result = await owner.ReadAsync<ProviderDto>(await owner.PostAsync($"{Base}/{Key}/disconnect", new { discardPendingImports = true }));
            Assert.Equal("DESCONECTADA", result.Connection!.Status);
        }
        finally
        {
            factory.Dda.OnlyFor = null;
        }
    }
}
