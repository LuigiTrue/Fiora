using System.ComponentModel.DataAnnotations;

namespace Fiora.Models;

public sealed record InvoiceCaptureRequest([Required, StringLength(44, MinimumLength = 44)] string Chave);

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
