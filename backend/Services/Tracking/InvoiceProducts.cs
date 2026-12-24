using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Tracking;

public sealed record InvoiceProductInput([Required] int ItemId, [Required] decimal Quantity,
    [Required] DateOnly ReceivedOn, string? Solicitation);
public sealed record InvoiceProductView([property: Required] int Id, [property: Required] int ItemId,
    [property: Required] string Code, [property: Required] string Name, [property: Required] string Unit,
    [property: Required] decimal Quantity, [property: Required] DateOnly ReceivedOn, string? Solicitation,
    int? SolicitationId, string? SolicitationSupplier, decimal? SolicitationQuantity, DateOnly? Expected,
    [property: Required] string CreatedBy, [property: Required] DateTimeOffset CreatedAt);
public sealed record InvoiceProductList([property: Required] DateOnly Today, DateOnly? Issued, [property: Required] InvoiceProductView[] Rows);
/// <summary>SC com o produto, para escolher a que a nota atende. Sem <c>Missing</c>, já foi toda recebida.</summary>
public sealed record SolicitationOption([property: Required] int Id, [property: Required] string Number, string? Supplier,
    [property: Required] decimal Quantity, [property: Required] decimal Missing, [property: Required] DateOnly IssuedOn, DateOnly? Expected);

/// <summary>
/// Produto que já chegou numa NF do acompanhamento, com a entrada no sistema ainda pendente. <c>ItemId</c> é o mestre da família,
/// como nas listas de estoque; código, nome e unidade são do produto registrado na nota.
/// </summary>
public sealed record AwaitingEntry([property: Required] int ItemId, [property: Required] string Code, [property: Required] string Name,
    [property: Required] string Unit, [property: Required] string Invoice, [property: Required] string Supplier,
    [property: Required] decimal Quantity, [property: Required] DateOnly ReceivedOn);
/// <summary><c>ReadAt</c> é a última leitura completa do Trello, de onde vem a pendência.</summary>
public sealed record AwaitingEntryList(DateTimeOffset? ReadAt, [property: Required] AwaitingEntry[] Rows);

/// <summary>
/// Registro de Produtos do card da NF: o que chegou na nota, quanto e por qual SC. O número da SC diz ao Acompanhamento de
/// Entregas a que item a nota pertence. A ligação é pelo número e pelo produto, sem chave estrangeira, porque a SC pode ainda
/// não ter sido lida do Drive.
/// </summary>
public sealed class InvoiceProducts(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);
    private static TrackingException Missing() => new("Nota não encontrada.", 404);

    public async Task<InvoiceProductList> ReadAsync(int danfeId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var note = await db.Danfes.Where(n => n.Id == danfeId).Select(n => new { n.Issued }).SingleOrDefaultAsync(ct) ?? throw Missing();
        var rows = await (from p in db.Set<InvoiceProduct>().AsNoTracking()
                          join i in db.Items on p.ItemId equals i.Id
                          where p.DanfeId == danfeId
                          orderby p.CreatedAt, p.Id
                          select new { Product = p, i.Code, i.Name, i.Unit }).ToListAsync(ct);
        var numbers = rows.Select(r => r.Product.OrderNumber).OfType<string>().Distinct().ToArray();
        var (solicitations, states) = numbers.Length == 0 ? ([], []) : await LoadAsync(db, s => numbers.Contains(s.Number), ct);
        return new(Today, note.Issued, rows.Select(r =>
        {
            var p = r.Product;
            var key = SolicitationProgress.CodeKey(r.Code);
            var solicitation = solicitations.FirstOrDefault(s => s.Number == p.OrderNumber && s.Lines.Any(l => SolicitationProgress.CodeKey(l.Code) == key));
            var line = solicitation?.Lines.First(l => SolicitationProgress.CodeKey(l.Code) == key);
            var terms = line == null ? null : states[line.Id].Terms;
            return new InvoiceProductView(p.Id, p.ItemId, r.Code, r.Name, r.Unit, p.Quantity, p.ReceivedOn, p.OrderNumber,
                solicitation?.Id, terms?.Supplier, line?.Quantity, terms?.Expected, p.CreatedBy, p.CreatedAt);
        }).ToArray());
    }

    /// <summary>As chegadas são distribuídas sobre todas as SCs, então o saldo é calculado com todas e só depois filtrado.</summary>
    private static async Task<(List<PurchaseSolicitation> Rows, Dictionary<int, LineState> States)> LoadAsync(AppDbContext db,
        Func<PurchaseSolicitation, bool> shown, CancellationToken ct)
    {
        var (rows, states) = await OpenSolicitations.LoadAsync(db, ct);
        return (rows.Where(shown).ToList(), states);
    }

    /// <summary>SCs do produto emitidas nos últimos 12 meses: as que ainda esperam entrega primeiro, depois as mais novas.</summary>
    public async Task<SolicitationOption[]> SolicitationsAsync(int itemId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.Items.Where(i => i.Id == itemId).Select(i => i.Code).SingleOrDefaultAsync(ct) is not { } code)
            throw new TrackingException("Produto não encontrado.", 404);
        var (key, since) = (SolicitationProgress.CodeKey(code), Today.AddMonths(-12));
        var (rows, states) = await LoadAsync(db, s => s.ClosedAt == null && (s.IssuedOn ?? SolicitationProgress.Day(s.ReadAt)) >= since, ct);
        return rows.SelectMany(s => s.Lines.Where(l => SolicitationProgress.CodeKey(l.Code) == key && states[l.Id].Status != DeliveryStatus.Cancelado)
                .Select(l => new SolicitationOption(s.Id, s.Number, states[l.Id].Terms.Supplier, l.Quantity, states[l.Id].Missing,
                    s.IssuedOn ?? SolicitationProgress.Day(s.ReadAt), states[l.Id].Terms.Expected)))
            .OrderBy(o => o.Missing == 0).ThenByDescending(o => o.IssuedOn).ThenByDescending(o => o.Id).ToArray();
    }

    /// <summary>
    /// Produtos registrados nas notas do acompanhamento que têm a entrada no sistema pendente no checklist do cartão. Só informa:
    /// o saldo e os cálculos de estoque não mudam. Um produto aparece uma vez por nota, com a soma das SCs.
    /// </summary>
    public async Task<AwaitingEntryList> AwaitingEntryAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var settings = await db.Set<InvoiceSettings>().AsNoTracking().SingleOrDefaultAsync(ct) ?? new();
        var rows = await (from n in TrackingDashboard.Listed(db, settings)
                          where n.Operation != TrelloFlow.Paid && n.Operation != TrelloFlow.Analysis
                          from issue in n.Issues
                          where issue.Kind == InvoiceRules.Checklist && issue.State != InvoiceRules.Closed
                          join p in db.Set<InvoiceProduct>().AsNoTracking() on n.Id equals p.DanfeId
                          join i in db.Items on p.ItemId equals i.Id
                          select new { n.Id, n.DanfeNumber, Supplier = n.Supplier.Name, issue.Evidence, p.ItemId, i.Code, i.Name, i.Unit, p.Quantity, p.ReceivedOn })
            .ToListAsync(ct);
        var families = await ProductFamilies.LoadAsync(db, ct);
        return new(settings.Success, rows.Where(r => InvoiceRules.AwaitsEntry(r.Evidence)).GroupBy(r => (r.Id, r.ItemId))
            .Select(g => (First: g.First(), Quantity: g.Sum(r => r.Quantity), Last: g.Max(r => r.ReceivedOn)))
            .Select(g => new AwaitingEntry(families.MasterOf(g.First.ItemId), g.First.Code, g.First.Name, g.First.Unit, g.First.DanfeNumber,
                g.First.Supplier, g.Quantity, g.Last))
            .OrderBy(r => r.ReceivedOn).ThenBy(r => r.Invoice, StringComparer.Ordinal).ThenBy(r => r.Code, StringComparer.Ordinal).ToArray());
    }

    public async Task<InvoiceProductList> AddAsync(int danfeId, InvoiceProductInput input, string by, CancellationToken ct)
    {
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            if (!await db.Danfes.AnyAsync(n => n.Id == danfeId, ct)) throw Missing();
            if (!await db.Items.AnyAsync(i => i.Id == input.ItemId, ct)) throw new TrackingException("Produto não encontrado. Escolha o produto na busca.", 404);
            if (input.Quantity <= 0) throw new TrackingException("Informe a quantidade recebida, maior que zero.");
            if (decimal.Round(input.Quantity, 3) != input.Quantity) throw new TrackingException("Use no máximo três casas decimais na quantidade.");
            if (input.ReceivedOn > Today) throw new TrackingException("A data de recebimento não pode estar no futuro.");
            var number = SolicitationDelivery.SolicitationNumber(input.Solicitation);
            if (number == null && !string.IsNullOrWhiteSpace(input.Solicitation) || number?.Length > 20)
                throw new TrackingException("Digite só os números da SC, como no Soul MV.");
            db.Add(new InvoiceProduct
            {
                DanfeId = danfeId, ItemId = input.ItemId, Quantity = input.Quantity, ReceivedOn = input.ReceivedOn,
                OrderNumber = number, CreatedBy = by, CreatedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(ct);
        }
        return await ReadAsync(danfeId, ct);
    }

    public async Task<InvoiceProductList> RemoveAsync(int danfeId, int productId, CancellationToken ct)
    {
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            if (!await db.Danfes.AnyAsync(n => n.Id == danfeId, ct)) throw Missing();
            var removed = await db.Set<InvoiceProduct>().Where(p => p.Id == productId && p.DanfeId == danfeId).ExecuteDeleteAsync(ct);
            if (removed == 0) throw new TrackingException("Este registro já tinha sido removido. A lista foi atualizada.", 404);
        }
        return await ReadAsync(danfeId, ct);
    }
}
