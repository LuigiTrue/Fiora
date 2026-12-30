using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Interfaces;
using Fiora.Services.Tracking;

namespace Fiora.Api;

public sealed record ManualInvoice(string Number, string Series, string Supplier, string Cnpj, DateOnly Issued, decimal Total);
public sealed record InvoiceReference(string Key, string Pdf);
public sealed record FolderQuery(string? CardId, int? Id);
public sealed class CardFile
{
    public required string CardId { get; init; }
    public required string Key { get; init; }
    public required IFormFile File { get; init; }
}
public sealed record SyncTarget(int? Id);
public sealed class InvoiceFile { public required IFormFile Xml { get; init; } public string? CardId { get; init; } }

[ApiController, Requires(Feature.InvoicesView), Route("api/acompanhamento")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class InvoiceTrackingController(InvoiceRegister register, TrackingDashboard dashboard, InvoiceSync sync,
    TrackingCache cache, InvoiceDocuments documents, InvoiceProducts products, CardTracking cards, CardBoard board) : ControllerBase
{
    private string Actor => User.Identity!.Name!;

    private string Owner => User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;

    [HttpPost("pastas"), Requires(Feature.InvoicesEdit), ProducesResponseType<CardFolder[]>(200)]
    public Task<IActionResult> Folders(FolderQuery input, CancellationToken ct) =>
        Handle(async () => Ok(await documents.Folders(Owner,input.CardId,input.Id,ct)));

    [HttpPost("anexo"), Requires(Feature.InvoicesEdit), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024), ProducesResponseType<bool>(200)]
    public Task<IActionResult> Upload([FromForm] CardFile input, CancellationToken ct) => Handle(async () =>
    {
        if (input.File.Length is < 1 or > 20971520 || Request.Form.Files.Count != 1)
            throw new TrackingException("Envie um documento de até 20 MiB.");
        using var data = new MemoryStream();
        await input.File.CopyToAsync(data,ct);
        return Ok(await documents.Upload(Owner,input.CardId,input.Key,input.File.FileName,data.ToArray(),ct));
    });

    public sealed record ReplaceInput(string CardId, string Key, string Name);
    public sealed record PaymentText(string? Text);
    public sealed record PaymentBlock(string? Block);

    /// <summary>Remove do cartão o original sem assinatura e versões assinadas anteriores do documento informado.</summary>
    [HttpPost("anexos/substituir"), Requires(Feature.InvoicesEdit), ProducesResponseType<ReplaceResult>(200)]
    public Task<IActionResult> Replace(ReplaceInput input, CancellationToken ct) =>
        Handle(async () => Ok(await documents.Replace(Owner,input.CardId,input.Key,input.Name,ct)));

    /// <summary>Sugere os dados bancários a partir das informações complementares da NF.</summary>
    [HttpPost("pagamento/dados"), Requires(Feature.InvoicesEdit), ProducesResponseType<PaymentDetailsView>(200)]
    public IActionResult PaymentSuggestion(PaymentText input) =>
        input.Text is { Length: > 20000 } ? Problem(statusCode: 400, title: "Texto longo demais.") : Ok(PaymentDetails.Parse(input.Text));

    [HttpGet("{id:int}/pagamento"), ProducesResponseType<CardPayment>(200)]
    public Task<IActionResult> Payment(int id, CancellationToken ct) => Handle(async () => Ok(await documents.Payment(id,ct)));

    [HttpPost("{id:int}/pagamento"), Requires(Feature.InvoicesEdit), ProducesResponseType<CardPayment>(200)]
    public Task<IActionResult> SavePayment(int id, PaymentBlock input, CancellationToken ct) =>
        Handle(async () => Ok(await documents.SavePayment(id,input.Block,ct)));

    /// <summary>Cartões de nota fiscal da lista acompanhada, com o andamento das assinaturas guardado na última verificação.</summary>
    [HttpGet("cartoes"), ProducesResponseType<CardPanel>(200)]
    public Task<IActionResult> Cards(CancellationToken ct) => Handle(async () => Ok(await cards.PanelAsync(ct)));

    [HttpGet("cartoes/{cardId}"), ProducesResponseType<InvoiceCardPage>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> Card(string cardId, CancellationToken ct) => Handle(async () => Ok(await cards.CardAsync(cardId,ct)));

    /// <summary>Marca ou desmarca um item do checklist do cartão no Trello.</summary>
    [HttpPost("cartoes/{cardId}/checklist"), Requires(Feature.InvoicesEdit), ProducesResponseType<InvoiceCardPage>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> CheckTask(string cardId, CardTaskInput input, CancellationToken ct) =>
        Handle(async () => Ok(await cards.CheckTaskAsync(cardId,input.ItemId,input.Complete,ct)));

    /// <summary>Identifica a NF de cada cartão pelo XML ou PDF anexado e atualiza quem já assinou. Roda só quando pedida, em lotes.</summary>
    [HttpPost("cartoes/verificar"), Requires(Feature.InvoicesEdit), ProducesResponseType<CardCheck>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> Verify(CardCheckInput input, CancellationToken ct) => Handle(async () => Ok(await cards.VerifyAsync(input,Actor,ct)), true);

    /// <summary>Links de assinatura pendentes dos cartões informados. Só para quem altera notas: o link permite abrir o documento.</summary>
    [HttpPost("cartoes/links"), Requires(Feature.InvoicesEdit), ProducesResponseType<PendingLinks>(200)]
    public Task<IActionResult> SignatureLinks(CardLinksInput input, CancellationToken ct) => Handle(async () => Ok(await cards.LinksAsync(input,ct)));

    [HttpPost("painel"), ProducesResponseType<TrackingResult>(200)]
    public Task<IActionResult> Panel(TrackingFilter filter, CancellationToken ct) => Handle(async () => Ok(await dashboard.Query(filter,ct)));

    [HttpGet("{id:int}"), ProducesResponseType<InvoiceDetail>(200)]
    public Task<IActionResult> Detail(int id, CancellationToken ct) => Handle(async () => Ok(await register.Detail(id,ct,Owner,includeHistory:false)));

    [HttpPost("xml"), Requires(Feature.InvoicesEdit), Consumes("multipart/form-data"), RequestSizeLimit(9 * 1024 * 1024), ProducesResponseType<Registration>(200)]
    public Task<IActionResult> Xml([FromForm] InvoiceFile file, CancellationToken ct) => Handle(async () =>
    {
        if (file.Xml.Length is < 1 or > 8388608 || Request.Form.Files.Count != 1) throw new TrackingException("Envie um XML de até 8 MiB.");
        using var data = new MemoryStream();
        await file.Xml.CopyToAsync(data,ct);
        if (file.CardId != null && !System.Text.RegularExpressions.Regex.IsMatch(file.CardId,"^[a-f0-9]{24}$"))
            throw new TrackingException("Cartão inválido.");
        return Ok(await register.Import(InvoiceXml.Read(data.ToArray()),Actor,file.CardId == null ? "XML local" : "Pasta da nota",ct,file.CardId));
    }, true);

    [HttpPost("manual"), Requires(Feature.InvoicesEdit), ProducesResponseType<Registration>(200)]
    public Task<IActionResult> Create(ManualInvoice x, CancellationToken ct) => Handle(async () =>
    {
        if (!Regex.IsMatch(x.Number,@"^[0-9]{1,9}$") || int.Parse(x.Number) == 0 || !Regex.IsMatch(x.Series,@"^[0-9]{1,3}$") ||
            !Regex.IsMatch(x.Cnpj,@"^[0-9]{14}$") || string.IsNullOrWhiteSpace(x.Supplier) || x.Supplier.Length > 255 ||
            x.Issued == default || x.Total is < 0 or >= 10000000000000000m)
            throw new TrackingException("Confira número, série, fornecedor, CNPJ, emissão e valor.");
        return Ok(await register.Import(new(null,int.Parse(x.Number).ToString(),int.Parse(x.Series).ToString(),
            x.Supplier.Trim(),x.Cnpj,x.Issued,x.Total,null,null,[]),Actor,"Manual",ct));
    }, true);

    [HttpPost("referencia"), Requires(Feature.InvoicesEdit), ProducesResponseType(204)]
    public Task<IActionResult> Reference(InvoiceReference input, CancellationToken ct) => Handle(async () =>
    {
        if (!Regex.IsMatch(input.Key,"^[0-9]{44}$")) throw new TrackingException("Chave inválida.");
        await register.Refresh(input.Key,input.Pdf,ct);
        return NoContent();
    }, true);

    /// <summary>Registro de Produtos: o que chegou nesta NF. Alimenta o acompanhamento de chegadas do pedido de compras.</summary>
    [HttpGet("{id:int}/produtos"), ProducesResponseType<InvoiceProductList>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> Products(int id, CancellationToken ct) => Handle(async () => Ok(await products.ReadAsync(id, ct)));

    [HttpPost("{id:int}/produtos"), Requires(Feature.InvoicesEdit), ProducesResponseType<InvoiceProductList>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> AddProduct(int id, InvoiceProductInput input, CancellationToken ct) =>
        Handle(async () => Ok(await products.AddAsync(id, input, Actor, ct)));

    [HttpPost("{id:int}/produtos/{productId:int}/exclusao"), Requires(Feature.InvoicesEdit), ProducesResponseType<InvoiceProductList>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> RemoveProduct(int id, int productId, CancellationToken ct) =>
        Handle(async () => Ok(await products.RemoveAsync(id, productId, ct)));

    /// <summary>SCs com o produto, para escolher a da entrega no Registro de Produtos.</summary>
    [HttpGet("solicitacoes/{itemId:int}"), Requires(Feature.InvoicesEdit), ProducesResponseType<SolicitationOption[]>(200)]
    public Task<IActionResult> ProductSolicitations(int itemId, CancellationToken ct) => Handle(async () => Ok(await products.SolicitationsAsync(itemId, ct)));

    [HttpPost("{id:int}/revisar"), Requires(Feature.InvoicesEdit), ProducesResponseType(204)]
    public Task<IActionResult> Review(int id, ReviewInvoice input, CancellationToken ct) => Handle(async () =>
    {
        await register.Review(id,input,Actor,ct);
        return NoContent();
    }, true);

    [HttpPost("sincronizar"), Requires(Feature.InvoicesEdit), ProducesResponseType<SyncResult>(200)]
    public Task<IActionResult> Sync(SyncTarget input, CancellationToken ct) =>
        Handle(async () => Ok(await sync.Run(input.Id,ct)), true);

    [AdminOnly, HttpGet("listas"), ProducesResponseType<TrelloList[]>(200)]
    public Task<IActionResult> Lists(CancellationToken ct) => Handle(async () => Ok(await sync.Lists(ct)));

    [AdminOnly, HttpGet("opcoes"), ProducesResponseType<TrackingOptions>(200)]
    public Task<IActionResult> Options(CancellationToken ct) => Handle(async () => Ok(await sync.Options(ct)));

    [AdminOnly, HttpPost("opcoes"), ProducesResponseType(204)]
    public Task<IActionResult> Configure(TrackingOptions input, CancellationToken ct) => Handle(async () =>
    {
        await sync.Configure(input,ct);
        board.Invalidate();
        return NoContent();
    }, true);

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> work, bool write = false)
    {
        if (!Request.IsHttps) return Problem(statusCode:400,title:"Use HTTPS para acessar notas fiscais.");
        try
        {
            var result = await work();
            if (write) cache.Invalidate();
            return result;
        }
        catch (SigningException e) { return Problem(statusCode:e.Status,title:e.Message); }
        catch (TrackingException e) { return Problem(statusCode:e.Status,title:e.Message); }
        catch (TrelloException e) { return Problem(statusCode:e.Status,title:e.Message); }
        catch (DbUpdateConcurrencyException) { return Problem(statusCode:409,title:"Dados atualizados em outra sessão. Reabra a ficha."); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Problem(statusCode:409,title:"Registro ou vínculo duplicado. Confira a nota existente."); }
        catch (Exception e) when (e is XmlException or RegexMatchTimeoutException or FormatException)
        { return Problem(statusCode:400,title:"Não foi possível interpretar os dados da nota."); }
        catch (Exception e) when (e is Npgsql.NpgsqlException or DbUpdateException or CryptographicException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { return Problem(statusCode:503,title:"Registro de notas indisponível. Confira a migração e as chaves de proteção."); }
    }
}
