using BulkyBook.DataAccess.Repositiry;
using BulkyBookWeb.Configuration;
using BulkyBookWeb.Seeding;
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

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        ResolveConnectionString(builder.Configuration)));

builder.Services.AddScoped<IUnitOfWork,UnitOfWork>();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(builder =>
        builder.AllowAnyOrigin()
               .AllowAnyMethod()
               .AllowAnyHeader());
});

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
        options.TokenValidationParameters = new TokenValidationParameters()
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidAudience = jwt.Value.ValidAudience,
            ValidIssuer = jwt.Value.ValidIssuer,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.Secret!))
        };
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles(); // the sample book covers under /images/covers

app.UseAuthorization();
app.UseCors();
app.MapControllers();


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
