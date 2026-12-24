using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Infrastructure.Identity;

/// <summary>O que a publicação fez com o administrador.</summary>
public enum SeedOutcome
{
    /// <summary>Não havia administrador ativo: criado com a senha informada, que precisa ser trocada na primeira entrada.</summary>
    Created,
    /// <summary>Já havia administrador ativo: nada mudou.</summary>
    Kept,
    /// <summary>Recuperação pedida com <c>IdentitySeed:ResetPassword</c>: senha provisória, acesso reativado e bloqueio removido.</summary>
    Recovered,
}

/// <summary>
/// Primeiro administrador e recuperação de acesso, só pelo comando de publicação. A senha vem sempre da configuração: sem ela nada é
/// criado, porque não existe senha padrão.
/// </summary>
public static class IdentitySeedData
{
    public const string DefaultAdminUserName = "admin";
    public const string DefaultAdminEmail = "admin@fiora.local";
    private const string Actor = "Publicação do sistema";

    public static async Task<SeedOutcome> SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var password = configuration["IdentitySeed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Defina IdentitySeed__AdminPassword para criar o administrador inicial.");
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var role in AuthRoles.All)
            if (!await roles.RoleExistsAsync(role)) Check(await roles.CreateAsync(new IdentityRole(role)), "Falha ao criar o perfil");

        var name = configuration["IdentitySeed:AdminUserName"] ?? DefaultAdminUserName;
        var email = configuration["IdentitySeed:AdminEmail"] ?? DefaultAdminEmail;
        var found = await users.FindByNameAsync(name) ?? await users.FindByEmailAsync(email);
        var recover = configuration.GetValue<bool>("IdentitySeed:ResetPassword");
        // Quem foi desativado ou deixou de ser administrador na tela de usuários continua assim nas próximas publicações.
        if (!recover && (await users.GetUsersInRoleAsync(AuthRoles.Admin)).Any(u => u.IsActive)) return SeedOutcome.Kept;

        if (found is null)
        {
            var admin = new ApplicationUser { UserName = name, Email = email, EmailConfirmed = true, Name = "Administrador", IsActive = true, MustChangePassword = true };
            Check(await users.CreateAsync(admin, password), "Falha ao criar o administrador inicial");
            Check(await users.AddToRoleAsync(admin, AuthRoles.Admin), "Falha ao definir o administrador inicial");
            await AuditAsync(services, admin, AccessAction.Created);
            return SeedOutcome.Created;
        }
        if (!recover)
            throw new InvalidOperationException($"Não há administrador ativo e o usuário '{name}' já existe. Para recuperá-lo com a senha de " +
                "IdentitySeed__AdminPassword, defina IdentitySeed__ResetPassword=true e publique de novo.");
        found.IsActive = true;
        found.MustChangePassword = true;
        Check(await users.ResetPasswordAsync(found, await users.GeneratePasswordResetTokenAsync(found), password), "Falha ao redefinir a senha do administrador");
        await users.ResetAccessFailedCountAsync(found);
        await users.SetLockoutEndDateAsync(found, null);
        if (!await users.IsInRoleAsync(found, AuthRoles.Admin)) Check(await users.AddToRoleAsync(found, AuthRoles.Admin), "Falha ao definir o administrador");
        await AuditAsync(services, found, AccessAction.PasswordReset);
        return SeedOutcome.Recovered;
    }

    private static async Task AuditAsync(IServiceProvider services, ApplicationUser user, AccessAction action)
    {
        await using var db = await services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        db.Add(new AccessAudit
        {
            At = services.GetRequiredService<TimeProvider>().GetUtcNow(), Actor = Actor, TargetId = user.Id, Target = user.UserName ?? "",
            Action = action, After = action == AccessAction.Created ? """{"admin":true,"active":true}""" : null,
        });
        await db.SaveChangesAsync();
    }

    private static void Check(IdentityResult result, string message)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"{message}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
    }
}
