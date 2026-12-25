using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace BulkyWeb.Tests;

/// <summary>Authentication, registration, roles and token validation.</summary>
[Collection(ApiCollection.Name)]
public class AuthApiTests
{
    private readonly SeededApiFixture _api;

    public AuthApiTests(SeededApiFixture api) => _api = api;

    [Fact]
    public async Task Login_returns_a_token_that_lives_at_most_an_hour()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/authentication/login",
            new { username = "customer@example.com", password = SeededApiFixture.DemoPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SeededApiFixture.LoginBody>();
        Assert.False(string.IsNullOrEmpty(body!.Token));
        Assert.InRange(body.Expiration, DateTime.UtcNow.AddMinutes(50), DateTime.UtcNow.AddMinutes(61));
    }

    [Fact]
    public async Task A_wrong_password_is_a_401_problem_that_does_not_say_which_part_was_wrong()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/authentication/login",
            new { username = "customer@example.com", password = "not-the-password-1A!" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var unknownUser = await client.PostAsJsonAsync("/api/authentication/login",
            new { username = "nobody@example.com", password = "not-the-password-1A!" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        // Same answer for an unknown user and a wrong password (the trace id differs per request, so compare the content).
        var wrong = await response.Content.ReadFromJsonAsync<ProblemDto>();
        var unknown = await unknownUser.Content.ReadFromJsonAsync<ProblemDto>();
        Assert.Equal((wrong!.Title, wrong.Status, wrong.Detail), (unknown!.Title, unknown.Status, unknown.Detail));
    }

    [Fact]
    public async Task Anyone_can_register_as_a_customer_and_then_sign_in()
    {
        using var shopper = await _api.NewCustomerAsync(); // registers and logs in, asserting both succeed
        var cart = await shopper.GetAsync("/api/cart");
        Assert.Equal(HttpStatusCode.OK, cart.StatusCode);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Employee")]
    [InlineData("Company")]
    public async Task An_anonymous_caller_cannot_register_a_privileged_account(string role)
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/authentication/register", NewUser(role));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_customer_cannot_register_an_admin()
    {
        using var customer = await _api.SignedInAsync("customer");

        var response = await customer.PostAsJsonAsync("/api/authentication/register", NewUser("Admin"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task An_admin_can_create_employee_and_company_accounts()
    {
        using var admin = await _api.SignedInAsync("admin");
        var employee = NewUser("Employee");
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/authentication/register", employee)).StatusCode);

        var companies = await admin.GetFromJsonAsync<PagedDto<CompanyDto>>("/api/companies");
        var company = NewUser("Company", companyId: companies!.Items[0].Id);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/authentication/register", company)).StatusCode);

        // The created employee really has the Employee role: it can use an Admin-or-Employee endpoint.
        var token = await _api.TokenAsync(employee.Username, employee.Password);
        using var asEmployee = _api.WithToken(token);
        Assert.Equal(HttpStatusCode.OK, (await asEmployee.GetAsync("/api/companies")).StatusCode);
    }

    [Fact]
    public async Task A_company_account_needs_an_existing_company()
    {
        using var admin = await _api.SignedInAsync("admin");

        var response = await admin.PostAsJsonAsync("/api/authentication/register", NewUser("Company", companyId: 999_999));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Registering_a_taken_user_name_is_a_409_and_an_unknown_role_a_400()
    {
        using var client = _api.Anonymous();
        var user = NewUser("Customer");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/authentication/register", user)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/authentication/register", user)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/authentication/register", NewUser("Superuser"))).StatusCode);
    }

    [Fact]
    public async Task A_weak_password_is_a_400_that_names_the_rule()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/authentication/register", NewUser("Customer", password: "abc"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>();
        Assert.Contains("Password", problem!.Errors!.Keys);
    }

    [Fact]
    public async Task The_roles_endpoints_are_for_admins_only()
    {
        using var anonymous = _api.Anonymous();
        using var customer = await _api.SignedInAsync("customer");
        using var employee = await _api.SignedInAsync("employee");
        using var admin = await _api.SignedInAsync("admin");

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync("/api/roles", new { name = "Hacker" })).StatusCode);

        var roles = await admin.GetFromJsonAsync<List<RoleDto>>("/api/roles");
        Assert.Equal(["Admin", "Company", "Customer", "Employee"], roles!.Select(r => r.Name).Order().ToArray());
    }

    [Fact]
    public async Task An_admin_manages_custom_roles_but_not_the_built_in_ones()
    {
        using var admin = await _api.SignedInAsync("admin");
        var name = "Buyer" + Guid.NewGuid().ToString("N")[..6];

        var created = await admin.PostAsJsonAsync("/api/roles", new { name });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var role = await created.Content.ReadFromJsonAsync<RoleDto>();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/roles", new { name })).StatusCode);

        var renamed = await admin.PutAsJsonAsync($"/api/roles/{role!.Id}", new { name = name + "X" });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/roles/{role.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/roles/{role.Id}")).StatusCode);

        var builtIn = (await admin.GetFromJsonAsync<List<RoleDto>>("/api/roles"))!.First(r => r.Name == "Customer");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/roles/{builtIn.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/roles/{builtIn.Id}", new { name = "Renamed" })).StatusCode);
    }

    // ---- token validation (SEC-09): unsigned, expired, wrong algorithm and tampered tokens are all 401 ----

    [Fact]
    public async Task A_token_with_alg_none_is_rejected()
    {
        var header = Base64Url("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64Url(
            $$"""{"iss":"{{SeededApiFixture.Issuer}}","aud":"{{SeededApiFixture.Audience}}","exp":{{DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()}},"http://schemas.microsoft.com/ws/2008/06/identity/claims/role":"Admin","User ID":"x"}""");

        using var client = _api.WithToken($"{header}.{payload}.");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/roles")).StatusCode);
    }

    [Fact]
    public async Task An_expired_token_is_rejected()
    {
        var now = DateTime.UtcNow;
        var token = Sign(SecurityAlgorithms.HmacSha256, notBefore: now.AddHours(-3), expires: now.AddHours(-2));

        using var client = _api.WithToken(token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/cart")).StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_the_right_key_but_another_algorithm_is_rejected()
    {
        var now = DateTime.UtcNow;
        var hs512 = Sign(SecurityAlgorithms.HmacSha512, notBefore: now, expires: now.AddHours(1));
        var hs256 = Sign(SecurityAlgorithms.HmacSha256, notBefore: now, expires: now.AddHours(1));

        using var rejected = _api.WithToken(hs512);
        using var accepted = _api.WithToken(hs256); // the same forging helper, with the allowed algorithm, is accepted: the test is not vacuous

        Assert.Equal(HttpStatusCode.Unauthorized, (await rejected.GetAsync("/api/cart")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await accepted.GetAsync("/api/cart")).StatusCode);
    }

    [Fact]
    public async Task A_tampered_token_is_rejected()
    {
        var token = await _api.TokenAsync("customer@example.com", SeededApiFixture.DemoPassword);
        var parts = token.Split('.');
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(Pad(parts[1].Replace('-', '+').Replace('_', '/'))));
        var forged = Base64Url(payload.Replace("Customer", "Admin"));

        using var client = _api.WithToken($"{parts[0]}.{forged}.{parts[2]}");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/roles")).StatusCode);
    }

    [Fact]
    public async Task Malformed_json_is_a_400_problem_without_a_stack_trace()
    {
        using var client = _api.Anonymous();

        // Not JSON at all: model binding rejects it with a 400 problem, never with a stack trace.
        var response = await client.PostAsync("/api/authentication/login",
            new StringContent("{ this is not json", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("   at ", await response.Content.ReadAsStringAsync());
    }

    private string Sign(string algorithm, DateTime notBefore, DateTime expires)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_api.JwtSecret));
        var token = new JwtSecurityToken(
            SeededApiFixture.Issuer, SeededApiFixture.Audience,
            [new Claim(ClaimTypes.Name, "forged"), new Claim("User ID", "forged-id")],
            notBefore, expires, new SigningCredentials(key, algorithm));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string Base64Url(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Pad(string base64) => base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');

    private static NewUserBody NewUser(string role, int? companyId = null, string password = "Sh0pper-Passw0rd!")
    {
        var name = "user-" + Guid.NewGuid().ToString("N")[..12];
        return new NewUserBody($"{name}@example.com", name, password, role, "Test User", companyId);
    }

    public sealed record NewUserBody(string Email, string Username, string Password, string Role, string Name, int? CompanyId);
}
