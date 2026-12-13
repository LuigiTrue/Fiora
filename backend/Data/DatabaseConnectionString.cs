using Npgsql;

namespace Fiora.Data;

public static class DatabaseConnectionString
{
    public static string GetRequired(IConfiguration configuration, string environment)
    {
        string[] keys = environment switch
        {
            _ when string.Equals(environment, Environments.Development, StringComparison.OrdinalIgnoreCase)
                => ["ConnectionStrings:LocalConnection"],
            _ when string.Equals(environment, Environments.Production, StringComparison.OrdinalIgnoreCase)
                => ["DATABASE_URL", "AIVEN_DATABASE_URL"],
            _ => ["ConnectionStrings:DefaultConnection", "AIVEN_DATABASE_URL", "DATABASE_URL", "POSTGRES_URL"]
        };

        foreach (var key in keys)
        {
            var rawConnectionString = configuration[key];
            if (string.IsNullOrWhiteSpace(rawConnectionString))
                continue;

            var connectionString = Normalize(rawConnectionString);
            ValidateHost(connectionString, key);

            return connectionString;
        }

        throw new InvalidOperationException(
            $"Conexão PostgreSQL ausente no ambiente {environment}. Configure {string.Join(" ou ", keys)}.");
    }

    private static string Normalize(string rawConnectionString)
    {
        var connectionString = ExtractConnectionStringValue(rawConnectionString);

        if (!Uri.TryCreate(connectionString, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
        {
            return connectionString;
        }

        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo.ElementAtOrDefault(0) ?? string.Empty),
            Password = Uri.UnescapeDataString(userInfo.ElementAtOrDefault(1) ?? string.Empty),
            SslMode = SslMode.Require
        };

        return builder.ConnectionString;
    }

    private static string ExtractConnectionStringValue(string rawConnectionString)
    {
        var connectionString = rawConnectionString.Trim().Trim('"', '\'');

        if (connectionString.StartsWith("export ", StringComparison.OrdinalIgnoreCase))
            connectionString = connectionString["export ".Length..].TrimStart();

        var assignmentIndex = connectionString.IndexOf('=');
        if (assignmentIndex <= 0)
            return connectionString;

        var value = connectionString[(assignmentIndex + 1)..].Trim().Trim('"', '\'');
        if (value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Host=", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        return connectionString;
    }

    private static void ValidateHost(string connectionString, string sourceKey)
    {
        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                $"A conexão PostgreSQL configurada em {sourceKey} está inválida.",
                exception);
        }

        if (string.IsNullOrWhiteSpace(builder.Host))
        {
            throw new InvalidOperationException(
                $"A connection string em {sourceKey} não possui Host configurado.");
        }

        if (builder.Host.Any(char.IsWhiteSpace))
        {
            throw new InvalidOperationException(
                $"O Host da connection string em {sourceKey} contém espaço ou quebra de linha. Informe o host em uma única linha.");
        }
    }
}
