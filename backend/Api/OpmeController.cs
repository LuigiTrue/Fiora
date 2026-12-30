using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Interfaces;
using Fiora.Services.Opme;
using Fiora.Services.Tracking;

namespace Fiora.Api;

public sealed class OpmeUpload
{
    public required List<IFormFile> Pdfs { get; init; }
}

public sealed class OpmeReportUpload
{
    public required List<IFormFile> Pdfs { get; init; }
    public required string Metadata { get; init; }
}

public sealed class OpmeAttachUpload
{
    public required IFormFile Pdf { get; init; }
    [StringLength(44)] public required string Key { get; init; }
    [StringLength(20)] public required string Kind { get; init; }
    [StringLength(240)] public required string Name { get; init; }
}

/// <summary>
/// Notas fiscais de OPME: leitura das notas, boletos e relatórios, andamento por paciente, cartão no Trello e sincronização
/// das versões assinadas. Os PDFs passam só pela memória; quem guarda os arquivos é a pasta do usuário.
/// </summary>
[ApiController, Requires(Feature.InvoicesEdit), Route("api/opme")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class OpmeController(OpmePdf reader, OpmeService service, TrackingBridge tracking) : ControllerBase
{
    private const int Batch = 21 * 1024 * 1024, MaxFiles = 30;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string Owner => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new SigningException(403, "Sessão inválida.");

    private static async Task<byte[]> Bytes(IFormFile file, CancellationToken token)
    {
        if (file.Length is < 1 or > SupportingPdf.MaxBytes) throw new SupportingPdfException(400, "Envie um PDF de até 20 MiB.");
        await using var data = new MemoryStream((int)file.Length);
        await file.CopyToAsync(data, token);
        return data.ToArray();
    }

    // Um arquivo ilegível não derruba o lote: volta com o aviso no lugar dos dados.
    private static async Task<T[]> Each<T>(List<IFormFile> files, Func<string, byte[], T> read, Func<string, string, T> failed, CancellationToken token)
    {
        if (files is not { Count: > 0 and <= MaxFiles }) throw new SupportingPdfException(400, $"Envie até {MaxFiles} PDFs por vez.");
        var result = new List<T>();
        foreach (var file in files)
        {
            var name = Path.GetFileName(file.FileName) is { Length: > 0 and <= 240 } n ? n : "documento.pdf";
            try { result.Add(read(name, await Bytes(file, token))); }
            catch (SupportingPdfException e) { result.Add(failed(name, e.Message)); }
        }
        return result.ToArray();
    }

    /// <summary>Lê os DANFEs do fornecedor: chave, valores, vencimento, paciente e data da cirurgia.</summary>
    [HttpPost("notas"), Consumes("multipart/form-data"), RequestSizeLimit(Batch), ProducesResponseType<OpmeInvoice[]>(200)]
    public Task<IActionResult> Invoices([FromForm] OpmeUpload upload, CancellationToken token) => Handle(async () =>
        Ok(await Each(upload.Pdfs, reader.ReadInvoice, (name, warning) =>
            new OpmeInvoice(name, null, null, null, null, null, null, null, [], null, null, null, null, [], null, 0, warning), token)));

    /// <summary>Lê os boletos pela linha digitável e pelo nº do documento.</summary>
    [HttpPost("boletos"), Consumes("multipart/form-data"), RequestSizeLimit(Batch), ProducesResponseType<OpmeSlip[]>(200)]
    public Task<IActionResult> Slips([FromForm] OpmeUpload upload, CancellationToken token) => Handle(async () =>
        Ok(await Each(upload.Pdfs, reader.ReadSlip, (name, warning) =>
            new OpmeSlip(name, null, null, null, null, null, null, [], null, 0, warning), token)));

    /// <summary>Vincula boletos às notas e diz com que certeza cada vínculo foi feito.</summary>
    [HttpPost("vinculos"), RequestSizeLimit(1024 * 1024), ProducesResponseType<OpmeSlipLink[]>(200)]
    public Task<IActionResult> Links(OpmeLinkInput input) => Handle(() =>
    {
        if (input.Invoices is not { Length: <= 500 } invoices || input.Slips is not { Length: <= 500 } slips ||
            invoices.Any(n => n?.Parts is not { Length: <= 24 }) || slips.Any(s => s?.Cnpjs == null))
            throw new SupportingPdfException(400, "Envie até 500 notas e 500 boletos por vez.");
        return Task.FromResult<IActionResult>(Ok(OpmeSlips.Match(invoices, slips)));
    });

    /// <summary>Compara relatórios do Soul MV com o processo, para achar a entrada e a saída da nota.</summary>
    [HttpPost("relatorios"), Consumes("multipart/form-data"), RequestSizeLimit(Batch), ProducesResponseType<OpmeReport[]>(200)]
    public Task<IActionResult> Reports([FromForm] OpmeReportUpload upload, CancellationToken token) => Handle(async () =>
    {
        var query = upload.Metadata.Length <= 8192 ? JsonSerializer.Deserialize<OpmeReportQuery>(upload.Metadata, Json) : null;
        if (query is not { Kind: OpmePdf.Entry or OpmePdf.Exit }) throw new SupportingPdfException(400, "Confira os dados enviados.");
        return Ok(await Each(upload.Pdfs, (name, pdf) => reader.ReadReport(name, pdf, query),
            (name, warning) => new OpmeReport(name, "outro", 0, false, [], null, null, null, null, warning), token));
    });

    [HttpGet("processos"), ProducesResponseType<OpmeProcess[]>(200)]
    public Task<IActionResult> List([Range(2000, 2100)] int? ano) => Handle(() => Task.FromResult<IActionResult>(Ok(service.List(ano))));

    [HttpPost("processos"), RequestSizeLimit(16 * 1024), ProducesResponseType<OpmeProcess>(200)]
    public Task<IActionResult> Save(OpmeSave input, CancellationToken token) => Handle(async () => Ok(await service.SaveAsync(Owner, input, token)));

    /// <summary>O que já existe desta NF: processo, envio para assinatura ou cartão da Captura.</summary>
    [HttpPost("registro"), ProducesResponseType<OpmeTrace>(200)]
    public Task<IActionResult> Trace(OpmeKeyInput input) => Handle(() => Task.FromResult<IActionResult>(Ok(service.Trace(input.Key))));

    /// <summary>Desconsidera o envio da nota para assinatura e libera outro. O documento anterior continua no Autentique.</summary>
    [HttpPost("reenvio"), ProducesResponseType<OpmeResend>(200)]
    public Task<IActionResult> Resend(OpmeResendInput input, CancellationToken token) => Handle(async () =>
    {
        RequireHttps();
        return Ok(await service.ResendAsync(Owner, input, token));
    });

    [HttpPost("cartao/preparar"), ProducesResponseType<OpmeCardPlan>(200)]
    public Task<IActionResult> Prepare(OpmeKeyInput input, CancellationToken token) => Card(input.Key, () => service.PrepareAsync(input.Key, token));

    /// <summary>
    /// Cria o cartão ou usa o existente. Com registro anterior e sem <c>confirmed</c>, nada é criado: volta o aviso com 202.
    /// </summary>
    [HttpPost("cartao"), RequestSizeLimit(32 * 1024), ProducesResponseType<OpmeCardPlan>(200), ProducesResponseType<OpmeCardPlan>(202)]
    public Task<IActionResult> Create(OpmeCardInput input, CancellationToken token) => Card(input.Key, () => service.CreateAsync(input, token), input.Due);

    [HttpPost("anexos"), Consumes("multipart/form-data"), RequestSizeLimit(Batch), ProducesResponseType<OpmeProcess>(200)]
    public Task<IActionResult> Attach([FromForm] OpmeAttachUpload upload, CancellationToken token) => Handle(async () =>
    {
        RequireHttps();
        return Ok(await service.AttachAsync(upload.Key, upload.Kind, upload.Name, await Bytes(upload.Pdf, token), token));
    });

    /// <summary>Troca os anexos do cartão pelas versões assinadas de um processo. A tela chama uma vez por pasta do mês.</summary>
    [HttpPost("sincronizar"), ProducesResponseType<OpmeSync>(200)]
    public Task<IActionResult> Sync(OpmeKeyInput input, CancellationToken token) => Handle(async () =>
    {
        RequireHttps();
        return Ok(await service.SyncAsync(Owner, input.Key, token));
    });

    /// <summary>Nome curto e dados para pagamento por fornecedor, usados quando não há boleto.</summary>
    [HttpGet("fornecedores"), ProducesResponseType<OpmeSupplier[]>(200)]
    public Task<IActionResult> Suppliers() => Handle(() => Task.FromResult<IActionResult>(Ok(service.Suppliers())));

    [HttpPost("fornecedores"), RequestSizeLimit(8 * 1024), ProducesResponseType<OpmeSupplier>(200)]
    public Task<IActionResult> SaveSupplier(OpmeSupplierInput input) => Handle(() => Task.FromResult<IActionResult>(Ok(service.SaveSupplier(input))));

    private void RequireHttps()
    {
        if (!Request.IsHttps) throw new TrelloException(400, "Abra o Fiora por HTTPS para usar o Trello e o Autentique.");
    }

    private Task<IActionResult> Card(string key, Func<Task<OpmeCardPlan>> work, DateOnly? due = null) => Handle(async () =>
    {
        RequireHttps();
        var plan = await work();
        if (plan is { Status: "criado", Card: not null }) await tracking.Refresh(key, due);
        return due != null && plan.Status != "criado" ? Accepted(plan) : Ok(plan);
    });

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (SupportingPdfException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (SigningException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (TrackingException e) { return Problem(statusCode: e.Status, title: e.Message); }
        catch (TrelloException e)
        {
            if (e.RetryAfter is { } delay) Response.Headers.RetryAfter = delay.ToString();
            return Problem(statusCode: e.Status, title: e.Message);
        }
        catch (JsonException) { return Problem(statusCode: 400, title: "Não foi possível ler os dados enviados."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        { return Problem(statusCode: 503, title: "Não foi possível abrir o registro do processo. Tente de novo em alguns minutos."); }
    }
}
