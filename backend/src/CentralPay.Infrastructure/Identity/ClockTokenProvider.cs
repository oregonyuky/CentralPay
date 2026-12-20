using System.Text;
using CentralPay.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentralPay.Infrastructure.Identity;

/// <summary>
/// Mesmo token do <see cref="DataProtectorTokenProvider{TUser}"/> (mesmo protetor e formato, então tokens
/// já emitidos continuam válidos), mas a criação e a expiração usam o <see cref="IClock"/> da aplicação
/// em vez do relógio do sistema. Assim a validade de 1 h da recuperação de senha (RF-004) segue o mesmo
/// tempo do resto do sistema e pode ser testada (CT-01).
/// </summary>
public sealed class ClockTokenProvider<TUser>(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<DataProtectionTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<TUser>> logger,
    IClock clock)
    : DataProtectorTokenProvider<TUser>(dataProtectionProvider, options, logger)
    where TUser : class
{
    public override async Task<string> GenerateAsync(string purpose, UserManager<TUser> manager, TUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        using var ms = new MemoryStream();
        var userId = await manager.GetUserIdAsync(user).ConfigureAwait(false);
        using (var writer = new BinaryWriter(ms, new UTF8Encoding(false, true), leaveOpen: true))
        {
            writer.Write(clock.UtcNow.UtcTicks);
            writer.Write(userId);
            writer.Write(purpose ?? string.Empty);
            string? stamp = null;
            if (manager.SupportsUserSecurityStamp)
            {
                stamp = await manager.GetSecurityStampAsync(user).ConfigureAwait(false);
            }

            writer.Write(stamp ?? string.Empty);
        }

        return Convert.ToBase64String(Protector.Protect(ms.ToArray()));
    }

    public override async Task<bool> ValidateAsync(string purpose, string token, UserManager<TUser> manager, TUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        try
        {
            var unprotected = Protector.Unprotect(Convert.FromBase64String(token));
            using var ms = new MemoryStream(unprotected);
            using var reader = new BinaryReader(ms, new UTF8Encoding(false, true), leaveOpen: true);

            var created = new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero);
            if (created + Options.TokenLifespan < clock.UtcNow)
            {
                return false;
            }

            var userId = reader.ReadString();
            if (!string.Equals(userId, await manager.GetUserIdAsync(user).ConfigureAwait(false), StringComparison.Ordinal))
            {
                return false;
            }

            if (!string.Equals(reader.ReadString(), purpose, StringComparison.Ordinal))
            {
                return false;
            }

            var stamp = reader.ReadString();
            if (reader.PeekChar() != -1)
            {
                return false;
            }

            if (manager.SupportsUserSecurityStamp)
            {
                return string.Equals(stamp, await manager.GetSecurityStampAsync(user).ConfigureAwait(false), StringComparison.Ordinal);
            }

            return stamp.Length == 0;
        }
        catch (Exception ex) when (ex is FormatException or System.Security.Cryptography.CryptographicException or EndOfStreamException or IOException or DecoderFallbackException)
        {
            // Token malformado, adulterado ou de outra chave: inválido, sem detalhes no log.
            return false;
        }
    }
}
