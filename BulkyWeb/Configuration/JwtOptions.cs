using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace BulkyBookWeb.Configuration
{
    /// <summary>The "JWT" configuration section. The secret comes from the JWT__Secret environment variable.</summary>
    public sealed class JwtOptions
    {
        public const string SectionName = "JWT";

        public string? ValidAudience { get; set; }
        public string? ValidIssuer { get; set; }
        public string? Secret { get; set; }
    }

    /// <summary>
    /// Fails the application start when the signing key is missing, shorter than 32 bytes,
    /// the .env.example placeholder, or the key that was once committed to this repository.
    /// Error messages never contain the key.
    /// </summary>
    public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
    {
        public const int MinimumKeyBytes = 32;
        public const string PlaceholderPrefix = "change-me";

        // SHA-256 of the key that was committed to appsettings.json (PORT-53). It is public and compromised,
        // so it must never be accepted again. Only the hash is kept here, not the value.
        private const string CompromisedKeySha256 = "67faaa5f54351bb17e2cc1cf8b2634dbbff9f1166f6688c745aab7c5930aab48"; // gitleaks:allow (SHA-256 of the revoked key, not a secret)

        public ValidateOptionsResult Validate(string? name, JwtOptions options)
        {
            var secret = options.Secret;

            if (string.IsNullOrWhiteSpace(secret))
                return ValidateOptionsResult.Fail(
                    "Configuration error: JWT__Secret is not set. Provide a random key of at least 32 bytes " +
                    "(for example: openssl rand -base64 48) through the JWT__Secret environment variable or dotnet user-secrets.");

            if (secret.StartsWith(PlaceholderPrefix, StringComparison.OrdinalIgnoreCase))
                return ValidateOptionsResult.Fail(
                    "Configuration error: JWT__Secret is still the .env.example placeholder. Generate a real key (openssl rand -base64 48).");

            if (Encoding.UTF8.GetByteCount(secret) < MinimumKeyBytes)
                return ValidateOptionsResult.Fail(
                    $"Configuration error: JWT__Secret must be at least {MinimumKeyBytes} bytes long. Generate one with: openssl rand -base64 48.");

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
            if (string.Equals(hash, CompromisedKeySha256, StringComparison.OrdinalIgnoreCase))
                return ValidateOptionsResult.Fail(
                    "Configuration error: JWT__Secret is a key that was published in this repository's history and must never be used. Generate a new one (openssl rand -base64 48).");

            return ValidateOptionsResult.Success;
        }
    }
}
