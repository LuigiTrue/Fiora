namespace Fiora.Domain.Entities;

/// <summary>Decisão sobre um par filho → mestre. Só o vínculo confirmado entra nos cálculos.</summary>
public enum FamilyLinkStatus
{
    Confirmed = 1,
    /// <summary>Sugestão recusada ou vínculo desfeito: o vinculador não volta a sugerir o par.</summary>
    Rejected = 2,
}

/// <summary>
/// Vínculo de um cadastro filho (um por fabricante ou apresentação comercial) ao cadastro mestre do Soul MV, cuja
/// descrição termina com "(M)". Nenhum relatório traz o código do mestre: o par vem do vinculador sugerido ou do
/// vínculo manual, sempre com confirmação. Produto sem vínculo confirmado é mestre de si mesmo.
/// </summary>
public sealed class ItemFamilyLink
{
    public int ItemId { get; set; }
    public int MasterItemId { get; set; }
    public FamilyLinkStatus Status { get; set; }
    /// <summary>Verdadeiro quando o par veio do vinculador; falso no vínculo manual.</summary>
    public bool Suggested { get; set; }
    public string DecidedBy { get; set; } = string.Empty;
    public DateTimeOffset DecidedAt { get; set; }
}
