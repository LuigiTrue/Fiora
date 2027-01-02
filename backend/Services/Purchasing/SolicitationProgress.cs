using System.ComponentModel.DataAnnotations;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Parte de uma chegada atribuída a um item da SC. <c>Confirmed</c>: a entrada está ligada à cotação e o fornecedor não diverge
/// do da SC, então conta como entregue; sem isso ela abate o saldo, mas o item fica "A confirmar".
/// </summary>
public sealed record SolicitationArrival(
    [property: Required] string Origin,
    [property: Required] DateOnly Date,
    string? Invoice,
    [property: Required] string Supplier,
    [property: Required] decimal Quantity,
    decimal? Value,
    [property: Required] bool Confirmed);

/// <summary>
/// O que chegou de um item: quantidade, valor das notas (só quando todas as partes têm valor) e cada chegada. <c>Others</c> são
/// entradas do mesmo produto por outro fornecedor, que não abatem o item e aparecem como aviso.
/// </summary>
public sealed record LineProgress(decimal Received, decimal? Value, DateOnly? Last, SolicitationArrival[] Arrivals, SolicitationArrival[] Others)
{
    public static readonly LineProgress None = new(0, 0, null, [], []);
    public decimal Confirmed => Arrivals.Where(a => a.Confirmed).Sum(a => a.Quantity);
}

/// <summary>
/// Recebido de cada item das SCs do Soul MV. As fontes são as entradas importadas do Soul MV (R_RESUMO_ENTRADA, tipo 1: compra
/// com nota), as NFs conferidas na criação do cartão e o Registro de Produtos do card. A ligação com a SC é pelo código do
/// produto e, quando se conhece, pelo fornecedor: o mesmo produto comprado de outro fornecedor não abate a SC. A mesma nota em
/// duas fontes conta uma vez: vale a entrada do Soul MV, que é o lançamento oficial; a NF conferida, ou o número da SC no
/// registro, diz a que SC ela pertence. Acima de tudo vale o comprovante de entrada salvo na Captura: a nota vai para as SCs que
/// ele cita, seja qual for o fornecedor, e a entrada sem solicitação de compras não abate nenhuma. O resto é distribuído por ordem de chegada, só depois da emissão e até a quantidade
/// solicitada: primeiro as SCs do mesmo fornecedor, depois as sem fornecedor conhecido, da mais antiga para a mais nova.
/// </summary>
public static class SolicitationProgress
{
    public const string FromEntry = "Entrada do Soul MV", FromCheck = "NF conferida", FromRegister = "Registro de Produtos";

    /// <summary>
    /// Item que espera entrega. <c>Suppliers</c>: fornecedores combinados (vazio: não se sabe). <c>Quoted</c>: a SC tem cotação.
    /// <c>End</c>: encerrado ou cancelado no dia. <c>IgnoreUntil</c>: marcado como pendente, então o que chegou até o dia não é dele.
    /// </summary>
    public sealed record Demand(int LineId, string Code, DateOnly Start, DateOnly? End, string Number, decimal Quantity,
        IReadOnlyList<string>? Suppliers = null, bool Quoted = false, DateOnly? IgnoreUntil = null);
    /// <summary>
    /// <c>LineId</c>: item apontado pela NF conferida ou pelo número da SC no Registro de Produtos. <c>Declared</c>: SCs da nota no
    /// comprovante de entrada; vazio é entrada sem SC, e nulo, nota sem comprovante registrado.
    /// </summary>
    public sealed record Arrival(string Code, DateOnly Date, string? Invoice, string Supplier, decimal Quantity, decimal? Value, string Origin,
        int? LineId = null, IReadOnlyCollection<string>? Declared = null);

    /// <summary>Código sem zeros à esquerda, só para comparar: o cadastro e o relatório guardam o código como vieram.</summary>
    public static string CodeKey(string code) => code.Trim().TrimStart('0') is { Length: > 0 } c ? c : "0";

    /// <summary>Número da nota só com os dígitos, sem zeros à esquerda. Vazio quando não há número.</summary>
    public static string? InvoiceKey(string? number)
    {
        var digits = new string((number ?? "").Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        return digits.Length == 0 ? null : digits;
    }

    /// <summary>Nulo quando falta um dos lados para comparar.</summary>
    private static bool? Same(Demand line, string supplier) => line.Suppliers is not { Count: > 0 } known || string.IsNullOrWhiteSpace(supplier)
        ? null : known.Any(k => SupplierNames.Same(k, supplier));

    public static Dictionary<int, LineProgress> Allocate(IReadOnlyCollection<Demand> demands, IEnumerable<Arrival> arrivals)
    {
        var parts = demands.ToDictionary(d => d.LineId, _ => new List<SolicitationArrival>());
        var others = demands.ToDictionary(d => d.LineId, _ => new List<SolicitationArrival>());
        var byId = demands.ToDictionary(d => d.LineId);
        var byCode = demands.ToLookup(d => CodeKey(d.Code));
        foreach (var all in arrivals.Where(a => a.Quantity > 0).GroupBy(a => CodeKey(a.Code)))
        {
            var lines = byCode[all.Key].OrderBy(d => d.Start).ThenBy(d => d.Number.Length).ThenBy(d => d.Number, StringComparer.Ordinal)
                .ThenBy(d => d.LineId).ToList();
            if (lines.Count == 0) continue;
            decimal Room(Demand line) => line.Quantity - parts[line.LineId].Sum(p => p.Quantity);
            // Comprovante de entrada: a nota vai para as SCs que ele cita. O que passar do pedido fica na última, porque chegou por ela.
            foreach (var a in all.Where(a => a.Declared != null).GroupBy(a => InvoiceKey(a.Invoice)).SelectMany(OneSource).OrderBy(a => a.Date))
            {
                var targets = lines.Where(l => a.Declared!.Contains(l.Number) && !(l.IgnoreUntil >= a.Date)).ToList();
                var left = a.Quantity;
                foreach (var line in targets)
                {
                    var take = line == targets[^1] ? left : Math.Min(Math.Max(0, Room(line)), left);
                    if (take <= 0) continue;
                    parts[line.LineId].Add(Part(a, take, true));
                    left -= take;
                }
            }
            var group = all.Where(a => a.Declared == null).ToList();
            var entries = group.Where(a => a.Origin == FromEntry).ToList();
            var checks = group.Where(a => a.Origin == FromCheck && a.LineId is int id && parts.ContainsKey(id)).ToList();
            var checkNotes = checks.Select(a => InvoiceKey(a.Invoice)).OfType<string>().ToHashSet();
            // Nota conferida contra a SC vale mais que a mesma nota digitada no Registro de Produtos.
            var registers = group.Where(a => a.Origin == FromRegister && (InvoiceKey(a.Invoice) is not string note || !checkNotes.Contains(note))).ToList();
            var pointed = checks.Concat(registers.Where(r => r.LineId is int id && parts.ContainsKey(id))).ToList();
            var entryNotes = entries.Select(a => InvoiceKey(a.Invoice)).OfType<string>().ToHashSet();
            // Quem aponta a SC diz para onde vai; quando o Soul MV já lançou a nota, a quantidade e o valor vêm da entrada.
            var pinned = new Dictionary<string, int>();
            foreach (var a in pointed)
                if (InvoiceKey(a.Invoice) is string note && entryNotes.Contains(note)) pinned.TryAdd(note, a.LineId!.Value);

            var direct = pointed.Where(c => InvoiceKey(c.Invoice) is not string note || !pinned.ContainsKey(note))
                .Concat(entries.Where(e => InvoiceKey(e.Invoice) is string note && pinned.ContainsKey(note))
                    .Select(e => e with { LineId = pinned[InvoiceKey(e.Invoice)!] }));
            foreach (var a in direct)
            {
                var line = byId[a.LineId!.Value];
                if (line.IgnoreUntil >= a.Date) continue;
                parts[line.LineId].Add(Part(a, a.Quantity, line.Quoted && Same(line, a.Supplier) != false));
            }

            var pool = entries.Where(e => InvoiceKey(e.Invoice) is not string note || !pinned.ContainsKey(note))
                .Concat(registers.Except(pointed).Where(r => InvoiceKey(r.Invoice) is not string note || !entryNotes.Contains(note)))
                .OrderBy(a => a.Date).ThenBy(a => a.Origin == FromEntry ? 0 : 1).ThenBy(a => a.Invoice, StringComparer.Ordinal);
            foreach (var a in pool)
            {
                var left = a.Quantity;
                var waiting = lines.Where(l => l.Start <= a.Date && !(l.End < a.Date) && !(l.IgnoreUntil >= a.Date))
                    .Select(l => (Line: l, Same: Same(l, a.Supplier))).ToList();
                foreach (var (line, same) in waiting.Where(w => w.Same != false).OrderBy(w => w.Same == true ? 0 : 1))
                {
                    if (left <= 0) break;
                    var room = Room(line);
                    if (room <= 0) continue;
                    var take = Math.Min(room, left);
                    parts[line.LineId].Add(Part(a, take, line.Quoted && same == true));
                    left -= take;
                }
                if (left > 0 && waiting.Where(w => w.Same == false).Select(w => w.Line).FirstOrDefault(l => Room(l) > 0) is { } other)
                    others[other.LineId].Add(Part(a, left, false));
            }
        }
        return parts.ToDictionary(p => p.Key, p => p.Value.Count == 0 && others[p.Key].Count == 0 ? LineProgress.None
            : new LineProgress(p.Value.Sum(a => a.Quantity), p.Value.All(a => a.Value != null) ? p.Value.Sum(a => a.Value!.Value) : null,
                p.Value.Count == 0 ? null : p.Value.Max(a => a.Date), p.Value.OrderBy(a => a.Date).ToArray(),
                others[p.Key].OrderBy(a => a.Date).ToArray()));
    }

    /// <summary>A mesma nota em mais de uma fonte conta uma vez: a entrada do Soul MV, depois a NF conferida e o Registro de Produtos.</summary>
    private static IEnumerable<Arrival> OneSource(IEnumerable<Arrival> note) =>
        note.GroupBy(a => a.Origin).OrderBy(g => g.Key == FromEntry ? 0 : g.Key == FromCheck ? 1 : 2).First();

    private static SolicitationArrival Part(Arrival a, decimal quantity, bool confirmed) => new(a.Origin, a.Date, a.Invoice?.Trim(), a.Supplier.Trim(),
        quantity, a.Value is decimal v && a.Quantity != 0 ? decimal.Round(v * quantity / a.Quantity, 2) : null, confirmed);

    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Brasilia).DateTime);
}
