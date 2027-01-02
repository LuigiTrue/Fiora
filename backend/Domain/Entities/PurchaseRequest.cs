namespace Fiora.Domain.Entities;

public class PurchaseRequest
{
    public Guid Id { get; set; }
    public string Description { get; set; } = "";
    public string Owner { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateOnly Reference { get; set; }
    public DateTimeOffset Created { get; set; }
    public bool Complete { get; set; }
    public int Version { get; set; }
    /// <summary>
    /// Quando a equipe conferiu as transferências em aberto no Soul MV, antes de gerar o espelho (Fase 5, P1b).
    /// Vazio nos pedidos anteriores a essa etapa.
    /// </summary>
    public DateTimeOffset? TransfersCheckedAt { get; set; }
    public string? TransfersCheckedBy { get; set; }
    public List<PurchaseStage> Stages { get; set; } = [];
}

/// <summary>SC do Soul MV feita a partir da sugestão. Produto da sugestão que está na SC conta como aprovado.</summary>
public class PurchaseRequestSolicitation
{
    public Guid RequestId { get; set; }
    public int SolicitationId { get; set; }
}

/// <summary>Produtos de um tipo no pedido, com os parâmetros do cálculo deles.</summary>
public class PurchaseStage
{
    public Guid RequestId { get; set; }
    /// <summary>Id do tipo em <c>product_types</c>. Pedidos anteriores à separação por tipo guardam as etapas da época.</summary>
    public int Section { get; set; }
    /// <summary>Nome do tipo quando a etapa foi calculada: mudar o cadastro depois não reescreve um pedido aprovado.</summary>
    public string Name { get; set; } = "";
    public string Policy { get; set; } = "{}";
    public DateTimeOffset? Generated { get; set; }
    public bool Complete { get; set; }
}

public class PurchaseLine
{
    public Guid RequestId { get; set; }
    public int ItemId { get; set; }
    public int Section { get; set; }
    /// <summary>Códigos dos estoques cujo setor pede o produto (seção −5), separados por vírgula.</summary>
    public string? Sectors { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal? Demand { get; set; }
    public decimal? Stock { get; set; }
    public decimal? Incoming { get; set; }
    public decimal? Suggested { get; set; }
    public decimal? Approved { get; set; }
    public decimal? Price { get; set; }
    public DateOnly? Shortage { get; set; }
    public bool Critical { get; set; }
    public bool Limited { get; set; }
    public bool Recheck { get; set; }
    public string? Reason { get; set; }
    public decimal? BeforeAdjustment { get; set; }
    public string Evidence { get; set; } = "{}";
}

public class PurchaseMemory
{
    public Guid RequestId { get; set; }
    public int ItemId { get; set; }
    public string Snapshot { get; set; } = "";
}

public class PurchaseProduct
{
    public int ItemId { get; set; }
    /// <summary>
    /// Setor escolhido na antiga aba "Quem pede" (−2, −3, −4 e 4, a CME). Só vale enquanto o estoque não tiver a marcação
    /// própria (<c>StockLinks</c>). Não separa mais os produtos do pedido: isso é o tipo.
    /// </summary>
    public int? Section { get; set; }
    public decimal? Pack { get; set; }
    public decimal Minimum { get; set; }
}
