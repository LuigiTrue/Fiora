namespace Fiora.Domain.Entities;

/// <summary>Papel de um estoque do espelho no pedido de compras (Fase 5, P2).</summary>
public enum PurchaseStockRole
{
    /// <summary>O saldo conta no pedido do almoxarifado e da farmácia.</summary>
    Purchase = 0,
    /// <summary>Estoques dos setores com pedido próprio: o saldo indica o setor do produto.</summary>
    Nutrition = 1,
    Sterilization = 2,
    Hemodialysis = 3,
    /// <summary>Carrinhos de parada, maletas e kits: abastecidos pelo estoque central, fora do saldo.</summary>
    Kit = 4,
    /// <summary>Outros estoques de setor que consomem: fora do saldo.</summary>
    Other = 5,
}
