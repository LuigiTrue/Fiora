using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import;

namespace Fiora.Api;

public sealed record ReportPreview(string? Ticket, MonthlyImportPreviewDto Report);
public sealed record PreviewTicket([Required] string Ticket);
public sealed record StockImportResult(string FileName, int Items, IReadOnlyList<StockMirrorDifference> Differences);

[ApiController, Route("api/importacoes")]
public sealed class ImportsController(MonthlyReports reports, TimeProvider clock, IDataProtectionProvider protection) : ControllerBase
{
    private const long RequestLimit = StockMirrorImport.MaximumBytes + 64 * 1024;

    /// <summary>Acesso de quem importa, para filtrar a resposta: a leitura e a gravação do arquivo valem para o hospital inteiro.</summary>
    private AccessScope Viewer => HttpContext.Session()!.Scope;

    private IDataProtector Protector(ReportKind kind) => protection.CreateProtector("MonthlyReport.v1", kind.ToString(),
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Sessão sem usuário."));

    [HttpGet("historico"), Requires(Feature.ImportsView, Feature.PurchasingView)]
    public async Task<PagedResultDto<ReportRegistration>> History(CancellationToken token,
        [FromQuery, Range(1, int.MaxValue)] int pagina = 1)
    {
        var history = await reports.HistoryAsync(token);
        const int size = 25;
        var page = Math.Min(pagina, Math.Max(1, (int)Math.Ceiling(history.Count / (decimal)size)));
        return new() { PageSize = size, PageNumber = page, TotalCount = history.Count,
            Items = history.Skip((page - 1) * size).Take(size).ToArray() };
    }

    [Requires(Feature.ImportsEdit)]
    [HttpPost("{kind}/previa"), Consumes("multipart/form-data"), RequestSizeLimit(RequestLimit)]
    public async Task<ActionResult<ReportPreview>> Preview([EnumDataType(typeof(ReportKind))] ReportKind kind,
        [FromForm, Required] DateOnly? competencia, IFormFile arquivo, CancellationToken token)
    {
        if (!SingleFile(arquivo) || arquivo.FileName.Length > 255 || !Path.GetExtension(arquivo.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            return Problem(statusCode: 400, title: "Selecione um CSV não vazio de até 10 MB e nome de até 255 caracteres.");
        var month = competencia!.Value;
        var today = ReportCalendar.Today(clock);
        if (month.Day != 1 || month > today || month.Year < ReportCalendar.FirstYear(today, await reports.HistoryAsync(token)))
            return Problem(statusCode: 400, title: "Selecione o primeiro dia de uma competência disponível.");
        await using var stream = arquivo.OpenReadStream();
        using var _ = AccessContext.Unfiltered();
        var preview = await reports.For(kind).PrepareImportAsync(stream, arquivo.FileName, month, token);
        var ticket = preview.CanConfirm ? Protector(kind).Protect(preview.ValidationId.ToString()) : null;
        return new ReportPreview(ticket, preview.For(Viewer));
    }

    [Requires(Feature.ImportsEdit)]
    [HttpPost("{kind}/confirmacao"), ProducesResponseType<ConsumptionImportResultDto>(200), ProducesResponseType<ConsumptionImportResultDto>(422)]
    public async Task<ActionResult<ConsumptionImportResultDto>> Confirm([EnumDataType(typeof(ReportKind))] ReportKind kind,
        PreviewTicket input, CancellationToken token)
    {
        if (!TryReadTicket(kind, input.Ticket, out var id)) return Problem(statusCode: 400, title: "Prévia inválida.");
        using var _ = AccessContext.Unfiltered();
        var result = (await reports.For(kind).ConfirmImportAsync(id, token)).For(Viewer);
        return result.Status == ConsumptionOperationStatus.Completed ? Ok(result) : UnprocessableEntity(result);
    }

    [Requires(Feature.ImportsEdit)]
    [HttpPost("{kind}/descarte"), ProducesResponseType(204)]
    public IActionResult Discard([EnumDataType(typeof(ReportKind))] ReportKind kind, PreviewTicket input)
    {
        if (!TryReadTicket(kind, input.Ticket, out var id)) return Problem(statusCode: 400, title: "Prévia inválida.");
        reports.For(kind).DiscardPreview(id);
        return NoContent();
    }

    [HttpPost("estoque/pdf"), Requires(Feature.ImportsEdit), Consumes("multipart/form-data"), RequestSizeLimit(RequestLimit)]
    public async Task<ActionResult<StockImportResult>> Stock(IFormFile arquivo, [FromServices] StockMirrorImport importer, CancellationToken token)
    {
        if (!SingleFile(arquivo)) return Problem(statusCode: 400, title: "Selecione um arquivo CSV ou PDF não vazio de até 10 MB.");
        await using var stream = arquivo.OpenReadStream();
        try
        {
            using var _ = AccessContext.Unfiltered();
            var outcome = await importer.ImportAsync(stream, arquivo.FileName, token);
            return new StockImportResult(Path.GetFileName(arquivo.FileName), outcome.Items, outcome.Differences.For(Viewer));
        }
        catch (InvalidDataException ex) { return Problem(statusCode: 422, title: ex.Message); }
    }

    [HttpGet("posicao"), Requires(Feature.ImportsView)]
    public async Task<PositionOverview> Position([FromServices] StockPositionService positions,
        CancellationToken token) => await positions.ReadAsync(this.Can(Feature.ImportsEdit), token);

    /// <summary>Posição mensal (R_POS_EST) em CSV. O relatório não traz a data: ela vem do formulário.</summary>
    [HttpPost("posicao"), Requires(Feature.ImportsEdit), Consumes("multipart/form-data"), RequestSizeLimit(RequestLimit)]
    public async Task<ActionResult<PositionSummary>> Position(IFormFile arquivo, [FromForm] DateOnly data, [FromServices] StockPositionService positions,
        CancellationToken token)
    {
        if (!SingleFile(arquivo) || !arquivo.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return Problem(statusCode: 400, title: "Selecione um arquivo CSV não vazio de até 10 MB.");
        if (data == default) return Problem(statusCode: 400, title: "Informe a data da posição.");
        await using var stream = arquivo.OpenReadStream();
        try { return await positions.ImportAsync(stream, arquivo.FileName, data, User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "", token); }
        catch (InvalidDataException ex) { return Problem(statusCode: 422, title: ex.Message); }
    }

    private bool SingleFile(IFormFile file) => Request.Form.Files.Count == 1 && file.Length is > 0 and <= StockMirrorImport.MaximumBytes;

    private bool TryReadTicket(ReportKind kind, string ticket, out Guid id)
    {
        id = default;
        try { return Guid.TryParse(Protector(kind).Unprotect(ticket), out id); }
        catch (CryptographicException) { return false; }
    }
}
