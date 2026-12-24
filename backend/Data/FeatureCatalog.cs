using Fiora.Domain.Entities;

namespace Fiora.Data;

/// <summary>Uma funcionalidade na tela de permissões. <c>Requires</c>: a consulta sem a qual ela não vale.</summary>
/// <param name="NeedsComplete">Só vale para quem tem todos os estoques e todos os tipos.</param>
public sealed record FeatureInfo(Feature Feature, string Area, string Label, string Description, bool Edit, Feature? Requires = null,
    bool NeedsComplete = false);

/// <summary>Lista única das funcionalidades, na ordem da tela, com as regras de dependência.</summary>
public static class FeatureCatalog
{
    private const string Purchasing = "Pedidos de compras";

    public static readonly IReadOnlyList<FeatureInfo> All =
    [
        new(Feature.OverviewView, "Visão geral", "Consultar", "Painel inicial com críticos, ruptura, baixo giro e transferências.", false),
        new(Feature.StockView, "Itens em estoque", "Consultar", "Lista, busca e ficha do produto.", false),
        new(Feature.StockEdit, "Itens em estoque", "Vincular famílias", "Confirmar, recusar e desfazer vínculos entre produtos.", true, Feature.StockView),
        new(Feature.AnalysisView, "Análise de estoque", "Consultar", "Críticos, atenção, curva ABC, validade, acurácia, carrinhos e transferências.", false),
        new(Feature.AnalysisEdit, "Análise de estoque", "Retirar críticos", "Retirar e devolver produtos da lista de críticos.", true, Feature.AnalysisView),
        new(Feature.CriticalityView, "Criticidade XYZ", "Consultar", "Nível de criticidade e histórico.", false),
        new(Feature.CriticalityEdit, "Criticidade XYZ", "Definir", "Definir ou retirar o nível de criticidade.", true, Feature.CriticalityView),
        new(Feature.ReplenishmentView, "Reposição", "Consultar", "Sugestões do dia, fracionamento, indicadores e avisos.", false),
        new(Feature.ReplenishmentEdit, "Reposição", "Registrar separações", "Marcar e desfazer separações.", true, Feature.ReplenishmentView),
        new(Feature.CountsView, "Contagens", "Consultar", "Produtos a contar e acurácia.", false),
        new(Feature.CountsEdit, "Contagens", "Registrar", "Registrar contagens físicas.", true, Feature.CountsView),
        new(Feature.PurchasingView, Purchasing, "Consultar", "Pedidos, sugestões e memória de cálculo.", false, null, true),
        new(Feature.PurchasingEdit, Purchasing, "Criar e ajustar", "Criar pedidos, recalcular, ajustar e conferir.", true, Feature.PurchasingView, true),
        new(Feature.PurchasingApprove, Purchasing, "Aprovar", "Aprovar itens e concluir etapas do pedido.", true, Feature.PurchasingEdit, true),
        new(Feature.SolicitationsView, "Solicitações e entregas", "Consultar", "SCs, produtos pedidos e acompanhamento de entregas.", false),
        new(Feature.SolicitationsEdit, "Solicitações e entregas", "Alterar", "Ler SCs, encerrar, reabrir e anotar entregas.", true, Feature.SolicitationsView),
        new(Feature.InvoicesView, "Notas fiscais", "Consultar", "Acompanhamento das notas.", false),
        new(Feature.InvoicesEdit, "Notas fiscais", "Alterar", "Captura, assinaturas, documentos, produtos da nota e pagamento.", true, Feature.InvoicesView),
        new(Feature.ImportsView, "Atualização de dados", "Consultar", "Histórico de importações e saúde dos dados.", false),
        new(Feature.ImportsEdit, "Atualização de dados", "Importar", "Importar relatórios e espelhos, que valem para o hospital inteiro.", true, Feature.ImportsView),
        new(Feature.CatalogView, "Cadastros", "Consultar", "Produtos, classificação, estoques e alertas.", false),
        new(Feature.CatalogEdit, "Cadastros", "Alterar", "Editar produtos, vínculos e estoques liberados.", true, Feature.CatalogView),
    ];

    private static readonly Dictionary<Feature, FeatureInfo> ByFeature = All.ToDictionary(f => f.Feature);

    public static FeatureInfo Of(Feature feature) => ByFeature[feature];

    /// <summary>A funcionalidade vale quando ela e as que ela exige estão liberadas.</summary>
    internal static bool Allows(AccessScope scope, Feature feature)
    {
        if (scope.All) return true;
        for (Feature? next = feature; next is Feature f; next = ByFeature[f].Requires)
            if (!scope.Features.Contains(f) || ByFeature[f].NeedsComplete && !scope.Complete) return false;
        return true;
    }

    /// <summary>Primeira funcionalidade marcada sem a que ela exige, para a gravação recusar.</summary>
    public static FeatureInfo? Broken(IReadOnlySet<Feature> features) =>
        All.FirstOrDefault(f => features.Contains(f.Feature) && f.Requires is Feature needed && !features.Contains(needed));
}
