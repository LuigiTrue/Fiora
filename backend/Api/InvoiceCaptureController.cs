using Fiora.Services.Tracking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Implementatios;
using Fiora.Services.Opme;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

[ApiController, Requires(Feature.InvoicesEdit), Route("api/notas-fiscais/captura")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InvoiceCaptureController(IPortalDanfeService portal, TrackingBridge tracking, OpmePdf reader) : ControllerBase
{
    [HttpPost, RequestSizeLimit(1024)]
    [ProducesResponseType<CapturedInvoice>(200), ProducesResponseType<ProblemDetails>(400)]
    [ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(429)]
    [ProducesResponseType<ProblemDetails>(502), ProducesResponseType<ProblemDetails>(503), ProducesResponseType<ProblemDetails>(504)]
    public async Task<ActionResult<CapturedInvoice>> Capture(InvoiceCaptureRequest input, CancellationToken token)
    {
        if (!Request.IsHttps) return Problem(statusCode: 400, title: "A captura de notas exige HTTPS.");
        try
        {
            var invoice = await portal.CaptureAsync(input.Chave, token);
            return invoice with { Tracked = await tracking.Capture(invoice,User.Identity!.Name!,token) };
        }
        catch (CaptureException error)
        {
            if (error.RetryAfter is int seconds) Response.Headers.RetryAfter = seconds.ToString();
            return Problem(statusCode: error.Status, title: error.Message);
        }
    }

    /// <summary>Lê a NF de um PDF escolhido pela pessoa, sem consultar o Portal Danfe. O arquivo passa só pela memória.</summary>
    [HttpPost("~/api/notas-fiscais/arquivo"), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<InvoicePdf>(200), ProducesResponseType<ProblemDetails>(400)]
    public async Task<ActionResult<InvoicePdf>> Read([FromForm] InvoicePdfUpload input, CancellationToken token)
    {
        if (input.Pdf.Length is < 1 or > SupportingPdf.MaxBytes) return Problem(statusCode: 400, title: "Envie um PDF de até 20 MiB.");
        await using var data = new MemoryStream((int)input.Pdf.Length);
        await input.Pdf.CopyToAsync(data, token);
        var pdf = data.ToArray();
        try
        {
            var read = reader.ReadInvoice("nota.pdf", pdf);
            var typed = string.IsNullOrWhiteSpace(input.Chave) ? null : input.Chave.Trim();
            if (typed != null) PortalDanfeService.ValidateKey(typed);
            if (typed != null && read.Key != null && typed != read.Key)
                return Problem(statusCode: 400, title: $"Este PDF é da NF {read.Number}. Confira a chave digitada ou escolha outro arquivo.");
            var key = read.Key ?? typed;
            var due = read.Parts.Where(p => p.Due != null).Select(p => p.Due!.Value).Distinct().Order().ToArray();
            if (key == null) return new InvoicePdf(null, read.Supplier, null, null, null, read.Issued, read.Total, due, null, null);
            var (number, series, cnpj) = (int.Parse(key[25..34]), int.Parse(key[22..25]), key[6..20]);
            // Sem fornecedor, emissão e valor, a ficha nasceria com dado inventado. O XML completa o registro depois.
            var tracked = read is { Supplier: not null, Issued: not null, Total: not null } && await tracking.Register(new(key, number.ToString(), series.ToString(),
                read.Supplier, cnpj, read.Issued.Value, read.Total.Value, null, null, []), User.Identity!.Name!, token);
            return new InvoicePdf(key, read.Supplier, cnpj, number, series, read.Issued, read.Total, due,
                reader.ReadInformation(pdf) is { Length: > 0 } text ? text : null, tracked);
        }
        catch (SupportingPdfException error) { return Problem(statusCode: error.Status, title: error.Message); }
        catch (CaptureException error) { return Problem(statusCode: error.Status, title: error.Message); }
    }
}
