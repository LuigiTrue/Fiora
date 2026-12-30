using System.ComponentModel.DataAnnotations;

namespace Fiora.Models;

public sealed record InvoiceCaptureRequest([Required, StringLength(44, MinimumLength = 44)] string Chave);

/// <summary>
/// NF lida de um PDF escolhido pela pessoa. O que o PDF não traz fica nulo. <c>Tracked</c>: a nota entrou no acompanhamento.
/// </summary>
public sealed record InvoicePdf(string? Chave, string? Fornecedor, string? Cnpj, int? Numero, int? Serie, DateOnly? Emissao, decimal? ValorTotal,
    [property: Required] DateOnly[] Vencimentos, string? Informacoes, bool? Tracked);

public sealed class InvoicePdfUpload
{
    public required Microsoft.AspNetCore.Http.IFormFile Pdf { get; init; }
    /// <summary>Chave digitada, para o PDF sem texto legível.</summary>
    [StringLength(44)] public string? Chave { get; init; }
}

public sealed record CapturedInvoice(
    [property: Required] string Fornecedor,
    [property: Required] string Cnpj,
    [property: Required] int Numero,
    [property: Required] int Serie,
    [property: Required] DateOnly Emissao,
    [property: Required] decimal ValorTotal,
    [property: Required] string Situacao,
    [property: Required] bool Irregular,
    [property: Required] bool OriginalFiscalVerificado,
    [property: Required] byte[] Pdf,
    [property: Required] byte[] Xml, bool? Tracked = null);
