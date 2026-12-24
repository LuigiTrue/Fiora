using Microsoft.AspNetCore.Identity;
using Fiora.Domain.Entities;
using Bcrypt = BCrypt.Net.BCrypt;

namespace Fiora.Infrastructure.Identity;

/// <summary>
/// Senhas em bcrypt, com sal próprio. A senha passa antes por SHA-384 (<c>Enhanced</c>), porque o bcrypt sozinho ignora o que
/// passa de 72 bytes. O hash antigo do Identity (PBKDF2) continua aceito e é convertido no próximo login de cada pessoa.
/// </summary>
public sealed class BcryptPasswordHasher : IPasswordHasher<ApplicationUser>
{
    /// <summary>2^12 rodadas: cerca de um quarto de segundo por tentativa.</summary>
    public const int WorkFactor = 12;
    private const string Prefix = "$2";
    private readonly PasswordHasher<ApplicationUser> legacy = new();

    public string HashPassword(ApplicationUser user, string password) => Bcrypt.EnhancedHashPassword(password, WorkFactor);

    public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
    {
        if (!hashedPassword.StartsWith(Prefix, StringComparison.Ordinal))
            return legacy.VerifyHashedPassword(user, hashedPassword, providedPassword) == PasswordVerificationResult.Failed
                ? PasswordVerificationResult.Failed : PasswordVerificationResult.SuccessRehashNeeded;
        try
        {
            if (!Bcrypt.EnhancedVerify(providedPassword, hashedPassword)) return PasswordVerificationResult.Failed;
            return Bcrypt.PasswordNeedsRehash(hashedPassword, WorkFactor)
                ? PasswordVerificationResult.SuccessRehashNeeded : PasswordVerificationResult.Success;
        }
        catch (BCrypt.Net.SaltParseException) { return PasswordVerificationResult.Failed; }
    }
}
