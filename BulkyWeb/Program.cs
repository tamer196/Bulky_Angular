using BulkyBook.DataAccess.Repositiry;
using BulkyBookWeb.Configuration;
using BulkyBookWeb.Contracts;
using BulkyBooks.Utility;
using BulkyBookWeb.Seeding;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using BulkyBook.DataAccess.Repositiry.IRepository;
using BulkyBooks.DataAcces.Data;
using BulkyBooks.DataAccess.Repositiry;
using BulkyBooks.DataAccess.Repositiry.IRepository;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Secrets can also arrive as files, one file per setting named like the environment variable (Docker/Kubernetes secrets style),
// for example /run/keys/JWT__Secret. docker compose generates the JWT key and the database password this way, so nothing is committed.
// The directory is optional; a file overrides the same setting from the environment.
builder.Configuration.AddKeyPerFile(builder.Configuration["Secrets:Directory"] ?? "/run/keys", optional: true);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        ResolveConnectionString(builder.Configuration)));

builder.Services.AddScoped<IUnitOfWork,UnitOfWork>();

// /health/live: the process answers. /health/ready: the database answers too. Both are anonymous and return no details.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>("database", tags: ["ready"]);

// Errors are RFC 9457 problem details; unhandled exceptions become a 500 without the exception message.
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);

// CORS is limited to the configured front-end origin(s): Cors__AllowedOrigins, comma separated. Nothing configured = no cross-origin access.
var allowedOrigins = (builder.Configuration["Cors:AllowedOrigins"] ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
builder.Services.AddCors(options =>
{
    if (allowedOrigins.Length > 0)
    {
        options.AddDefaultPolicy(policy => policy.WithOrigins(allowedOrigins).AllowAnyMethod().AllowAnyHeader());
    }
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.CatalogueManager, policy => policy.RequireRole(SD.Role_Admin, SD.Role_Employee));

builder.Services.AddIdentity<IdentityUser, IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// The JWT signing key comes from the environment (JWT__Secret) or user-secrets, never from a committed file.
// The application refuses to start when it is missing, too short or a placeholder.
// Start-up database work is opt-in (Database__MigrateOnStart, Seed__SampleData, Seed__DemoUsers); all of it is off by default.
builder.Services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName);
builder.Services.AddSingleton<IValidateOptions<SeedOptions>, SeedOptionsValidator>();
builder.Services.AddOptions<SeedOptions>()
    .BindConfiguration(SeedOptions.SectionName)
    .ValidateOnStart();

builder.Services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .ValidateOnStart();

// Adding Authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
})

// Adding Jwt Bearer
.AddJwtBearer(options =>
{
    options.SaveToken = true;
    options.RequireHttpsMetadata = false;
});

// Configure the validation parameters from the validated JwtOptions (resolved only after ValidateOnStart passed).
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwt) =>
    {
        // Strict validation (SEC-09): issuer, audience, lifetime and signing key, only HS256, at most 1 minute of clock skew.
        options.TokenValidationParameters = new TokenValidationParameters()
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidateIssuerSigningKey = true,
            ValidAudience = jwt.Value.ValidAudience,
            ValidIssuer = jwt.Value.ValidIssuer,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.Secret!)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseExceptionHandler();   // unhandled exception -> 500 problem details, no stack trace or message
app.UseStatusCodePages();    // bare 401/403/404 -> problem details

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles(); // the sample book covers under /images/covers

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });


if (DatabaseInitializer.IsRequested(app.Services))
{
    await DatabaseInitializer.InitializeAsync(app.Services);
}

app.Run();

// No connection string is committed (appsettings.json has none): it comes from ConnectionStrings__DefaultConnection or user-secrets.
static string ResolveConnectionString(IConfiguration configuration)
{
    var connectionString = configuration.GetConnectionString("DefaultConnection");
    return string.IsNullOrWhiteSpace(connectionString)
        ? throw new InvalidOperationException(
            "Configuration error: ConnectionStrings__DefaultConnection is not set. " +
            "Provide the SQL Server connection string through the ConnectionStrings__DefaultConnection environment variable or dotnet user-secrets.")
        : connectionString;
}

// Makes the entry point visible to WebApplicationFactory in the integration tests.
public partial class Program { }
