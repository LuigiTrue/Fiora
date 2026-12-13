using Fiora.Models;

namespace Fiora.Services.Interfaces;

public interface IUserSettingsService
{
    Task<UserProfileSettings?> GetCurrentProfileAsync();
    Task UpdateCurrentProfileAsync(string name, string avatarDataUrl);
    Task RequestPasswordChangeAsync();
    Task<int> GetPendingPasswordRequestCountAsync();
    Task<List<UserPasswordChangeRequest>> GetPendingPasswordRequestsAsync();
    Task ChangeUserPasswordAsync(string username, string newPassword);
}
