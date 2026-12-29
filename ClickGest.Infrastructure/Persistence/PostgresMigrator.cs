using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Npgsql;
using ClickGest.Infrastructure.Persistence.Context;

namespace ClickGest.Infrastructure.Persistence;

/// <summary>Explicit, transactional SQL migration runner. Never bootstraps an existing database.</summary>
public static class PostgresMigrator
{
    private const long LockId = 0x434749434b474553L; // stable ClickGest migration lock
    private static readonly Assembly Assembly = typeof(PostgresMigrator).Assembly;
    private static string Read(string resource)
    {
        using var stream = Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException("Missing SQL resource.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }
    public static async Task<int> RunAsync(string connectionString, bool initializeEmpty = false, CancellationToken ct = default)
    {
        await using var connection = new NpgsqlConnection(PostgresSession.ForBackend(connectionString));
        await connection.OpenAsync(ct);
        async Task<object?> Scalar(string sql, NpgsqlTransaction? tx = null)
        {
            await using var cmd = new NpgsqlCommand(sql, connection, tx) { CommandTimeout = 120 };
            return await cmd.ExecuteScalarAsync(ct);
        }
        async Task Execute(string sql, NpgsqlTransaction? tx = null)
        {
            await using var cmd = new NpgsqlCommand(sql, connection, tx) { CommandTimeout = 120 };
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await Scalar($"SELECT pg_advisory_lock({LockId})");
        try
        {
            bool exists = (bool)(await Scalar("SELECT to_regclass('management.customers') IS NOT NULL AND to_regclass('security.users') IS NOT NULL"))!;
            if (initializeEmpty)
            {
                bool empty = (bool)(await Scalar("SELECT NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname IN ('management','security') AND c.relkind IN ('r','p','v','m','f'))"))!;
                if (!empty) throw new InvalidOperationException("Inicialización rechazada: la base contiene objetos ClickGest. Usa --cg-migrate.");
                await using var bootstrap = await connection.BeginTransactionAsync(ct);
                await Execute(Read("ClickGest.Sql.DB.SQL"), bootstrap);
                await bootstrap.CommitAsync(ct);
                exists = true;
            }
            if (!exists) throw new InvalidOperationException("Esquema ClickGest no encontrado. Solo una base vacía puede inicializarse con --cg-init-db.");
            await Execute("""
                CREATE TABLE IF NOT EXISTS Security.schema_migrations(
                    version text PRIMARY KEY, checksum text NOT NULL,
                    applied_at timestamptz NOT NULL DEFAULT now())
                """);
            int applied = 0;
            foreach (var resource in Assembly.GetManifestResourceNames()
                .Where(x => x.StartsWith("ClickGest.Sql.Migrations.", StringComparison.Ordinal) && x.EndsWith(".sql", StringComparison.Ordinal))
                .OrderBy(x => x, StringComparer.Ordinal))
            {
                var version = resource["ClickGest.Sql.Migrations.".Length..];
                var script = Read(resource);
                var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(script)));
                await using var tx = await connection.BeginTransactionAsync(ct);
                await using var lookup = new NpgsqlCommand("SELECT checksum FROM Security.schema_migrations WHERE version=@version", connection, tx);
                lookup.Parameters.AddWithValue("version", version);
                var stored = await lookup.ExecuteScalarAsync(ct) as string;
                if (stored is not null)
                {
                    if (stored != checksum) throw new InvalidOperationException($"La migración {version} cambió después de aplicarse.");
                    await tx.CommitAsync(ct);
                    continue;
                }
                // The four historical scripts wrapped themselves in BEGIN/COMMIT.
                // Strip only outer standalone markers; the journal and SQL share this transaction.
                var body = Regex.Replace(script, @"\A\s*BEGIN;\s*|\s*COMMIT;\s*\z", "", RegexOptions.IgnoreCase);
                await Execute(body, tx);
                await using var journal = new NpgsqlCommand("INSERT INTO Security.schema_migrations(version,checksum) VALUES(@version,@checksum)", connection, tx);
                journal.Parameters.AddWithValue("version", version);
                journal.Parameters.AddWithValue("checksum", checksum);
                await journal.ExecuteNonQueryAsync(ct);
                await tx.CommitAsync(ct);
                applied++;
            }
            return applied;
        }
        finally
        {
            // Closing the dedicated connection also releases the lock if the command fails.
            await using var unlock = new NpgsqlCommand($"SELECT pg_advisory_unlock({LockId})", connection);
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
