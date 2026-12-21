namespace Fiora.Domain.Entities;

/// <summary>
/// Solicitação de compra do Soul MV (R_SOL_COM), lida do PDF guardado na pasta da cotação no Google Drive
/// ou enviado à mão. Guarda o que foi pedido, por produto, para conferir as NFs que chegam pela mesma cotação.
/// O número é o da solicitação no Soul MV, com os zeros iniciais como vieram no arquivo.
/// </summary>
public sealed class PurchaseSolicitation
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    /// <summary>
    /// Primeira cotação em que a solicitação foi encontrada. A mesma solicitação pode ser reaproveitada em outras
    /// cotações: todas ficam em <see cref="SolicitationQuotation"/>.
    /// </summary>
    public string? Quotation { get; set; }
    public DateOnly? IssuedOn { get; set; }
    /// <summary>Setor solicitante, quando o arquivo traz (no Soul MV, "Setor: 3660 HEL - CAF" vira "HEL - CAF").</summary>
    public string? Requester { get; set; }
    /// <summary>Código do setor solicitante no Soul MV: diz se a SC é do Almoxarifado ou da CAF. Vazio nas lidas antes de o Fiora guardá-lo.</summary>
    public string? RequesterCode { get; set; }
    /// <summary>Motivo da solicitação no Soul MV ("COMPRA DE ROTINA").</summary>
    public string? Reason { get; set; }
    /// <summary>Situação no Soul MV quando o relatório foi impresso ("PARCIALMENTE ATENDIDA"). Informativa: o saldo vem das NFs.</summary>
    public string? MvStatus { get; set; }
    /// <summary>Data máxima pedida para a entrega.</summary>
    public DateOnly? Deadline { get; set; }
    /// <summary>Valor total da solicitação impresso no relatório.</summary>
    public decimal? Total { get; set; }
    /// <summary>"Google Drive" ou "Arquivo".</summary>
    public string Source { get; set; } = "";
    public string? FileId { get; set; }
    public string FileName { get; set; } = "";
    public DateTimeOffset? FileModified { get; set; }
    public string? FolderId { get; set; }
    public string? FolderName { get; set; }
    public int Pages { get; set; }
    /// <summary>Aviso da leitura (itens sem quantidade, páginas sem itens). Vazio quando a leitura fechou.</summary>
    public string? Warning { get; set; }
    public string ReadBy { get; set; } = "";
    public DateTimeOffset ReadAt { get; set; }
    /// <summary>Encerrada à mão: sai da lista de abertas mesmo com saldo (item cancelado no Soul MV, por exemplo).</summary>
    public DateTimeOffset? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    public List<PurchaseSolicitationLine> Lines { get; set; } = [];
    public List<SolicitationQuotation> Quotations { get; set; } = [];
}

/// <summary>
/// Cotação em que a solicitação aparece. Uma solicitação do Soul MV pode ser reaproveitada em várias cotações; o número
/// do cabeçalho identifica a solicitação e evita duplicá-la.
/// </summary>
public sealed class SolicitationQuotation
{
    public int Id { get; set; }
    public int SolicitationId { get; set; }
    public string Quotation { get; set; } = "";
    public string? FolderId { get; set; }
    public string? FolderName { get; set; }
    /// <summary>Arquivo da pasta desta cotação em que a solicitação foi encontrada.</summary>
    public string? FileId { get; set; }
    public string? FileName { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
}

/// <summary>Item da solicitação. Código do produto como texto, para manter os zeros à esquerda.</summary>
public sealed class PurchaseSolicitationLine
{
    public int Id { get; set; }
    public int SolicitationId { get; set; }
    public int Position { get; set; }
    public string Code { get; set; } = "";
    public string Description { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    /// <summary>Classe ABC impressa no relatório.</summary>
    public string? Abc { get; set; }
    /// <summary>Última compra do produto antes da solicitação, como o Soul MV imprime: fornecedor, preço unitário e data.</summary>
    public string? LastSupplier { get; set; }
    public decimal? LastPrice { get; set; }
    public DateOnly? LastPurchaseOn { get; set; }
}

/// <summary>
/// Item de uma NF conferido contra a solicitação. Gravado quando o cartão da NF é preparado na captura;
/// uma nova conferência da mesma chave substitui as linhas anteriores. LineId vazio: item da NF sem par na solicitação.
/// </summary>
public sealed class SolicitationReceipt
{
    public int Id { get; set; }
    public int SolicitationId { get; set; }
    public int? LineId { get; set; }
    public string InvoiceKey { get; set; } = "";
    public string InvoiceNumber { get; set; } = "";
    public string Supplier { get; set; } = "";
    public string ProductCode { get; set; } = "";
    public string Description { get; set; } = "";
    public string Unit { get; set; } = "";
    /// <summary>Quantidade na unidade da NF (qCom).</summary>
    public decimal Quantity { get; set; }
    /// <summary>Quantidade que abate o saldo da linha. Igual à da NF, exceto quando a unidade é outra e não se sabe converter (zero).</summary>
    public decimal Counted { get; set; }
    public bool SameUnit { get; set; }
    /// <summary>Valor do item na NF (quantidade × preço unitário médio dos lotes). Vazio quando o XML não traz o preço.</summary>
    public decimal? Value { get; set; }
    public string CheckedBy { get; set; } = "";
    public DateTimeOffset CheckedAt { get; set; }
}

/// <summary>Pasta de cotação já percorrida pela leitura das solicitações. Controla a varredura incremental do Drive.</summary>
public sealed class SolicitationFolderScan
{
    public string FolderId { get; set; } = "";
    public string Quotation { get; set; } = "";
    public DateTimeOffset ScannedAt { get; set; }
    public int Found { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// PDF de pasta de cotação já analisado, com ou sem solicitação. O nome do arquivo não é padronizado, então cada PDF
/// da pasta é lido até a solicitação aparecer; este registro evita baixar de novo o mesmo arquivo na mesma versão.
/// </summary>
public sealed class SolicitationFileScan
{
    public string FileId { get; set; } = "";
    public DateTimeOffset? Modified { get; set; }
    public string FolderId { get; set; } = "";
    /// <summary>Números das solicitações encontradas no arquivo, separados por vírgula. Vazio: o arquivo não é solicitação.</summary>
    public string? Numbers { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset ScannedAt { get; set; }
}
