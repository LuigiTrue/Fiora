using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Documents;
using Fiora.Services.Implementatios;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Dados do comprovante de entrada conferidos na Captura. <c>Solicitations</c> traz as SCs da nota; sem SC, é preciso dizer
/// <c>WithoutSolicitation</c>. O número da nota sai da chave.
/// </summary>
public sealed record InvoiceEntryInput(
    [Required, StringLength(44, MinimumLength = 44)] string Key,
    [Required, MaxLength(10)] string[] Solicitations,
    bool WithoutSolicitation,
    [StringLength(20)] string? EntryCode,
    [StringLength(120)] string? RegisteredBy);

public sealed record InvoiceEntryView(
    [property: Required] string InvoiceNumber,
    [property: Required] string[] Solicitations,
    [property: Required] bool WithoutSolicitation,
    string? EntryCode,
    string? RegisteredBy);

/// <summary>Nota que cita uma SC ainda não importada.</summary>
public sealed record MissingSolicitationInvoice(
    [property: Required] string Number,
    string? Supplier,
    string? EntryCode,
    string? RegisteredBy);

/// <summary>SC citada no comprovante de entrada de alguma nota e que o Fiora ainda não tem.</summary>
public sealed record MissingSolicitation(
    [property: Required] string Number,
    [property: Required] MissingSolicitationInvoice[] Invoices);

/// <summary>Entradas do Soul MV registradas na Captura: a nota, a SC de que ela veio e quem deu a entrada.</summary>
public sealed class InvoiceEntryService(IDbContextFactory<AppDbContext> factory)
{
    /// <summary>Grava a entrada da nota. Salvar de novo substitui o que havia para a mesma chave.</summary>
    public async Task<InvoiceEntryView> SaveAsync(InvoiceEntryInput input, CancellationToken ct)
    {
        var key = input.Key.Trim();
        PortalDanfeService.ValidateKey(key);
        var numbers = input.Solicitations.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => SolicitationDelivery.SolicitationNumber(n)
            ?? throw new SupportingPdfException(400, "O código da SC tem só números. Confira no comprovante.")).Distinct().ToArray();
        if (numbers.Any(n => n.Length > 20)) throw new SupportingPdfException(400, "O código da SC tem até 20 números. Confira no comprovante.");
        if (numbers.Length == 0 && !input.WithoutSolicitation)
            throw new SupportingPdfException(400, "Informe o código da SC ou marque entrada sem solicitação de compras.");
        if (numbers.Length > 0 && input.WithoutSolicitation)
            throw new SupportingPdfException(400, "Escolha entre informar a SC e marcar entrada sem solicitação de compras.");
        await using var db = await factory.CreateDbContextAsync(ct);
        db.RemoveRange(await db.Set<InvoiceEntry>().Where(e => e.AccessKey == key).ToListAsync(ct));
        var rows = (numbers.Length > 0 ? numbers : [null]).Select(number => new InvoiceEntry
        {
            AccessKey = key, InvoiceNumber = NumberOf(key), SolicitationNumber = number,
            EntryCode = Clean(input.EntryCode), RegisteredBy = Clean(input.RegisteredBy),
        }).ToList();
        db.AddRange(rows);
        await db.SaveChangesAsync(ct);
        return View(rows);
    }

    public async Task<InvoiceEntryView?> FindAsync(string key, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.Set<InvoiceEntry>().AsNoTracking().Where(e => e.AccessKey == key).OrderBy(e => e.Id).ToListAsync(ct);
        return rows.Count == 0 ? null : View(rows);
    }

    /// <summary>SCs citadas nas entradas e não guardadas, da citada por último para a primeira.</summary>
    public static async Task<MissingSolicitation[]> MissingAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await (from e in db.Set<InvoiceEntry>().AsNoTracking()
                          where e.SolicitationNumber != null && !db.Set<PurchaseSolicitation>().Any(s => s.Number == e.SolicitationNumber)
                          join n in db.Danfes.AsNoTracking() on e.AccessKey equals n.AccessKey into notes
                          from n in notes.DefaultIfEmpty()
                          orderby e.Id descending
                          select new { Number = e.SolicitationNumber!, e.InvoiceNumber, Supplier = n == null ? null : n.Supplier.Name, e.EntryCode, e.RegisteredBy })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.Number).Select(g => new MissingSolicitation(g.Key,
            g.Select(r => new MissingSolicitationInvoice(r.InvoiceNumber, r.Supplier, r.EntryCode, r.RegisteredBy)).ToArray())).ToArray();
    }

    /// <summary>SCs de cada nota, pelo número dela sem zeros à esquerda. Lista vazia: entrada sem solicitação de compras.</summary>
    public static async Task<Dictionary<string, string[]>> ByInvoiceAsync(AppDbContext db, CancellationToken ct) =>
        (await db.Set<InvoiceEntry>().AsNoTracking().Select(e => new { e.InvoiceNumber, e.SolicitationNumber }).ToListAsync(ct))
            .GroupBy(e => SolicitationProgress.InvoiceKey(e.InvoiceNumber) ?? "")
            .ToDictionary(g => g.Key, g => g.Select(e => e.SolicitationNumber).OfType<string>().Distinct().ToArray());

    /// <summary>Número da nota dentro da chave de acesso (posições 26 a 34), sem zeros à esquerda.</summary>
    private static string NumberOf(string key) => key.Substring(25, 9).TrimStart('0') is { Length: > 0 } number ? number : "0";

    private static string? Clean(string? text) => text?.Trim() is { Length: > 0 } value ? value : null;

    private static InvoiceEntryView View(IReadOnlyList<InvoiceEntry> rows) => new(rows[0].InvoiceNumber,
        rows.Select(r => r.SolicitationNumber).OfType<string>().ToArray(), rows.All(r => r.SolicitationNumber == null), rows[0].EntryCode, rows[0].RegisteredBy);
}
