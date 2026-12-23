using BulkyBook.Models;
using BulkyBooks.DataAcces.Data;
using BulkyBooks.Utility;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BulkyBookWeb.Seeding
{
    /// <summary>
    /// Start-up database work, all of it opt-in: migrations (Database__MigrateOnStart), the sample catalogue (Seed__SampleData)
    /// and the demo accounts (Seed__DemoUsers). Safe to run on every start: nothing is loaded twice.
    /// </summary>
    public static class DatabaseInitializer
    {
        public static readonly string[] Roles = [SD.Role_Customer, SD.Role_Company, SD.Role_Admin, SD.Role_Employee];

        // Demo account name (also the user name and the e-mail prefix) -> role.
        public static readonly (string Name, string Role)[] DemoAccounts =
        [
            ("admin", SD.Role_Admin),
            ("employee", SD.Role_Employee),
            ("company", SD.Role_Company),
            ("customer", SD.Role_Customer),
        ];

        public static bool IsRequested(IServiceProvider services)
        {
            var database = services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            var seed = services.GetRequiredService<IOptions<SeedOptions>>().Value;
            return database.MigrateOnStart || seed.SampleData || seed.DemoUsers;
        }

        public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
        {
            using var scope = services.CreateScope();
            var provider = scope.ServiceProvider;
            var database = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            var seed = provider.GetRequiredService<IOptions<SeedOptions>>().Value;
            var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));
            var db = provider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5)); // the first start creates the schema and can be slow on a busy disk

            if (database.MigrateOnStart)
            {
                logger.LogInformation("Applying database migrations.");
                await db.Database.MigrateAsync(cancellationToken);
            }

            await EnsureRolesAsync(provider.GetRequiredService<RoleManager<IdentityRole>>(), logger);

            if (seed.SampleData)
                await SeedSampleDataAsync(db, logger, cancellationToken);

            if (seed.DemoUsers)
                await SeedDemoUsersAsync(db, provider.GetRequiredService<UserManager<IdentityUser>>(), seed, logger, cancellationToken);
        }

        private static async Task EnsureRolesAsync(RoleManager<IdentityRole> roles, ILogger logger)
        {
            foreach (var role in Roles)
            {
                if (await roles.RoleExistsAsync(role))
                    continue;

                var created = await roles.CreateAsync(new IdentityRole(role));
                if (!created.Succeeded)
                    throw new InvalidOperationException($"Could not create the role '{role}': {Describe(created)}");
                logger.LogInformation("Created role {Role}.", role);
            }
        }

        private static async Task SeedSampleDataAsync(ApplicationDbContext db, ILogger logger, CancellationToken cancellationToken)
        {
            // "Loads once": nothing that exists is changed or loaded again, so restarts and manual edits are never overwritten.
            // Categories are matched by name: the first migration already inserts Action, Scifi and History, and a sample
            // category with the same name (History) is reused instead of duplicated.
            var existing = await db.Category.ToListAsync(cancellationToken);
            var missing = SampleCatalogue.CreateCategories()
                .Where(sample => !existing.Any(c => string.Equals(c.Name, sample.Name, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (missing.Count > 0)
            {
                db.Category.AddRange(missing);
                await db.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Loaded {Count} sample categories.", missing.Count);
            }

            if (!await db.Product.AnyAsync(cancellationToken))
            {
                var all = await db.Category.ToListAsync(cancellationToken);
                var sampleCategories = SampleCatalogue.CategoryNames
                    .Select(name => all.First(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                db.Product.AddRange(SampleCatalogue.CreateProducts(sampleCategories));
                await db.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Loaded the sample books.");
            }

            if (!await db.Company.AnyAsync(cancellationToken))
            {
                db.Company.AddRange(SampleCatalogue.CreateCompanies());
                await db.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Loaded the sample companies.");
            }
        }

        private static async Task SeedDemoUsersAsync(
            ApplicationDbContext db, UserManager<IdentityUser> users, SeedOptions seed, ILogger logger, CancellationToken cancellationToken)
        {
            var companyId = await db.Company.OrderBy(c => c.Id).Select(c => (int?)c.Id).FirstOrDefaultAsync(cancellationToken);
            var created = new List<string>();

            foreach (var (name, role) in DemoAccounts)
            {
                var email = $"{name}@example.com";
                if (await users.FindByNameAsync(email) != null)
                    continue;

                var user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    Name = $"Demo {char.ToUpperInvariant(name[0])}{name[1..]}",
                    SecurityStamp = Guid.NewGuid().ToString(),
                    CompanyId = role == SD.Role_Company ? companyId : null,
                };

                var result = await users.CreateAsync(user, seed.DemoPassword!);
                if (!result.Succeeded)
                    throw new InvalidOperationException($"Could not create the demo user '{email}': {Describe(result)}");

                var inRole = await users.AddToRoleAsync(user, role);
                if (!inRole.Succeeded)
                    throw new InvalidOperationException($"Could not add the demo user '{email}' to the role '{role}': {Describe(inRole)}");

                created.Add(email);
            }

            // Always warn when the switch is on: a stack with demo accounts must never be exposed (SEC-08).
            logger.LogWarning(
                "Seed__DemoUsers is ON. Demo accounts with a shared, publicly known password exist: {Accounts}. " +
                "For local use only; never expose this stack.",
                string.Join(", ", DemoAccounts.Select(a => $"{a.Name}@example.com ({a.Role})")));

            if (created.Count > 0)
                logger.LogInformation("Created the demo users: {Created}.", string.Join(", ", created));
        }

        // Identity error descriptions never contain the password.
        private static string Describe(IdentityResult result) => string.Join("; ", result.Errors.Select(e => e.Description));
    }
}
