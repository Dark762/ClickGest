using Npgsql;
using Xunit;

namespace ClickGest.Tests;

/// <summary>Build a uniquely named disposable database; never reset the database provided in the connection string.
///</summary>
public sealed class IsolatedPostgres : IAsyncLifetime
{
    private readonly string name = "clickgest_test_" + Guid.NewGuid().ToString("N");
    private string? admin;
    private bool created;
    public string ConnectionString { get; private set; } = "";
    public async Task InitializeAsync()
    {
        var value = Environment.GetEnvironmentVariable("CLICKGEST_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set CLICKGEST_TEST_CONNECTION to a dedicated PostgreSQL test server.");
        var cs = new NpgsqlConnectionStringBuilder(value);
        if (cs.Database != "postgres" || (cs.Host != "localhost" && cs.Host != "127.0.0.1"))
            throw new InvalidOperationException("Tests require a local isolated PostgreSQL server with database postgres.");
        cs.Pooling = false; admin = cs.ConnectionString;
        await using (var conn = new NpgsqlConnection(admin))
        {
            await conn.OpenAsync(); await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", conn); await cmd.ExecuteNonQueryAsync(); created = true;
        }
        cs.Database = name; ConnectionString = cs.ConnectionString;
        try
        {
            await using var conn = new NpgsqlConnection(ConnectionString); await conn.OpenAsync();
            var root = Path.Combine(AppContext.BaseDirectory, "Sql");
            foreach (var file in new[] { Path.Combine(root, "DB.SQL") }.Concat(Directory.GetFiles(Path.Combine(root, "Migrations"), "*.sql").OrderBy(x => x)))
            {
                await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(file), conn); await cmd.ExecuteNonQueryAsync();
            }
        }
        catch { await DisposeAsync(); throw; }
    }
    public async Task DisposeAsync()
    {
        if (!created || admin is null) return;
        await using var conn = new NpgsqlConnection(admin); await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync(); created = false;
    }
}
