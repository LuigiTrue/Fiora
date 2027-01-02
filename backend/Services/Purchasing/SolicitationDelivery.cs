using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Purchasing;

/// <summary>
/// O combinado sobre a entrega de um item: data prevista e fornecedor (digitados ou da cotação), a situação marcada à mão e a
/// última alteração. <c>ConfirmedOn</c> é o dia em que a cotação foi confirmada com o fornecedor.
/// </summary>
public sealed record LineTerms(DateOnly? Expected, string? ExpectedFrom, string? Supplier, string? SupplierFrom, DateOnly? ConfirmedOn,
    DeliveryStatus? Manual, string? Note, string? ChangedBy, DateTimeOffset? ChangedAt, int Version)
{
    public const string FromBuyer = "Comprador", FromQuotation = "Cotação";
    public static readonly LineTerms None = new(null, null, null, null, null, null, null, null, null, 0);
}

/// <summary>
/// Situação de um item da SC. Cancelado e Recebido marcados à mão são definitivos. Nos outros casos vale o que as notas dizem:
/// nada chegou, chegou parte, chegou tudo (Recebido) ou chegou tudo sem ligação com a cotação e o fornecedor (A confirmar).
/// </summary>
public sealed record LineState(decimal Requested, LineProgress Progress, LineTerms Terms, bool Closed)
{
    public decimal Received => Progress.Received;
    private decimal Short => Math.Max(0, Requested - Received);

    public DeliveryStatus Status => Terms.Manual is DeliveryStatus.Cancelado or DeliveryStatus.Recebido ? Terms.Manual.Value
        : Short > 0 ? Closed ? DeliveryStatus.Cancelado
            : Terms.Manual == DeliveryStatus.EntregaParcial || Received > 0 ? DeliveryStatus.EntregaParcial : DeliveryStatus.Pendente
        : Progress.Confirmed >= Requested ? DeliveryStatus.Recebido : DeliveryStatus.AConfirmar;

    /// <summary>O que ainda se espera receber: zero no cancelado e no recebido.</summary>
    public decimal Missing => Status is DeliveryStatus.Cancelado or DeliveryStatus.Recebido ? 0 : Short;
}

/// <summary>Junta SC, cotação, anotações do comprador e chegadas. É a única porta para o saldo das SCs em todas as telas.</summary>
public static class SolicitationDelivery
{
    private sealed record Key(int SolicitationId, string Code, string Unit);

    public static async Task<Dictionary<int, LineState>> ReadAsync(AppDbContext db, IReadOnlyCollection<PurchaseSolicitation> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(r => r.Id).ToArray();
        var updates = (await db.Set<SolicitationItemUpdate>().AsNoTracking().Where(u => ids.Contains(u.SolicitationId)).ToListAsync(ct))
            .GroupBy(u => new Key(u.SolicitationId, u.Code, u.Unit)).ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.Version).ToList());
        var links = (await db.Set<SolicitationQuotation>().AsNoTracking().Where(q => ids.Contains(q.SolicitationId))
            .Select(q => new { q.SolicitationId, q.Quotation }).ToListAsync(ct)).ToLookup(q => q.SolicitationId, q => q.Quotation);
        var reports = await db.Set<QuotationReport>().AsNoTracking().Include(r => r.Offers).ToListAsync(ct);
        var byNumber = reports.Where(r => r.SolicitationNumber != null).ToLookup(r => r.SolicitationNumber!);
        var byQuotation = reports.Where(r => r.SolicitationNumber == null).ToDictionary(r => r.Quotation);

        var demands = new List<SolicitationProgress.Demand>();
        var terms = new Dictionary<int, LineTerms>();
        foreach (var row in rows)
        {
            var quotations = links[row.Id].Append(row.Quotation).OfType<string>().ToHashSet();
            // O título da cotação diz de que SC ela é; sem o número, vale a pasta em que a SC foi encontrada.
            var offers = byNumber[row.Number].Concat(quotations.Where(byQuotation.ContainsKey).Select(q => byQuotation[q]))
                .SelectMany(r => r.Offers).ToLookup(o => SolicitationProgress.CodeKey(o.Code));
            var quoted = quotations.Count > 0 || offers.Count > 0;
            foreach (var line in row.Lines)
            {
                var history = updates.GetValueOrDefault(new Key(row.Id, line.Code, line.Unit)) ?? [];
                var known = offers[SolicitationProgress.CodeKey(line.Code)].ToList();
                terms[line.Id] = Terms(history.FirstOrDefault(), known);
                // A situação marcada vale desde o dia em que foi marcada, mesmo que a pessoa volte só para mudar a observação.
                var since = history.TakeWhile(u => u.Status == history[0].Status).LastOrDefault();
                DateOnly? marked = since == null ? null : SolicitationProgress.Day(since.CreatedAt);
                DateOnly? closed = row.ClosedAt is DateTimeOffset at ? SolicitationProgress.Day(at) : null;
                demands.Add(new(line.Id, line.Code, row.IssuedOn ?? SolicitationProgress.Day(row.ReadAt),
                    since?.Status == DeliveryStatus.Cancelado && (closed == null || marked < closed) ? marked : closed, row.Number, line.Quantity,
                    history.FirstOrDefault()?.Supplier is { } typed ? [typed] : known.Select(o => o.Supplier).OfType<string>().Distinct().ToArray(),
                    quoted, since?.Status == DeliveryStatus.Pendente ? marked : null));
            }
        }
        var progress = SolicitationProgress.Allocate(demands, await ArrivalsAsync(db, demands, ct));
        return rows.SelectMany(r => r.Lines.Select(l => (Row: r, Line: l))).ToDictionary(x => x.Line.Id,
            x => new LineState(x.Line.Quantity, progress[x.Line.Id], terms[x.Line.Id], x.Row.ClosedAt != null));
    }

    /// <summary>O digitado vale mais que a cotação, campo a campo. Com mais de um fornecedor confirmado, a data é a do último a entregar.</summary>
    private static LineTerms Terms(SolicitationItemUpdate? update, List<QuotationOffer> offers)
    {
        var quoted = offers.Where(o => o.ConfirmedOn != null && o.TermDays != null).Select(o => (DateOnly?)o.ConfirmedOn!.Value.AddDays(o.TermDays!.Value)).Max();
        var names = offers.Select(o => o.Supplier).OfType<string>().Distinct().ToArray();
        var expected = update?.Expected ?? quoted;
        var supplier = update?.Supplier ?? (names.Length > 0 ? string.Join(" / ", names) : null);
        return new(expected, expected == null ? null : update?.Expected != null ? LineTerms.FromBuyer : LineTerms.FromQuotation,
            supplier, supplier == null ? null : update?.Supplier != null ? LineTerms.FromBuyer : LineTerms.FromQuotation,
            offers.Max(o => o.ConfirmedOn), update?.Status, update?.Note, update?.CreatedBy, update?.CreatedAt, update?.Version ?? 0);
    }

    /// <summary>Carrega as chegadas dos produtos das SCs, de todas as fontes.</summary>
    private static async Task<List<SolicitationProgress.Arrival>> ArrivalsAsync(AppDbContext db, List<SolicitationProgress.Demand> demands, CancellationToken ct)
    {
        var arrivals = new List<SolicitationProgress.Arrival>();
        if (demands.Count == 0) return arrivals;
        var byKey = demands.ToLookup(d => SolicitationProgress.CodeKey(d.Code));
        var items = (await db.Items.AsNoTracking().Select(i => new { i.Id, i.Code }).ToListAsync(ct))
            .Where(i => byKey.Contains(SolicitationProgress.CodeKey(i.Code))).ToDictionary(i => i.Id, i => i.Code);
        var ids = items.Keys.ToArray();
        var since = demands.Min(d => d.Start);
        if (ids.Length > 0)
        {
            arrivals.AddRange((await db.StockEntries.AsNoTracking()
                    .Where(e => e.DocumentTypeCode == "1" && ids.Contains(e.ItemId) && e.EntryDate >= since)
                    .Select(e => new { e.ItemId, e.EntryDate, e.InvoiceNumber, e.Supplier, e.Quantity, e.TotalValue }).ToListAsync(ct))
                .Select(e => new SolicitationProgress.Arrival(items[e.ItemId], e.EntryDate, e.InvoiceNumber, e.Supplier, e.Quantity, e.TotalValue,
                    SolicitationProgress.FromEntry)));
            arrivals.AddRange((await (from p in db.Set<InvoiceProduct>().AsNoTracking()
                                      join n in db.Danfes.AsNoTracking() on p.DanfeId equals n.Id
                                      where ids.Contains(p.ItemId) && p.ReceivedOn >= since
                                      select new { p.ItemId, p.ReceivedOn, n.DanfeNumber, Supplier = n.Supplier.Name, p.Quantity, p.OrderNumber }).ToListAsync(ct))
                .Select(p => new SolicitationProgress.Arrival(items[p.ItemId], p.ReceivedOn, p.DanfeNumber, p.Supplier, p.Quantity, null,
                    SolicitationProgress.FromRegister, Pointed(p.OrderNumber, byKey[SolicitationProgress.CodeKey(items[p.ItemId])]))));
        }
        var lines = demands.ToDictionary(d => d.LineId, d => d.Code);
        var lineIds = lines.Keys.ToArray();
        arrivals.AddRange((await db.Set<SolicitationReceipt>().AsNoTracking()
                .Where(r => r.LineId != null && lineIds.Contains(r.LineId.Value) && r.Counted > 0)
                .Select(r => new { LineId = r.LineId!.Value, r.CheckedAt, r.InvoiceNumber, r.Supplier, r.Counted, r.Value }).ToListAsync(ct))
            .Select(r => new SolicitationProgress.Arrival(lines[r.LineId], SolicitationProgress.Day(r.CheckedAt), r.InvoiceNumber, r.Supplier, r.Counted,
                r.Value, SolicitationProgress.FromCheck, r.LineId)));
        var declared = await InvoiceEntryService.ByInvoiceAsync(db, ct);
        return declared.Count == 0 ? arrivals : arrivals.Select(a => SolicitationProgress.InvoiceKey(a.Invoice) is { } note
            && declared.TryGetValue(note, out var numbers) ? a with { Declared = numbers } : a).ToList();
    }

    /// <summary>Item da SC cujo número foi digitado no Registro de Produtos do card da NF.</summary>
    private static int? Pointed(string? number, IEnumerable<SolicitationProgress.Demand> lines) => SolicitationNumber(number) is { } key
        ? lines.FirstOrDefault(l => l.Number == key)?.LineId : null;

    /// <summary>Número da SC como é guardado: só dígitos, sem zeros à esquerda. Vazio quando o texto não é um número.</summary>
    public static string? SolicitationNumber(string? typed) => typed?.Trim() is { Length: > 0 } text && text.All(char.IsAsciiDigit)
        && text.TrimStart('0') is { Length: > 0 } digits ? digits : null;

    /// <summary>
    /// Desvio, em dias, entre a confirmação da cotação e a chegada que completou o item, por fornecedor. Precisa de três entregas
    /// completas e confirmadas; com menos, não há desvio. Entra na proteção da sugestão de compra.
    /// </summary>
    public static Func<string, decimal?> LeadDeviation(IEnumerable<LineState> states)
    {
        var leads = states.Where(s => s.Status == DeliveryStatus.Recebido && s.Terms.Supplier != null && s.Terms.ConfirmedOn is DateOnly on
                && s.Progress.Last is DateOnly last && last >= on && s.Received >= s.Requested)
            .Select(s => (s.Terms.Supplier, Days: (decimal)(s.Progress.Last!.Value.DayNumber - s.Terms.ConfirmedOn!.Value.DayNumber))).ToList();
        return supplier =>
        {
            var days = leads.Where(l => SupplierNames.Same(l.Supplier!, supplier)).Select(l => l.Days).ToList();
            if (days.Count < 3) return null;
            var mean = days.Average();
            return Math.Round((decimal)Math.Sqrt((double)(days.Sum(d => (d - mean) * (d - mean)) / (days.Count - 1))), 1);
        };
    }
}
