using CentralPay.Api.Infrastructure;
using CentralPay.Application.Dashboard;
using CentralPay.Application.Documents;
using CentralPay.Application.Integrations;
using CentralPay.Application.Invoices;
using CentralPay.Application.Notifications;
using CentralPay.Application.Organization;
using CentralPay.Application.Privacy;
using CentralPay.Application.Recurrences;
using CentralPay.Application.Reports;
using CentralPay.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CentralPay.Api.Endpoints;

/// <summary>Endpoints REST do MVP (11.1), organizados por módulo. Todos exigem autenticação.</summary>
public static class DomainEndpoints
{
    public static void MapDomainEndpoints(this RouteGroupBuilder api)
    {
        MapOrganization(api);
        MapInvoices(api);
        MapDocuments(api);
        MapRecurrences(api);
        MapImports(api);
        MapIntegrations(api);
        MapDashboard(api);
        MapNotifications(api);
        MapPrivacy(api);
    }

    private static void MapOrganization(RouteGroupBuilder api)
    {
        var residences = api.MapGroup("/residences").WithTags("Residências").RequireAuthorization();
        residences.MapGet(string.Empty, (bool? includeArchived, ResidenceService s, CancellationToken ct) => s.ListAsync(includeArchived == true, ct));
        residences.MapPost(string.Empty, async (ResidenceRequest r, ResidenceService s, CancellationToken ct) =>
        {
            var dto = await s.CreateAsync(r, ct);
            return TypedResults.Created($"/api/v1/residences/{dto.Id}", dto);
        });
        residences.MapGet("/{id:guid}", (Guid id, ResidenceService s, CancellationToken ct) => s.GetAsync(id, ct));
        residences.MapPatch("/{id:guid}", (Guid id, ResidenceRequest r, ResidenceService s, CancellationToken ct) => s.UpdateAsync(id, r, ct));
        residences.MapPost("/{id:guid}/archive", (Guid id, ResidenceService s, CancellationToken ct) => s.ArchiveAsync(id, ct));

        var categories = api.MapGroup("/categories").WithTags("Categorias").RequireAuthorization();
        categories.MapGet(string.Empty, (bool? includeArchived, CategoryService s, CancellationToken ct) => s.ListAsync(includeArchived == true, ct));
        categories.MapPost(string.Empty, async (CategoryRequest r, CategoryService s, CancellationToken ct) =>
        {
            var dto = await s.CreateAsync(r, ct);
            return TypedResults.Created($"/api/v1/categories/{dto.Id}", dto);
        });
        categories.MapPatch("/{id:guid}", (Guid id, CategoryRequest r, CategoryService s, CancellationToken ct) => s.UpdateAsync(id, r, ct));
        categories.MapPost("/{id:guid}/archive", (Guid id, CategoryService s, CancellationToken ct) => s.ArchiveAsync(id, ct));

        var suppliers = api.MapGroup("/suppliers").WithTags("Fornecedores").RequireAuthorization();
        suppliers.MapGet(string.Empty, (string? search, bool? includeArchived, SupplierService s, CancellationToken ct) => s.ListAsync(search, includeArchived == true, ct));
        suppliers.MapPost(string.Empty, async (SupplierRequest r, SupplierService s, CancellationToken ct) =>
        {
            var dto = await s.CreateAsync(r, ct);
            return TypedResults.Created($"/api/v1/suppliers/{dto.Id}", dto);
        });
        suppliers.MapGet("/{id:guid}", (Guid id, SupplierService s, CancellationToken ct) => s.GetAsync(id, ct));
        suppliers.MapPatch("/{id:guid}", (Guid id, SupplierRequest r, SupplierService s, CancellationToken ct) => s.UpdateAsync(id, r, ct));
        suppliers.MapPost("/{id:guid}/archive", (Guid id, SupplierService s, CancellationToken ct) => s.ArchiveAsync(id, ct));
    }

    private static void MapInvoices(RouteGroupBuilder api)
    {
        var invoices = api.MapGroup("/invoices").WithTags("Faturas").RequireAuthorization();
        invoices.MapGet(string.Empty, ([AsParameters] InvoiceQueryParams q, InvoiceService s, CancellationToken ct) => s.ListAsync(q.ToQuery(), ct));
        invoices.MapPost(string.Empty, async (CreateInvoiceRequest r, InvoiceService s, CancellationToken ct) =>
        {
            var dto = await s.CreateAsync(r, ct);
            return TypedResults.Created($"/api/v1/invoices/{dto.Id}", dto);
        }).AddEndpointFilter<IdempotencyFilter>();
        invoices.MapGet("/{id:guid}", (Guid id, InvoiceService s, CancellationToken ct) => s.GetAsync(id, ct));
        invoices.MapPatch("/{id:guid}", async (Guid id, UpdateInvoiceRequest r, HttpRequest http, InvoiceService s, CancellationToken ct) =>
        {
            // Aceita If-Match com o rowVersion como alternativa ao campo no corpo.
            if (r.RowVersion is null && uint.TryParse(http.Headers.IfMatch.FirstOrDefault()?.Trim('"', 'W', '/'), out var v))
            {
                r = r with { RowVersion = v };
            }

            return await s.UpdateAsync(id, r, ct);
        });
        invoices.MapPost("/{id:guid}/confirm", (Guid id, ConfirmInvoiceRequest? r, InvoiceService s, CancellationToken ct) =>
            s.ConfirmAsync(id, r ?? new ConfirmInvoiceRequest(null, false), ct)).AddEndpointFilter<IdempotencyFilter>();
        invoices.MapPost("/{id:guid}/cancel", (Guid id, CancelInvoiceRequest r, InvoiceService s, CancellationToken ct) => s.CancelAsync(id, r, ct));
        invoices.MapPost("/{id:guid}/duplicate", async (Guid id, InvoiceService s, CancellationToken ct) =>
        {
            var dto = await s.DuplicateAsDraftAsync(id, ct);
            return TypedResults.Created($"/api/v1/invoices/{dto.Id}", dto);
        });
        invoices.MapGet("/{id:guid}/events", (Guid id, InvoiceService s, CancellationToken ct) => s.EventsAsync(id, ct));
        invoices.MapGet("/{id:guid}/payment-options", (Guid id, InvoiceService s, CancellationToken ct) => s.PaymentOptionsAsync(id, ct));
        invoices.MapPost("/{id:guid}/payment-code/reveal", (Guid id, RevealCodeRequest r, InvoiceService s, CancellationToken ct) => s.RevealCodeAsync(id, r, ct));
        invoices.MapPost("/{id:guid}/payments/manual", async (Guid id, ManualPaymentRequest r, PaymentService s, CancellationToken ct) =>
        {
            var dto = await s.RegisterManualAsync(id, r, ct);
            return TypedResults.Created($"/api/v1/invoices/{id}", dto);
        }).AddEndpointFilter<IdempotencyFilter>();
        invoices.MapPost("/{id:guid}/payments/{paymentId:guid}/reverse-record", (Guid id, Guid paymentId, ReversePaymentRequest r, PaymentService s, CancellationToken ct) =>
            s.ReverseAsync(id, paymentId, r, ct)).AddEndpointFilter<IdempotencyFilter>();
    }

    private static void MapDocuments(RouteGroupBuilder api)
    {
        api.MapGet("/invoices/{id:guid}/documents", (Guid id, DocumentService s, CancellationToken ct) => s.ListForInvoiceAsync(id, ct))
            .WithTags("Documentos").RequireAuthorization();
        api.MapPost("/invoices/{id:guid}/documents", async (Guid id, HttpRequest request, DocumentService s, CancellationToken ct) =>
        {
            var (file, form) = await ReadSingleFileAsync(request, ct);
            await using var stream = file.OpenReadStream();
            var dto = await s.AttachAsync(id, new UploadedFile(file.FileName, file.ContentType, file.Length, stream), form["purpose"].FirstOrDefault(), ct);
            return TypedResults.Created($"/api/v1/documents/{dto.Id}/download", dto);
        }).WithTags("Documentos").RequireAuthorization().DisableAntiforgery();

        api.MapGet("/documents/{id:guid}/download", async (Guid id, DocumentService s, CancellationToken ct) =>
        {
            var result = await s.DownloadAsync(id, ct);
            return Results.File(result.Content, result.MimeType, result.FileName, enableRangeProcessing: false);
        }).WithTags("Documentos").RequireAuthorization();
        api.MapDelete("/documents/{id:guid}", async (Guid id, DocumentService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return TypedResults.NoContent();
        }).WithTags("Documentos").RequireAuthorization();
    }

    private static void MapRecurrences(RouteGroupBuilder api)
    {
        var rec = api.MapGroup("/recurrences").WithTags("Recorrências").RequireAuthorization();
        rec.MapGet(string.Empty, (RecurrenceService s, CancellationToken ct) => s.ListAsync(ct));
        rec.MapPost(string.Empty, async (RecurrenceRequest r, RecurrenceService s, CancellationToken ct) =>
        {
            var dto = await s.CreateAsync(r, ct);
            return TypedResults.Created($"/api/v1/recurrences/{dto.Id}", dto);
        });
        rec.MapGet("/{id:guid}", (Guid id, RecurrenceService s, CancellationToken ct) => s.GetAsync(id, ct));
        rec.MapPatch("/{id:guid}", (Guid id, RecurrenceRequest r, RecurrenceService s, CancellationToken ct) => s.UpdateAsync(id, r, ct));
        rec.MapPost("/{id:guid}/pause", (Guid id, RecurrenceService s, CancellationToken ct) => s.PauseAsync(id, ct));
        rec.MapPost("/{id:guid}/resume", (Guid id, RecurrenceService s, CancellationToken ct) => s.ResumeAsync(id, ct));
    }

    private static void MapImports(RouteGroupBuilder api)
    {
        var imports = api.MapGroup("/imports").WithTags("Importações").RequireAuthorization();
        imports.MapGet(string.Empty, (string? status, int? page, int? pageSize, ImportService s, CancellationToken ct) => s.ListAsync(status, page, pageSize, ct));
        imports.MapPost(string.Empty, async (HttpRequest request, ImportService s, CancellationToken ct) =>
        {
            var (file, _) = await ReadSingleFileAsync(request, ct);
            await using var stream = file.OpenReadStream();
            var dto = await s.UploadAsync(new UploadedFile(file.FileName, file.ContentType, file.Length, stream), ct);
            return TypedResults.Created($"/api/v1/imports/{dto.Id}", dto);
        }).DisableAntiforgery();
        imports.MapGet("/{id:guid}", (Guid id, ImportService s, CancellationToken ct) => s.GetAsync(id, ct));
        imports.MapPost("/{id:guid}/confirm", (Guid id, ConfirmImportRequest r, ImportService s, CancellationToken ct) => s.ConfirmAsync(id, r, ct))
            .AddEndpointFilter<IdempotencyFilter>();
        imports.MapPost("/{id:guid}/retry", async (Guid id, ImportService s, CancellationToken ct) =>
            TypedResults.Accepted($"/api/v1/imports/{id}", await s.RetryExtractionAsync(id, ct)));
        imports.MapPost("/{id:guid}/discard", async (Guid id, ImportService s, CancellationToken ct) =>
        {
            await s.DiscardAsync(id, ct);
            return TypedResults.NoContent();
        });
    }

    private static void MapIntegrations(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/integrations").WithTags("Integrações");
        g.MapGet(string.Empty, (IntegrationService s, CancellationToken ct) => s.ListAsync(ct)).RequireAuthorization();
        g.MapPost("/gmail/connect", (IntegrationService s, CancellationToken ct) => s.StartGmailAsync(ct)).RequireAuthorization();

        // Retorno do Google (navegação de topo): sempre redireciona para a tela, nunca responde JSON.
        g.MapGet("/gmail/callback", async (string? state, string? code, string? error, HttpContext http, IntegrationService s, CancellationToken ct) =>
        {
            if (http.User.Identity?.IsAuthenticated != true)
            {
                return Results.Redirect("/app/integracoes?gmail=erro&motivo=SESSAO_EXPIRADA");
            }

            return Results.Redirect(await s.CompleteGmailAsync(state, code, error, ct));
        }).AllowAnonymous();

        // Provedores de faturas (fase 3, RF-051): só consulta, sempre para a fila de revisão.
        var providers = g.MapGroup("/providers").RequireAuthorization();
        providers.MapGet(string.Empty, (ProviderService s, CancellationToken ct) => s.ListAsync(ct));
        providers.MapPost("/{key}/connect", (string key, ProviderConnectRequest r, ProviderService s, CancellationToken ct) => s.ConnectAsync(key, r, ct));
        providers.MapPatch("/{key}", (string key, ProviderPatchRequest r, ProviderService s, CancellationToken ct) => s.UpdateAsync(key, r, ct));
        providers.MapPost("/{key}/sync", async (string key, bool? full, ProviderService s, CancellationToken ct) =>
            TypedResults.Accepted("/api/v1/integrations/providers", await s.SyncNowAsync(key, full == true, ct)));
        providers.MapPost("/{key}/disconnect", (string key, DisconnectRequest? r, ProviderService s, CancellationToken ct) =>
            s.DisconnectAsync(key, r ?? new DisconnectRequest(false), ct));

        var one = g.MapGroup("/{id:guid}").RequireAuthorization();
        one.MapPatch(string.Empty, (Guid id, IntegrationPatchRequest r, IntegrationService s, CancellationToken ct) => s.UpdateAsync(id, r, ct));
        one.MapPost("/rules", async (Guid id, RuleRequest r, IntegrationService s, CancellationToken ct) =>
            TypedResults.Created($"/api/v1/integrations/{id}", await s.AddRuleAsync(id, r, ct)));
        one.MapPatch("/rules/{ruleId:guid}", (Guid id, Guid ruleId, RuleRequest r, IntegrationService s, CancellationToken ct) => s.UpdateRuleAsync(id, ruleId, r, ct));
        one.MapDelete("/rules/{ruleId:guid}", (Guid id, Guid ruleId, IntegrationService s, CancellationToken ct) => s.DeleteRuleAsync(id, ruleId, ct));
        one.MapPost("/sync", async (Guid id, bool? full, IntegrationService s, CancellationToken ct) =>
            TypedResults.Accepted($"/api/v1/integrations/{id}", await s.SyncNowAsync(id, ct, full == true)));
        one.MapPost("/disconnect", (Guid id, DisconnectRequest? r, IntegrationService s, CancellationToken ct) =>
            s.DisconnectAsync(id, r ?? new DisconnectRequest(false), ct));
    }

    private static void MapDashboard(RouteGroupBuilder api)
    {
        api.MapGet("/dashboard", (string? month, Guid? residenceId, Guid? categoryId, Guid? supplierId, DashboardService s, CancellationToken ct) =>
            s.GetAsync(new DashboardFilter(month, residenceId, categoryId, supplierId), ct)).WithTags("Dashboard").RequireAuthorization();
        api.MapGet("/calendar", (string? month, Guid? residenceId, Guid? categoryId, Guid? supplierId, DashboardService s, CancellationToken ct) =>
            s.CalendarAsync(new DashboardFilter(month, residenceId, categoryId, supplierId), ct)).WithTags("Dashboard").RequireAuthorization();
        api.MapGet("/reports/invoices.csv", async ([AsParameters] InvoiceQueryParams q, CsvExportService s, CancellationToken ct) =>
        {
            var bytes = await s.ExportAsync(q.ToQuery(), ct);
            return Results.File(bytes, "text/csv; charset=utf-8", $"centralpay-faturas-{DateTime.UtcNow:yyyyMMdd}.csv");
        }).WithTags("Relatórios").RequireAuthorization();
    }

    private static void MapNotifications(RouteGroupBuilder api)
    {
        var n = api.MapGroup("/notifications").WithTags("Notificações").RequireAuthorization();
        n.MapGet(string.Empty, (bool? unreadOnly, int? page, int? pageSize, NotificationService s, CancellationToken ct) => s.ListAsync(unreadOnly == true, page, pageSize, ct));
        n.MapPost("/{id:guid}/read", async (Guid id, NotificationService s, CancellationToken ct) =>
        {
            await s.MarkReadAsync(id, ct);
            return TypedResults.NoContent();
        });
        n.MapPost("/read-all", async (NotificationService s, CancellationToken ct) => new { updated = await s.MarkAllReadAsync(ct) });

        var prefs = api.MapGroup("/notification-preferences").WithTags("Notificações").RequireAuthorization();
        prefs.MapGet(string.Empty, (NotificationService s, CancellationToken ct) => s.GetPreferencesAsync(ct));
        prefs.MapPatch(string.Empty, (NotificationPreferenceRequest r, NotificationService s, CancellationToken ct) => s.UpdatePreferencesAsync(r, ct));
    }

    private static void MapPrivacy(RouteGroupBuilder api)
    {
        var p = api.MapGroup("/privacy/requests").WithTags("Privacidade").RequireAuthorization();
        p.MapGet(string.Empty, (PrivacyService s, CancellationToken ct) => s.ListAsync(ct));
        p.MapPost(string.Empty, async (CreatePrivacyRequest r, PrivacyService s, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, CentralPay.Infrastructure.Persistence.AppDbContext db, CancellationToken ct) =>
        {
            var dto = await s.CreateAsync(r, ct);
            if (dto.Type == Domain.PrivacyRequestType.DELETE)
            {
                // Bloqueia novos logins e encerra a sessão imediatamente; o worker conclui a exclusão.
                var user = await users.GetUserAsync(http.User);
                if (user is not null)
                {
                    user.AccountStatus = AccountStatus.DeletionPending;
                    await users.UpdateAsync(user);
                    await users.UpdateSecurityStampAsync(user);
                    await DbTicketStore.RemoveAllForUserAsync(db, user.Id, ct);
                }

                await signIn.SignOutAsync();
            }

            return TypedResults.Accepted($"/api/v1/privacy/requests/{dto.Id}", dto);
        }).RequireRateLimiting("auth");
        p.MapGet("/{id:guid}/download", async (Guid id, PrivacyService s, CancellationToken ct) =>
        {
            var (content, fileName) = await s.DownloadAsync(id, ct);
            return Results.File(content, "application/json", fileName);
        });
    }

    private static async Task<(IFormFile File, IFormCollection Form)> ReadSingleFileAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasFormContentType)
        {
            throw new ApiException(415, "TIPO_NAO_SUPORTADO", "Envie o arquivo como multipart/form-data no campo 'file'.");
        }

        var form = await request.ReadFormAsync(ct);
        var file = form.Files.GetFile("file");
        if (file is null || form.Files.Count != 1)
        {
            throw new ApiException(400, "ARQUIVO_OBRIGATORIO", "Envie exatamente um arquivo no campo 'file'.");
        }

        return (file, form);
    }
}

/// <summary>Parâmetros de consulta de faturas (allowlist de filtros e ordenação, 11.4).</summary>
public sealed class InvoiceQueryParams
{
    public int? Page { get; init; }

    public int? PageSize { get; init; }

    public string? Sort { get; init; }

    public string? Direction { get; init; }

    [FromQuery(Name = "q")]
    public string? Search { get; init; }

    public string? Month { get; init; }

    public string? View { get; init; }

    public string? State { get; init; }

    public string? DueStatus { get; init; }

    public string? Source { get; init; }

    public Guid? ResidenceId { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? SupplierId { get; init; }

    public InvoiceQuery ToQuery() => new(Page, PageSize, Sort, Direction, Search, Month, View, State, DueStatus, Source, ResidenceId, CategoryId, SupplierId);
}
