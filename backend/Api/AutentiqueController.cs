using Fiora.Services.Tracking;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

public sealed class SigningUpload
{
    public required IFormFile Pdf { get; init; }
    public required string Metadata { get; init; }
}

[ApiController, Authorize(Policy = Access.EditOperations), Route("api/autentique")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class AutentiqueController(IAutentiqueService service, TrackingBridge tracking) : ControllerBase
{
    private string Owner => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new SigningException(403, "Sessão inválida.");

    [HttpGet("configuracao"), ProducesResponseType<SigningSettings>(200)]
    public Task<IActionResult> Settings() => Handle(() => Task.FromResult<IActionResult>(Ok(service.Settings())));

    [HttpPost("configuracao"), Authorize(Roles = AuthRoles.Admin), ProducesResponseType(204)]
    public Task<IActionResult> Configure(SigningDefaults defaults) => Handle(() =>
    {
        service.Configure(defaults);
        return Task.FromResult<IActionResult>(NoContent());
    });

    [ProducesResponseType<ProblemDetails>(422)]
    [HttpPost("envios"), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<SigningReceipt>(200), ProducesResponseType<SigningReceipt>(202)]
    public Task<IActionResult> Send([FromForm] SigningUpload upload, CancellationToken token) => Handle(async () =>
    {
        if (upload.Pdf.Length is < 1 or > 20 * 1024 * 1024 || upload.Pdf.ContentType != "application/pdf" ||
            Request.Form.Files.Count != 1 || upload.Metadata.Length > 16384)
            throw new SigningException(400, "Envie apenas o PDF com atestos, de até 20 MiB.");
        var input = JsonSerializer.Deserialize<SigningRequest>(upload.Metadata, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new SigningException(400, "Confira os dados de envio.");
        await using var data = new MemoryStream();
        await upload.Pdf.CopyToAsync(data, token);
        var receipt = await service.SendAsync(Owner, input, data.ToArray(), token);
        if (receipt.Status == "sent") await tracking.Refresh(input.Key);
        return Result(receipt);
    });

    [HttpPost("versao"), ProducesResponseType<FileContentResult>(200), ProducesResponseType(204)]
    public Task<IActionResult> Latest(InvoiceCaptureRequest input,CancellationToken token) => Handle(async () =>
    {
        var pdf = await service.LatestAsync(Owner,input.Chave,token);
        return pdf == null ? NoContent() : File(pdf,"application/pdf");
    });

    [HttpPost("registro"), ProducesResponseType<SigningReceipt>(200), ProducesResponseType(204)]
    public Task<IActionResult> Registered(InvoiceCaptureRequest input) =>
        Handle(() => Task.FromResult<IActionResult>(service.Registered(Owner, input.Chave) is { } receipt
            ? Ok(receipt) : NoContent()));

    [HttpPost("conferir"), ProducesResponseType<SigningReceipt>(200), ProducesResponseType<SigningReceipt>(202)]
    [ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> Check(SigningLookup input, CancellationToken token) =>
        Handle(async () =>
        {
            var receipt = await service.CheckAsync(Owner, input, token);
            if (receipt.Status == "sent") await tracking.Refresh(input.Key);
            return Result(receipt);
        });

    private IActionResult Result(SigningReceipt receipt) => receipt.Status == "sent" ? Ok(receipt) : Accepted(receipt);

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        if (!Request.IsHttps) return Problem(statusCode: 400, title: "O Autentique exige HTTPS.");
        try { return await action(); }
        catch (SigningException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (JsonException) { return Problem(statusCode: 400, title: "Não foi possível ler os dados da assinatura."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException
            or HttpRequestException or OperationCanceledException)
        { return Problem(statusCode: 503, title: "Não foi possível confirmar o registro. Confira o envio antes de tentar novamente."); }
    }
}
