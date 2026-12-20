using System.Diagnostics;
using System.Security.Claims;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Documents;
using CentralPay.Domain.Common;
using CentralPay.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CentralPay.Api.Infrastructure;

public static class AppClaims
{
    public const string TimeZone = "cp:tz";
    public const string Name = "cp:name";
}

/// <summary>Titular autenticado derivado dos claims do cookie de sessão.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && TryUserId(out _);

    public Guid UserId => TryUserId(out var id) ? id : throw new UnauthorizedAccessException();

    public string TimeZoneId => Principal?.FindFirstValue(AppClaims.TimeZone) ?? TimeZones.Default;

    private bool TryUserId(out Guid id)
    {
        id = Guid.Empty;
        var value = Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        return value is not null && Guid.TryParse(value, out id);
    }
}

/// <summary>Adiciona fuso e nome ao principal da sessão.</summary>
public sealed class AppClaimsFactory(
    UserManager<AppUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    Microsoft.Extensions.Options.IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(AppClaims.TimeZone, user.TimeZoneId));
        identity.AddClaim(new Claim(AppClaims.Name, user.Name));
        return identity;
    }
}

/// <summary>Reautenticação via Identity (RF-006).</summary>
public sealed class IdentityPasswordVerifier(UserManager<AppUser> users) : IPasswordVerifier
{
    public async Task<bool> VerifyAsync(Guid userId, string password, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is not null && await users.CheckPasswordAsync(user, password);
    }
}

/// <summary>Erro HTTP com código estável (usado pelos endpoints de autenticação).</summary>
public sealed class ApiException(int status, string code, string message, IReadOnlyDictionary<string, string[]>? fieldErrors = null) : Exception(message)
{
    public int Status { get; } = status;

    public string Code { get; } = code;

    public IReadOnlyDictionary<string, string[]>? FieldErrors { get; } = fieldErrors;
}

/// <summary>Converte exceções em RFC Problem Details com code, message pt-BR, fieldErrors e traceId (11.4).</summary>
public sealed class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var (status, code, message, fields, details) = Map(ex);
            if (status >= 500)
            {
                logger.LogError(ex, "Erro não tratado em {Path}", context.Request.Path);
            }

            await Problems.WriteAsync(context, status, code, message, fields, details);
        }
    }

    private static (int Status, string Code, string Message, IReadOnlyDictionary<string, string[]>? Fields, object? Details) Map(Exception ex) => ex switch
    {
        DomainValidationException v => (400, v.Code, v.Message, v.Errors, null),
        DomainException d when d.Field is not null => (400, d.Code, d.Message, new Dictionary<string, string[]> { [d.Field] = [d.Message] }, null),
        DomainException d => (422, d.Code, d.Message, null, null),
        ApiException a => (a.Status, a.Code, a.Message, a.FieldErrors, null),
        NotFoundException n => (404, "NAO_ENCONTRADO", n.Message, null, null),
        ConflictException c => (409, c.Code, c.Message, null, c.Details),
        ConcurrencyException c => (409, "CONFLITO_CONCORRENCIA", c.Message, null, null),
        UniqueConstraintException => (409, "CONFLITO_UNICIDADE", "O registro conflita com outro já existente.", null, null),
        ForeignKeyException => (400, "VINCULO_INVALIDO", "Um dos vínculos informados é inválido.", null, null),
        ForbiddenException f => (403, "PROIBIDO", f.Message, null, null),
        UploadRejectedException u => (u.StatusCode, u.Code, u.Message, null, null),
        UnauthorizedAccessException => (401, "NAO_AUTENTICADO", "Sessão expirada ou inexistente. Entre novamente.", null, null),
        BadHttpRequestException b => (b.StatusCode, b.StatusCode == 413 ? "REQUISICAO_GRANDE_DEMAIS" : "REQUISICAO_INVALIDA", b.StatusCode == 413 ? "Requisição maior que o limite permitido." : "Requisição inválida.", null, null),
        System.Text.Json.JsonException => (400, "JSON_INVALIDO", "Corpo da requisição inválido.", null, null),
        OperationCanceledException => (499, "CANCELADA", "Requisição cancelada.", null, null),
        _ => (500, "ERRO_INTERNO", "Ocorreu um erro inesperado. Tente novamente.", null, null),
    };
}

public static class Problems
{
    public static async Task WriteAsync(HttpContext context, int status, string code, string message, IReadOnlyDictionary<string, string[]>? fieldErrors = null, object? details = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = message,
            Detail = message,
            Type = $"https://centralpay.local/problems/{code.ToLowerInvariant()}",
        };
        problem.Extensions["code"] = code;
        problem.Extensions["message"] = message;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        if (fieldErrors is not null)
        {
            problem.Extensions["fieldErrors"] = fieldErrors;
        }

        if (details is not null)
        {
            problem.Extensions["details"] = details;
        }

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, contentType: "application/problem+json");
    }
}

/// <summary>
/// Validação CSRF para métodos não seguros em /api/v1 (RNF-01). O token é obtido em GET /api/v1/auth/csrf
/// e enviado no cabeçalho X-CSRF-TOKEN; o cookie correspondente é HttpOnly e SameSite=Strict.
/// </summary>
public sealed class CsrfMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase)
            && !HttpMethods.IsGet(context.Request.Method)
            && !HttpMethods.IsHead(context.Request.Method)
            && !HttpMethods.IsOptions(context.Request.Method))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                await Problems.WriteAsync(context, 400, "CSRF_INVALIDO", "Token de segurança ausente ou expirado. Recarregue a página e tente novamente.");
                return;
            }
        }

        await next(context);
    }
}

/// <summary>Cabeçalhos de segurança e request ID para correlação (RNF-15).</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var requestId = context.Request.Headers["X-Request-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 64 || !requestId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            requestId = Guid.NewGuid().ToString("N");
        }

        context.TraceIdentifier = requestId;
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h["X-Request-Id"] = requestId;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h["Cross-Origin-Resource-Policy"] = "same-origin";
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                h.CacheControl = "no-store";
            }

            return Task.CompletedTask;
        });
        return next(context);
    }
}
