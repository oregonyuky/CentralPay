using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Organization;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Identity;
using CentralPay.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.Api;

/// <summary>
/// Seed opt-in com dados fictícios do cenário 7.3 (sem códigos de pagamento utilizáveis).
/// Senha lida de SEED_DEMO_PASSWORD; nunca usar em produção.
/// </summary>
public static class DemoSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config)
    {
        var email = config["SEED_DEMO_EMAIL"] ?? "demo@centralpay.local";
        var password = config["SEED_DEMO_PASSWORD"];
        if (string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Defina SEED_DEMO_PASSWORD (mínimo 10 caracteres) para criar o usuário de demonstração.");
            return;
        }

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        if (await users.FindByEmailAsync(email) is not null)
        {
            Console.WriteLine($"Usuário de demonstração {email} já existe; nada a fazer.");
            return;
        }

        var now = clock.UtcNow;
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            Name = "Pessoa Demonstração",
            TimeZoneId = TimeZones.Default,
            PolicyAcceptedAt = now,
            CreatedAt = now,
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            Console.Error.WriteLine("Falha ao criar usuário de demonstração: " + string.Join("; ", created.Errors.Select(e => e.Code)));
            return;
        }

        var db = ActivatorUtilities.CreateInstance<AppDbContext>(scope.ServiceProvider, new SystemDataScope());
        await SeedDataAsync(db, user.Id, TimeZones.Today(now, user.TimeZoneId), now);
        Console.WriteLine($"Usuário de demonstração criado: {email}");
    }

    /// <summary>Cria o cenário 7.3 na competência de <paramref name="today"/>. Reutilizado pelos testes (CT-17).</summary>
    public static async Task SeedDataAsync(AppDbContext db, Guid userId, DateOnly today, DateTimeOffset now)
    {
        var categories = CategoryService.InitialFor(userId).ToList();
        db.Categories.AddRange(categories);
        db.NotificationPreferences.Add(new NotificationPreference(userId));
        var home = new Residence(userId, "Casa", null);
        home.SetDefault(true);
        db.Residences.Add(home);
        await db.SaveChangesAsync();

        Category Cat(string name) => categories.First(c => c.Name == name);
        var month = Competence.Of(today);
        var scenario = new (string Supplier, string Category, decimal Amount, int Day, bool Paid)[]
        {
            ("Água", "Água", 110.40m, 10, false),
            ("Energia elétrica", "Energia", 300.00m, 15, false),
            ("Aluguel", "Aluguel", 1000.00m, 5, false),
            ("Internet", "Internet", 120.00m, 20, false),
            ("Condomínio", "Condomínio", 150.00m, 8, true),
        };

        foreach (var s in scenario)
        {
            var category = Cat(s.Category);
            var supplier = new Supplier(userId, s.Supplier, category.Id, null, null);
            db.Suppliers.Add(supplier);
            var due = RecurringRule.DueDateFor(month, s.Day);
            var invoice = Invoice.CreateDraft(
                userId,
                new InvoiceFields(home.Id, supplier.Id, category.Id, $"{s.Supplier} - {month:MM/yyyy}", month, null, due, s.Amount, null, null, null, "Dados fictícios de demonstração."),
                InvoiceSource.MANUAL);
            invoice.Confirm(now);
            db.Invoices.Add(invoice);
            db.InvoiceEvents.Add(new InvoiceEvent(userId, invoice.Id, ActorType.SISTEMA, null, EventTypes.Created, null, "{\"seed\":true}", now));
            db.InvoiceEvents.Add(new InvoiceEvent(userId, invoice.Id, ActorType.SISTEMA, null, EventTypes.Confirmed, null, "{\"seed\":true}", now));
            if (s.Paid)
            {
                invoice.RegisterInformedPayment(s.Amount);
                db.PaymentRecords.Add(new PaymentRecord(userId, invoice.Id, s.Amount, due < today ? due : today, PaymentMethod.PIX, null, userId));
                db.InvoiceEvents.Add(new InvoiceEvent(userId, invoice.Id, ActorType.SISTEMA, null, EventTypes.PaymentInformed, null, "{\"seed\":true}", now));
            }
        }

        await db.SaveChangesAsync();
    }
}
