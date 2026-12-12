using System.Data.Common;
using System.Security.Cryptography;
using BulkyBooks.DataAcces.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BulkyWeb.Tests;

/// <summary>
/// One real SQL Server database (with one user) shared by every test of a class.
/// Creating a database is slow on a busy disk, so it is done once, with a generous timeout.
/// </summary>
public sealed class SqlDatabaseFixture : IAsyncLifetime
{
    public const string UserName = "jwt-user";
    public const string Password = "Pa$$w0rd-Test1";

    private static readonly TimeSpan CreateTimeout = TimeSpan.FromMinutes(5);

    private readonly string _databaseName = "BulkyTest_" + Guid.NewGuid().ToString("N");

    public string ConnectionString
    {
        get
        {
            var builder = ServerConnection();
            builder["Database"] = _databaseName;
            return builder.ConnectionString;
        }
    }

    public static string RandomSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(36)); // 48 characters

    /// <summary>The API, configured the way production configures it: the signing key arrives as configuration (JWT__Secret).</summary>
    public WebApplicationFactory<Program> CreateFactory(string secret) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
            builder.UseSetting("JWT:ValidIssuer", "http://issuer.test");
            builder.UseSetting("JWT:ValidAudience", "http://audience.test");
            builder.UseSetting("JWT:Secret", secret);
        });

    public async Task InitializeAsync()
    {
        using var factory = CreateFactory(RandomSecret());
        using var client = factory.CreateClient(); // starts the host
        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetCommandTimeout(CreateTimeout); // also applies to the user insert below (same scoped context)
        // The schema is built from the model, not from the migrations: the migration chain does not apply on an
        // empty database today (20240330210728_E drops a column that does not exist). Reported in the PORT-53 hand-off.
        await db.Database.EnsureCreatedAsync();

        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var created = await users.CreateAsync(new IdentityUser { UserName = UserName, Email = "jwt-user@example.com" }, Password);
        Assert.True(created.Succeeded, string.Join(";", created.Errors.Select(e => e.Description)));
    }

    public async Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        var builder = ServerConnection();
        builder["Database"] = "master";
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandTimeout = (int)CreateTimeout.TotalSeconds;
        command.CommandText =
            $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]; END";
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
