using System.Security.Claims;
using CentralPay.Application.Abstractions;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CentralPay.Infrastructure.Identity;

/// <summary>
/// Armazena o ticket de autenticação no servidor; o cookie carrega apenas o identificador da sessão.
/// Permite invalidar a sessão no logout (RF-003) e, futuramente, gerenciar sessões ativas (RF-007).
/// </summary>
public sealed class DbTicketStore(IServiceScopeFactory scopes, IDataProtectionProvider protection) : ITicketStore
{
    private readonly IDataProtector _protector = protection.CreateProtector("CentralPay.AuthTicket.v1");

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var userId = Guid.Parse(ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var session = new AuthSession(userId, Serialize(ticket), ticket.Properties.ExpiresUtc, clock.UtcNow);
        db.AuthSessions.Add(session);
        await db.SaveChangesAsync();
        return session.Id.ToString("N");
    }

    public async Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        if (!Guid.TryParseExact(key, "N", out var id))
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var session = await db.AuthSessions.FirstOrDefaultAsync(s => s.Id == id);
        if (session is not null)
        {
            session.Renew(Serialize(ticket), ticket.Properties.ExpiresUtc, clock.UtcNow);
            await db.SaveChangesAsync();
        }
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!Guid.TryParseExact(key, "N", out var id))
        {
            return null;
        }

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var session = await db.AuthSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (session is null || session.ExpiresAt < clock.UtcNow)
        {
            return null;
        }

        try
        {
            return TicketSerializer.Default.Deserialize(_protector.Unprotect(session.Ticket));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    public async Task RemoveAsync(string key)
    {
        if (!Guid.TryParseExact(key, "N", out var id))
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.AuthSessions.Where(s => s.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>Encerra todas as sessões do usuário (troca de senha, exclusão de conta).</summary>
    public static Task RemoveAllForUserAsync(AppDbContext db, Guid userId, CancellationToken ct) =>
        db.AuthSessions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);

    private byte[] Serialize(AuthenticationTicket ticket) => _protector.Protect(TicketSerializer.Default.Serialize(ticket));
}
