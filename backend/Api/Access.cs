using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Fiora.Domain.Entities;

namespace Fiora.Api;

public static class Access
{
    public const string ReadModules = "ReadModules";
    public const string EditOperations = "EditOperations";
}

internal static class SessionValidation
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is not { } principal) return;

        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<ApplicationUser>>();
        var user = await signIn.UserManager.GetUserAsync(principal);
        if (user is not { IsActive: true })
        {
            context.RejectPrincipal();
            return;
        }
        // Reavalia permissões e claims existentes também após alterações administrativas.
        context.ReplacePrincipal(await signIn.CreateUserPrincipalAsync(user));
    }
}
