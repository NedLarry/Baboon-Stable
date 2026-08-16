using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace StrategicBaboon.IntegrationTests;

/// <summary>
/// Boots the real host in-process against a throwaway Postgres database.
/// </summary>
/// <remarks>
/// Deliberately not an in-memory provider. The behaviour under test is the money path, and
/// that path depends on things only a real Postgres has: the transaction the ledger writes
/// inside, and the <c>xmin</c> system column the wallet uses as a concurrency token. An
/// in-memory database would pass this test while proving nothing about either.
/// <para>
/// The host migrates and seeds itself on start when <c>Seeding:Enabled</c> is on, so the
/// factory only has to supply an empty database to point it at.
/// </para>
/// </remarks>
public class BaboonApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Where the scratch database is created. Overridable for CI.</summary>
    private static string AdminConnectionString =>
        Environment.GetEnvironmentVariable("BABOON_TEST_POSTGRES")
        ?? "Host=localhost;Database=postgres;Username=postgres;Password=admin@12345!;";

    private readonly string _databaseName = $"baboon_it_{Guid.NewGuid():N}"[..24];

    private string TestConnectionString
    {
        get
        {
            var builder = new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = _databaseName };

            return builder.ConnectionString;
        }
    }

    /// <summary>
    /// True when a Postgres we can create databases on is reachable. The integration test
    /// ignores itself rather than failing red when there is no server - a missing database is
    /// an absent environment, not a broken build.
    /// </summary>
    public static bool TryReachPostgres(out string detail)
    {
        try
        {
            using var connection = new NpgsqlConnection(AdminConnectionString);
            connection.Open();

            detail = connection.PostgreSqlVersion.ToString();

            return true;
        }
        catch (Exception ex)
        {
            detail = ex.Message;

            return false;
        }
    }

    public void CreateDatabase() => RunOnAdmin($"""CREATE DATABASE "{_databaseName}";""");

    public void DropDatabase()
    {
        // The host holds pooled connections open past disposal; without clearing them the drop
        // fails with "database is being accessed by other users" and leaks a database per run.
        NpgsqlConnection.ClearAllPools();

        RunOnAdmin($"""DROP DATABASE IF EXISTS "{_databaseName}" WITH (FORCE);""");
    }

    private void RunOnAdmin(string sql)
    {
        using var connection = new NpgsqlConnection(AdminConnectionString);
        connection.Open();

        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestConnectionString,

                // The host migrates and seeds on start behind this flag, which is exactly the
                // fixture this test needs.
                ["Seeding:Enabled"] = "true",

                // Signature enforcement off: this test never posts a callback, and leaving it
                // on would only assert something the unit tests already cover.
                ["NombaConnection:RequireWebhookSignature"] = "false",
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            DropDatabase();
        }
    }
}
