using System.Text.Json.Serialization;

namespace Fiora.Domain.Entities;

/// <summary>
/// Situação da entrega de um item da SC. <see cref="AConfirmar"/> só é calculada: a nota cobre a quantidade, mas falta ligar a
/// entrada à cotação ou confirmar o fornecedor. As outras podem ser marcadas à mão no Acompanhamento de Entregas.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<DeliveryStatus>))]
public enum DeliveryStatus { Pendente = 0, EntregaParcial = 1, AConfirmar = 2, Recebido = 3, Cancelado = 4 }

/// <summary>
/// O que o comprador anotou sobre a entrega de um item da SC. Cada alteração é uma linha nova, com quem fez e quando: vale a de
/// maior versão e as outras são o histórico. A chave é SC, código e unidade, porque a releitura do PDF pode recriar a linha.
/// </summary>
public sealed class SolicitationItemUpdate
{
    public int Id { get; set; }
    public int SolicitationId { get; set; }
    public string Code { get; set; } = "";
    public string Unit { get; set; } = "";
    public int Version { get; set; }
    /// <summary>Data prevista digitada. Vazia: vale a da cotação, se houver.</summary>
    public DateOnly? Expected { get; set; }
    /// <summary>Situação marcada à mão. Vazia: a situação sai das notas.</summary>
    public DeliveryStatus? Status { get; set; }
    /// <summary>Fornecedor digitado. Vazio: vale o da cotação, se houver.</summary>
    public string? Supplier { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Relatório de produtos confirmados de uma cotação: a última versão lida. Sem dados de contato do fornecedor.</summary>
public sealed class QuotationReport
{
    public string Quotation { get; set; } = "";
    /// <summary>SC impressa no título da cotação, "(SOL.123)".</summary>
    public string? SolicitationNumber { get; set; }
    public string? FileId { get; set; }
    public string? FileName { get; set; }
    public DateTimeOffset? FileModified { get; set; }
    /// <summary>Por que não há itens: relatório ainda não salvo na pasta ou PDF que não deu para ler.</summary>
    public string? Error { get; set; }
    public DateTimeOffset ReadAt { get; set; }
    public List<QuotationOffer> Offers { get; set; } = [];
}

/// <summary>Produto confirmado com um fornecedor. O prazo é o do campo "Prazo de entrega", em dias corridos após a confirmação.</summary>
public sealed class QuotationOffer
{
    public int Id { get; set; }
    public string Quotation { get; set; } = "";
    public string Code { get; set; } = "";
    public string? Supplier { get; set; }
    public string? SupplierCnpj { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public DateOnly? ConfirmedOn { get; set; }
    public int? TermDays { get; set; }
}
