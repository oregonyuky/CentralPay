using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace CentralPay.Infrastructure;

/// <summary>
/// Desenvolvimento local: lê o arquivo <c>.env</c> da raiz do repositório (ignorado pelo git) e aplica as
/// chaves no formato do .NET (<c>Gmail__ClientId</c> → <c>Gmail:ClientId</c>). Só em Development; em
/// produção use variáveis de ambiente ou o cofre do provedor. Variáveis do sistema continuam valendo mais.
/// </summary>
public static class LocalDotEnv
{
    public static void AddLocalDotEnv(this IConfigurationManager configuration, IHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        var file = Find(environment.ContentRootPath);
        if (file is null)
        {
            return;
        }

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (line.Length == 0 || line.StartsWith('#') || eq <= 0)
            {
                continue;
            }

            var key = line[..eq].Trim();
            if (!key.Contains("__", StringComparison.Ordinal) || Environment.GetEnvironmentVariable(key) is not null)
            {
                continue; // só chaves do .NET; variável já definida no sistema tem prioridade
            }

            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && value[0] == value[^1] && value[0] is '"' or '\'')
            {
                value = value[1..^1];
            }

            if (value.Length > 0)
            {
                values[key.Replace("__", ":", StringComparison.Ordinal)] = value;
            }
        }

        configuration.AddInMemoryCollection(values);
    }

    private static string? Find(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (Directory.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return null; // não sai do repositório
            }
        }

        return null;
    }
}
