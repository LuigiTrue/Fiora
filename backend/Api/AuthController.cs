using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;

namespace Fiora.Api;

public sealed record LoginRequest([Required] string Username, [Required] string Password, bool RememberMe);
public sealed record CsrfResponse([property: Required] string Token);
public sealed record SessionResponse([property: Required] string Username, [property: Required] string Name, [property: Required] string[] Roles, [property: Required] bool CanReadModules);

[ApiController, Route("api/auth"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController : ControllerBase
{
    [AllowAnonymous, HttpGet("csrf")]
    public CsrfResponse Csrf([FromServices] IAntiforgery antiforgery) =>
        new(antiforgery.GetAndStoreTokens(HttpContext).RequestToken!);

    [AllowAnonymous, HttpPost("login"), ProducesResponseType(204), ProducesResponseType<ProblemDetails>(401)]
    public async Task<IActionResult> Login(LoginRequest input, [FromServices] SignInManager<ApplicationUser> signIn)
    {
        var identifier = input.Username.Trim();
        var user = await signIn.UserManager.FindByNameAsync(identifier) ?? await signIn.UserManager.FindByEmailAsync(identifier);
        if (user is { IsActive: true })
        {
            var result = await signIn.PasswordSignInAsync(user, input.Password, input.RememberMe, lockoutOnFailure: true);
            if (result.Succeeded) return NoContent();
        }
        return Problem(statusCode: 401, title: "Não foi possível entrar com essas credenciais.");
    }

    [Authorize, HttpGet("me"), ProducesResponseType<SessionResponse>(200), ProducesResponseType(401)]
    public async Task<ActionResult<SessionResponse>> Me([FromServices] UserManager<ApplicationUser> users)
    {
        var user = await users.GetUserAsync(User);
        if (user is not { IsActive: true }) return Unauthorized();
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct().ToArray();
        var username = user.UserName ?? "";
        return new SessionResponse(username, string.IsNullOrWhiteSpace(user.Name) ? username : user.Name,
            roles, AuthRoles.All.Any(User.IsInRole));
    }

    [Authorize, HttpPost("logout"), ProducesResponseType(204)]
    public async Task<IActionResult> Logout([FromServices] SignInManager<ApplicationUser> signIn)
    {
        await signIn.SignOutAsync();
        return NoContent();
    }
}
