using CentralPay.Application.Abstractions;
using CentralPay.Application.Integrations;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using CentralPay.Infrastructure;
using CentralPay.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace CentralPay.IntegrationTests;

/// <summary>Provedor simulado da fase 3: códigos fictícios válidos e bloqueio fora de Development.</summary>
public class SimulatedProviderTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "testes";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ServiceProvider Build(string environment, bool enableSimulated, Dictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Database=nao-usado",
            ["Providers:EnableSimulated"] = enableSimulated ? "true" : "false",
        };
        foreach (var (k, v) in extra ?? [])
        {
            values[k] = v;
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new Env(environment));
        services.AddLogging();
        services.AddInfrastructure(config);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Simulated_provider_is_refused_outside_development()
    {
        using var production = Build(Environments.Production, enableSimulated: true);
        Assert.Throws<InvalidOperationException>(() => production.GetServices<IInvoiceProvider>().ToList());

        using var off = Build(Environments.Production, enableSimulated: false);
        Assert.Empty(off.GetServices<IInvoiceProvider>());

        using var dev = Build(Environments.Development, enableSimulated: true);
        Assert.Equal(SimulatedDdaProvider.ProviderKey, Assert.Single(dev.GetServices<IInvoiceProvider>()).Info.Key);
    }

    [Fact]
    public void Pluggy_is_registered_only_with_a_client_id_and_offered_only_to_its_owner()
    {
        using var none = Build(Environments.Production, enableSimulated: false);
        Assert.Empty(none.GetServices<IInvoiceProvider>());

        using var configured = Build(Environments.Production, enableSimulated: false, new()
        {
            ["Pluggy:ClientId"] = "cliente-teste",
            ["Pluggy:ClientSecret"] = "segredo-teste",
            ["Pluggy:ItemIds"] = "item-1",
            ["Pluggy:OwnerEmail"] = "titular@teste.local",
        });
        var pluggy = Assert.Single(configured.GetServices<IInvoiceProvider>());
        Assert.Equal(PluggyProvider.ProviderKey, pluggy.Info.Key);
        Assert.True(pluggy.IsAvailableFor("TITULAR@teste.local"));
        Assert.False(pluggy.IsAvailableFor("outra@teste.local"));

        // Faltando o e-mail da dona dos dados, ninguém vê o provedor (falha fechada).
        using var incomplete = Build(Environments.Production, enableSimulated: false, new() { ["Pluggy:ClientId"] = "cliente-teste" });
        Assert.False(Assert.Single(incomplete.GetServices<IInvoiceProvider>()).IsAvailableFor("titular@teste.local"));
    }

    [Theory]
    [InlineData("2026-12-10", "650.00")]
    [InlineData("2025-02-21", "1.00")]
    [InlineData("2025-02-22", "389.90")]
    [InlineData("2049-12-31", "99999.99")]
    public void Fictitious_bank_lines_are_structurally_valid_and_carry_the_amount(string due, string amount)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);
        var line = SimulatedDdaProvider.FictitiousBankLine(value, DateOnly.Parse(due, System.Globalization.CultureInfo.InvariantCulture));
        var result = PaymentCodeValidator.ValidatePaymentLine(line);
        Assert.True(result.IsValid, result.ErrorMessage);
        Assert.Equal(value, result.EmbeddedAmount);
        Assert.StartsWith("999", line, StringComparison.Ordinal); // banco fictício
    }

    [Fact]
    public async Task Revoked_or_foreign_credentials_are_refused()
    {
        var provider = new SimulatedDdaProvider(new CentralPay.IntegrationTests.Infrastructure.MutableClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));
        var grant = await provider.ConnectAsync(Guid.NewGuid(), default);
        Assert.NotEmpty(await provider.ListBillsAsync(grant.Credential, new DateOnly(2026, 11, 1), default));
        await Assert.ThrowsAsync<ProviderAuthorizationException>(() => provider.ListBillsAsync("outra-coisa", new DateOnly(2026, 11, 1), default));
        await provider.RevokeAsync(grant.Credential, default);
        await Assert.ThrowsAsync<ProviderAuthorizationException>(() => provider.ListBillsAsync(grant.Credential, new DateOnly(2026, 11, 1), default));
    }

    [Theory]
    [InlineData("Condomínio  Residencial Fictício", "condominio residencial ficticio")]
    [InlineData(" ESCOLA FICTÍCIA ", "escola ficticia")]
    public void Names_fold_case_accents_and_spaces(string a, string b) => Assert.Equal(Names.Fold(b), Names.Fold(a));

    [Theory]
    [InlineData("")]
    [InlineData("Com Espaço")]
    [InlineData("chave_invalida")]
    public void Provider_key_must_be_simple(string key) =>
        Assert.Throws<ArgumentException>(() => Integration.ForProvider(Guid.NewGuid(), key, 60));

    [Fact]
    public void Provider_connections_cannot_be_built_as_plain_integrations() =>
        Assert.Throws<ArgumentException>(() => new Integration(Guid.NewGuid(), IntegrationType.PROVEDOR));
}
