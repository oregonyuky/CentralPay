using CentralPay.Application.Integrations;
using System.Text.Json;
using CentralPay.Application.Common;
using CentralPay.Application.Dashboard;
using CentralPay.Application.Documents;
using CentralPay.Application.Invoices;
using CentralPay.Application.Notifications;
using CentralPay.Application.Organization;
using CentralPay.Application.Privacy;
using CentralPay.Application.Recurrences;
using CentralPay.Application.Reports;
using CentralPay.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace CentralPay.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddOptions<DocumentOptions>();
        services.AddScoped<LinkGuard>();
        services.AddScoped<ResidenceService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<SupplierService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<RecurrenceService>();
        services.AddScoped<RecurrenceGenerator>();
        services.AddScoped<DocumentService>();
        services.AddScoped<ImportService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<CsvExportService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<AlertGenerator>();
        services.AddScoped<PrivacyService>();
        services.AddScoped<PrivacyProcessor>();
        services.AddScoped<IInvoiceExtractor, InvoiceExtractor>();
        services.AddScoped<ImportExtractionProcessor>();
        services.AddScoped<IntegrationService>();
        services.AddScoped<EmailSyncProcessor>();
        services.AddScoped<ProviderService>();
        services.AddScoped<ProviderSyncProcessor>();
        services.AddScoped<ProviderSyncScheduler>();
        services.AddScoped<EmailSyncScheduler>();
        services.AddScoped<JobDispatcher>();
        return services;
    }
}

/// <summary>Despacha jobs persistentes para os casos de uso correspondentes.</summary>
public sealed class JobDispatcher(RecurrenceGenerator recurrences, AlertGenerator alerts, PrivacyProcessor privacy, ImportExtractionProcessor extraction, EmailSyncProcessor emailSync, EmailSyncScheduler emailScheduler, ProviderSyncProcessor providerSync, ProviderSyncScheduler providerScheduler)
{
    public async Task RunAsync(Job job, CancellationToken ct)
    {
        switch (job.Type)
        {
            case Jobs.GenerateRecurrences:
                await recurrences.RunAsync(ct);
                break;
            case Jobs.GenerateAlerts:
                await alerts.RunAsync(ct);
                break;
            case Jobs.ProcessPrivacyRequest:
                using (var doc = JsonDocument.Parse(job.Payload))
                {
                    var id = doc.RootElement.GetProperty("requestId").GetGuid();
                    await privacy.ProcessAsync(id, ct);
                }

                break;
            case Jobs.ExtractImport:
                using (var doc = JsonDocument.Parse(job.Payload))
                {
                    var importId = doc.RootElement.GetProperty("importId").GetGuid();
                    var ownerUserId = doc.RootElement.GetProperty("ownerUserId").GetGuid();
                    await extraction.ProcessAsync(importId, ownerUserId, ct);
                }

                break;
            case Jobs.SyncEmail:
                using (var doc = JsonDocument.Parse(job.Payload))
                {
                    var integrationId = doc.RootElement.GetProperty("integrationId").GetGuid();
                    var ownerUserId = doc.RootElement.GetProperty("ownerUserId").GetGuid();
                    await emailSync.ProcessAsync(integrationId, ownerUserId, ct);
                }

                break;
            case Jobs.ScheduleEmailSync:
                // A mesma agenda horária cobre o Gmail e os provedores de faturas; cada um respeita seu intervalo.
                await emailScheduler.RunAsync(ct);
                await providerScheduler.RunAsync(ct);
                break;
            case Jobs.SyncProvider:
                using (var doc = JsonDocument.Parse(job.Payload))
                {
                    var integrationId = doc.RootElement.GetProperty("integrationId").GetGuid();
                    var ownerUserId = doc.RootElement.GetProperty("ownerUserId").GetGuid();
                    await providerSync.ProcessAsync(integrationId, ownerUserId, ct);
                }

                break;
            case Jobs.Cleanup:
                await privacy.CleanupAsync(ct);
                break;
            default:
                throw new InvalidOperationException($"Tipo de job desconhecido: {job.Type}");
        }
    }
}
