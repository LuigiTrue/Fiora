using System.Text.Json.Serialization;

namespace Fiora.Domain.Entities;

/// <summary>
/// Funcionalidade que o administrador libera para cada usuário. <c>View</c> consulta; <c>Edit</c> altera e só vale com a consulta
/// liberada. O nome é gravado no banco: renomear exige migration. A lista com textos e regras está em <c>FeatureCatalog</c>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<Feature>))]
public enum Feature
{
    OverviewView,
    StockView, StockEdit,
    AnalysisView, AnalysisEdit,
    CriticalityView, CriticalityEdit,
    ReplenishmentView, ReplenishmentEdit,
    CountsView, CountsEdit,
    PurchasingView, PurchasingEdit, PurchasingApprove,
    SolicitationsView, SolicitationsEdit,
    InvoicesView, InvoicesEdit,
    ImportsView, ImportsEdit,
    CatalogView, CatalogEdit,
}

/// <summary>Funcionalidade liberada para o usuário.</summary>
public sealed class UserFeature
{
    public string UserId { get; set; } = "";
    public Feature Feature { get; set; }
}

/// <summary>Estoque liberado para o usuário.</summary>
public sealed class UserLocation
{
    public string UserId { get; set; } = "";
    public int LocationId { get; set; }
}

/// <summary>Tipo de produto liberado para o usuário.</summary>
public sealed class UserProductType
{
    public string UserId { get; set; } = "";
    public int TypeId { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<AccessAction>))]
public enum AccessAction { Created, Edited, AccessChanged, Deactivated, Reactivated, PasswordReset, PasswordChanged }

/// <summary>
/// Registro das mudanças em usuários e permissões: quem fez, em quem, o que havia antes e o que ficou. Só recebe linhas novas.
/// Nunca guarda senha nem hash: a redefinição registra apenas que aconteceu.
/// </summary>
public sealed class AccessAudit
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>Vazio quando a mudança veio da publicação (primeiro administrador, recuperação de senha).</summary>
    public string? ActorId { get; set; }
    public string Actor { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string Target { get; set; } = "";
    public AccessAction Action { get; set; }
    /// <summary>Só os campos que mudaram, em JSON, com os nomes de estoques e tipos da data da mudança.</summary>
    public string? Before { get; set; }
    public string? After { get; set; }
}
