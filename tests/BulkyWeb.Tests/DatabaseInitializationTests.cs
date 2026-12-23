using System.Net;
using System.Net.Http.Json;
using BulkyBooks.DataAcces.Data;
using BulkyBookWeb.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BulkyWeb.Tests;

/// <summary>
/// Acceptance scenario "One-command start": migrations run from an empty database, sample data loads once,
/// and demo users exist only when asked for. Every test starts the real application against a new empty database.
/// </summary>
public class DatabaseInitializationTests
{
    private const string DemoPassword = "Demo-Passw0rd-Local1";

    private static readonly (string Key, string Value) Migrate = ("Database:MigrateOnStart", "true");
    private static readonly (string Key, string Value) SampleData = ("Seed:SampleData", "true");
    private static readonly (string Key, string Value) DemoUsers = ("Seed:DemoUsers", "true");
    private static readonly (string Key, string Value) Password = ("Seed:DemoPassword", DemoPassword);

    [Fact]
    public async Task The_migration_chain_applies_to_an_empty_database_and_creates_the_four_roles()
    {
        await using var database = new FreshDatabase();
        using var factory = database.CreateFactory(Migrate);
        using var client = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(3)); // a busy disk can stall a query

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges(), "the migrations no longer match the model: add a migration");

        var roles = await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().Roles.Select(r => r.Name).ToListAsync();
        Assert.Equal(["Admin", "Company", "Customer", "Employee"], roles.OrderBy(r => r).ToArray());
    }

    [Fact]
    public async Task By_default_nothing_is_migrated_or_seeded()
    {
        await using var database = new FreshDatabase();
        using var factory = database.CreateFactory();
        using var client = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(3)); // a busy disk can stall a query

        Assert.False(await db.Database.CanConnectAsync(), "the default configuration must not touch the database at start-up");
    }

    [Fact]
    public async Task Sample_data_loads_once_with_books_that_have_cover_images()
    {
        await using var database = new FreshDatabase();

        int categoriesAfterFirstStart, productsAfterFirstStart;

        using (var first = database.CreateFactory(Migrate, SampleData))
        using (var client = first.CreateClient())
        {
            var counts = await CountAsync(first);
            Assert.True(counts.Categories >= SampleCatalogue.CategoryNames.Length, "all sample categories must exist");
            Assert.True(counts.Products >= 20, $"expected at least 20 books, found {counts.Products}");
            Assert.Equal(2, counts.Companies);
            Assert.Equal(0, counts.Users);
            categoriesAfterFirstStart = counts.Categories;
            productsAfterFirstStart = counts.Products;

            await using var scope = first.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(3)); // a busy disk can stall a query
            var products = await db.Product.AsNoTracking().ToListAsync();
            Assert.All(products, p =>
            {
                Assert.False(string.IsNullOrWhiteSpace(p.ImageUrl));
                Assert.NotNull(p.CategoryId);
            });

            // Every cover referenced by the catalogue is actually served.
            foreach (var imageUrl in products.Select(p => p.ImageUrl).Distinct())
            {
                var cover = await client.GetAsync(imageUrl);
                Assert.True(cover.StatusCode == HttpStatusCode.OK, $"{imageUrl} returned {(int)cover.StatusCode}");
            }
        }

        // A second start against the same database loads nothing again.
        using var second = database.CreateFactory(Migrate, SampleData);
        using var secondClient = second.CreateClient();
        var again = await CountAsync(second);
        Assert.Equal(categoriesAfterFirstStart, again.Categories);
        Assert.Equal(productsAfterFirstStart, again.Products);
        Assert.Equal(2, again.Companies);
    }

    [Fact]
    public async Task Demo_users_are_created_only_when_requested()
    {
        await using var database = new FreshDatabase();

        using (var plain = database.CreateFactory(Migrate, SampleData))
        using (var client = plain.CreateClient())
        {
            Assert.Equal(0, (await CountAsync(plain)).Users);
        }

        using var withDemo = database.CreateFactory(Migrate, SampleData, DemoUsers, Password);
        using var demoClient = withDemo.CreateClient();

        await using var scope = withDemo.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var expected = new Dictionary<string, string>
        {
            ["admin@example.com"] = "Admin",
            ["employee@example.com"] = "Employee",
            ["company@example.com"] = "Company",
            ["customer@example.com"] = "Customer",
        };

        Assert.Equal(4, (await CountAsync(withDemo)).Users);
        foreach (var (email, role) in expected)
        {
            var user = await users.FindByNameAsync(email);
            Assert.NotNull(user);
            Assert.Equal(email, user!.Email);
            Assert.Equal([role], await users.GetRolesAsync(user));

            var login = await demoClient.PostAsJsonAsync("/api/Authentication/Login", new { username = email, password = DemoPassword });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }
    }

    [Fact]
    public async Task Starting_twice_with_demo_users_does_not_duplicate_them()
    {
        await using var database = new FreshDatabase();

        for (var start = 0; start < 2; start++)
        {
            using var factory = database.CreateFactory(Migrate, DemoUsers, Password);
            using var client = factory.CreateClient();
            Assert.Equal(4, (await CountAsync(factory)).Users);
        }
    }

    [Fact]
    public async Task A_missing_connection_string_fails_the_start_with_a_clear_error()
    {
        await using var database = new FreshDatabase();
        using var factory = database.CreateFactory(Migrate, ("ConnectionStrings:DefaultConnection", ""));

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(ex), e => e is InvalidOperationException && e.Message.Contains("ConnectionStrings__DefaultConnection"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("change-me-demo-password")]
    [InlineData("short")]
    public async Task Demo_users_without_a_usable_password_fail_the_start_without_printing_it(string password)
    {
        await using var database = new FreshDatabase();
        using var factory = database.CreateFactory(Migrate, DemoUsers, ("Seed:DemoPassword", password));

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var failure = Flatten(ex).OfType<OptionsValidationException>().FirstOrDefault();
        Assert.NotNull(failure);
        Assert.Contains("Seed__DemoPassword", failure!.Message);
        if (password.Length > 0)
            Assert.DoesNotContain(password, failure.Message);
    }

    private static async Task<(int Categories, int Products, int Companies, int Users)> CountAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(3)); // a busy disk can stall a query
        return (await db.Category.CountAsync(), await db.Product.CountAsync(), await db.Company.CountAsync(), await db.Users.CountAsync());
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
}
