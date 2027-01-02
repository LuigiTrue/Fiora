namespace Fiora.Domain.Entities;

/// <summary>
/// Entrada da NF no Soul MV, como está no comprovante de entrada de produtos salvo na Captura. Uma linha por SC: a mesma nota
/// pode trazer produtos de mais de uma. <see cref="SolicitationNumber"/> vazio é a resposta "entrada sem solicitação de
/// compras", nunca falta de preenchimento. A SC pode ainda não estar guardada no Fiora: por isso é o número, sem chave estrangeira.
/// </summary>
public sealed class InvoiceEntry
{
    public int Id { get; set; }
    /// <summary>Chave de acesso da NF-e (44 dígitos).</summary>
    public string AccessKey { get; set; } = "";
    public string InvoiceNumber { get; set; } = "";
    /// <summary>Código da entrada no Soul MV.</summary>
    public string? EntryCode { get; set; }
    /// <summary>Código da SC no Soul MV, só dígitos e sem zeros à esquerda, como em <see cref="PurchaseSolicitation.Number"/>.</summary>
    public string? SolicitationNumber { get; set; }
    /// <summary>Usuário do Soul MV que registrou a entrada. Não é o usuário do Fiora.</summary>
    public string? RegisteredBy { get; set; }
}
