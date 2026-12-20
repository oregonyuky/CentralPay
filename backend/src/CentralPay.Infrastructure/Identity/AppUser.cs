using Microsoft.AspNetCore.Identity;

namespace CentralPay.Infrastructure.Identity;

public static class AccountStatus
{
    public const string Active = "ATIVA";
    public const string DeletionPending = "EXCLUSAO_PENDENTE";
}

/// <summary>Usuário titular (ASP.NET Core Identity com chave UUID).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public const string CurrentPolicyVersion = "2026-12";

    public string Name { get; set; } = string.Empty;

    public string TimeZoneId { get; set; } = "America/Sao_Paulo";

    public string AccountStatus { get; set; } = Identity.AccountStatus.Active;

    public DateTimeOffset PolicyAcceptedAt { get; set; }

    public string PolicyVersion { get; set; } = CurrentPolicyVersion;

    public DateTimeOffset CreatedAt { get; set; }
}
