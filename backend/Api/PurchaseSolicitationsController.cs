using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Documents;
using Fiora.Services.Drive;
using Fiora.Services.Interfaces;
using Fiora.Services.Purchasing;
using Fiora.Services.Tracking;

namespace Fiora.Api;

public sealed class SolicitationUpload
{
    public required IFormFile Pdf { get; init; }
    public string? Quotation { get; init; }
}

/// <summary>
/// Solicitações de compra do Soul MV lidas das pastas de cotação do Google Drive: lista das abertas em Compras → OC,
/// leitura sob demanda, envio de PDF e conferência da NF na criação do cartão. Regras em docs/solicitacoes-compra.md.
/// </summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/compras/solicitacoes")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class PurchaseSolicitationsController(PurchaseSolicitationService service, IAuthorizationService authorization) : ControllerBase
{
    private static readonly SemaphoreSlim Manual = new(1, 1);
    private static DateTimeOffset last = DateTimeOffset.MinValue;
    private string Actor => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";

    /// <summary>Abertas e parciais. Com <c>todas=true</c>, também as entregues e encerradas.</summary>
    [HttpGet, ProducesResponseType<SolicitationOverview>(200)]
    public async Task<SolicitationOverview> Read([FromQuery] bool todas, CancellationToken token) =>
        await service.ReadAsync(todas, (await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);

    /// <summary>Acompanhamento da chegada por solicitação. Sem <paramref name="solicitacao"/>, a primeira da lista (a mais atrasada).</summary>
    [HttpGet("acompanhamento"), ProducesResponseType<SolicitationTracking>(200)]
    public Task<SolicitationTracking> Track([FromQuery] int? solicitacao, [FromQuery] bool todas, CancellationToken token) =>
        service.TrackAsync(solicitacao, todas, token);

    /// <summary>Itens das solicitações com o produto: por <paramref name="codigo"/> (um ou mais) ou pelo texto <paramref name="q"/>.</summary>
    [HttpGet("produtos"), ProducesResponseType<SolicitationProductSearch>(200)]
    public Task<IActionResult> Search([FromQuery] string? q, [FromQuery] string[]? codigo, CancellationToken token) => Handle(async () =>
    {
        if (q?.Length > 120 || codigo?.Length > 50 || codigo?.Any(c => c.Length > 20) == true)
            return Problem(statusCode: 400, title: "Busca longa demais.");
        return Ok(await service.SearchAsync(q, codigo ?? [], token));
    });

    /// <summary>Lê agora as pastas de cotação ainda não lidas. Uma leitura manual por minuto.</summary>
    [HttpPost("drive"), Authorize(Policy = Access.EditOperations), ProducesResponseType<SolicitationImport>(200), ProducesResponseType<ProblemDetails>(429)]
    public Task<IActionResult> Sweep(CancellationToken token) => Manually(() => service.SweepAsync(Actor, token), token);

    /// <summary>Lê as solicitações salvas no Drive no período, até 93 dias. Divide o limite de uma leitura manual por minuto.</summary>
    [HttpPost("drive/periodo"), Authorize(Policy = Access.EditOperations), ProducesResponseType<SolicitationImport>(200), ProducesResponseType<ProblemDetails>(429)]
    public async Task<IActionResult> Period(SolicitationPeriodInput input, CancellationToken token)
    {
        try { service.ValidatePeriod(input.From, input.To); }
        catch (SupportingPdfException ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
        return await Manually(() => service.PeriodAsync(input.From, input.To, Actor, token), token);
    }

    private Task<IActionResult> Manually(Func<Task<SolicitationImport>> read, CancellationToken token) => Handle(async () =>
    {
        if (!await Manual.WaitAsync(0, token)) return Problem(statusCode: 429, title: "A leitura do Drive já está em andamento.");
        try
        {
            if (DateTimeOffset.UtcNow - last < TimeSpan.FromSeconds(60)) return Problem(statusCode: 429, title: "As pastas acabaram de ser lidas. Aguarde um minuto.");
            last = DateTimeOffset.UtcNow;
            return Ok(await read());
        }
        finally { Manual.Release(); }
    });

    [HttpPost("arquivo"), Authorize(Policy = Access.EditOperations), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<SolicitationImport>(200), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Upload([FromForm] SolicitationUpload upload, CancellationToken token) => Handle(async () =>
    {
        if (upload.Pdf.Length is < 1 or > SupportingPdf.MaxBytes || Request.Form.Files.Count != 1)
            return Problem(statusCode: 400, title: "Envie um PDF de até 20 MiB.");
        await using var data = new MemoryStream();
        await upload.Pdf.CopyToAsync(data, token);
        var quotation = string.IsNullOrWhiteSpace(upload.Quotation) ? null : upload.Quotation.Trim();
        return Ok(await service.ImportFileAsync(data.ToArray(), upload.Pdf.FileName, quotation, Actor, token));
    });

    [HttpPost("{id:int}/encerramento"), Authorize(Policy = Access.EditOperations), ProducesResponseType(204), ProducesResponseType(404)]
    public async Task<IActionResult> Close(int id, CancellationToken token) =>
        await service.CloseAsync(id, true, Actor, token) ? NoContent() : NotFound();

    [HttpPost("{id:int}/reabertura"), Authorize(Policy = Access.EditOperations), ProducesResponseType(204), ProducesResponseType(404)]
    public async Task<IActionResult> Reopen(int id, CancellationToken token) =>
        await service.CloseAsync(id, false, Actor, token) ? NoContent() : NotFound();

    /// <summary>Confere a NF com as solicitações da cotação e registra a entrega. Chamado na preparação do cartão.</summary>
    [HttpPost("conferencia"), Authorize(Policy = Access.EditOperations), RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType<SolicitationCheckResult>(200)]
    public Task<IActionResult> Check(SolicitationCheckInput input, CancellationToken token) => Handle(async () =>
        Ok(await service.CheckAsync(input, Actor, token)));

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (SupportingPdfException ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
        catch (TrackingException ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
        catch (CaptureException) { return Problem(statusCode: 400, title: "Chave da NF-e inválida."); }
        catch (DriveException ex) { return Problem(statusCode: ex.Status is >= 400 and < 600 ? ex.Status : 503, title: ex.Message); }
        catch (HttpRequestException) { return Problem(statusCode: 503, title: "Não foi possível consultar o Google Drive. Tente novamente."); }
    }
}
