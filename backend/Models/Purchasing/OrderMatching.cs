using System.Globalization;
using System.Text;

namespace Fiora.Models.Purchasing;

public sealed record OrderRef(int Id, int ItemId, string Supplier, decimal Quantity, DateOnly IssuedOn, DateOnly PromisedOn);
public sealed record EntryRef(long Id, int ItemId, string Supplier, DateOnly Date, decimal Quantity, string? Invoice);
public sealed record Delivery(long EntryId, DateOnly Date, decimal Quantity, string? Invoice);
public enum OrderStatus { Aberta, Parcial, Atrasada, Entregue }
public sealed record OrderProgress(int Id, decimal Received, List<Delivery> Deliveries, DateOnly? CompletedOn, OrderStatus Status,
    int? LeadDays, bool? OnTime, int DaysLate);
public sealed record SupplierLead(string Supplier, int Orders, decimal MeanLead, decimal? Deviation, decimal OnTime, decimal MeanPromised, int Open, int Late);

/// <summary>
/// P7: concilia as OCs com as entradas de compra. Cada entrada vai para a OC mais antiga do mesmo produto e fornecedor,
/// emitida até a data da entrada e ainda com saldo; a sobra passa para a OC seguinte. Entrega parcial soma até completar.
/// </summary>
public static class OrderMatching
{
    private static readonly HashSet<string> Noise = ["LTDA", "ME", "EPP", "EIRELI", "SA", "S", "A", "CIA", "COMERCIO", "COM", "DE", "DA", "DO", "E", "DOS", "DAS"];

    /// <summary>Nome do fornecedor sem acento, pontuação e termos societários, para comparar o digitado com o do MV.</summary>
    public static string Normalize(string supplier)
    {
        var plain = new string(supplier.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant();
        var tokens = new string(plain.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !Noise.Contains(t));
        return string.Join(' ', tokens);
    }

    public static bool SameSupplier(string a, string b)
    {
        var (x, y) = (Normalize(a), Normalize(b));
        return x.Length > 0 && y.Length > 0 && (x == y || x.StartsWith(y + " ") || y.StartsWith(x + " "));
    }

    public static Dictionary<int, OrderProgress> Match(IReadOnlyList<OrderRef> orders, IReadOnlyList<EntryRef> entries, DateOnly today)
    {
        var remaining = orders.ToDictionary(o => o.Id, o => o.Quantity);
        var deliveries = orders.ToDictionary(o => o.Id, _ => new List<Delivery>());
        foreach (var entry in entries.OrderBy(e => e.Date).ThenBy(e => e.Id))
        {
            var left = entry.Quantity;
            foreach (var o in orders.Where(o => o.ItemId == entry.ItemId && o.IssuedOn <= entry.Date && SameSupplier(o.Supplier, entry.Supplier))
                         .OrderBy(o => o.IssuedOn).ThenBy(o => o.Id))
            {
                if (left <= 0) break;
                var take = Math.Min(left, remaining[o.Id]);
                if (take <= 0) continue;
                remaining[o.Id] -= take;
                left -= take;
                deliveries[o.Id].Add(new(entry.Id, entry.Date, take, entry.Invoice));
            }
        }
        return orders.ToDictionary(o => o.Id, o =>
        {
            var received = o.Quantity - remaining[o.Id];
            DateOnly? completed = remaining[o.Id] <= 0 ? deliveries[o.Id].Max(d => d.Date) : null;
            var status = completed != null ? OrderStatus.Entregue : today > o.PromisedOn ? OrderStatus.Atrasada
                : received > 0 ? OrderStatus.Parcial : OrderStatus.Aberta;
            var end = completed ?? today;
            return new OrderProgress(o.Id, received, deliveries[o.Id], completed, status,
                completed is DateOnly c ? c.DayNumber - o.IssuedOn.DayNumber : null, completed is DateOnly d ? d <= o.PromisedOn : null,
                Math.Max(0, end.DayNumber - o.PromisedOn.DayNumber));
        });
    }

    /// <summary>Prazo realizado por fornecedor, só com OCs entregues. Desvio amostral a partir de duas OCs.</summary>
    public static List<SupplierLead> Suppliers(IReadOnlyList<OrderRef> orders, IReadOnlyDictionary<int, OrderProgress> progress) =>
        orders.GroupBy(o => Normalize(o.Supplier)).Where(g => g.Key.Length > 0).Select(g =>
        {
            var done = g.Where(o => progress[o.Id].LeadDays.HasValue).ToList();
            var leads = done.Select(o => (decimal)progress[o.Id].LeadDays!.Value).ToList();
            var mean = leads.Count > 0 ? leads.Average() : 0;
            decimal? deviation = leads.Count > 1 ? (decimal)Math.Sqrt((double)(leads.Sum(l => (l - mean) * (l - mean)) / (leads.Count - 1))) : null;
            var name = g.GroupBy(o => o.Supplier.Trim()).OrderByDescending(n => n.Count()).First().Key;
            return new SupplierLead(name, done.Count, Math.Round(mean, 1), deviation is decimal d ? Math.Round(d, 1) : null,
                done.Count > 0 ? Math.Round((decimal)done.Count(o => progress[o.Id].OnTime == true) / done.Count, 4) : 0,
                done.Count > 0 ? Math.Round((decimal)done.Average(o => o.PromisedOn.DayNumber - o.IssuedOn.DayNumber), 1) : 0,
                g.Count(o => progress[o.Id].Status != OrderStatus.Entregue), g.Count(o => progress[o.Id].Status == OrderStatus.Atrasada));
        }).OrderBy(s => s.Supplier).ToList();
}
