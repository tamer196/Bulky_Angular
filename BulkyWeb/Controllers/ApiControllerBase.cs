using Microsoft.AspNetCore.Mvc;

namespace BulkyBookWeb.Controllers
{
    /// <summary>Shared helpers. The user id is the "User ID" claim that the login endpoint puts into every token.</summary>
    public abstract class ApiControllerBase : ControllerBase
    {
        protected string? CurrentUserId => User.FindFirst("User ID")?.Value;

        protected ObjectResult Conflict(string title, string detail) =>
            Problem(title: title, detail: detail, statusCode: StatusCodes.Status409Conflict);
    }
}
