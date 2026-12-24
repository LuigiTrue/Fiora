using Fiora.Services.Tracking;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

[ApiController, Requires(Feature.InvoicesEdit), Route("api/trello/notas")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
[ProducesResponseType<InvoiceCardPlan>(200), ProducesResponseType<InvoiceCardPlan>(202)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409)]
[ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(429)]
[ProducesResponseType<ProblemDetails>(502), ProducesResponseType<ProblemDetails>(503), ProducesResponseType<ProblemDetails>(504)]
public sealed class InvoiceCardController(IInvoiceCardService service, TrackingBridge tracking) : ControllerBase
{
    [HttpPost("preparar")]
    public Task<IActionResult> Prepare(SigningLookup lookup, CancellationToken token) =>
        Handle(lookup.Key, owner => service.PrepareAsync(owner, lookup, token));

    [HttpPost("checklist")]
    public Task<IActionResult> Complete(SigningLookup lookup, CancellationToken token) =>
        Handle(lookup.Key, owner => service.CompleteAsync(owner, lookup, token));

    [HttpPost("cartao")]
    public Task<IActionResult> Create(InvoiceCardRequest input, CancellationToken token) =>
        Handle(input.Key, owner => service.CreateAsync(owner, input, token), input);

    private async Task<IActionResult> Handle(string key, Func<string, Task<InvoiceCardPlan>> work, InvoiceCardRequest? input = null)
    {
        if (!Request.IsHttps) return Problem(statusCode: 400, title: "Abra o Fiora por HTTPS para consultar o Trello.");
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } owner) return Forbid();
        try
        {
            var plan = await work(owner);
            if (plan.Card != null) await tracking.Refresh(key,input?.Due,input?.Quotation);
            return plan.Status is "unknown" or "partial" ? Accepted(plan) : Ok(plan);
        }
        catch (TrelloException ex)
        {
            if (ex.RetryAfter is { } delay) Response.Headers.RetryAfter = delay.ToString();
            return Problem(statusCode: ex.Status, title: ex.Message);
        }
        catch (SigningException ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        { return Problem(statusCode: 503, title: "Não foi possível conferir o registro do cartão. Tente consultar novamente."); }
    }
}
