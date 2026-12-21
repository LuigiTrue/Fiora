using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Item de SC aberta: ainda falta receber <c>Missing</c>. <c>Expected</c> é a data de entrega combinada com o fornecedor e fica
/// vazia até alguém informar; <c>Deadline</c> é a data máxima do relatório do Soul MV.
/// </summary>
public sealed record OpenSolicitationLine(int SolicitationId, int LineId, string Number, DateOnly IssuedOn, DateOnly? Expected, DateOnly? Deadline,
    string Code, decimal Requested, decimal Received, decimal Missing, string? Supplier)
{
    /// <summary>Data que vale para dizer se atrasou: a combinada ou, sem ela, a máxima da SC.</summary>
    public DateOnly? Due => Expected ?? Deadline;
    public bool Late(DateOnly today) => Due < today;
}

/// <summary>
/// Regra única de "SC aberta": emitida nos últimos 3 meses, não encerrada e com saldo a receber no item. SC mais antiga fica
/// de fora porque, quando o fornecedor não entrega, o setor abre outra e a primeira nunca recebe entrada.
/// </summary>
public static class OpenSolicitations
{
    public const int WindowMonths = 3;

    public static DateOnly Since(DateOnly today) => today.AddMonths(-WindowMonths);

    public static async Task<IReadOnlyList<OpenSolicitationLine>> ReadAsync(AppDbContext db, DateOnly today, CancellationToken ct)
    {
        // As chegadas são distribuídas sobre todas as SCs, da mais antiga para a mais nova, para não contar duas vezes.
        var rows = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines).ToListAsync(ct);
        return Select(rows, await SolicitationProgress.ReadAsync(db, rows, ct), today);
    }

    public static IReadOnlyList<OpenSolicitationLine> Select(IEnumerable<PurchaseSolicitation> solicitations,
        IReadOnlyDictionary<int, LineProgress> progress, DateOnly today) =>
        (from s in solicitations
         let issued = s.IssuedOn ?? SolicitationProgress.Day(s.ReadAt)
         where s.ClosedAt == null && issued >= Since(today)
         from l in s.Lines
         let received = progress.GetValueOrDefault(l.Id)?.Received ?? 0
         where l.Quantity - received > 0
         orderby issued, s.Id, l.Position
         select new OpenSolicitationLine(s.Id, l.Id, s.Number, issued, null, s.Deadline, l.Code, l.Quantity, received, l.Quantity - received,
             string.IsNullOrWhiteSpace(l.LastSupplier) ? null : l.LastSupplier.Trim())).ToList();
}
