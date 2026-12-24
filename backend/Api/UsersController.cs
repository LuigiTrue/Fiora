using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Access;

namespace Fiora.Api;

/// <summary>Usuários, permissões e o registro das mudanças (Configurações → Usuários). Só administradores. Ver docs/acesso.md.</summary>
[ApiController, AdminOnly, Route("api/usuarios")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
public sealed class UsersController(UserAdministration users) : ControllerBase
{
    /// <summary>Usuários com o acesso de cada um, e os estoques, tipos e funcionalidades que podem ser liberados.</summary>
    [HttpGet, ProducesResponseType<UserDirectory>(200)]
    public Task<UserDirectory> Read(CancellationToken token) => users.ReadAsync(token);

    /// <summary>Cria o usuário e devolve a senha provisória, que não pode ser consultada depois.</summary>
    [HttpPost, ProducesResponseType<TemporaryPassword>(200)]
    public Task<IActionResult> Create(NewUserInput input, CancellationToken token) =>
        Run(async () => Ok(await users.CreateAsync(input, HttpContext.Session()!.User, token)));

    /// <summary>Altera nome, e-mail, perfil de administrador e acesso. Vale na requisição seguinte do usuário.</summary>
    [HttpPost("{id}"), ProducesResponseType(204)]
    public Task<IActionResult> Save(string id, UserInput input, CancellationToken token) =>
        Run(async () => { await users.SaveAsync(id, input, HttpContext.Session()!.User, token); return NoContent(); });

    [HttpPost("{id}/desativacao"), ProducesResponseType(204)]
    public Task<IActionResult> Deactivate(string id, CancellationToken token) =>
        Run(async () => { await users.SetActiveAsync(id, false, HttpContext.Session()!.User, token); return NoContent(); });

    [HttpPost("{id}/reativacao"), ProducesResponseType(204)]
    public Task<IActionResult> Reactivate(string id, CancellationToken token) =>
        Run(async () => { await users.SetActiveAsync(id, true, HttpContext.Session()!.User, token); return NoContent(); });

    /// <summary>Gera uma senha provisória nova, desbloqueia o usuário e derruba as sessões abertas.</summary>
    [HttpPost("{id}/senha"), ProducesResponseType<TemporaryPassword>(200)]
    public Task<IActionResult> ResetPassword(string id, CancellationToken token) =>
        Run(async () => Ok(await users.ResetPasswordAsync(id, HttpContext.Session()!.User, token)));

    /// <summary>Quem mudou o quê, em qual usuário e quando, com os valores antes e depois. 25 por página.</summary>
    [HttpGet("auditoria"), ProducesResponseType<AuditPage>(200)]
    public Task<AuditPage> Audit([FromQuery, StringLength(450)] string? usuario, [FromQuery, Range(1, int.MaxValue)] int pagina = 1,
        CancellationToken token = default) => users.AuditAsync(usuario, pagina, token);

    private async Task<IActionResult> Run(Func<Task<IActionResult>> work)
    {
        try { return await work(); }
        catch (UserRefused ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
    }
}
