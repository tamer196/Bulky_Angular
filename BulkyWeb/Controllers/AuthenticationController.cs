using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BulkyBook.DataAccess.Repositiry.IRepository;
using BulkyBook.Models;
using BulkyBookWeb.Configuration;
using BulkyBookWeb.Contracts;
using BulkyBookWeb.Seeding;
using BulkyBooks.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BulkyBookWeb.Controllers
{
    [ApiController]
    [Route("api/authentication")]
    [AllowAnonymous]
    public class AuthenticationController : ApiControllerBase
    {
        /// <summary>Access tokens live for 60 minutes at most (ADR-015).</summary>
        public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(60);

        private readonly UserManager<IdentityUser> _userManager;
        private readonly IOptions<JwtOptions> _jwt;
        private readonly TimeProvider _time;
        private readonly IUnitOfWork _unitOfWork;

        public AuthenticationController(UserManager<IdentityUser> userManager, IOptions<JwtOptions> jwt, TimeProvider time, IUnitOfWork unitOfWork)
        {
            _userManager = userManager;
            _jwt = jwt;
            _time = time;
            _unitOfWork = unitOfWork;
        }

        [HttpPost("login", Name = "LoginUser")]
        public async Task<ActionResult<LoginResponse>> Login([FromBody] Login model)
        {
            var user = await _userManager.FindByNameAsync(model.Username);
            if (user is null || !await _userManager.CheckPasswordAsync(user, model.Password))
                return Problem(title: "Invalid credentials", detail: "The user name or the password is wrong.", statusCode: StatusCodes.Status401Unauthorized);

            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, user.UserName!),
                new("User ID", user.Id),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            };
            foreach (var role in await _userManager.GetRolesAsync(user))
                claims.Add(new Claim(ClaimTypes.Role, role));

            var token = CreateToken(claims);
            return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(token), token.ValidTo);
        }

        /// <summary>
        /// Creates an account. Anyone can register as a Customer. Other roles (Admin, Employee, Company) can only be given by an Admin,
        /// who must be signed in; a Company user must belong to an existing company.
        /// </summary>
        [HttpPost("register", Name = "RegisterUser")]
        public async Task<ActionResult<RegisterResponse>> Register([FromBody] Register model)
        {
            var role = DatabaseInitializer.Roles.FirstOrDefault(r => string.Equals(r, model.Role, StringComparison.OrdinalIgnoreCase));
            if (role is null)
                return ValidationProblem(new ValidationProblemDetails(
                    new Dictionary<string, string[]> { [nameof(BulkyBook.Models.Register.Role)] = [$"The role must be one of: {string.Join(", ", DatabaseInitializer.Roles)}."] }));

            if (role != SD.Role_Customer && !User.IsInRole(SD.Role_Admin))
                return Problem(title: "Not allowed", detail: $"Only an administrator can create a {role} account.",
                    statusCode: User.Identity?.IsAuthenticated == true ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized);

            if (role == SD.Role_Company && (model.CompanyId is null || _unitOfWork.company.Get(c => c.Id == model.CompanyId) is null))
                return ValidationProblem(new ValidationProblemDetails(
                    new Dictionary<string, string[]> { [nameof(BulkyBook.Models.Register.CompanyId)] = ["A Company account needs the id of an existing company."] }));

            if (await _userManager.FindByNameAsync(model.Username) is not null)
                return Conflict("The user exists", "A user with this name already exists.");

            var user = new ApplicationUser
            {
                Email = model.Email,
                SecurityStamp = Guid.NewGuid().ToString(),
                UserName = model.Username,
                PhoneNumber = model.PhoneNumber,
                Name = model.Name,
                City = model.City,
                StreetAddress = model.StreetAddress,
                PostalCode = model.PostalCode,
                State = model.State,
                CompanyId = role == SD.Role_Company ? model.CompanyId : null,
            };

            var created = await _userManager.CreateAsync(user, model.Password);
            if (!created.Succeeded)
                return ValidationProblem(new ValidationProblemDetails(
                    new Dictionary<string, string[]> { [nameof(BulkyBook.Models.Register.Password)] = created.Errors.Select(e => e.Description).ToArray() }));

            await _userManager.AddToRoleAsync(user, role);
            return Created($"/api/authentication/users/{user.Id}", new RegisterResponse(user.UserName!, role));
        }

        private JwtSecurityToken CreateToken(IEnumerable<Claim> claims)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Value.Secret!));
            return new JwtSecurityToken(
                issuer: _jwt.Value.ValidIssuer,
                audience: _jwt.Value.ValidAudience,
                expires: _time.GetUtcNow().UtcDateTime.Add(TokenLifetime),
                claims: claims,
                signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        }
    }
}
