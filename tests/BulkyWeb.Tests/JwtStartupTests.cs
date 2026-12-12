using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace BulkyWeb.Tests;

/// <summary>
/// Integration tests against a real SQL Server (see compose.test.yaml); the database is shared by the class.
/// </summary>
public class JwtStartupTests : IClassFixture<SqlDatabaseFixture>
{
    private readonly SqlDatabaseFixture _database;

    public JwtStartupTests(SqlDatabaseFixture database) => _database = database;

    [Theory]
    [InlineData("")]
    [InlineData("too-short-for-hs256")]
    [InlineData("change-me-generate-with-openssl-rand-base64-48")]
    public void Startup_fails_with_a_clear_error_when_the_key_is_unusable(string secret)
    {
        using var factory = _database.CreateFactory(secret);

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
        using var factory = _database.CreateFactory(SqlDatabaseFixture.RandomSecret());
        using var client = factory.CreateClient();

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
        using (var issuer = _database.CreateFactory(SqlDatabaseFixture.RandomSecret()))
        using (var issuerClient = issuer.CreateClient())
        {
            token = await LoginAsync(issuerClient);
        }

        using var verifier = _database.CreateFactory(SqlDatabaseFixture.RandomSecret());
        using var verifierClient = verifier.CreateClient();
        verifierClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await verifierClient.GetAsync("/api/Category");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<string> LoginAsync(HttpClient client)
    {
        var login = await client.PostAsJsonAsync("/api/Authentication/Login",
            new { username = SqlDatabaseFixture.UserName, password = SqlDatabaseFixture.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.False(string.IsNullOrEmpty(body?.Token));
        return body!.Token;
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
