using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Services.Access;

namespace Fiora.Api;

/// <summary>
/// Exige uma das funcionalidades informadas. Sem sessão, 401; sem a funcionalidade, 403. Na classe e na ação, valem as duas.
/// Toda ação da API tem este atributo, <see cref="AdminOnlyAttribute"/> ou está na lista de exceções de <c>AccessRouteTests</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequiresAttribute(params Feature[] any) : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    public IReadOnlyList<Feature> Any { get; } = any;
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [this];
}

/// <summary>Só administrador com a senha definitiva.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AdminOnlyAttribute : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [this];
}

internal sealed class AccessHandler(IHttpContextAccessor http) : IAuthorizationHandler
{
    public Task HandleAsync(AuthorizationHandlerContext context)
    {
        if (http.HttpContext?.Session() is not { } session) return Task.CompletedTask;
        foreach (var requirement in context.PendingRequirements.ToArray())
            if (requirement is RequiresAttribute requires && requires.Any.Any(session.Can) ||
                requirement is CompleteAccessAttribute && session.Scope.Complete || requirement is AdminOnlyAttribute && session.Admin)
                context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>Sessão da requisição, com as permissões lidas do banco agora.</summary>
/// <param name="Scope">O acesso do usuário. Continua o mesmo quando a requisição passa a consultar sem o filtro.</param>
public sealed record UserSession(ApplicationUser User, bool Admin, AccessScope Scope)
{
    public bool Can(Feature feature) => Scope.Allows(feature);
}

public static class SessionExtensions
{
    /// <summary>Vazio sem sessão válida.</summary>
    public static UserSession? Session(this HttpContext context) => context.Features.Get<UserSession>();

    /// <summary>A funcionalidade está liberada para quem fez a requisição.</summary>
    public static bool Can(this ControllerBase controller, Feature feature) => controller.HttpContext.Session()?.Can(feature) == true;

    /// <summary>Todos os estoques e tipos liberados, como <see cref="CompleteAccessAttribute"/> exige.</summary>
    public static bool HasCompleteAccess(this ControllerBase controller) => controller.HttpContext.Session()?.Scope.Complete == true;
}

/// <summary>
/// Exige todos os estoques e todos os tipos liberados (403 sem eles). Para o que vale em qualquer setor: pedido de compras e
/// cadastros compartilhados.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CompleteAccessAttribute : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData, IAsyncResourceFilter
{
    /// <summary>
    /// A rota consulta sem o filtro de produtos: produto sem tipo gravado ou sem estoque vinculado também entra na conta.
    /// </summary>
    public bool Unfiltered { get; init; }

    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [this];

    public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (Unfiltered) AccessContext.Replace(AccessScope.System);
        return next();
    }
}

internal static class AccessMiddleware
{
    /// <summary>
    /// Entra entre a autenticação e a autorização. A requisição começa sem acesso a nada e só depois recebe o do usuário: o que
    /// falhar no caminho fica negado.
    /// </summary>
    public static IApplicationBuilder UseUserAccess(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        using var _ = AccessContext.Enter(AccessScope.Denied);
        if (context.Features.Get<ApplicationUser>() is { } user && context.User.Identity?.IsAuthenticated == true &&
            context.Request.Path.StartsWithSegments("/api"))
        {
            // Senha provisória: a sessão existe para trocá-la, sem acesso a mais nada.
            var admin = !user.MustChangePassword && context.User.IsInRole(AuthRoles.Admin);
            var scope = user.MustChangePassword ? AccessScope.Denied : admin ? AccessScope.System
                : await context.RequestServices.GetRequiredService<AccessScopeLoader>().LoadAsync(user.Id, context.RequestAborted);
            context.Features.Set(new UserSession(user, admin, scope));
            AccessContext.Replace(scope);
        }
        await next(context);
    });
}

/// <summary>Registro fora do acesso responde como inexistente.</summary>
internal sealed class OutOfScopeFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not OutOfScopeException) return;
        context.Result = new NotFoundObjectResult(new ProblemDetails { Status = 404, Title = "Registro não encontrado." });
        context.ExceptionHandled = true;
    }
}

internal static class SessionValidation
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is not { } principal) return;

        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<ApplicationUser>>();
        var user = await signIn.UserManager.GetUserAsync(principal);
        // O carimbo muda com a senha: redefinição ou troca derruba as outras sessões na requisição seguinte.
        var stamp = principal.FindFirst(signIn.UserManager.Options.ClaimsIdentity.SecurityStampClaimType)?.Value;
        if (user is not { IsActive: true } || stamp != user.SecurityStamp)
        {
            context.RejectPrincipal();
            return;
        }
        // Reavalia permissões e claims existentes também após alterações administrativas.
        context.ReplacePrincipal(await signIn.CreateUserPrincipalAsync(user));
        context.HttpContext.Features.Set(user);
    }
}
