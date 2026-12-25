using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace BulkyWeb.Tests;

/// <summary>
/// What docker compose relies on: health endpoints for the container health check, and the JWT key read from a file
/// (a generated key in a volume), so that nothing secret is committed.
/// </summary>
public class HealthAndSecretFilesTests
{
    private static readonly (string Key, string Value) Migrate = ("Database:MigrateOnStart", "true");

    [Fact]
    public async Task Live_answers_without_a_database_and_ready_waits_for_it()
    {
        await using var database = new FreshDatabase();

        // No schema yet: the database "Bulky..." does not exist.
        using (var factory = database.CreateFactory())
        using (var client = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
        }

        using (var factory = database.CreateFactory(Migrate))
        using (var client = factory.CreateClient())
        {
            var ready = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task The_signing_key_can_come_from_a_file_and_issues_working_tokens()
    {
        await using var database = new FreshDatabase();
        using var secrets = new TempDirectory();
        File.WriteAllText(Path.Combine(secrets.Path, "JWT__Secret"), SqlDatabaseFixture.RandomSecret());

        // JWT:Secret is explicitly empty in the settings: only the file can provide the key.
        using var factory = database.CreateFactory(
            Migrate, ("Seed:DemoUsers", "true"), ("Seed:DemoPassword", "Demo-Passw0rd-Local"),
            ("Secrets:Directory", secrets.Path), ("JWT:Secret", ""));
        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/Authentication/Login",
            new { username = "customer@example.com", password = "Demo-Passw0rd-Local" });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task A_key_file_with_an_unusable_key_fails_the_start_without_printing_it()
    {
        await using var database = new FreshDatabase();
        using var secrets = new TempDirectory();
        const string tooShort = "too-short-for-hs256";
        File.WriteAllText(Path.Combine(secrets.Path, "JWT__Secret"), tooShort);
        using var factory = database.CreateFactory(("Secrets:Directory", secrets.Path), ("JWT:Secret", ""));

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var failure = Flatten(ex).OfType<OptionsValidationException>().FirstOrDefault();
        Assert.NotNull(failure);
        Assert.Contains("JWT__Secret", failure!.Message);
        Assert.DoesNotContain(tooShort, failure.Message);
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

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bulky-secrets-" + Guid.NewGuid().ToString("N"));

        public TempDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
