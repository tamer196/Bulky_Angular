using System.Data.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace BulkyWeb.Tests;

/// <summary>
/// A new, empty database name on the test SQL Server (no schema: the application has to create it) that is dropped on dispose.
/// Each test gets its own, so one test's data never leaks into another.
/// </summary>
public sealed class FreshDatabase : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private readonly string _name = "BulkyInit_" + Guid.NewGuid().ToString("N");

    public string ConnectionString
    {
        get
        {
            var builder = ServerConnection();
            builder["Database"] = _name;
            return builder.ConnectionString;
        }
    }

    /// <summary>The API configured like production: signing key from configuration, plus the given settings.</summary>
    public WebApplicationFactory<Program> CreateFactory(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
            builder.UseSetting("JWT:ValidIssuer", "http://issuer.test");
            builder.UseSetting("JWT:ValidAudience", "http://audience.test");
            builder.UseSetting("JWT:Secret", SqlDatabaseFixture.RandomSecret());
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        });

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        var builder = ServerConnection();
        builder["Database"] = "master";
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandTimeout = (int)Timeout.TotalSeconds;
        command.CommandText =
            $"IF DB_ID(N'{_name}') IS NOT NULL BEGIN ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]; END";
        await command.ExecuteNonQueryAsync();
    }

    private static DbConnectionStringBuilder ServerConnection()
    {
        var raw = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? throw new InvalidOperationException(
                "ConnectionStrings__DefaultConnection must point at the test SQL Server (run the tests through compose.test.yaml).");
        return new DbConnectionStringBuilder { ConnectionString = raw };
    }
}
