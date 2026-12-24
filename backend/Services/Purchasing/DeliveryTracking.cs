using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Tracking;

namespace Fiora.Services.Purchasing;

// Acompanhamento de Entregas (docs/acompanhamento-entregas.md): uma linha por item de SC, com o prazo combinado, a situação e as notas.

public sealed record DeliveryRow(
    [property: Required] int SolicitationId,
    [property: Required] int LineId,
    [property: Required] string Number,
    [property: Required] DateOnly IssuedOn,
    [property: Required] string Destination,
    [property: Required] string Code,
    [property: Required] string Description,
    [property: Required] string Unit,
    [property: Required] decimal Requested,
    [property: Required] decimal Received,
    [property: Required] decimal Missing,
    [property: Required] DeliveryStatus Status,
    /// <summary>Situação marcada à mão. Vazia: a situação sai das notas.</summary>
    DeliveryStatus? Marked,
    DateOnly? Expected,
    /// <summary>"Comprador" ou "Cotação": de onde veio a data prevista.</summary>
    string? ExpectedFrom,
    /// <summary>Data máxima impressa na SC.</summary>
    DateOnly? Deadline,
    /// <summary>Dias depois da data prevista (sem ela, da máxima) com saldo em aberto. Zero: no prazo.</summary>
    [property: Required] int DaysLate,
    string? Supplier,
    string? SupplierFrom,
    string? Note,
    string? ChangedBy,
    DateTimeOffset? ChangedAt,
    [property: Required] int Version,
    [property: Required] SolicitationArrival[] Arrivals,
    /// <summary>Entradas do mesmo produto por outro fornecedor, que não contam para esta SC.</summary>
    [property: Required] SolicitationArrival[] Others,
    [property: Required] string[] Quotations,
    [property: Required] bool Closed);

public sealed record DeliveryOverview(
    [property: Required] DateOnly Today,
    [property: Required] DateOnly From,
    [property: Required] DateOnly To,
    [property: Required] bool Editable,
    [property: Required] DeliveryRow[] Rows);

/// <summary>Anotação do comprador. Os campos vazios voltam para a cotação ou para o cálculo pelas notas.</summary>
public sealed record DeliveryInput(
    [Required] int SolicitationId,
    [Required, StringLength(20)] string Code,
    [Required(AllowEmptyStrings = true), StringLength(60)] string Unit,
    [Required, Range(0, int.MaxValue)] int Version,
    DateOnly? Expected,
    DeliveryStatus? Status,
    [StringLength(255)] string? Supplier,
    [StringLength(300)] string? Note);

public sealed record DeliveryChange(
    [property: Required] int Version,
    [property: Required] string By,
    [property: Required] DateTimeOffset At,
    DateOnly? Expected,
    DeliveryStatus? Status,
    string? Supplier,
    string? Note);

public sealed class DeliveryTracking(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private DateOnly Today => SolicitationProgress.Day(clock.GetUtcNow());

    /// <summary>Itens das SCs emitidas no período (máximo de 3 meses), dos mais atrasados para os que ainda têm prazo.</summary>
    public async Task<DeliveryOverview> ReadAsync(DateOnly? from, DateOnly? to, bool editable, CancellationToken ct)
    {
        var (start, end) = PurchaseSolicitationService.Period(from, to, Today);
        await using var db = await factory.CreateDbContextAsync(ct);
        return new(Today, start, end, editable, await RowsAsync(db, s => s.IssuedOn >= start && s.IssuedOn <= end, ct));
    }

    private sealed record Source(PurchaseSolicitation Row, DateOnly IssuedOn);

    private async Task<DeliveryRow[]> RowsAsync(AppDbContext db, Func<Source, bool> shown, CancellationToken ct)
    {
        var (rows, states) = await OpenSolicitations.LoadAsync(db, ct);
        var links = (await db.Set<SolicitationQuotation>().AsNoTracking().OrderBy(q => q.LinkedAt).ThenBy(q => q.Id)
            .Select(q => new { q.SolicitationId, q.Quotation }).ToListAsync(ct)).ToLookup(q => q.SolicitationId, q => q.Quotation);
        var today = Today;
        return rows.Select(r => new Source(r, r.IssuedOn ?? SolicitationProgress.Day(r.ReadAt))).Where(shown)
            .SelectMany(s => s.Row.Lines.Select(l => Row(s, l, states[l.Id], links[s.Row.Id].Prepend(s.Row.Quotation).OfType<string>().Distinct().ToArray(), today)))
            .OrderByDescending(r => r.DaysLate).ThenBy(r => r.Missing == 0 && r.Status != DeliveryStatus.AConfirmar)
            .ThenBy(r => r.Expected ?? r.Deadline ?? DateOnly.MaxValue).ThenByDescending(r => r.IssuedOn).ThenBy(r => r.Description, StringComparer.Ordinal)
            .ThenBy(r => r.LineId).ToArray();
    }

    private static DeliveryRow Row(Source s, PurchaseSolicitationLine l, LineState state, string[] quotations, DateOnly today)
    {
        var due = state.Terms.Expected ?? s.Row.Deadline;
        return new(s.Row.Id, l.Id, s.Row.Number, s.IssuedOn, PurchaseSolicitationService.Destination(s.Row.RequesterCode, s.Row.Requester),
            l.Code, l.Description, l.Unit, l.Quantity, state.Received, state.Missing, state.Status, state.Terms.Manual, state.Terms.Expected,
            state.Terms.ExpectedFrom, s.Row.Deadline, state.Missing > 0 && due is DateOnly d && today > d ? today.DayNumber - d.DayNumber : 0,
            state.Terms.Supplier, state.Terms.SupplierFrom, state.Terms.Note, state.Terms.ChangedBy, state.Terms.ChangedAt, state.Terms.Version,
            state.Progress.Arrivals, state.Progress.Others, quotations, state.Closed);
    }

    /// <summary>
    /// Guarda a anotação como uma versão nova, com quem fez e quando. Se outra pessoa mudou o item depois que a tela abriu, recusa
    /// para ninguém apagar o que o outro escreveu. Sem mudança, nada é gravado.
    /// </summary>
    public async Task<DeliveryRow> SaveAsync(DeliveryInput input, string by, CancellationToken ct)
    {
        if (input.Status == DeliveryStatus.AConfirmar) throw new TrackingException("Escolha Pendente, Entrega parcial, Recebido ou Cancelado.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines).SingleOrDefaultAsync(s => s.Id == input.SolicitationId, ct);
        if (row?.Lines.FirstOrDefault(l => l.Code == input.Code && l.Unit == input.Unit) is not { } line)
            throw new TrackingException("Este item não está mais na SC. Atualize a lista.", 404);
        if (row.ClosedAt != null) throw new TrackingException($"A SC {row.Number} está encerrada. Reabra a SC para alterar a entrega.", 409);
        var issued = row.IssuedOn ?? SolicitationProgress.Day(row.ReadAt);
        if (input.Expected < issued) throw new TrackingException($"A data prevista não pode vir antes da emissão da SC ({issued:dd/MM/yyyy}).");
        if (input.Expected > issued.AddYears(1)) throw new TrackingException("A data prevista passa de um ano da emissão da SC. Confira o ano.");
        var last = await db.Set<SolicitationItemUpdate>().AsNoTracking()
            .Where(u => u.SolicitationId == row.Id && u.Code == line.Code && u.Unit == line.Unit).OrderByDescending(u => u.Version).FirstOrDefaultAsync(ct);
        if ((last?.Version ?? 0) != input.Version) throw Conflict();
        var (supplier, note) = (Clean(input.Supplier), Clean(input.Note));
        if (input.Expected != last?.Expected || input.Status != last?.Status || supplier != last?.Supplier || note != last?.Note)
        {
            db.Add(new SolicitationItemUpdate
            {
                SolicitationId = row.Id, Code = line.Code, Unit = line.Unit, Version = input.Version + 1, Expected = input.Expected, Status = input.Status,
                Supplier = supplier, Note = note, CreatedBy = by.Length > 256 ? by[..256] : by, CreatedAt = clock.GetUtcNow(),
            });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { throw Conflict(); }
        }
        return (await RowsAsync(db, s => s.Row.Id == row.Id, ct)).Single(r => r.LineId == line.Id);
    }

    private static TrackingException Conflict() => new("Outra pessoa acabou de alterar este item. A lista foi atualizada: confira e salve de novo.", 409);
    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Histórico do item, da alteração mais recente para a mais antiga. Nulo quando o item está fora do acesso.</summary>
    public async Task<DeliveryChange[]?> HistoryAsync(int solicitationId, string code, string unit, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!db.Access.All && !db.Access.ItemKeys.Contains(SolicitationProgress.CodeKey(code))) return null;
        return await db.Set<SolicitationItemUpdate>().AsNoTracking().Where(u => u.SolicitationId == solicitationId && u.Code == code && u.Unit == unit)
            .OrderByDescending(u => u.Version).Select(u => new DeliveryChange(u.Version, u.CreatedBy, u.CreatedAt, u.Expected, u.Status, u.Supplier, u.Note))
            .ToArrayAsync(ct);
    }
}
