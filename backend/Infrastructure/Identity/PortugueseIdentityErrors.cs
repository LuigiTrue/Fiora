using Microsoft.AspNetCore.Identity;

namespace Fiora.Infrastructure.Identity;

/// <summary>Mensagens do Identity que chegam às telas de usuário e de senha.</summary>
public sealed class PortugueseIdentityErrors : IdentityErrorDescriber
{
    private static IdentityError Error(string code, string text) => new() { Code = code, Description = text };

    public override IdentityError DuplicateUserName(string userName) => Error(nameof(DuplicateUserName), $"Já existe um usuário \"{userName}\".");
    public override IdentityError DuplicateEmail(string email) => Error(nameof(DuplicateEmail), "Já existe um usuário com este e-mail.");
    public override IdentityError InvalidUserName(string? userName) =>
        Error(nameof(InvalidUserName), "No nome de usuário, use só letras sem acento, números, ponto, hífen e sublinhado.");
    public override IdentityError InvalidEmail(string? email) => Error(nameof(InvalidEmail), "Confira o e-mail.");
    public override IdentityError PasswordMismatch() => Error(nameof(PasswordMismatch), "A senha atual não confere.");
    public override IdentityError PasswordTooShort(int length) => Error(nameof(PasswordTooShort), $"Use pelo menos {length} caracteres.");
    public override IdentityError PasswordRequiresDigit() => Error(nameof(PasswordRequiresDigit), "Inclua um número.");
    public override IdentityError PasswordRequiresLower() => Error(nameof(PasswordRequiresLower), "Inclua uma letra minúscula.");
    public override IdentityError PasswordRequiresUpper() => Error(nameof(PasswordRequiresUpper), "Inclua uma letra maiúscula.");
    public override IdentityError PasswordRequiresNonAlphanumeric() => Error(nameof(PasswordRequiresNonAlphanumeric), "Inclua um símbolo, como ! ou #.");
}
