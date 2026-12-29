using Npgsql;

namespace ClickGest.Infrastructure.Persistence.Context;

/// <summary>Keep technical database sessions in UTC regardless of the database default.</summary>
internal static class PostgresSession
{
    internal static string ForBackend(string connectionString)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        settings["Timezone"] = "UTC";
        return settings.ConnectionString;
    }
}
