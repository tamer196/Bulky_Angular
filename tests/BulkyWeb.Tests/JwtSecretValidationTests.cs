using System.Security.Cryptography;
using BulkyBookWeb.Configuration;
using Microsoft.Extensions.Options;

namespace BulkyWeb.Tests;

public class JwtSecretValidationTests
{
    private static ValidateOptionsResult Validate(string? secret) =>
        new JwtOptionsValidator().Validate(null, new JwtOptions { Secret = secret });

    [Fact]
    public void Accepts_a_random_48_byte_key()
    {
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(36));
        Assert.Equal(48, secret.Length);
        Assert.True(Validate(secret).Succeeded);
    }

    [Fact]
    public void Accepts_exactly_32_bytes()
    {
        Assert.True(Validate(new string('k', 32)).Succeeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_a_missing_key(string? secret)
    {
        var result = Validate(secret);
        Assert.True(result.Failed);
        Assert.Contains("JWT__Secret", result.FailureMessage);
    }

    [Fact]
    public void Rejects_a_key_shorter_than_32_bytes()
    {
        var result = Validate(new string('k', 31));
        Assert.True(result.Failed);
        Assert.Contains("32 bytes", result.FailureMessage);
    }

    [Theory]
    [InlineData("change-me-generate-with-openssl-rand-base64-48")]
    [InlineData("CHANGE-ME-generate-with-openssl-rand-base64-48")]
    public void Rejects_the_env_example_placeholder(string secret)
    {
        var result = Validate(secret);
        Assert.True(result.Failed);
        Assert.Contains("placeholder", result.FailureMessage);
    }

    [Fact]
    public void Failure_message_never_contains_the_key()
    {
        const string secret = "short-but-secret";
        Assert.DoesNotContain(secret, Validate(secret).FailureMessage);
    }
}
