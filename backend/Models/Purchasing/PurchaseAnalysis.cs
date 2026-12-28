using Fiora.Domain.Entities;

namespace Fiora.Models.Purchasing;

/// <summary>
/// Separação do pedido de compras. Cada etapa é um tipo de produto de Configurações → Classificação, e a seção da linha é o
/// id do tipo em vigor (docs/intelligence/phase-04-pedido-de-compras.md). Fora das etapas: −1 é "sem tipo"; −5 (<see cref="ByStock"/>) é o
/// produto marcado como "Pedido pelo setor" num estoque incluído no pedido, com os estoques na linha; −2, −3 e −4 são os setores
/// Nutrição, CME e Hemodiálise dos pedidos criados até 17/12/2026. Os pedidos anteriores à separação por tipo guardam as etapas
/// da época a partir de <see cref="FormerStage"/>, com o nome gravado.
/// </summary>
public static class Sections
{
    public const int Unclassified = -1;
    /// <summary>Produto que o setor pede, pela configuração do estoque (Configurações → Estoques).</summary>
    public const int ByStock = -5;
    /// <summary>Primeira das etapas antigas (Medicamentos, Materiais, Higienização, Escritório e CME), longe dos ids de tipo.</summary>
    public const int FormerStage = 1_000_000;
    public const string ByStockName = "Pedido pelo setor", UnclassifiedName = "Sem tipo";
    public static readonly string[] Sectors = ["Nutrição", "CME", "Hemodiálise"];
    public static readonly int Nutrition = Sector(0), Sterilization = Sector(1), Hemodialysis = Sector(2);

    public static int Sector(int index) => -2 - index;
    /// <summary>A linha está numa etapa e entra no cálculo.</summary>
    public static bool IsStage(int section) => section > 0;
    /// <summary>Setores dos pedidos criados até 17/12/2026.</summary>
    public static bool IsSector(int section) => section <= -2 && section >= -1 - Sectors.Length;
    /// <summary>Linha pedida por um setor, antiga ou pela configuração do estoque: fica fora da sugestão.</summary>
    public static bool IsSectorOrder(int section) => IsSector(section) || section == ByStock;
    public static string? SectorName(int section) => section == ByStock ? ByStockName : IsSector(section) ? Sectors[-2 - section] : null;
}

/// <summary>
/// Papel de cada estoque no pedido, sempre configurado à mão em Configurações → Estoques (decisão de 17/12/2026).
/// Estoque sem papel fica pendente e fora do saldo. Não há mais lista fixa de estoques do pedido.
/// </summary>
public sealed class PurchaseScope
{
    /// <summary>
    /// Estoques que entravam no pedido sem configuração até 17/12/2026. Hoje servem só de sugestão na tela de estoques.
    /// </summary>
    public static readonly string[] FormerPurchaseCodes = ["996", "997", "998", "999", "1059", "1103", "1765", "1458"];
    /// <summary>
    /// Estoque de cada setor no padrão antigo. Lê as escolhas gravadas na aba "Quem pede" (seções −2, −3, −4 e a etapa
    /// CME antiga, 4): o produto vinculado a esse estoque aparece como pedido pelo setor, até alguém mudar a marcação.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string> LegacySectorCodes = new Dictionary<int, string>
    {
        [Sections.Nutrition] = "1137", [Sections.Sterilization] = "1055", [Sections.Hemodialysis] = "2390", [4] = "1055",
    };
    public static readonly PurchaseScope Default = new(new Dictionary<string, PurchaseStockRole?>());

    private readonly IReadOnlyDictionary<string, PurchaseStockRole?> saved;
    public PurchaseScope(IReadOnlyDictionary<string, PurchaseStockRole?> saved) =>
        this.saved = saved.ToDictionary(p => p.Key.Trim(), p => p.Value);

    public PurchaseStockRole? Role(string code) => saved.GetValueOrDefault(code.Trim());
    public bool Pending(string code) => Role(code) is null;
    public bool Counts(string code) => Role(code) == PurchaseStockRole.Purchase;

    public static int? SectionOf(PurchaseStockRole? role) => role switch
    {
        PurchaseStockRole.Nutrition => Sections.Nutrition,
        PurchaseStockRole.Sterilization => Sections.Sterilization,
        PurchaseStockRole.Hemodialysis => Sections.Hemodialysis,
        _ => null,
    };
}

public sealed record Coverage
{
    public const int PurchaseDays = 30;
    public bool ThirtyDayProjection { get; init; }
    public bool Manual { get; set; } = true;
    public int Days { get; set; } = PurchaseDays;
    public int Review { get; set; } = 15;
    public int? Lead { get; set; }
    public int Lag { get; set; } = 1;
    public bool Percent { get; set; }
    public decimal Safety { get; set; }
    /// <summary>
    /// P5: a reserva vem do nível de serviço do item (padrão de demanda, ABC e criticidade). Falso, o padrão: segurança
    /// manual em dias ou percentual. A simulação de 15/12/2026 não justificou trocar o padrão (Fase 5, P5).
    /// </summary>
    public bool ServiceLevel { get; set; }
    public int Horizon => Manual ? Days : Review + Lead.GetValueOrDefault();

    public string? ValidationError()
    {
        if (Manual && (Days is < 1 or > 365))
            return "Informe uma cobertura total entre 1 e 365 dias.";
        if (Review is < 1 or > 365)
            return "Informe um intervalo entre revisões de 1 a 365 dias.";
        if (Lead is < 0 or > 365)
            return "Informe um prazo de reposição entre 0 e 365 dias.";
        if (!Manual && !Lead.HasValue)
            return "Informe o prazo de reposição para calcular a cobertura.";
        if (Horizon > 365)
            return "A soma do intervalo entre revisões e do prazo de reposição deve ser de até 365 dias.";
        if (Lag is < 0 or > 90)
            return "Informe uma defasagem do diário entre 0 e 90 dias.";
        if (Safety < 0)
            return "A segurança deve ser igual ou maior que zero.";
        return null;
    }

    public void Validate()
    {
        if (ValidationError() is { } error)
            throw new InvalidOperationException(error);
    }
}

public sealed class ConfirmedReceipt
{
    public string Number { get; set; } = "";
    public decimal Ordered { get; set; }
    public decimal Received { get; set; }
    public DateOnly? Due { get; set; }
    public decimal Remaining => Ordered - Received;
    public string Status(DateOnly reference, int horizon)
    {
        if (Remaining == 0) return "Entregue";
        if (!Due.HasValue) return "Sem previsão";
        if (Due <= reference) return "Vencida ou devida na referência";
        return Due > reference.AddDays(horizon) ? "Fora do horizonte" : "Elegível";
    }
}

public sealed class VerifiedLot
{
    public string Location { get; set; } = "";
    public string Batch { get; set; } = "";
    public DateOnly? Expiry { get; set; }
    public decimal Quantity { get; set; }
}

public sealed class BuyerEvidence
{
    public string? By { get; set; }
    public string? StockSignature { get; set; }
    public string? DailySignature { get; set; }
    public DateTimeOffset? At { get; set; }
    public bool FinalUse { get; set; }
    public bool OrdersChecked { get; set; }
    public bool StockChecked { get; set; }
    public bool ReplaceStock { get; set; }
    public decimal? BookQuantityAtCount { get; set; }
    public List<VerifiedLot> Lots { get; set; } = [];
    public List<ConfirmedReceipt> Receipts { get; set; } = [];
    public DateOnly? StockoutFrom { get; set; }
    public DateOnly? StockoutTo { get; set; }
    public decimal? Pack { get; set; }
    public decimal Minimum { get; set; }

    public void Validate(DateOnly reference)
    {
        if (Pack <= 0 || Minimum < 0 || StockoutFrom.HasValue != StockoutTo.HasValue ||
            StockoutTo < StockoutFrom || StockoutTo > reference)
            throw new InvalidOperationException("Confira o fator positivo, o mínimo e o intervalo de ruptura histórica.");
        if (Receipts.Any(r => string.IsNullOrWhiteSpace(r.Number) || r.Ordered <= 0 || r.Received < 0 || r.Remaining < 0)
            || Receipts.Select(r => (r.Number.Trim(), r.Due)).Distinct().Count() != Receipts.Count || (!OrdersChecked && Receipts.Count > 0))
            throw new InvalidOperationException("Confira número, quantidades e data de cada parcela de SC e confirme a conferência das SCs.");
        if (ReplaceStock && (!StockChecked || Lots.Any(l => string.IsNullOrWhiteSpace(l.Batch) || string.IsNullOrWhiteSpace(l.Location) ||
            !l.Expiry.HasValue || l.Quantity < 0) || Lots.Select(l => (l.Batch.Trim(), l.Location.Trim())).Distinct().Count() != Lots.Count))
            throw new InvalidOperationException("Informe local, lote, validade e saldo utilizável de cada lote contado e confirme o saldo.");
    }
}

public sealed record Observation(DateOnly Date, decimal Quantity, DateOnly Available, Guid? ImportId = null);
public sealed record DiarySource(Guid Id, string File, DateOnly Month, DateOnly Through, DateTimeOffset Imported);
public sealed record Lot(string Location, string Batch, DateOnly Expiry, decimal Quantity, DateOnly Updated, bool Eligible);
/// <summary>
/// Carrinhos, maletas e kits (P3b): lotes que vencem nesses estoques dentro do horizonte, que o estoque central troca,
/// e uma recomposição de cada tipo confirmado que leva o produto.
/// </summary>
public sealed record KitNeed(decimal Exchange, decimal Recomposition, List<string> Types, List<Lot> Lots);
public sealed record PeriodTotal(DateOnly Start, DateOnly End, decimal? Total);
public sealed record Variation(List<PeriodTotal> Periods, int Valid, int Positive, decimal? Mean, decimal? Deviation, decimal? Cv);
public sealed record WindowScore(int Days, int Trials, decimal? Mae, int Under, decimal? MeanUnder, decimal? CurrentRate);
public sealed record Forecast(decimal? Rate, int? Window, string Reason, bool Limited, List<WindowScore> Scores, decimal? SampleTotal, int SampleDays)
{
    /// <summary>Erros dos ensaios retrospectivos da janela escolhida, para a proteção estatística (P5).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<decimal> Errors { get; init; } = [];
}
public sealed record ProjectedDay(DateOnly Date, decimal Incoming, decimal Loss, decimal Balance, decimal Unmet,
    decimal? Simulated, decimal? SimulatedUnmet);
public sealed class PurchaseCalculation
{
    public DateTimeOffset Generated { get; set; }
    public List<DiarySource> Sources { get; set; } = [];
    public string? AbcAnalysis { get; set; }
    public int? XyzVersion { get; set; }
    public DateOnly Reference { get; set; }
    public Coverage Policy { get; set; } = new();
    public BuyerEvidence Evidence { get; set; } = new();
    public List<Observation> History { get; set; } = [];
    public List<Lot> Lots { get; set; } = [];
    public Forecast Forecast { get; set; } = null!;
    public Variation Fortnights { get; set; } = null!;
    public Variation? CoverageVariation { get; set; }
    public string? Abc { get; set; }
    public string? Xyz { get; set; }
    public decimal? Price { get; set; }
    public DateOnly? PriceMonth { get; set; }
    public decimal? Demand { get; set; }
    public decimal? Reserve { get; set; }
    public decimal? Target { get; set; }
    public decimal? Stock { get; set; }
    public decimal? Incoming { get; set; }
    public decimal? Net { get; set; }
    public decimal? Packs { get; set; }
    public decimal? Suggested { get; set; }
    public decimal? Expired { get; set; }
    public KitNeed? Kits { get; set; }
    /// <summary>Padrão de demanda e proteção estatística, calculados sempre; usados no alvo quando a etapa adota o nível de serviço.</summary>
    public Protection? Protection { get; set; }
    /// <summary>
    /// Hierarquia e mínimo/máximo do CAF na posição mensal mais recente (P9). Lidos ao abrir a memória, sem entrar no cálculo
    /// nem no registro da geração.
    /// </summary>
    public Fiora.Services.Import.PositionContext? Position { get; set; }
    /// <summary>Nome atual de cada estoque dos lotes, lido ao abrir a memória (Configurações → Estoques).</summary>
    public Dictionary<string, string>? StockNames { get; set; }
    public List<ProjectedDay> Projection { get; set; } = [];
    public DateOnly? Shortage => Projection.FirstOrDefault(p => p.Unmet > 0)?.Date;
    public bool IncompleteData { get; set; }
    public List<string> Alerts { get; set; } = [];
}
