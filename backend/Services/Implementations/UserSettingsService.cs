using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public class UserSettingsService : IUserSettingsService
{
    private readonly IHttpContextAccessor _http;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly UserManager<ApplicationUser> _userManager;

    public UserSettingsService(
        IHttpContextAccessor http,
        UserManager<ApplicationUser> userManager,
        IDbContextFactory<AppDbContext> factory)
    {
        _http = http;
        _userManager = userManager;
        _factory = factory;
    }

    private bool IsAdmin => _http.HttpContext?.User.IsInRole(AuthRoles.Admin) == true;

    public async Task<UserProfileSettings?> GetCurrentProfileAsync()
    {
        var user = await GetCurrentApplicationUserAsync();
        if (user is null)
            return null;

        return new UserProfileSettings
        {
            Username = user.UserName ?? string.Empty,
            Name = user.Name,
            Email = user.Email ?? string.Empty,
            AvatarDataUrl = user.AvatarDataUrl,
            IsAdmin = await _userManager.IsInRoleAsync(user, AuthRoles.Admin),
            PasswordChangeRequested = user.PasswordChangeRequested
        };
    }

    public async Task UpdateCurrentProfileAsync(string name, string avatarDataUrl)
    {
        var user = await GetCurrentApplicationUserAsync()
            ?? throw new InvalidOperationException("Usuário não autenticado.");

        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Informe o nome do usuário.");

        if (!string.IsNullOrEmpty(avatarDataUrl) && avatarDataUrl != user.AvatarDataUrl)
        {
            var comma = avatarDataUrl.IndexOf(',');
            if (comma < 0 || avatarDataUrl[..comma] is not ("data:image/png;base64" or "data:image/jpeg;base64" or "data:image/webp;base64"))
                throw new ArgumentException("Selecione uma imagem PNG, JPEG ou WebP.");
            const int limit = 1024 * 1024;
            var encoded = avatarDataUrl.AsSpan(comma + 1).ToString();
            if (encoded.Length > 4 * ((limit + 2) / 3) || Convert.FromBase64String(encoded).Length > limit)
                throw new ArgumentException("A imagem deve ter no máximo 1 MB.");
        }
        user.Name = name.Trim();
        user.AvatarDataUrl = avatarDataUrl;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(GetIdentityErrorMessage("Falha ao atualizar o perfil", result));

    }

    public async Task RequestPasswordChangeAsync()
    {
        var user = await GetCurrentApplicationUserAsync()
            ?? throw new InvalidOperationException("Usuário não autenticado.");

        user.PasswordChangeRequested = true;
        user.PasswordChangeRequestedAt = DateTime.UtcNow;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(GetIdentityErrorMessage("Falha ao registrar solicitação de senha", result));

    }

    public async Task<int> GetPendingPasswordRequestCountAsync()
    {
        if (!IsAdmin) throw new UnauthorizedAccessException();
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Users.CountAsync(user => user.PasswordChangeRequested);
    }

    public async Task<List<UserPasswordChangeRequest>> GetPendingPasswordRequestsAsync()
    {
        if (!IsAdmin) throw new UnauthorizedAccessException();
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking()
            .Where(user => user.PasswordChangeRequested)
            .OrderBy(user => user.PasswordChangeRequestedAt ?? DateTime.MaxValue)
            .Select(user => new UserPasswordChangeRequest
            {
                Username = user.UserName ?? string.Empty,
                Name = string.IsNullOrWhiteSpace(user.Name) ? user.UserName ?? string.Empty : user.Name,
                Email = user.Email ?? string.Empty,
                RequestedAt = user.PasswordChangeRequestedAt
            })
            .ToListAsync();
    }

    public async Task ChangeUserPasswordAsync(string username, string newPassword)
    {
        if (!IsAdmin)
            throw new InvalidOperationException("Somente administradores podem alterar senhas.");

        if (string.IsNullOrWhiteSpace(username))
            throw new InvalidOperationException("Usuário inválido.");

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
            throw new InvalidOperationException("Informe uma senha com pelo menos 8 caracteres.");

        var user = await _userManager.FindByNameAsync(username)
            ?? await _userManager.FindByEmailAsync(username);

        if (user is null)
            throw new InvalidOperationException("Usuário não encontrado.");

        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, resetToken, newPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException(GetIdentityErrorMessage("Falha ao alterar a senha", result));

        user.PasswordChangeRequested = false;
        user.PasswordChangeRequestedAt = null;

        result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(GetIdentityErrorMessage("Falha ao atualizar solicitação de senha", result));

    }

    private Task<ApplicationUser?> GetCurrentApplicationUserAsync() =>
        _http.HttpContext is { } context ? _userManager.GetUserAsync(context.User) : Task.FromResult<ApplicationUser?>(null);

    private static string GetIdentityErrorMessage(string message, IdentityResult result)
    {
        return $"{message}: {string.Join("; ", result.Errors.Select(error => error.Description))}";
    }

}
