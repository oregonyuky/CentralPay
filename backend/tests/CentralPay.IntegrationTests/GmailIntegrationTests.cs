using System.Net;
using CentralPay.Application.Common;
using CentralPay.Application.Documents;
using CentralPay.Application.Integrations;
using CentralPay.Application.Invoices;
using CentralPay.Application.Privacy;
using CentralPay.Domain;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Services;
using CentralPay.IntegrationTests.Infrastructure;
using CentralPay.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.IntegrationTests;

/// <summary>
/// CT-22 (fase 2, etapa Gmail): conexão OAuth com state/PKCE, regras de remetente, sincronização com uma
/// importação por anexo, revogação, desconexão e LGPD. Usa a caixa falsa: nada sai para o Google.
/// </summary>
[Collection("api")]
public class GmailIntegrationTests(ApiFactory factory)
{
    private const string Sender = "faturas@agua-ficticia.example";
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    private FakeEmailConnector Mailbox => factory.Gmail;

    private static async Task<IntegrationDto> GmailAsync(Session s) =>
        (await s.GetJsonAsync<List<IntegrationDto>>("/api/v1/integrations")).Single(i => i.Type == IntegrationType.GMAIL);

    /// <summary>Faz o fluxo inteiro: pede a URL, "autoriza" (a caixa falsa devolve direto ao callback) e segue o redirecionamento.</summary>
    private static async Task<string> ConnectAsync(Session s)
    {
        var start = await s.PostJsonAsync<ConnectResponse>("/api/v1/integrations/gmail/connect");
        var callback = await s.GetAsync(start.AuthorizationUrl);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        return callback.Headers.Location!.OriginalString;
    }

    private static async Task<(IntegrationDto Gmail, Setup Setup)> ConnectWithRuleAsync(Session s, string sender = Sender)
    {
        var setup = await Setup.CreateAsync(s, supplier: "Companhia de Água Fictícia", category: "Água");
        Assert.Equal("/app/integracoes?gmail=conectado", await ConnectAsync(s));
        var gmail = await GmailAsync(s);
        gmail = await s.ReadAsync<IntegrationDto>(await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = sender, supplierId = setup.SupplierId }));
        return (gmail, setup);
    }

    private FakeEmailMessage Bill(string id, string from = $"Água Fictícia <{Sender}>", decimal amount = 98.76m, string docNumber = "", int daysAgo = 2, params FakeEmailAttachment[] extra)
    {
        var pdf = FakeEmailConnector.FictitiousUtilityBill(SyntheticCodes.UtilityLine(amount), docNumber.Length > 0 ? docNumber : id, amount, new DateOnly(2027, 1, 15), "12/2026");
        return new FakeEmailMessage(id, from, "Sua fatura de dezembro", factory.Clock.UtcNow.AddDays(-daysAgo), [new FakeEmailAttachment($"{id}-a1", "fatura.pdf", "application/pdf", pdf), .. extra]);
    }

    private static Task<int> PendingSyncJobsAsync(CentralPay.Infrastructure.Persistence.AppDbContext db, Guid integrationId) =>
        db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM jobs WHERE type = {Jobs.SyncEmail} AND status = 'PENDENTE' AND payload ->> 'integrationId' = {integrationId.ToString()}").SingleAsync();

    private async Task<List<Import>> ImportsOfAsync(Guid owner)
    {
        await using var db = factory.CreateSystemContext();
        return await db.Imports.AsNoTracking().Where(i => i.OwnerUserId == owner).OrderBy(i => i.CreatedAt).ToListAsync();
    }

    [Fact]
    public async Task Connect_uses_single_use_state_and_stores_the_token_encrypted()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var before = await GmailAsync(s);
        Assert.Equal(IntegrationService.NotConnected, before.Status);
        Assert.True(before.Available);
        Assert.True(before.TestMode);

        var start = await s.PostJsonAsync<ConnectResponse>("/api/v1/integrations/gmail/connect");
        Assert.Contains("state=", start.AuthorizationUrl, StringComparison.Ordinal);
        Assert.Equal("/app/integracoes?gmail=conectado", (await s.GetAsync(start.AuthorizationUrl)).Headers.Location!.OriginalString);

        var gmail = await GmailAsync(s);
        Assert.Equal("ATIVA", gmail.Status);
        Assert.Equal("ti•••@gmail.com", gmail.AccountReference);
        Assert.NotNull(gmail.ConsentAt);

        // Reusar o mesmo state (replay) não faz nada.
        Assert.Equal("/app/integracoes?gmail=erro&motivo=STATE_INVALIDO", (await s.GetAsync(start.AuthorizationUrl)).Headers.Location!.OriginalString);

        // Token nunca em texto puro no banco, nunca na resposta da API.
        await using var db = factory.CreateSystemContext();
        var raw = await db.Database.SqlQuery<string>($"SELECT encrypted_tokens AS \"Value\" FROM integrations WHERE id = {gmail.Id}").SingleAsync();
        Assert.DoesNotContain("fake-refresh", raw, StringComparison.Ordinal);
        Assert.StartsWith("fake-refresh-", (await db.Integrations.SingleAsync(i => i.Id == gmail.Id)).RefreshToken, StringComparison.Ordinal);
        var json = await (await s.GetAsync("/api/v1/integrations")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("fake-refresh", json, StringComparison.Ordinal);
        Assert.DoesNotContain("titular.teste@", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_rejects_expired_foreign_denied_and_anonymous_attempts()
    {
        var s = await factory.RegisterAsync();
        var other = await factory.RegisterAsync();

        // State de outro titular: não serve.
        var foreign = await s.PostJsonAsync<ConnectResponse>("/api/v1/integrations/gmail/connect");
        Assert.Equal("/app/integracoes?gmail=erro&motivo=STATE_INVALIDO", (await other.GetAsync(foreign.AuthorizationUrl)).Headers.Location!.OriginalString);
        Assert.Equal(IntegrationService.NotConnected, (await GmailAsync(other)).Status);

        // Sem sessão: só redireciona.
        var anonymous = await factory.NewSessionAsync();
        Assert.Equal("/app/integracoes?gmail=erro&motivo=SESSAO_EXPIRADA", (await anonymous.GetAsync(foreign.AuthorizationUrl)).Headers.Location!.OriginalString);

        // Expirado (10 min).
        var expired = await s.PostJsonAsync<ConnectResponse>("/api/v1/integrations/gmail/connect");
        var now = factory.Clock.UtcNow;
        factory.Clock.UtcNow = now.AddMinutes(11);
        try
        {
            Assert.Equal("/app/integracoes?gmail=erro&motivo=STATE_INVALIDO", (await s.GetAsync(expired.AuthorizationUrl)).Headers.Location!.OriginalString);
        }
        finally
        {
            factory.Clock.UtcNow = now;
        }

        // Negado na tela do Google.
        var denied = await s.PostJsonAsync<ConnectResponse>("/api/v1/integrations/gmail/connect");
        var state = denied.AuthorizationUrl[(denied.AuthorizationUrl.IndexOf("state=", StringComparison.Ordinal) + 6)..];
        Assert.Equal("/app/integracoes?gmail=erro&motivo=AUTORIZACAO_NEGADA", (await s.GetAsync($"/api/v1/integrations/gmail/callback?error=access_denied&state={state}")).Headers.Location!.OriginalString);
        Assert.NotEqual("ATIVA", (await GmailAsync(s)).Status);

        // Código adulterado.
        var tampered = await s.PostJsonAsync<ConnectResponse>("/api/v1/integrations/gmail/connect");
        Assert.Equal("/app/integracoes?gmail=erro&motivo=AUTORIZACAO_RECUSADA", (await s.GetAsync(tampered.AuthorizationUrl.Replace(FakeEmailConnector.ValidCode, "outro", StringComparison.Ordinal))).Headers.Location!.OriginalString);
        Assert.NotEqual("ATIVA", (await GmailAsync(s)).Status);
    }

    [Fact]
    public async Task Rules_validate_sender_and_supplier_and_are_isolated()
    {
        var s = await factory.RegisterAsync();
        var (gmail, setup) = await ConnectWithRuleAsync(s);
        Assert.Equal(Sender, gmail.Rules.Single().SenderPattern);
        Assert.Equal("Companhia de Água Fictícia", gmail.Rules.Single().SupplierName);

        var duplicate = await (await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = Sender.ToUpperInvariant(), supplierId = setup.SupplierId })).ProblemAsync(HttpStatusCode.Conflict);
        Assert.Equal("REGRA_DUPLICADA", duplicate.Code());
        var invalid = await (await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = "from:(*) OR x", supplierId = setup.SupplierId })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(invalid.GetProperty("fieldErrors").TryGetProperty("senderPattern", out _));

        // Domínio inteiro também é aceito.
        var domain = await s.ReadAsync<IntegrationDto>(await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = "energia-ficticia.example", supplierId = setup.SupplierId, subjectTerms = "fatura" }));
        Assert.Contains(domain.Rules, r => r.SenderPattern == "@energia-ficticia.example" && r.SubjectTerms == "fatura");

        // Outro titular: não vê, não altera, não usa fornecedor alheio.
        var other = await factory.RegisterAsync();
        var otherSetup = await Setup.CreateAsync(other);
        await (await other.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = "x@y.example", supplierId = otherSetup.SupplierId })).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await other.PostAsync($"/api/v1/integrations/{gmail.Id}/sync")).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await other.PatchAsync($"/api/v1/integrations/{gmail.Id}", new { syncEnabled = true })).EnsureStatusAsync(HttpStatusCode.NotFound);
        await (await other.PostAsync($"/api/v1/integrations/{gmail.Id}/disconnect", new { discardPendingImports = true })).EnsureStatusAsync(HttpStatusCode.NotFound);
        var foreignSupplier = await (await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = "z@y.example", supplierId = otherSetup.SupplierId })).ProblemAsync(HttpStatusCode.BadRequest);
        Assert.True(foreignSupplier.GetProperty("fieldErrors").TryGetProperty("supplierId", out _));

        // Sem regras ativas, não sincroniza.
        foreach (var rule in domain.Rules)
        {
            await (await s.DeleteAsync($"/api/v1/integrations/{gmail.Id}/rules/{rule.Id}")).EnsureStatusAsync(HttpStatusCode.OK);
        }

        Assert.Equal("SEM_REGRAS", (await (await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync")).ProblemAsync(HttpStatusCode.Conflict)).Code());
    }

    [Fact]
    public async Task Sync_creates_one_reviewed_import_per_attachment_only_for_matching_senders()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, setup) = await ConnectWithRuleAsync(s);

        var second = FakeEmailConnector.FictitiousUtilityBill(SyntheticCodes.UtilityLine(45.10m), "segunda-via", 45.10m, new DateOnly(2027, 1, 20), "12/2026");
        var m1 = Bill("m-1", extra: [
            new FakeEmailAttachment("m-1-a2", "segunda-via.pdf", "application/pdf", second),
            new FakeEmailAttachment("m-1-a3", "leia-me.txt", "text/plain", "não é fatura"u8.ToArray()),
        ]);
        Mailbox.Add(m1);
        Mailbox.Add(Bill("m-2", from: "Promo <ofertas@loja-ficticia.example>"));
        Mailbox.Add(Bill("m-3", from: $"Golpe <faturas@agua-ficticia.example.golpe.example>"));
        Mailbox.Add(Bill("m-4", from: "Sub <faturas@sub.agua-ficticia.example>"));
        Mailbox.Add(Bill("m-5", daysAgo: 200));
        Mailbox.Add(Bill("m-6", from: $"Falso <{Sender}>", extra: [new FakeEmailAttachment("m-6-a2", "fatura-falsa.pdf", "application/pdf", "isto não é um PDF"u8.ToArray())]));
        Mailbox.Add(Bill("m-8", from: $"Forjado <{Sender}>") with { DmarcFail = true });

        await s.ReadAsync<IntegrationDto>(await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync"));
        await factory.Jobs.DrainAsync(Lease, default);

        var query = Mailbox.Queries.Last();
        Assert.StartsWith($"from:({Sender}) has:attachment after:", query, StringComparison.Ordinal);

        var imports = await ImportsOfAsync(s.UserId);
        Assert.All(imports, i => Assert.Equal(ImportSource.GMAIL, i.Source));
        Assert.Equal(["m-1", "m-1", "m-6", "m-6", "m-8"], imports.Select(i => i.ExternalMessageId!).Order());
        Assert.Equal(3, imports.Count(i => i.Status == ImportStatus.REVISAO));
        Assert.Equal("CONTEUDO_INCOMPATIVEL", imports.Single(i => i.ExternalAttachmentId == "m-6-a2").ErrorCode);
        Assert.Equal(("REMETENTE_NAO_AUTENTICADO", null), (imports.Single(i => i.ExternalMessageId == "m-8").ErrorCode, imports.Single(i => i.ExternalMessageId == "m-8").Sha256));

        var list = await s.GetJsonAsync<PagedResult<ImportDto>>("/api/v1/imports?status=REVISAO");
        var first = list.Items.Single(i => i.Id == imports.Single(x => x.ExternalAttachmentId == "m-1-a1").Id);
        Assert.Equal(Sender, first.Sender);
        Assert.NotNull(first.ReceivedAt);

        // Rascunho com fornecedor da regra e campos sugeridos pela extração, sempre para revisão.
        var detail = await s.GetJsonAsync<ImportDetailDto>($"/api/v1/imports/{first.Id}");
        Assert.Equal(InvoiceState.RASCUNHO, detail.Draft!.State);
        Assert.Equal(setup.SupplierId, detail.Draft.SupplierId);
        Assert.Equal(setup.CategoryId, detail.Draft.CategoryId);
        Assert.Equal("98.76", detail.Draft.Amount);
        Assert.Equal(ExtractionStatus.CONCLUIDA, detail.Import.Extraction!.Status);

        var status = await GmailAsync(s);
        Assert.Equal("ATIVA", status.Status);
        Assert.NotNull(status.LastSyncAt);
        Assert.Equal(3, status.PendingReviewCount);

        // Nova sincronização: nada duplicado; um anexo igual em outra mensagem vira DUPLICADO.
        Mailbox.Add(Bill("m-7", daysAgo: 0) with { Attachments = [m1.Attachments[0] with { Id = "m-7-a1" }] });
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        imports = await ImportsOfAsync(s.UserId);
        Assert.Equal(6, imports.Count);
        Assert.Equal(ImportStatus.DUPLICADO, imports.Single(i => i.ExternalMessageId == "m-7").Status);
        Assert.Contains("after:", Mailbox.Queries.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adding_the_right_sender_after_a_sync_still_finds_older_emails()
    {
        // Caso real: primeira sincronização com o remetente errado; depois de corrigir, a fatura de dias atrás tem que vir.
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, setup) = await ConnectWithRuleAsync(s, sender: "contato@agua-ficticia.example");
        Mailbox.Add(Bill("late-1", daysAgo: 20));
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        var first = await GmailAsync(s);
        Assert.Equal((0, 0), (first.LastSyncMessages, first.LastSyncImported));
        Assert.Empty(await ImportsOfAsync(s.UserId));

        await s.ReadAsync<IntegrationDto>(await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = "@agua-ficticia.example", supplierId = setup.SupplierId }));
        Assert.Equal(factory.Clock.UtcNow.AddDays(-90), (await GmailAsync(s)).SearchSince);
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);

        var second = await GmailAsync(s);
        Assert.Equal((1, 1), (second.LastSyncMessages, second.LastSyncImported));
        Assert.Single(await ImportsOfAsync(s.UserId));
    }

    [Fact]
    public async Task Full_resync_searches_the_whole_initial_period_again()
    {
        // Uma sincronização já avançou o cursor; um e-mail antigo só aparece na busca completa.
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, _) = await ConnectWithRuleAsync(s);
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        Mailbox.Add(Bill("old-1", daysAgo: 40));

        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Empty(await ImportsOfAsync(s.UserId));

        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        var response = await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync?full=true");
        await response.EnsureStatusAsync(HttpStatusCode.Accepted);
        var accepted = await s.ReadAsync<IntegrationDto>(response);
        Assert.Equal(factory.Clock.UtcNow.AddDays(-90), accepted.SearchSince);
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Single(await ImportsOfAsync(s.UserId));

        // De novo completa: a identidade (mensagem, anexo) não deixa duplicar.
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync?full=true");
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Single(await ImportsOfAsync(s.UserId));
    }

    [Fact]
    public async Task Subject_filter_rejections_are_reported_and_fixing_the_rule_imports()
    {
        // Caso real: remetente certo, mas o termo do assunto não aparece no assunto ("boleto" x "Sua fatura de dezembro").
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var setup = await Setup.CreateAsync(s, supplier: "Companhia de Água Fictícia", category: "Água");
        Assert.Equal("/app/integracoes?gmail=conectado", await ConnectAsync(s));
        var gmail = await GmailAsync(s);
        gmail = await s.ReadAsync<IntegrationDto>(await s.PostAsync($"/api/v1/integrations/{gmail.Id}/rules", new { senderPattern = Sender, subjectTerms = "boleto", supplierId = setup.SupplierId }));
        Mailbox.Add(Bill("subj-1", daysAgo: 10));

        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        var first = await GmailAsync(s);
        Assert.Equal((1, 1, 0, 0), (first.LastSyncFound, first.LastSyncSubjectRejected, first.LastSyncMessages, first.LastSyncImported));

        // "Fatúra" com acento encontra "fatura": a regra corrigida busca de novo o período e importa.
        await (await s.PatchAsync($"/api/v1/integrations/{gmail.Id}/rules/{gmail.Rules.Single().Id}", new { subjectTerms = "Fatúra" })).EnsureStatusAsync(HttpStatusCode.OK);
        factory.Clock.UtcNow = factory.Clock.UtcNow.AddMinutes(1);
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        var second = await GmailAsync(s);
        Assert.Equal((1, 0, 1, 1), (second.LastSyncFound, second.LastSyncSubjectRejected, second.LastSyncMessages, second.LastSyncImported));
    }

    [Fact]
    public async Task Revoked_access_requires_reconnection_and_notifies()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, _) = await ConnectWithRuleAsync(s);
        Mailbox.Add(Bill("r-1"));
        Mailbox.RevokeAll = true;
        try
        {
            await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
            await factory.Jobs.DrainAsync(Lease, default);
        }
        finally
        {
            Mailbox.RevokeAll = false;
        }

        var status = await GmailAsync(s);
        Assert.Equal("REQUER_RECONEXAO", status.Status);
        Assert.Equal("AUTORIZACAO_REVOGADA", status.LastErrorCode);
        Assert.Empty(await ImportsOfAsync(s.UserId));
        await using var db = factory.CreateSystemContext();
        Assert.Null((await db.Integrations.SingleAsync(i => i.Id == gmail.Id)).RefreshToken);
        Assert.Single(await db.Notifications.Where(n => n.OwnerUserId == s.UserId && n.Kind == NotificationKind.INTEGRACAO).ToListAsync());
        Assert.Equal("INTEGRACAO_INATIVA", (await (await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync")).ProblemAsync(HttpStatusCode.Conflict)).Code());

        // Reconectar reativa sem recriar regras.
        Assert.Equal("/app/integracoes?gmail=conectado", await ConnectAsync(s));
        var again = await GmailAsync(s);
        Assert.Equal("ATIVA", again.Status);
        Assert.Single(again.Rules);
    }

    [Fact]
    public async Task Provider_failure_keeps_the_cursor_and_retries_with_backoff()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, _) = await ConnectWithRuleAsync(s);
        Mailbox.Add(Bill("f-1"));
        Mailbox.FailSearch = true;
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);

        var failed = await GmailAsync(s);
        Assert.Equal(("ATIVA", "GMAIL_INDISPONIVEL"), (failed.Status, failed.LastErrorCode));
        Assert.Null(failed.LastSyncAt);
        Assert.Empty(await ImportsOfAsync(s.UserId));
        await using (var db = factory.CreateSystemContext())
        {
            Assert.Null((await db.Integrations.SingleAsync(i => i.Id == gmail.Id)).SyncedThrough);
            Assert.Equal(1, await PendingSyncJobsAsync(db, gmail.Id!.Value));
        }

        // Gmail de volta: a nova tentativa (após o backoff) importa e avança o cursor.
        Mailbox.FailSearch = false;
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

        var recovered = await GmailAsync(s);
        Assert.Null(recovered.LastErrorCode);
        Assert.NotNull(recovered.LastSyncAt);
        Assert.Single(await ImportsOfAsync(s.UserId));
    }

    [Fact]
    public async Task Disconnect_revokes_cancels_pending_sync_and_optionally_discards_reviews()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, setup) = await ConnectWithRuleAsync(s);
        Mailbox.Add(Bill("d-1"));
        Mailbox.Add(Bill("d-2", amount: 50m));
        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        await factory.Jobs.DrainAsync(Lease, default);
        var imports = await ImportsOfAsync(s.UserId);

        // Uma confirmada fica; a outra ainda em revisão será descartada.
        var keep = imports.Single(i => i.ExternalMessageId == "d-1");
        var detail = await s.GetJsonAsync<ImportDetailDto>($"/api/v1/imports/{keep.Id}");
        await s.ReadAsync<InvoiceDetailDto>(await s.PostAsync($"/api/v1/imports/{keep.Id}/confirm", new { residenceId = setup.ResidenceId, supplierId = setup.SupplierId, categoryId = setup.CategoryId, description = "Água", dueDate = "2027-01-15", amount = "98.76", competence = "2026-12" }, idempotencyKey: Guid.NewGuid().ToString()));

        string token;
        await using (var db = factory.CreateSystemContext())
        {
            token = (await db.Integrations.SingleAsync(i => i.Id == gmail.Id)).RefreshToken!;
        }

        await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync");
        var result = await s.ReadAsync<IntegrationDto>(await s.PostAsync($"/api/v1/integrations/{gmail.Id}/disconnect", new { discardPendingImports = true }));
        Assert.Equal("DESCONECTADA", result.Status);
        Assert.False(result.SyncEnabled);
        Assert.Contains(token, Mailbox.RevokedTokens);

        await using (var db = factory.CreateSystemContext())
        {
            Assert.Null((await db.Integrations.SingleAsync(i => i.Id == gmail.Id)).RefreshToken);
            Assert.Equal(0, await PendingSyncJobsAsync(db, gmail.Id!.Value));
            Assert.Equal(ImportStatus.CONCLUIDO, (await db.Imports.SingleAsync(i => i.Id == keep.Id)).Status);
            Assert.Equal(InvoiceState.ABERTA, (await db.Invoices.SingleAsync(i => i.Id == detail.Draft!.Id)).State);
            var discarded = await db.Imports.SingleAsync(i => i.OwnerUserId == s.UserId && i.ExternalMessageId == "d-2");
            Assert.Equal(("DESCARTADA_PELO_USUARIO", ImportStatus.FALHA), (discarded.ErrorCode, discarded.Status));
        }

        Assert.Equal("INTEGRACAO_INATIVA", (await (await s.PostAsync($"/api/v1/integrations/{gmail.Id}/sync")).ProblemAsync(HttpStatusCode.Conflict)).Code());
    }

    [Fact]
    public async Task Periodic_sync_is_opt_in_and_respects_the_interval()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, _) = await ConnectWithRuleAsync(s);

        async Task<int> PendingAsync()
        {
            await using var db = factory.CreateSystemContext();
            return await PendingSyncJobsAsync(db, gmail.Id!.Value);
        }

        await factory.Resolve<EmailSyncScheduler>().RunAsync(default);
        Assert.Equal(0, await PendingAsync());

        var updated = await s.ReadAsync<IntegrationDto>(await s.PatchAsync($"/api/v1/integrations/{gmail.Id}", new { syncEnabled = true, initialDays = 30 }));
        Assert.True(updated.SyncEnabled);
        Assert.Equal(30, updated.InitialDays);
        Assert.Equal("PERIODO_INVALIDO", (await (await s.PatchAsync($"/api/v1/integrations/{gmail.Id}", new { initialDays = 400 })).ProblemAsync(HttpStatusCode.BadRequest)).Code());

        await factory.Resolve<EmailSyncScheduler>().RunAsync(default);
        await factory.Resolve<EmailSyncScheduler>().RunAsync(default);
        Assert.Equal(1, await PendingAsync());
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Contains(Mailbox.Queries, q => q.EndsWith($"after:{factory.Clock.UtcNow.AddDays(-30):yyyy/MM/dd}", StringComparison.Ordinal));

        // Logo depois de sincronizar, não está "vencida".
        await factory.Resolve<EmailSyncScheduler>().RunAsync(default);
        Assert.Equal(0, await PendingAsync());
    }

    [Fact]
    public async Task Export_omits_tokens_and_account_deletion_revokes_access()
    {
        Mailbox.Clear();
        var s = await factory.RegisterAsync();
        var (gmail, _) = await ConnectWithRuleAsync(s);
        string token;
        await using (var db = factory.CreateSystemContext())
        {
            token = (await db.Integrations.SingleAsync(i => i.Id == gmail.Id)).RefreshToken!;
        }

        var export = await s.ReadAsync<PrivacyRequestDto>(await s.PostAsync("/api/v1/privacy/requests", new { type = "EXPORT", password = s.Password }));
        await factory.Jobs.DrainAsync(Lease, default);
        var json = await (await s.GetAsync($"/api/v1/privacy/requests/{export.Id}/download")).Content.ReadAsStringAsync();
        Assert.Contains("integrationRules", json, StringComparison.Ordinal);
        Assert.Contains(Sender, json, StringComparison.Ordinal);
        Assert.DoesNotContain(token, json, StringComparison.Ordinal);
        Assert.DoesNotContain("fake-refresh", json, StringComparison.Ordinal);

        await (await s.PostAsync("/api/v1/privacy/requests", new { type = "DELETE", password = s.Password, confirmation = "EXCLUIR" })).EnsureStatusAsync(HttpStatusCode.Accepted);
        await factory.Jobs.DrainAsync(Lease, default);
        Assert.Contains(token, Mailbox.RevokedTokens);
        await using (var db = factory.CreateSystemContext())
        {
            Assert.False(await db.Integrations.AnyAsync(i => i.OwnerUserId == s.UserId));
            Assert.False(await db.IntegrationRules.AnyAsync(i => i.OwnerUserId == s.UserId));
        }
    }
}
