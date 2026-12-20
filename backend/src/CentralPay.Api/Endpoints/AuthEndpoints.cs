using System.Text;
using CentralPay.Api.Infrastructure;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Organization;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Identity;
using CentralPay.Infrastructure.Persistence;
using CentralPay.Infrastructure.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace CentralPay.Api.Endpoints;

public sealed record RegisterRequest(string? Name, string? Email, string? Password, bool AcceptPolicy);

public sealed record LoginRequest(string? Email, string? Password);

public sealed record ForgotPasswordRequest(string? Email);

public sealed record ResetPasswordRequest(string? Email, string? Token, string? NewPassword);

public sealed record ProfileRequest(string? Name, string? TimeZone);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public sealed record ChangeEmailRequest(string? NewEmail, string? Password);

public sealed record ConfirmEmailChangeRequest(string? NewEmail, string? Token);

public sealed record MeDto(Guid Id, string Name, string Email, string TimeZone, bool EmailConfirmed, string PolicyVersion, DateTimeOffset PolicyAcceptedAt);

public sealed record CsrfDto(string Token);

/// <summary>Conta, autenticação e preferências (RF-001..005).</summary>
public static class AuthEndpoints
{
    private const string GenericLoginError = "E-mail ou senha inválidos.";

    public static void MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Autenticação");

        auth.MapGet("/csrf", (HttpContext http, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(http);
            return TypedResults.Ok(new CsrfDto(tokens.RequestToken!));
        }).AllowAnonymous();

        auth.MapPost("/register", RegisterAsync).AllowAnonymous().RequireRateLimiting("auth");
        auth.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting("auth");
        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return TypedResults.NoContent();
        }).AllowAnonymous();
        auth.MapGet("/me", MeAsync).RequireAuthorization();
        auth.MapPost("/forgot-password", ForgotPasswordAsync).AllowAnonymous().RequireRateLimiting("auth");
        auth.MapPost("/reset-password", ResetPasswordAsync).AllowAnonymous().RequireRateLimiting("auth");

        var profile = api.MapGroup("/profile").WithTags("Perfil").RequireAuthorization();
        profile.MapPatch(string.Empty, UpdateProfileAsync);
        profile.MapPost("/password", ChangePasswordAsync).RequireRateLimiting("auth");
        profile.MapPost("/email", RequestEmailChangeAsync).RequireRateLimiting("auth");
        profile.MapPost("/email/confirm", ConfirmEmailChangeAsync).RequireRateLimiting("auth");
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        UserManager<AppUser> users,
        SignInManager<AppUser> signIn,
        AppDbContext db,
        IClock clock)
    {
        var errors = new Dictionary<string, string[]>();
        var name = request.Name?.Trim();
        var email = request.Email?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100)
        {
            errors["name"] = ["Informe seu nome (até 100 caracteres)."];
        }

        if (string.IsNullOrEmpty(email) || email.Length > 254 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
        {
            errors["email"] = ["Informe um e-mail válido."];
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors["password"] = ["Informe uma senha."];
        }

        if (!request.AcceptPolicy)
        {
            errors["acceptPolicy"] = ["É necessário aceitar a política de privacidade."];
        }

        if (errors.Count > 0)
        {
            throw new ApiException(400, "VALIDACAO", "Há campos inválidos.", errors);
        }

        var now = clock.UtcNow;
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            Name = name!,
            TimeZoneId = TimeZones.Default,
            PolicyAcceptedAt = now,
            PolicyVersion = AppUser.CurrentPolicyVersion,
            CreatedAt = now,
        };

        await using var tx = await db.Database.BeginTransactionAsync();
        var result = await users.CreateAsync(user, request.Password!);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                // Mensagem neutra: não confirma explicitamente a existência da conta.
                throw new ApiException(400, "CADASTRO_INDISPONIVEL", "Não foi possível concluir o cadastro com esses dados. Se você já possui conta, entre ou recupere a senha.");
            }

            throw new ApiException(400, "VALIDACAO", "Senha não atende aos requisitos.", new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => IdentityMessages.Translate(e)).ToArray() });
        }

        db.Categories.AddRange(CategoryService.InitialFor(user.Id));
        db.NotificationPreferences.Add(new NotificationPreference(user.Id));
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await signIn.SignInAsync(user, isPersistent: false);
        return TypedResults.Created("/api/v1/auth/me", ToMe(user));
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            throw new ApiException(401, "CREDENCIAIS_INVALIDAS", GenericLoginError);
        }

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            // Executa um hash para reduzir diferença de tempo entre conta existente e inexistente.
            users.PasswordHasher.HashPassword(new AppUser(), request.Password);
            throw new ApiException(401, "CREDENCIAIS_INVALIDAS", GenericLoginError);
        }

        var result = await signIn.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            throw new ApiException(401, "CREDENCIAIS_INVALIDAS", GenericLoginError);
        }

        return TypedResults.Ok(ToMe(user));
    }

    private static async Task<IResult> MeAsync(ICurrentUser current, UserManager<AppUser> users)
    {
        var user = await users.FindByIdAsync(current.UserId.ToString())
            ?? throw new ApiException(401, "NAO_AUTENTICADO", "Sessão inválida.");
        return TypedResults.Ok(ToMe(user));
    }

    /// <summary>Sempre 202, exista ou não a conta (proteção contra enumeração, RNF-02).</summary>
    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        UserManager<AppUser> users,
        IEmailSender email,
        IOptions<EmailOptions> emailOptions,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var user = await users.FindByEmailAsync(request.Email.Trim());
            if (user is not null && user.AccountStatus == AccountStatus.Active)
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                var link = $"{emailOptions.Value.PublicBaseUrl.TrimEnd('/')}/redefinir-senha?email={Uri.EscapeDataString(user.Email!)}&token={encoded}";
                await email.SendAsync(
                    user.Email!,
                    "CentralPay — redefinição de senha",
                    $"Olá, {user.Name}.\n\nRecebemos um pedido para redefinir sua senha. O link abaixo vale por 1 hora e pode ser usado uma única vez:\n\n{link}\n\nSe você não fez esse pedido, ignore este e-mail.",
                    ct);
            }
        }

        return TypedResults.Accepted((string?)null, new { message = "Se o e-mail estiver cadastrado, enviaremos as instruções de redefinição." });
    }

    private static async Task<IResult> ResetPasswordAsync(ResetPasswordRequest request, UserManager<AppUser> users, AppDbContext db)
    {
        const string invalid = "Link de redefinição inválido ou expirado. Solicite um novo.";
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrEmpty(request.NewPassword))
        {
            throw new ApiException(400, "TOKEN_INVALIDO", invalid);
        }

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            throw new ApiException(400, "TOKEN_INVALIDO", invalid);
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch (FormatException)
        {
            throw new ApiException(400, "TOKEN_INVALIDO", invalid);
        }

        var result = await users.ResetPasswordAsync(user, token, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "InvalidToken"))
            {
                throw new ApiException(400, "TOKEN_INVALIDO", invalid);
            }

            throw new ApiException(400, "VALIDACAO", "Senha não atende aos requisitos.", new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(IdentityMessages.Translate).ToArray() });
        }

        // A troca de senha atualiza o security stamp (token de uso único) e encerra todas as sessões.
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await DbTicketStore.RemoveAllForUserAsync(db, user.Id, CancellationToken.None);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> UpdateProfileAsync(ProfileRequest request, ICurrentUser current, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var user = await users.FindByIdAsync(current.UserId.ToString()) ?? throw new UnauthorizedAccessException();
        var errors = new Dictionary<string, string[]>();
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100)
        {
            errors["name"] = ["Informe seu nome (até 100 caracteres)."];
        }

        var tz = string.IsNullOrWhiteSpace(request.TimeZone) ? user.TimeZoneId : request.TimeZone.Trim();
        if (!TimeZones.IsValid(tz))
        {
            errors["timeZone"] = ["Fuso horário inválido."];
        }

        if (errors.Count > 0)
        {
            throw new ApiException(400, "VALIDACAO", "Há campos inválidos.", errors);
        }

        user.Name = name!;
        user.TimeZoneId = tz;
        await users.UpdateAsync(user);
        await signIn.RefreshSignInAsync(user);
        return TypedResults.Ok(ToMe(user));
    }

    private static async Task<IResult> ChangePasswordAsync(ChangePasswordRequest request, ICurrentUser current, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db)
    {
        var user = await users.FindByIdAsync(current.UserId.ToString()) ?? throw new UnauthorizedAccessException();
        if (string.IsNullOrEmpty(request.CurrentPassword) || string.IsNullOrEmpty(request.NewPassword))
        {
            throw new ApiException(400, "VALIDACAO", "Informe a senha atual e a nova senha.");
        }

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "PasswordMismatch"))
            {
                throw new ApiException(400, "VALIDACAO", "Senha atual incorreta.", new Dictionary<string, string[]> { ["currentPassword"] = ["Senha atual incorreta."] });
            }

            throw new ApiException(400, "VALIDACAO", "Senha não atende aos requisitos.", new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(IdentityMessages.Translate).ToArray() });
        }

        // Encerra todas as sessões e cria uma nova para o dispositivo atual.
        await DbTicketStore.RemoveAllForUserAsync(db, user.Id, CancellationToken.None);
        await signIn.SignInAsync(user, isPersistent: false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RequestEmailChangeAsync(
        ChangeEmailRequest request,
        ICurrentUser current,
        UserManager<AppUser> users,
        IEmailSender email,
        IOptions<EmailOptions> emailOptions,
        CancellationToken ct)
    {
        var user = await users.FindByIdAsync(current.UserId.ToString()) ?? throw new UnauthorizedAccessException();
        var newEmail = request.NewEmail?.Trim();
        if (string.IsNullOrEmpty(newEmail) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(newEmail))
        {
            throw new ApiException(400, "VALIDACAO", "Informe um e-mail válido.", new Dictionary<string, string[]> { ["newEmail"] = ["Informe um e-mail válido."] });
        }

        if (string.IsNullOrEmpty(request.Password) || !await users.CheckPasswordAsync(user, request.Password))
        {
            throw new ApiException(400, "VALIDACAO", "Senha incorreta.", new Dictionary<string, string[]> { ["password"] = ["Senha incorreta."] });
        }

        var token = await users.GenerateChangeEmailTokenAsync(user, newEmail);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = $"{emailOptions.Value.PublicBaseUrl.TrimEnd('/')}/app/configuracoes?confirmEmail={Uri.EscapeDataString(newEmail)}&token={encoded}";
        await email.SendAsync(newEmail, "CentralPay — confirme seu novo e-mail", $"Olá, {user.Name}.\n\nPara confirmar a troca de e-mail da sua conta, acesse (válido por 1 hora):\n\n{link}\n\nSe você não pediu essa alteração, ignore este e-mail.", ct);
        return TypedResults.Accepted((string?)null, new { message = "Enviamos um link de confirmação para o novo e-mail." });
    }

    private static async Task<IResult> ConfirmEmailChangeAsync(ConfirmEmailChangeRequest request, ICurrentUser current, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var user = await users.FindByIdAsync(current.UserId.ToString()) ?? throw new UnauthorizedAccessException();
        const string invalid = "Link de confirmação inválido ou expirado.";
        if (string.IsNullOrWhiteSpace(request.NewEmail) || string.IsNullOrWhiteSpace(request.Token))
        {
            throw new ApiException(400, "TOKEN_INVALIDO", invalid);
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch (FormatException)
        {
            throw new ApiException(400, "TOKEN_INVALIDO", invalid);
        }

        var newEmail = request.NewEmail.Trim();
        var result = await users.ChangeEmailAsync(user, newEmail, token);
        if (!result.Succeeded)
        {
            throw new ApiException(400, "TOKEN_INVALIDO", result.Errors.Any(e => e.Code is "DuplicateEmail") ? "Não foi possível usar este e-mail." : invalid);
        }

        await users.SetUserNameAsync(user, newEmail);
        await signIn.RefreshSignInAsync(user);
        return TypedResults.Ok(ToMe(user));
    }

    private static MeDto ToMe(AppUser u) => new(u.Id, u.Name, u.Email ?? string.Empty, u.TimeZoneId, u.EmailConfirmed, u.PolicyVersion, u.PolicyAcceptedAt);
}

public static class IdentityMessages
{
    public static string Translate(IdentityError e) => e.Code switch
    {
        "PasswordTooShort" => "A senha deve ter pelo menos 10 caracteres.",
        "PasswordRequiresUniqueChars" => "A senha deve ter mais caracteres diferentes.",
        "PasswordRequiresDigit" => "A senha deve conter um número.",
        "PasswordRequiresLower" => "A senha deve conter uma letra minúscula.",
        "PasswordRequiresUpper" => "A senha deve conter uma letra maiúscula.",
        "PasswordRequiresNonAlphanumeric" => "A senha deve conter um símbolo.",
        "InvalidEmail" or "InvalidUserName" => "E-mail inválido.",
        _ => "Valor inválido.",
    };
}
