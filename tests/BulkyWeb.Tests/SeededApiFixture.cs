using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BulkyWeb.Tests;

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<SeededApiFixture>
{
    public const string Name = "api";
}

/// <summary>
/// The real API on one migrated, seeded SQL Server database, shared by all the API test classes (creating a database is slow).
/// Tests that change data create their own rows and users, so they do not depend on each other.
/// </summary>
public sealed class SeededApiFixture : IAsyncLifetime
{
    public const string DemoPassword = "Demo-Passw0rd-Local";
    public const string Issuer = "http://issuer.test";
    public const string Audience = "http://audience.test";

    private readonly FreshDatabase _database = new();
    private readonly Dictionary<string, string> _tokens = new();

    /// <summary>96 characters = 768 bits, long enough to also sign test tokens with HS512.</summary>
    public string JwtSecret { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(72));

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Factory = _database.CreateFactory(
            ("Database:MigrateOnStart", "true"), ("Seed:SampleData", "true"), ("Seed:DemoUsers", "true"),
            ("Seed:DemoPassword", DemoPassword), ("JWT:Secret", JwtSecret));
        using var warmUp = Factory.CreateClient(); // starts the host: migrations and seeding run here
        await Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        Factory.Dispose();
        await _database.DisposeAsync();
    }

    public HttpClient Anonymous() => Factory.CreateClient();

    /// <summary>A client signed in as one of the demo users: admin, employee, company or customer.</summary>
    public async Task<HttpClient> SignedInAsync(string demoUser) => WithToken(await TokenAsync($"{demoUser}@example.com", DemoPassword));

    /// <summary>A client signed in as a user created through the public registration endpoint.</summary>
    public async Task<HttpClient> NewCustomerAsync()
    {
        var name = "shopper-" + Guid.NewGuid().ToString("N")[..12];
        const string password = "Sh0pper-Passw0rd!";
        using var client = Anonymous();
        var register = await client.PostAsJsonAsync("/api/authentication/register",
            new { email = $"{name}@example.com", username = name, password, role = "Customer", name = "Test Shopper" });
        Assert.Equal(System.Net.HttpStatusCode.Created, register.StatusCode);
        return WithToken(await TokenAsync(name, password));
    }

    public HttpClient WithToken(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<string> TokenAsync(string username, string password)
    {
        var key = $"{username}:{password}";
        if (_tokens.TryGetValue(key, out var cached))
            return cached;

        using var client = Anonymous();
        var login = await client.PostAsJsonAsync("/api/authentication/login", new { username, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<LoginBody>();
        Assert.False(string.IsNullOrEmpty(body?.Token));
        return _tokens[key] = body!.Token;
    }

    public sealed record LoginBody(string Token, DateTime Expiration);
}
