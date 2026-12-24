using Fiora.Services.Tracking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

[ApiController, Requires(Feature.InvoicesEdit), Route("api/notas-fiscais/captura")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InvoiceCaptureController(IPortalDanfeService portal, TrackingBridge tracking) : ControllerBase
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
}
