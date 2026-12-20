using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CentralPay.Api.Infrastructure;

/// <summary>
/// Idempotency-Key (11.4): mesma chave + mesmo payload devolve o resultado original; payload diferente gera 409.
/// A proteção final contra duplicidade continua nas constraints e transações do banco.
/// </summary>
public sealed class IdempotencyFilter : IEndpointFilter
{
    public const string Header = "Idempotency-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers[Header].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key))
        {
            return await next(context);
        }

        if (key.Length > 100 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':'))
        {
            throw new ApiException(400, "IDEMPOTENCY_KEY_INVALIDA", "Idempotency-Key inválida (até 100 caracteres alfanuméricos, '-', '_' ou ':').");
        }

        var services = http.RequestServices;
        var user = services.GetRequiredService<ICurrentUser>();
        var clock = services.GetRequiredService<IClock>();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var jsonOptions = services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        var scope = $"{http.Request.Method} {http.GetEndpoint()?.DisplayName}";
        var payload = JsonSerializer.Serialize(
            context.Arguments.Where(a => a is not null and not CancellationToken && a.GetType().Namespace?.StartsWith("CentralPay", StringComparison.Ordinal) == true || a is Guid),
            jsonOptions);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(http.Request.Path + "|" + payload)));

        using (var s = scopes.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
            var existing = await db.IdempotencyRecords.FirstOrDefaultAsync(r => r.OwnerUserId == user.UserId && r.Key == key);
            if (existing is null)
            {
                db.IdempotencyRecords.Add(new IdempotencyRecord(user.UserId, key, scope, hash, clock.UtcNow));
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (UniqueConstraintException)
                {
                    throw new ConflictException("REQUISICAO_EM_ANDAMENTO", "Uma requisição com esta Idempotency-Key está em processamento.");
                }
            }
            else
            {
                if (existing.RequestHash != hash || existing.Scope != scope)
                {
                    throw new ConflictException("IDEMPOTENCIA_CONFLITO", "Esta Idempotency-Key já foi usada com outro conteúdo.");
                }

                if (existing.ResponseStatus is null)
                {
                    throw new ConflictException("REQUISICAO_EM_ANDAMENTO", "Uma requisição com esta Idempotency-Key está em processamento.");
                }

                http.Response.Headers["Idempotent-Replayed"] = "true";
                return Results.Text(existing.ResponseBody ?? string.Empty, "application/json", Encoding.UTF8, existing.ResponseStatus.Value);
            }
        }

        object? result;
        try
        {
            result = await next(context);
        }
        catch
        {
            // Falhou: libera a chave para nova tentativa (nenhum efeito foi persistido pelo caso de uso).
            using var s = scopes.CreateScope();
            var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.IdempotencyRecords.Where(r => r.OwnerUserId == user.UserId && r.Key == key).ExecuteDeleteAsync();
            throw;
        }

        var status = result is IStatusCodeHttpResult sc ? sc.StatusCode ?? 200 : 200;
        var value = result is IValueHttpResult v ? v.Value : result;
        var body = value is null ? null : JsonSerializer.Serialize(value, value.GetType(), jsonOptions);

        using (var s = scopes.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
            var record = await db.IdempotencyRecords.FirstAsync(r => r.OwnerUserId == user.UserId && r.Key == key);
            record.Complete(status, body, clock.UtcNow);
            await db.SaveChangesAsync();
        }

        return result;
    }
}
