using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using BulkyBooks.DataAcces.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BulkyWeb.Tests;

/// <summary>
/// Integration tests against a real SQL Server (see compose.test.yaml).
/// The signing key is supplied the way production supplies it: as configuration (JWT__Secret).
/// Every test uses its own database, dropped afterwards.
/// </summary>
public class JwtStartupTests : IAsyncLifetime
{
    private const string UserName = "jwt-user";
    private const string Password = "Pa$$w0rd-Test1";

    private readonly string _databaseName = "BulkyTest_" + Guid.NewGuid().ToString("N");

    private DbConnectionStringBuilder ServerConnection()
    {
        var raw = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? throw new InvalidOperationException(
                "ConnectionStrings__DefaultConnection must point at the test SQL Server (run the tests through compose.test.yaml).");
        return new DbConnectionStringBuilder { ConnectionString = raw };
    }

    private string TestConnectionString()
    {
        var builder = ServerConnection();
        builder["Database"] = _databaseName;
        return builder.ConnectionString;
    }

    private WebApplicationFactory<Program> CreateFactory(string secret) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", TestConnectionString());
            builder.UseSetting("JWT:ValidIssuer", "http://issuer.test");
            builder.UseSetting("JWT:ValidAudience", "http://audience.test");
            builder.UseSetting("JWT:Secret", secret);
        });

    private static string RandomSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(36)); // 48 characters

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        var builder = ServerConnection();
        builder["Database"] = "master";
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]; END";
        await command.ExecuteNonQueryAsync();
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short-for-hs256")]
    [InlineData("change-me-generate-with-openssl-rand-base64-48")]
    public void Startup_fails_with_a_clear_error_when_the_key_is_unusable(string secret)
    {
        using var factory = CreateFactory(secret);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var failure = Flatten(ex).OfType<OptionsValidationException>().FirstOrDefault();
        Assert.NotNull(failure);
        Assert.Contains("JWT__Secret", failure!.Message);
        if (secret.Length > 0)
            Assert.DoesNotContain(secret, failure.Message);
    }

    [Fact]
    public async Task A_key_from_the_environment_issues_a_token_that_a_protected_endpoint_accepts()
    {
        using var factory = CreateFactory(RandomSecret());
        using var client = factory.CreateClient();
        await CreateDatabaseAndUserAsync(factory.Services);

        var anonymous = await client.GetAsync("/api/Category");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var token = await LoginAsync(client);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var protectedCall = await client.GetAsync("/api/Category");
        Assert.Equal(HttpStatusCode.OK, protectedCall.StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        string token;
        using (var issuer = CreateFactory(RandomSecret()))
        using (var issuerClient = issuer.CreateClient())
        {
            await CreateDatabaseAndUserAsync(issuer.Services);
            token = await LoginAsync(issuerClient);
        }

        using var verifier = CreateFactory(RandomSecret());
        using var verifierClient = verifier.CreateClient();
        verifierClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await verifierClient.GetAsync("/api/Category");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<string> LoginAsync(HttpClient client)
    {
        var login = await client.PostAsJsonAsync("/api/Authentication/Login", new { username = UserName, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.False(string.IsNullOrEmpty(body?.Token));
        return body!.Token;
    }

    private static async Task CreateDatabaseAndUserAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // The schema is built from the model, not from the migrations: the migration chain does not apply on an
        // empty database today (20240330210728_E drops a column that does not exist). Reported in the PORT-53 hand-off.
        await db.Database.EnsureCreatedAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var created = await users.CreateAsync(new IdentityUser { UserName = UserName, Email = "jwt-user@example.com" }, Password);
        Assert.True(created.Succeeded, string.Join(";", created.Errors.Select(e => e.Description)));
    }

    private static IEnumerable<Exception> Flatten(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            yield return e;
            if (e is AggregateException agg)
                foreach (var inner in agg.InnerExceptions.SelectMany(Flatten))
                    yield return inner;
        }
    }

    private sealed record LoginResponse(string Token);
}
