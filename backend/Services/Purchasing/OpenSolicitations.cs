using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Item de SC aberta: ainda falta receber <c>Missing</c>. <c>Expected</c> é a data prevista (da cotação ou digitada) e fica vazia
/// até alguém informar; <c>Deadline</c> é a data máxima do relatório do Soul MV.
/// </summary>
public sealed record OpenSolicitationLine(int SolicitationId, int LineId, string Number, DateOnly IssuedOn, DateOnly? Expected, DateOnly? Deadline,
    string Code, decimal Requested, decimal Received, decimal Missing, string? Supplier)
{
    /// <summary>Data que vale para dizer se atrasou: a prevista ou, sem ela, a máxima da SC.</summary>
    public DateOnly? Due => Expected ?? Deadline;
    public bool Late(DateOnly today) => Due < today;
}

/// <summary>
/// Regra única de "SC aberta": emitida nos últimos 3 meses, não encerrada, item não cancelado e com saldo a receber. SC mais
/// antiga fica de fora porque, quando o fornecedor não entrega, o setor abre outra e a primeira nunca recebe entrada.
/// </summary>
public static class OpenSolicitations
{
    public const int WindowMonths = 3;

    public static DateOnly Since(DateOnly today) => today.AddMonths(-WindowMonths);

    public static async Task<IReadOnlyList<OpenSolicitationLine>> ReadAsync(AppDbContext db, DateOnly today, CancellationToken ct)
    {
        var (rows, states) = await LoadAsync(db, ct);
        return Select(rows, states, today);
    }

    /// <summary>As chegadas são distribuídas sobre todas as SCs, da mais antiga para a mais nova, para não contar duas vezes.</summary>
    public static async Task<(List<PurchaseSolicitation> Rows, Dictionary<int, LineState> States)> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines).ToListAsync(ct);
        return (rows, await SolicitationDelivery.ReadAsync(db, rows, ct));
    }

    public static IReadOnlyList<OpenSolicitationLine> Select(IEnumerable<PurchaseSolicitation> solicitations,
        IReadOnlyDictionary<int, LineState> states, DateOnly today) =>
        (from s in solicitations
         let issued = s.IssuedOn ?? SolicitationProgress.Day(s.ReadAt)
         where s.ClosedAt == null && issued >= Since(today) && issued <= today
         from l in s.Lines
         let state = states[l.Id]
         where state.Missing > 0
         orderby issued, s.Id, l.Position
         select new OpenSolicitationLine(s.Id, l.Id, s.Number, issued, state.Terms.Expected, s.Deadline, l.Code, l.Quantity, state.Received,
             state.Missing, state.Terms.Supplier)).ToList();

    /// <summary>
    /// SCs abertas por produto do cadastro, pelo código sem os zeros à esquerda. Dois cadastros que só diferem nos zeros
    /// dividiriam a mesma SC, então ela fica com o de código igual ou, sem ele, com o primeiro.
    /// </summary>
    public static ILookup<int, OpenSolicitationLine> ByItem(IReadOnlyList<OpenSolicitationLine> lines, IEnumerable<(int Id, string Code)> items)
    {
        var known = items.ToLookup(i => SolicitationProgress.CodeKey(i.Code));
        return lines.Select(l => (Line: l, Item: known[SolicitationProgress.CodeKey(l.Code)].OrderBy(i => i.Code == l.Code ? 0 : 1).ThenBy(i => i.Id)
                .Select(i => (int?)i.Id).FirstOrDefault()))
            .Where(x => x.Item != null).ToLookup(x => x.Item!.Value, x => x.Line);
    }
}
