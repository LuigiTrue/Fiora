using Microsoft.AspNetCore.Identity;

namespace Fiora.Domain.Entities;

public class ApplicationUser : IdentityUser
{
    public string Name { get; set; } = string.Empty;
    public string AvatarDataUrl { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool PasswordChangeRequested { get; set; }
    public DateTime? PasswordChangeRequestedAt { get; set; }
    /// <summary>Senha provisória: até trocá-la, a sessão só serve para trocar a senha e sair.</summary>
    public bool MustChangePassword { get; set; }
}
