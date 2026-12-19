using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Drive;

namespace Fiora.Api;

public sealed record QuotationLinkInput(
    [property: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.RegularExpression("^[0-9]{7}$")] string Quotation,
    [property: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(128)] string FolderId);

public sealed record DriveQuotationResult(
    [property: System.ComponentModel.DataAnnotations.Required] DriveFolderMatch[] Folders,
    QuotationLinkView? Linked);

/// <summary>
/// Conexão do Fiora com a conta Google que enxerga a pasta das cotações e consultas somente de leitura ao Drive.
/// A autorização é feita uma vez pelo Admin; o refresh token fica protegido no servidor.
/// </summary>
[ApiController, Authorize(Policy = Access.EditOperations), Route("api/google-drive")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class GoogleDriveController(GoogleDriveService drive, DriveIndex index, QuotationLocator locator,
    IOptions<GoogleDriveOptions> options, IWebHostEnvironment environment, ILogger<GoogleDriveController> log) : ControllerBase
{
    private string Actor => User.Identity!.Name!;

    private string RedirectUri
    {
        get
        {
            var configured = options.Value.RedirectUri.Trim();
            return configured.Length > 0 ? configured : $"{Request.Scheme}://{Request.Host}/api/google-drive/retorno";
        }
    }

    [HttpGet("status"), ProducesResponseType<DriveStatus>(200)]
    public IActionResult Status() => Ok(drive.Status(RedirectUri));

    /// <summary>Redireciona o Admin ao consentimento do Google. O retorno volta para /api/google-drive/retorno.</summary>
    [HttpGet("conectar"), Authorize(Roles = AuthRoles.Admin), ProducesResponseType(302)]
    public IActionResult Connect()
    {
        if (!Request.IsHttps && !environment.IsDevelopment()) return Back("erro", "https");
        try { return Redirect(drive.AuthorizationUrl(Actor, RedirectUri)); }
        catch (DriveException ex) { return Back("erro", ex.Code); }
    }

    [HttpGet("retorno"), Authorize(Roles = AuthRoles.Admin), ProducesResponseType(302)]
    public async Task<IActionResult> Return([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error,
        CancellationToken token)
    {
        if (!string.IsNullOrEmpty(error))
        {
            log.LogWarning("Google Drive: o Google devolveu o erro {Error} na autorização de {User}.", GoogleDriveService.SafeCode(error), Actor);
            return Back("erro", error == "access_denied" ? "negado" : "google");
        }
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state) || state.Length > 128)
        {
            log.LogWarning("Google Drive: retorno sem código ou estado para {User}.", Actor);
            return Back("erro", "estado");
        }
        try
        {
            await drive.CompleteAsync(Actor, state, code, token);
            log.LogInformation("Google Drive conectado por {User}.", Actor);
            return Back("conectado", null);
        }
        catch (DriveException ex)
        {
            log.LogWarning("Google Drive: a conexão de {User} falhou ({Code}): {Message}", Actor, ex.Code, ex.Message);
            return Back("erro", ex.Code);
        }
    }

    private RedirectResult Back(string result, string? reason) =>
        Redirect("/Configuracoes?aba=drive&drive=" + result + (reason == null ? "" : "&motivo=" + Uri.EscapeDataString(reason)));

    [HttpPost("teste"), Authorize(Roles = AuthRoles.Admin), ProducesResponseType<DriveConnection>(200)]
    public Task<IActionResult> Test(CancellationToken token) => Handle(async () => Ok(await drive.TestAsync(token)));

    [HttpPost("desconectar"), Authorize(Roles = AuthRoles.Admin), ProducesResponseType(204)]
    public Task<IActionResult> Disconnect(CancellationToken token) => Handle(async () =>
    {
        await drive.DisconnectAsync(token);
        log.LogInformation("Google Drive desconectado por {User}.", Actor);
        return NoContent();
    });

    /// <summary>Remonta o índice de pastas e procura as cotações pendentes da Central.</summary>
    [HttpPost("indice"), ProducesResponseType<DriveIndexStatus>(200)]
    public Task<IActionResult> Rebuild(CancellationToken token) => Handle(async () =>
    {
        var status = await index.RebuildAsync(token, manual: true);
        await locator.RunAsync(token);
        return Ok(status);
    });

    [HttpPost("cotacoes/busca"), ProducesResponseType<DriveQuotationResult>(200)]
    public Task<IActionResult> Search(DriveSearch input, CancellationToken token) => Handle(async () =>
        Ok(new DriveQuotationResult(index.Find(input.Quotation), await locator.LinkedAsync(input.Quotation, token))));

    [HttpPost("cotacoes/arquivos"), ProducesResponseType<DriveFileView[]>(200)]
    public Task<IActionResult> Files(DriveFolderQuery input, CancellationToken token) => Handle(async () =>
    {
        if (!GoogleDriveService.ValidId(input.FolderId)) throw new DriveException(400, "Pasta inválida.");
        return Ok(await index.FilesAsync(input.FolderId, input.Quotation, token));
    });

    /// <summary>Confirma a pasta da cotação e marca o documento como localizado nas notas em acompanhamento.</summary>
    [HttpPost("cotacoes/vinculo"), ProducesResponseType<QuotationLinkView>(200)]
    public Task<IActionResult> Link(QuotationLinkInput input, CancellationToken token) => Handle(async () =>
    {
        if (!GoogleDriveService.ValidId(input.FolderId)) throw new DriveException(400, "Pasta inválida.");
        return Ok(await locator.LinkAsync(input.Quotation, input.FolderId, Actor, token));
    });

    /// <summary>Baixa um documento de uma pasta indexada para o navegador gravá-lo na pasta da NF.</summary>
    [HttpPost("arquivo"), ProducesResponseType<FileContentResult>(200)]
    public Task<IActionResult> Download(DriveFileQuery input, CancellationToken token) => Handle(async () =>
    {
        if (!GoogleDriveService.ValidId(input.FileId)) throw new DriveException(400, "Arquivo inválido.");
        var (item, data) = await index.DownloadAsync(input.FileId, token);
        var name = GoogleDriveService.FileName(item);
        var type = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "application/octet-stream";
        Response.Headers["X-Drive-Name"] = Uri.EscapeDataString(name);
        return File(data, type);
    });

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (DriveException ex) { return Problem(statusCode: ex.Status is >= 400 and < 600 ? ex.Status : 503, title: ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException
            or HttpRequestException or RegexMatchTimeoutException)
        { return Problem(statusCode: 503, title: "Não foi possível consultar o Google Drive. Tente novamente."); }
    }
}
