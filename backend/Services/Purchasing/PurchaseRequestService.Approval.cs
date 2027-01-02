using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Situação da sugestão pela SC vinculada a ela. A SC só é feita no Soul MV com a aprovação da gestora, então produto que está
/// na SC está aprovado.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SuggestionStatus>))]
public enum SuggestionStatus
{
    /// <summary>Todos os produtos com compra estão nas SCs vinculadas.</summary>
    Aprovado,
    /// <summary>Gerada há mais de dois dias e ainda com produto fora das SCs.</summary>
    ProdutosPendentes,
    /// <summary>Gerada há até dois dias.</summary>
    AguardandoSc,
}

/// <summary>SC vinculada à sugestão.</summary>
public sealed record LinkedSolicitation(int Id, string Number, DateOnly? IssuedOn);

/// <summary>Saldo válido do produto num estoque. <c>Counts</c> falso: o estoque não entra no saldo usado na sugestão.</summary>
public sealed record ItemStock(string Code, string Name, decimal Quantity, bool Counts);
/// <summary>
/// Entrada com nota do produto. <c>Solicitations</c> são as SCs do comprovante ou, sem ele, as que receberam a entrada no acompanhamento.
/// </summary>
public sealed record ItemEntry(string? EntryCode, string? Invoice, DateOnly Date, decimal Quantity, string Unit, string[] Solicitations);
public sealed record ItemSolicitation(string Number, decimal Pending, DateOnly? Expected);
/// <summary>Estoque, últimas entradas e SCs em aberto de um produto da sugestão, somados pela família.</summary>
public sealed record ItemContext(decimal Stock, ItemStock[] Stocks, ItemEntry[] Entries, decimal Pending, ItemSolicitation[] Solicitations);

public static class SuggestionApproval
{
    public static readonly TimeSpan Wait = TimeSpan.FromDays(2);

    public static SuggestionStatus Status(int approved, int pending, DateTimeOffset created, DateTimeOffset now) =>
        approved > 0 && pending == 0 ? SuggestionStatus.Aprovado
        : pending > 0 && now - created > Wait ? SuggestionStatus.ProdutosPendentes : SuggestionStatus.AguardandoSc;

    /// <summary>O produto, ou um membro da família dele, está nas SCs. <paramref name="keys"/>: códigos das SCs sem zeros à esquerda.</summary>
    public static bool Approved(string code, IReadOnlySet<string> keys, ProductFamilies families) =>
        keys.Count > 0 && families.MembersOf(code).Any(c => keys.Contains(SolicitationProgress.CodeKey(c)));

    /// <summary>
    /// Quantidade sugerida como ela aparece na tela: inteira, ou com uma casa abaixo de 1. É a que já vem preenchida para aprovar;
    /// uma necessidade positiva nunca vira zero.
    /// </summary>
    public static decimal? Shown(decimal? suggested) => suggested is not decimal value ? null
        : value is > 0 and < 0.05m ? 0.1m : decimal.Round(value, Math.Abs(value) < 1 ? 1 : 0, MidpointRounding.AwayFromZero);

    /// <summary>Sugestões geradas antes desse arredondamento guardam o valor exato: sem ajuste, a quantidade é a da tela.</summary>
    public static decimal? Quantity(decimal? suggested, decimal? approved, string? reason) =>
        reason == null && approved == suggested ? Shown(suggested) : approved;
}

public sealed partial class PurchaseRequestService
{
    public const int EntriesShown = 5;

    /// <summary>Códigos, sem zeros à esquerda, dos produtos das SCs vinculadas a cada sugestão.</summary>
    private static async Task<ILookup<Guid, string>> ApprovedKeysAsync(AppDbContext db, Guid? id) =>
        (await (from r in db.Set<PurchaseRequestSolicitation>().AsNoTracking()
                join l in db.Set<PurchaseSolicitationLine>().AsNoTracking() on r.SolicitationId equals l.SolicitationId
                where id == null || r.RequestId == id
                select new { r.RequestId, l.Code }).ToListAsync())
            .ToLookup(l => l.RequestId, l => SolicitationProgress.CodeKey(l.Code));

    /// <summary>Vincula SCs já guardadas, pelo número. Vale também para a sugestão com a revisão concluída; repetir não duplica.</summary>
    public async Task LinkAsync(Guid id, IReadOnlyCollection<string> numbers, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var ids = await db.Set<PurchaseSolicitation>().Where(s => numbers.Contains(s.Number)).Select(s => s.Id).ToListAsync(ct);
        var linked = await db.Set<PurchaseRequestSolicitation>().Where(s => s.RequestId == id).Select(s => s.SolicitationId).ToListAsync(ct);
        db.AddRange(ids.Except(linked).Select(s => new PurchaseRequestSolicitation { RequestId = id, SolicitationId = s }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Desfaz o vínculo. A SC continua guardada.</summary>
    public async Task UnlinkAsync(Guid id, int solicitation, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.RemoveRange(await db.Set<PurchaseRequestSolicitation>().Where(s => s.RequestId == id && s.SolicitationId == solicitation).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Apaga a sugestão com os produtos, os cálculos e os vínculos dela. As SCs, as entradas e o acompanhamento não dependem da
    /// sugestão e ficam como estão. Falso quando ela não existe.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Set<PurchaseRequest>().Where(r => r.Id == id).ExecuteDeleteAsync(ct) > 0;
    }

    /// <summary>Situação atual do produto para decidir a quantidade. Nulo quando ele não está na sugestão.</summary>
    public async Task<ItemContext?> ContextAsync(Guid id, int item, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Set<PurchaseLine>().AnyAsync(l => l.RequestId == id && l.ItemId == item, ct)) return null;
        return await ContextAsync(db, item, ReportCalendar.Today(clock), ct);
    }

    public static async Task<ItemContext> ContextAsync(AppDbContext db, int item, DateOnly today, CancellationToken ct)
    {
        var members = (await ProductFamilies.LoadAsync(db, ct)).MembersOf(item).ToArray();
        var scope = await ScopeAsync(db);
        var day = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var stocks = (await db.StockBalances.AsNoTracking().Where(b => members.Contains(b.ItemId) && b.Quantity > 0 && b.Batch.Validity >= day)
                .Select(b => new { b.Location.Code, b.Location.Name, b.Quantity }).ToListAsync(ct))
            .GroupBy(b => (b.Code, b.Name)).Select(g => new ItemStock(g.Key.Code, g.Key.Name, g.Sum(b => b.Quantity), scope.Counts(g.Key.Code)))
            .OrderByDescending(s => s.Quantity).ThenBy(s => s.Code, StringComparer.Ordinal).ToArray();

        // Só as SCs com o produto: as chegadas são distribuídas por código, então o resultado é o mesmo do acompanhamento.
        var keys = (await db.Items.AsNoTracking().Where(i => members.Contains(i.Id)).Select(i => i.Code).ToListAsync(ct))
            .Select(SolicitationProgress.CodeKey).ToArray();
        var rows = await db.Set<PurchaseSolicitation>().AsNoTracking().Where(s => s.Lines.Any(l => keys.Contains(l.Code.Trim().TrimStart('0'))))
            .Include(s => s.Lines.Where(l => keys.Contains(l.Code.Trim().TrimStart('0')))).ToListAsync(ct);
        var states = await SolicitationDelivery.ReadAsync(db, rows, ct);
        var open = OpenSolicitations.Select(rows, states, today).GroupBy(l => l.Number)
            .Select(g => new ItemSolicitation(g.Key, g.Sum(l => l.Missing), g.Min(l => l.Expected))).ToArray();
        var received = (from s in rows from l in s.Lines from a in states[l.Id].Progress.Arrivals select (Note: SolicitationProgress.InvoiceKey(a.Invoice), s.Number))
            .Where(a => a.Note != null).ToLookup(a => a.Note!, a => a.Number);

        var entries = await db.StockEntries.AsNoTracking().Where(e => members.Contains(e.ItemId) && e.DocumentTypeCode == "1")
            .OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.Id).Take(EntriesShown)
            .Select(e => new { e.InvoiceNumber, e.EntryDate, e.Quantity, e.Unit }).ToListAsync(ct);
        var notes = entries.Select(e => SolicitationProgress.InvoiceKey(e.InvoiceNumber)).OfType<string>().Distinct().ToArray();
        var registered = (await db.Set<InvoiceEntry>().AsNoTracking().Where(e => notes.Contains(e.InvoiceNumber)).ToListAsync(ct)).ToLookup(e => e.InvoiceNumber);
        return new(stocks.Sum(s => s.Quantity), stocks, entries.Select(e =>
        {
            var note = SolicitationProgress.InvoiceKey(e.InvoiceNumber) ?? "";
            var proof = registered[note].ToList();
            return new ItemEntry(proof.Select(p => p.EntryCode).OfType<string>().FirstOrDefault(), e.InvoiceNumber?.Trim(), e.EntryDate, e.Quantity, e.Unit,
                (proof.Count > 0 ? proof.Select(p => p.SolicitationNumber).OfType<string>() : received[note]).Distinct().ToArray());
        }).ToArray(), open.Sum(s => s.Pending), open);
    }
}
