using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Purchasing;

/// <summary>Parte de uma chegada atribuída a um item da solicitação.</summary>
public sealed record SolicitationArrival(
    [property: Required] string Origin,
    [property: Required] DateOnly Date,
    string? Invoice,
    [property: Required] string Supplier,
    [property: Required] decimal Quantity,
    decimal? Value);

/// <summary>O que chegou de um item: quantidade, valor das notas (só quando todas as partes têm valor) e cada chegada.</summary>
public sealed record LineProgress(decimal Received, decimal? Value, DateOnly? Last, SolicitationArrival[] Arrivals)
{
    public static readonly LineProgress None = new(0, 0, null, []);
}

/// <summary>
/// Recebido de cada item das solicitações de compra do Soul MV. As fontes são as entradas importadas do Soul MV
/// (R_RESUMO_ENTRADA, tipo 1: compra com nota), as NFs conferidas na criação do cartão e o Registro de Produtos do card.
/// A ligação com a solicitação é pelo código do produto. A mesma nota em duas fontes conta uma vez: vale a entrada do
/// Soul MV, que é o lançamento oficial; a NF conferida diz a que solicitação ela pertence. O resto é distribuído por
/// ordem de chegada, da solicitação mais antiga para a mais nova, só depois da emissão e até a quantidade solicitada.
/// </summary>
public static class SolicitationProgress
{
    public const string FromEntry = "Entrada do Soul MV", FromCheck = "NF conferida", FromRegister = "Registro de Produtos";

    public sealed record Demand(int LineId, string Code, DateOnly Start, DateOnly? End, string Number, decimal Quantity);
    public sealed record Arrival(string Code, DateOnly Date, string? Invoice, string Supplier, decimal Quantity, decimal? Value, string Origin,
        int? LineId = null);

    /// <summary>Código sem zeros à esquerda, só para comparar: o cadastro e o relatório guardam o código como vieram.</summary>
    public static string CodeKey(string code) => code.Trim().TrimStart('0') is { Length: > 0 } c ? c : "0";

    /// <summary>Número da nota só com os dígitos, sem zeros à esquerda. Vazio quando não há número.</summary>
    public static string? InvoiceKey(string? number)
    {
        var digits = new string((number ?? "").Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        return digits.Length == 0 ? null : digits;
    }

    public static Dictionary<int, LineProgress> Allocate(IReadOnlyCollection<Demand> demands, IEnumerable<Arrival> arrivals)
    {
        var parts = demands.ToDictionary(d => d.LineId, _ => new List<SolicitationArrival>());
        var byCode = demands.ToLookup(d => CodeKey(d.Code));
        foreach (var group in arrivals.Where(a => a.Quantity > 0).GroupBy(a => CodeKey(a.Code)))
        {
            var lines = byCode[group.Key].OrderBy(d => d.Start).ThenBy(d => d.Number.Length).ThenBy(d => d.Number, StringComparer.Ordinal)
                .ThenBy(d => d.LineId).ToList();
            if (lines.Count == 0) continue;
            var entries = group.Where(a => a.Origin == FromEntry).ToList();
            var checks = group.Where(a => a.Origin == FromCheck && a.LineId is int id && parts.ContainsKey(id)).ToList();
            var registers = group.Where(a => a.Origin == FromRegister).ToList();
            var entryNotes = entries.Select(a => InvoiceKey(a.Invoice)).OfType<string>().ToHashSet();
            // A NF conferida aponta a solicitação; quando o Soul MV já lançou a nota, a quantidade e o valor vêm da entrada.
            var pinned = new Dictionary<string, int>();
            foreach (var check in checks)
                if (InvoiceKey(check.Invoice) is string note && entryNotes.Contains(note)) pinned.TryAdd(note, check.LineId!.Value);
            var checkNotes = checks.Select(a => InvoiceKey(a.Invoice)).OfType<string>().ToHashSet();

            var direct = checks.Where(c => InvoiceKey(c.Invoice) is not string note || !pinned.ContainsKey(note))
                .Concat(entries.Where(e => InvoiceKey(e.Invoice) is string note && pinned.ContainsKey(note))
                    .Select(e => e with { LineId = pinned[InvoiceKey(e.Invoice)!] }));
            foreach (var a in direct) parts[a.LineId!.Value].Add(Part(a, a.Quantity));

            var pool = entries.Where(e => InvoiceKey(e.Invoice) is not string note || !pinned.ContainsKey(note))
                .Concat(registers.Where(r => InvoiceKey(r.Invoice) is not string note || !entryNotes.Contains(note) && !checkNotes.Contains(note)))
                .OrderBy(a => a.Date).ThenBy(a => a.Origin == FromEntry ? 0 : 1).ThenBy(a => a.Invoice, StringComparer.Ordinal);
            foreach (var a in pool)
            {
                var left = a.Quantity;
                foreach (var line in lines)
                {
                    if (left <= 0) break;
                    if (line.Start > a.Date || line.End is DateOnly end && a.Date > end) continue;
                    var room = line.Quantity - parts[line.LineId].Sum(p => p.Quantity);
                    if (room <= 0) continue;
                    var take = Math.Min(room, left);
                    parts[line.LineId].Add(Part(a, take));
                    left -= take;
                }
            }
        }
        return parts.ToDictionary(p => p.Key, p => p.Value.Count == 0 ? LineProgress.None : new LineProgress(p.Value.Sum(a => a.Quantity),
            p.Value.All(a => a.Value != null) ? p.Value.Sum(a => a.Value!.Value) : null, p.Value.Max(a => a.Date),
            p.Value.OrderBy(a => a.Date).ToArray()));
    }

    private static SolicitationArrival Part(Arrival a, decimal quantity) => new(a.Origin, a.Date, a.Invoice?.Trim(), a.Supplier.Trim(), quantity,
        a.Value is decimal v && a.Quantity != 0 ? decimal.Round(v * quantity / a.Quantity, 2) : null);

    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Brasilia).DateTime);

    /// <summary>Carrega as chegadas dos produtos das solicitações e distribui entre os itens.</summary>
    public static async Task<Dictionary<int, LineProgress>> ReadAsync(AppDbContext db, IReadOnlyCollection<PurchaseSolicitation> solicitations,
        CancellationToken ct)
    {
        var demands = solicitations.SelectMany(s => s.Lines.Select(l => new Demand(l.Id, l.Code, s.IssuedOn ?? Day(s.ReadAt),
            s.ClosedAt is DateTimeOffset closed ? Day(closed) : null, s.Number, l.Quantity))).ToList();
        if (demands.Count == 0) return [];
        var keys = demands.Select(d => CodeKey(d.Code)).ToHashSet();
        var items = (await db.Items.AsNoTracking().Select(i => new { i.Id, i.Code }).ToListAsync(ct))
            .Where(i => keys.Contains(CodeKey(i.Code))).ToDictionary(i => i.Id, i => i.Code);
        var ids = items.Keys.ToArray();
        var since = demands.Min(d => d.Start);
        var arrivals = new List<Arrival>();
        if (ids.Length > 0)
        {
            arrivals.AddRange((await db.StockEntries.AsNoTracking()
                    .Where(e => e.DocumentTypeCode == "1" && ids.Contains(e.ItemId) && e.EntryDate >= since)
                    .Select(e => new { e.ItemId, e.EntryDate, e.InvoiceNumber, e.Supplier, e.Quantity, e.TotalValue }).ToListAsync(ct))
                .Select(e => new Arrival(items[e.ItemId], e.EntryDate, e.InvoiceNumber, e.Supplier, e.Quantity, e.TotalValue, FromEntry)));
            arrivals.AddRange((await (from p in db.Set<InvoiceProduct>().AsNoTracking()
                                      join n in db.Danfes.AsNoTracking() on p.DanfeId equals n.Id
                                      where ids.Contains(p.ItemId) && p.ReceivedOn >= since
                                      select new { p.ItemId, p.ReceivedOn, n.DanfeNumber, Supplier = n.Supplier.Name, p.Quantity }).ToListAsync(ct))
                .Select(p => new Arrival(items[p.ItemId], p.ReceivedOn, p.DanfeNumber, p.Supplier, p.Quantity, null, FromRegister)));
        }
        var lineIds = demands.Select(d => d.LineId).ToArray();
        var codes = demands.ToDictionary(d => d.LineId, d => d.Code);
        arrivals.AddRange((await db.Set<SolicitationReceipt>().AsNoTracking()
                .Where(r => r.LineId != null && lineIds.Contains(r.LineId.Value) && r.Counted > 0)
                .Select(r => new { LineId = r.LineId!.Value, r.CheckedAt, r.InvoiceNumber, r.Supplier, r.Counted, r.Value }).ToListAsync(ct))
            .Select(r => new Arrival(codes[r.LineId], Day(r.CheckedAt), r.InvoiceNumber, r.Supplier, r.Counted, r.Value, FromCheck, r.LineId)));
        return Allocate(demands, arrivals);
    }
}
