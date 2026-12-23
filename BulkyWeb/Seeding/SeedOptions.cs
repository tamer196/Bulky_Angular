using Microsoft.Extensions.Options;

namespace BulkyBookWeb.Seeding
{
    /// <summary>The "Database" section: schema management at start-up. Off by default (the image grants nothing unless asked).</summary>
    public sealed class DatabaseOptions
    {
        public const string SectionName = "Database";

        /// <summary>Apply pending EF Core migrations and make sure the four roles exist. Environment variable: Database__MigrateOnStart.</summary>
        public bool MigrateOnStart { get; set; }
    }

    /// <summary>The "Seed" section. Everything is off by default (ADR-015, SEC-08); compose.yaml and .env.example switch it on for local use.</summary>
    public sealed class SeedOptions
    {
        public const string SectionName = "Seed";

        /// <summary>Invented categories, books with cover images and companies, loaded only into an empty catalogue. Seed__SampleData.</summary>
        public bool SampleData { get; set; }

        /// <summary>The four demo accounts (admin, employee, company, customer @example.com). Local use only. Seed__DemoUsers.</summary>
        public bool DemoUsers { get; set; }

        /// <summary>Password shared by the demo accounts. Required when DemoUsers is on. Seed__DemoPassword.</summary>
        public string? DemoPassword { get; set; }
    }

    /// <summary>Fails the start when demo users are requested without a usable password. Messages never contain the password.</summary>
    public sealed class SeedOptionsValidator : IValidateOptions<SeedOptions>
    {
        public const int MinimumPasswordLength = 12;

        public ValidateOptionsResult Validate(string? name, SeedOptions options)
        {
            if (!options.DemoUsers)
                return ValidateOptionsResult.Success;

            var password = options.DemoPassword;

            if (string.IsNullOrWhiteSpace(password))
                return ValidateOptionsResult.Fail(
                    "Configuration error: Seed__DemoUsers is on but Seed__DemoPassword is not set. Set a password for the demo accounts (local use only).");

            if (password.StartsWith("change-me", StringComparison.OrdinalIgnoreCase))
                return ValidateOptionsResult.Fail(
                    "Configuration error: Seed__DemoPassword is still the .env.example placeholder. Set a password for the demo accounts.");

            if (password.Length < MinimumPasswordLength)
                return ValidateOptionsResult.Fail(
                    $"Configuration error: Seed__DemoPassword must be at least {MinimumPasswordLength} characters long.");

            return ValidateOptionsResult.Success;
        }
    }
}
