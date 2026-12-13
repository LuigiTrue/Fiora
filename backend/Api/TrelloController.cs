using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

[ApiController, Authorize(Roles = AuthRoles.Admin), Route("api/trello")]
[Produces("application/json")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(429), ProducesResponseType<ProblemDetails>(502)]
[ProducesResponseType<ProblemDetails>(503), ProducesResponseType<ProblemDetails>(504)]
public sealed class TrelloController(ITrelloService service) : ControllerBase
{
    [HttpGet("status"), ProducesResponseType<TrelloStatus>(200)]
    public Task<ActionResult<TrelloStatus>> Status() => Read(() => Task.FromResult(service.Status()));

    [HttpGet("conexao"), ProducesResponseType<TrelloConnection>(200)]
    public Task<ActionResult<TrelloConnection>> Test(CancellationToken token) => Read(() => service.TestAsync(token));

    [HttpGet("conta"), ProducesResponseType<TrelloMember>(200)]
    public Task<ActionResult<TrelloMember>> Account(CancellationToken token) => Read(() => service.AccountAsync(token));

    [HttpGet("quadros"), ProducesResponseType<TrelloBoard[]>(200)]
    public Task<ActionResult<TrelloBoard[]>> Boards(CancellationToken token) => Read(() => service.BoardsAsync(token));

    [HttpGet("quadro"), ProducesResponseType<TrelloStructure>(200)]
    public Task<ActionResult<TrelloStructure>> Board(CancellationToken token) => Read(() => service.BoardAsync(token));

    [HttpGet("cartoes"), ProducesResponseType<TrelloPage<TrelloCard>>(200)]
    public Task<ActionResult<TrelloPage<TrelloCard>>> Cards([FromQuery] string? before, CancellationToken token) =>
        Read(() => service.CardsAsync(before, token));

    [HttpGet("cartoes/{cardId}/comentarios"), ProducesResponseType<TrelloPage<TrelloComment>>(200)]
    public Task<ActionResult<TrelloPage<TrelloComment>>> Comments(string cardId, [FromQuery] string? before, CancellationToken token) =>
        Read(() => service.CommentsAsync(cardId, before, token));

    private async Task<ActionResult<T>> Read<T>(Func<Task<T>> operation)
    {
        if (!Request.IsHttps) return Problem(statusCode: 400, title: "Abra o Fiora por HTTPS para consultar o Trello.");
        try { return Ok(await operation()); }
        catch (TrelloException ex)
        {
            if (ex.RetryAfter is { } delay) Response.Headers.RetryAfter = delay.ToString();
            return Problem(statusCode: ex.Status, title: ex.Message);
        }
    }
}
