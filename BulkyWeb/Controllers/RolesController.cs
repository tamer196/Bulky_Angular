using BulkyBookWeb.Contracts;
using BulkyBookWeb.Seeding;
using BulkyBooks.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BulkyBookWeb.Controllers
{
    /// <summary>Role administration. Admin only. The four built-in roles cannot be renamed or deleted.</summary>
    [ApiController]
    [Route("api/roles")]
    [Authorize(Roles = SD.Role_Admin)]
    public class RolesController : ApiControllerBase
    {
        private readonly RoleManager<IdentityRole> _roleManager;

        public RolesController(RoleManager<IdentityRole> roleManager) => _roleManager = roleManager;

        [HttpGet(Name = "ListRoles")]
        public ActionResult<IReadOnlyList<RoleResponse>> List() =>
            _roleManager.Roles.OrderBy(r => r.Name).Select(r => new RoleResponse(r.Id, r.Name!)).ToList();

        [HttpPost(Name = "CreateRole")]
        public async Task<ActionResult<RoleResponse>> Create([FromBody] RoleRequest request)
        {
            if (await _roleManager.RoleExistsAsync(request.Name))
                return Conflict("The role exists", $"The role '{request.Name}' already exists.");

            var role = new IdentityRole(request.Name);
            var result = await _roleManager.CreateAsync(role);
            if (!result.Succeeded)
                return BadRequestFrom(result);

            return Created($"/api/roles/{role.Id}", new RoleResponse(role.Id, role.Name!));
        }

        [HttpPut("{id}", Name = "UpdateRole")]
        public async Task<ActionResult<RoleResponse>> Update(string id, [FromBody] RoleRequest request)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role is null)
                return NotFound();
            if (IsBuiltIn(role.Name))
                return Conflict("Built-in role", $"The role '{role.Name}' is built in and cannot be renamed.");
            if (!string.Equals(role.Name, request.Name, StringComparison.OrdinalIgnoreCase) && await _roleManager.RoleExistsAsync(request.Name))
                return Conflict("The role exists", $"The role '{request.Name}' already exists.");

            role.Name = request.Name;
            var result = await _roleManager.UpdateAsync(role);
            return result.Succeeded ? new RoleResponse(role.Id, role.Name!) : BadRequestFrom(result);
        }

        [HttpDelete("{id}", Name = "DeleteRole")]
        public async Task<IActionResult> Delete(string id)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role is null)
                return NotFound();
            if (IsBuiltIn(role.Name))
                return Conflict("Built-in role", $"The role '{role.Name}' is built in and cannot be deleted.");

            var result = await _roleManager.DeleteAsync(role);
            return result.Succeeded ? NoContent() : BadRequestFrom(result);
        }

        private static bool IsBuiltIn(string? name) =>
            DatabaseInitializer.Roles.Contains(name, StringComparer.OrdinalIgnoreCase);

        private ActionResult BadRequestFrom(IdentityResult result) =>
            ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { [nameof(RoleRequest.Name)] = result.Errors.Select(e => e.Description).ToArray() }));
    }
}
