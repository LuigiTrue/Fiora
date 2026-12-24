using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Access;

namespace Fiora.Api;

public sealed record LoginRequest([Required] string Username, [Required] string Password, bool RememberMe);
public sealed record PasswordInput([Required, StringLength(200)] string Current, [Required, StringLength(200)] string Password);
public sealed record CsrfResponse([property: Required] string Token);
/// <summary>Quem está na sessão e o que pode fazer agora.</summary>
/// <param name="MustChangePassword">Senha provisória: até trocá-la, nenhuma funcionalidade abre.</param>
/// <param name="Complete">Todos os estoques e tipos liberados.</param>
/// <param name="Features">Funcionalidades que valem agora. O administrador recebe todas.</param>
/// <param name="SeesProducts">Há estoque e tipo liberados. Sem um dos dois, nenhuma tela mostra produto.</param>
/// <param name="Stocks">Códigos dos estoques liberados, para a tela esconder os outros. Nulo quando são todos (administrador).</param>
public sealed record SessionResponse([property: Required] string Username, [property: Required] string Name, [property: Required] bool Admin,
    [property: Required] bool MustChangePassword, [property: Required] bool Complete, [property: Required] Feature[] Features,
    [property: Required] bool SeesProducts, string[]? Stocks);

[ApiController, Route("api/auth"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController : ControllerBase
{
    [AllowAnonymous, HttpGet("csrf")]
    public CsrfResponse Csrf([FromServices] IAntiforgery antiforgery) =>
        new(antiforgery.GetAndStoreTokens(HttpContext).RequestToken!);

    /// <summary>Cinco senhas erradas bloqueiam o usuário por 15 minutos; o endereço tem limite próprio de tentativas por minuto.</summary>
    [AllowAnonymous, HttpPost("login"), EnableRateLimiting(LoginLimit.Policy)]
    [ProducesResponseType(204), ProducesResponseType<ProblemDetails>(401), ProducesResponseType<ProblemDetails>(429)]
    public async Task<IActionResult> Login(LoginRequest input, [FromServices] SignInManager<ApplicationUser> signIn,
        [FromServices] IPasswordHasher<ApplicationUser> hasher)
    {
        var identifier = input.Username.Trim();
        var user = await signIn.UserManager.FindByNameAsync(identifier) ?? await signIn.UserManager.FindByEmailAsync(identifier);
        if (user is { IsActive: true })
        {
            var result = await signIn.PasswordSignInAsync(user, input.Password, input.RememberMe, lockoutOnFailure: true);
            if (result.Succeeded) return NoContent();
        }
        // Usuário inexistente demora o mesmo que senha errada, para a resposta não dizer quais usuários existem.
        else hasher.VerifyHashedPassword(new(), LoginLimit.Decoy, input.Password);
        return Problem(statusCode: 401, title: "Não foi possível entrar com essas credenciais.");
    }

    [Authorize, HttpGet("me"), ProducesResponseType<SessionResponse>(200), ProducesResponseType(401)]
    public ActionResult<SessionResponse> Me()
    {
        if (HttpContext.Session() is not { } session) return Unauthorized();
        var username = session.User.UserName ?? "";
        return new SessionResponse(username, string.IsNullOrWhiteSpace(session.User.Name) ? username : session.User.Name, session.Admin,
            session.User.MustChangePassword, session.Scope.Complete, FeatureCatalog.All.Select(f => f.Feature).Where(session.Can).ToArray(),
            session.Scope.All || session.Scope is { Locations.Length: > 0, Types.Length: > 0 }, session.Scope.All ? null : session.Scope.LocationCodes);
    }

    /// <summary>Troca a própria senha. As outras sessões do usuário caem; esta continua.</summary>
    [Authorize, HttpPost("senha"), EnableRateLimiting(LoginLimit.Policy)]
    [ProducesResponseType(204), ProducesResponseType<ProblemDetails>(400), ProducesResponseType(401), ProducesResponseType<ProblemDetails>(429)]
    public async Task<IActionResult> ChangePassword(PasswordInput input, [FromServices] UserAdministration users,
        [FromServices] SignInManager<ApplicationUser> signIn, CancellationToken token)
    {
        if (HttpContext.Session() is not { } session) return Unauthorized();
        try { await users.ChangeOwnPasswordAsync(session.User, input.Current, input.Password, token); }
        catch (UserRefused ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
        await signIn.RefreshSignInAsync(session.User);
        return NoContent();
    }

    [Authorize, HttpPost("logout"), ProducesResponseType(204)]
    public async Task<IActionResult> Logout([FromServices] SignInManager<ApplicationUser> signIn)
    {
        await signIn.SignOutAsync();
        return NoContent();
    }
}

/// <summary>Limite de tentativas por endereço, além do bloqueio por usuário: contém quem testa uma senha em vários usuários.</summary>
internal static class LoginLimit
{
    public const string Policy = "login";
    /// <summary>Folga para a troca de turno, quando várias pessoas entram pela mesma rede do hospital.</summary>
    public const int PerMinute = 30;
    /// <summary>Hash de senha aleatória descartada, com o mesmo custo dos reais.</summary>
    public static readonly string Decoy = new Infrastructure.Identity.BcryptPasswordHasher().HashPassword(new(), Guid.NewGuid().ToString());

    public static void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, token) =>
        {
            context.HttpContext.Response.Headers.RetryAfter = "60";
            await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails { Status = 429, Title = "Muitas tentativas seguidas. Aguarde um minuto e tente de novo." },
                (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", token);
        };
        options.AddPolicy(Policy, http => RateLimitPartition.GetSlidingWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "?",
            _ => new() { PermitLimit = PerMinute, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6, QueueLimit = 0 }));
    }
}
