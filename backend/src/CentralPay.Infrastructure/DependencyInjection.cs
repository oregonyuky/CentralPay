using CentralPay.Application.Abstractions;
using CentralPay.Infrastructure.Jobs;
using CentralPay.Infrastructure.Persistence;
using CentralPay.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CentralPay.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registra persistência, armazenamento, e-mail e jobs. O chamador registra <see cref="IDataScope"/>
    /// (UserDataScope na API, SystemDataScope no worker).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? configuration["DATABASE_URL"]
            ?? throw new InvalidOperationException("Configure ConnectionStrings:Default (ou DATABASE_URL).");

        services.AddDbContext<AppDbContext>(o => o
            .UseNpgsql(ConnectionStrings.Normalize(connectionString), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history")));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        // Chaves de proteção (criptografia de códigos de pagamento e tickets) ficam fora do banco (RNF-07).
        var keysPath = configuration["DataProtection:KeysPath"] ?? "./data/keys";
        services.AddDataProtection()
            .SetApplicationName("CentralPay")
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath));

        services.TryAddSingleton<IClock, SystemClock>();
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.Section));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.Section));
        services.Configure<WorkerOptions>(configuration.GetSection(WorkerOptions.Section));
        services.Configure<ExtractionOptions>(configuration.GetSection(ExtractionOptions.Section));
        services.Configure<Application.Documents.DocumentOptions>(configuration.GetSection(Application.Documents.DocumentOptions.Section));

        services.AddSingleton<IDocumentStorage, LocalDocumentStorage>();
        services.AddSingleton<Application.Documents.IDocumentTextReader, DocumentTextReader>();
        services.AddSingleton<IEmailSender>(sp =>
        {
            var mode = sp.GetRequiredService<IOptions<EmailOptions>>().Value.Mode;
            return string.Equals(mode, "Smtp", StringComparison.OrdinalIgnoreCase)
                ? ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp)
                : ActivatorUtilities.CreateInstance<FileEmailSender>(sp);
        });
        services.AddScoped<IJobQueue, DbJobQueue>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IAccountEraser, AccountEraser>();
        services.AddSingleton<JobRunner>();

        // Gmail (fase 2): conector real por HTTP; o falso só em Development e nos testes.
        services.Configure<Application.Integrations.GmailOptions>(configuration.GetSection(Application.Integrations.GmailOptions.Section));
        services.AddHttpClient<GmailConnector>((sp, c) =>
            c.Timeout = TimeSpan.FromSeconds(Math.Max(5, sp.GetRequiredService<IOptions<Application.Integrations.GmailOptions>>().Value.TimeoutSeconds)));
        services.TryAddSingleton(sp =>
        {
            if (!sp.GetRequiredService<IHostEnvironment>().IsDevelopment())
            {
                throw new InvalidOperationException("Gmail:Mode=Fake só é permitido em Development.");
            }

            return new FakeEmailConnector(seedDemoMailbox: true);
        });
        services.AddTransient<Application.Integrations.IEmailConnector>(sp =>
            string.Equals(sp.GetRequiredService<IOptions<Application.Integrations.GmailOptions>>().Value.Mode, "Fake", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<FakeEmailConnector>()
                : sp.GetRequiredService<GmailConnector>());

        // Provedores de faturas (fase 3): só os contratados e homologados entram aqui. Hoje há apenas o DDA simulado,
        // ligado por Providers:EnableSimulated e aceito só em Development (os testes registram o seu).
        services.Configure<Application.Integrations.ProviderOptions>(configuration.GetSection(Application.Integrations.ProviderOptions.Section));
        if (configuration.GetValue<bool>($"{Application.Integrations.ProviderOptions.Section}:EnableSimulated"))
        {
            services.TryAddSingleton(sp => sp.GetRequiredService<IHostEnvironment>().IsDevelopment()
                ? new SimulatedDdaProvider(sp.GetRequiredService<IClock>())
                : throw new InvalidOperationException("Providers:EnableSimulated só é permitido em Development."));
            services.AddSingleton<Application.Integrations.IInvoiceProvider>(sp => sp.GetRequiredService<SimulatedDdaProvider>());
        }

        // Open Finance pelo acesso pessoal do Pluggy Passport (gratuito para os próprios dados): entra quando há Client ID.
        // Configuração incompleta não derruba a aplicação: o provedor fica indisponível e a partida avisa o que falta.
        services.Configure<PluggyOptions>(configuration.GetSection(PluggyOptions.Section));
        services.AddHttpClient(PluggyProvider.HttpClientName);
        if (!string.IsNullOrWhiteSpace(configuration[$"{PluggyOptions.Section}:ClientId"]))
        {
            services.TryAddSingleton<PluggyProvider>();
            services.AddSingleton<Application.Integrations.IInvoiceProvider>(sp => sp.GetRequiredService<PluggyProvider>());
        }

        return services;
    }
}

public static class ConnectionStrings
{
    /// <summary>Aceita string Npgsql ou URL postgres:// (ex.: Railway DATABASE_URL).</summary>
    public static string Normalize(string value)
    {
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
        };
        return builder.ConnectionString;
    }
}
