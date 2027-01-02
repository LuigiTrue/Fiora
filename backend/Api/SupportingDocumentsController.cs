using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Interfaces;
using Fiora.Services.Purchasing;

namespace Fiora.Api;

public sealed class SupportingUpload
{
    public required IFormFile Pdf { get; init; }
    public required string Metadata { get; init; }
}

public sealed record QuotationAnalysisInput(string? Cnpj, string? Supplier, string? Quotation);
public sealed record EntryAnalysisInput(string? Number, string? Cnpj);
public sealed record InvoiceEntryKey([Required, StringLength(44, MinimumLength = 44)] string Key);
public sealed record PageSelection(int[] Pages);
public sealed record SupportingSend(string Kind, string Key, string Title, bool? Sandbox, Responsible Signer, SupportingBox Box);
public sealed record SupportingKey([Required] string Kind, [Required] string Key);
public sealed record SupportingLookup([Required] string Kind, [Required] string Key, bool Sandbox);

/// <summary>
/// Cotação e comprovante de entrada da NF: leitura do PDF para sugerir página e local da assinatura,
/// separação das páginas do fornecedor e envio ao Autentique com um só signatário, o responsável pelo recebimento.
/// </summary>
[ApiController, Requires(Feature.InvoicesEdit), Route("api/documentos-apoio")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class SupportingDocumentsController(SupportingPdf reader, IAutentiqueService autentique, InvoiceEntryService entries) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string Owner => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new SigningException(403, "Sessão inválida.");

    private async Task<(byte[] Pdf, T Input)> Read<T>(SupportingUpload upload, CancellationToken token)
    {
        if (upload.Pdf.Length is < 1 or > SupportingPdf.MaxBytes || Request.Form.Files.Count != 1 || upload.Metadata.Length > 8192)
            throw new SupportingPdfException(400, "Envie um PDF de até 20 MiB.");
        var input = JsonSerializer.Deserialize<T>(upload.Metadata, Json) ?? throw new SupportingPdfException(400, "Confira os dados enviados.");
        await using var data = new MemoryStream();
        await upload.Pdf.CopyToAsync(data, token);
        return (data.ToArray(), input);
    }

    [HttpPost("cotacao/analise"), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<QuotationAnalysis>(200)]
    public Task<IActionResult> Quotation([FromForm] SupportingUpload upload, CancellationToken token) => Handle(async () =>
    {
        var (pdf, input) = await Read<QuotationAnalysisInput>(upload, token);
        return Ok(reader.AnalyzeQuotation(pdf, input.Cnpj, input.Supplier?.Trim() is { Length: <= 255 } s ? s : null, input.Quotation));
    });

    [HttpPost("entrada/analise"), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<EntryAnalysis>(200)]
    public Task<IActionResult> Entry([FromForm] SupportingUpload upload, CancellationToken token) => Handle(async () =>
    {
        var (pdf, input) = await Read<EntryAnalysisInput>(upload, token);
        return Ok(reader.AnalyzeEntry(pdf, input.Number, input.Cnpj));
    });

    /// <summary>
    /// Grava a entrada da NF no Soul MV: código, usuário e as SCs, ou "entrada sem solicitação de compras". 400 sem uma das duas
    /// respostas. Salvar de novo substitui a entrada da mesma chave.
    /// </summary>
    [HttpPost("entrada"), ProducesResponseType<InvoiceEntryView>(200)]
    public Task<IActionResult> SaveEntry(InvoiceEntryInput input, CancellationToken token) => Handle(async () => Ok(await entries.SaveAsync(input, token)));

    /// <summary>Entrada já gravada da NF; 204 quando não há.</summary>
    [HttpPost("entrada/consulta"), ProducesResponseType<InvoiceEntryView>(200), ProducesResponseType(204)]
    public Task<IActionResult> FindEntry(InvoiceEntryKey input, CancellationToken token) => Handle(async () =>
        await entries.FindAsync(input.Key, token) is { } entry ? Ok(entry) : NoContent());

    /// <summary>Devolve um PDF só com as páginas escolhidas (a página do fornecedor da NF).</summary>
    [HttpPost("paginas"), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<FileContentResult>(200)]
    public Task<IActionResult> Pages([FromForm] SupportingUpload upload, CancellationToken token) => Handle(async () =>
    {
        var (pdf, input) = await Read<PageSelection>(upload, token);
        return File(reader.Extract(pdf, input.Pages ?? []), "application/pdf");
    });

    [ProducesResponseType<ProblemDetails>(422)]
    [HttpPost("envios"), Consumes("multipart/form-data"), RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<SigningReceipt>(200), ProducesResponseType<SigningReceipt>(202)]
    public Task<IActionResult> Send([FromForm] SupportingUpload upload, CancellationToken token) => Handle(async () =>
    {
        RequireHttps();
        var (pdf, input) = await Read<SupportingSend>(upload, token);
        if (input.Box == null) throw new SupportingPdfException(400, "Informe o local da assinatura.");
        var region = SupportingPdf.Region(pdf, input.Box);
        var receipt = await autentique.SendSupportingAsync(Owner,
            new SupportingSigningRequest(input.Kind, input.Key, input.Title?.Trim() ?? "", input.Sandbox, input.Signer), pdf, region, token);
        return Result(receipt);
    }, signing: true);

    [HttpPost("registro"), ProducesResponseType<SigningReceipt>(200), ProducesResponseType(204)]
    public Task<IActionResult> Registered(SupportingKey input) => Handle(() =>
    {
        RequireHttps();
        return Task.FromResult<IActionResult>(autentique.RegisteredSupporting(Owner, input.Kind, input.Key) is { } receipt
            ? Ok(receipt) : NoContent());
    }, signing: true);

    [HttpPost("conferir"), ProducesResponseType<SigningReceipt>(200), ProducesResponseType<SigningReceipt>(202)]
    [ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> Check(SupportingLookup input, CancellationToken token) => Handle(async () =>
    {
        RequireHttps();
        return Result(await autentique.CheckSupportingAsync(Owner, input.Kind,
            new SigningLookup { Key = input.Key, Sandbox = input.Sandbox }, token));
    }, signing: true);

    [HttpPost("versao"), ProducesResponseType<FileContentResult>(200), ProducesResponseType(204)]
    public Task<IActionResult> Latest(SupportingKey input, CancellationToken token) => Handle(async () =>
    {
        RequireHttps();
        var pdf = await autentique.LatestSupportingAsync(Owner, input.Kind, input.Key, token);
        return pdf == null ? NoContent() : File(pdf, "application/pdf");
    }, signing: true);

    private void RequireHttps()
    {
        if (!Request.IsHttps) throw new SigningException(400, "O Autentique exige HTTPS.");
    }

    private IActionResult Result(SigningReceipt receipt) => receipt.Status == "sent" ? Ok(receipt) : Accepted(receipt);

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> action, bool signing = false)
    {
        try { return await action(); }
        catch (SupportingPdfException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (SigningException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (CaptureException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (JsonException) { return Problem(statusCode: 400, title: "Não foi possível ler os dados enviados."); }
        catch (Exception ex) when (signing && ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException
            or HttpRequestException or OperationCanceledException)
        { return Problem(statusCode: 503, title: "Não foi possível confirmar o registro. Confira o envio antes de tentar novamente."); }
    }
}
