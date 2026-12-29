using System.ComponentModel.DataAnnotations;

namespace Fiora.Services.Opme;

public sealed record OpmeSlipLink([property: Required] int Slip, [property: Required] int Invoice, [property: Required] string Level);
/// <summary>Só o que o vínculo compara. Nome de paciente e nome de arquivo não entram.</summary>
public sealed record OpmeLinkInvoice(string? Number, string? Cnpj, DateOnly? Issued, decimal? Total, OpmePart[] Parts);
public sealed record OpmeLinkSlip(string? Origin, string? Number, decimal? Amount, DateOnly? Due, DateOnly? Issued, string[] Cnpjs);
public sealed record OpmeLinkInput(OpmeLinkInvoice[] Invoices, OpmeLinkSlip[] Slips);

/// <summary>
/// Vincula boletos às notas. O nome do arquivo do boleto ("pv12345-1.pdf") é o pedido de venda, não a NF, e várias notas têm
/// o mesmo valor e o mesmo vencimento. Por isso cada vínculo diz com que certeza foi feito.
/// </summary>
public static class OpmeSlips
{
    /// <summary>O boleto cita a NF; valor e vencimento conferem.</summary>
    public const string Exact = "nota";
    /// <summary>Só uma nota tem este valor, vencimento e emissão, e só um boleto serve para ela.</summary>
    public const string Unique = "unico";
    /// <summary>Há notas iguais em valor e vencimento; vale a ordem dos pedidos e das notas. A pessoa precisa conferir.</summary>
    public const string Sequence = "ordem";

    private sealed record Target(int Invoice, int Number, OpmeLinkInvoice Data, OpmePart Part);

    /// <summary>Valor, vencimento e fornecedor não se contradizem. Sem valor no boleto não há vínculo.</summary>
    private static bool Fits(OpmeLinkSlip slip, Target target) =>
        slip.Amount != null && slip.Amount == target.Part.Amount && (target.Part.Due == null || slip.Due == target.Part.Due) &&
        (target.Data.Cnpj == null || slip.Cnpjs.Length == 0 || slip.Cnpjs.Contains(target.Data.Cnpj)) &&
        (slip.Issued == null || target.Data.Issued == null || slip.Issued == target.Data.Issued);

    /// <summary>Nota citada no boleto que não bate em valor ou vencimento: nunca serve para outra nota.</summary>
    private static bool Cites(OpmeLinkSlip slip) => slip.Origin == "NF" && slip.Number != null;

    public static OpmeSlipLink[] Match(OpmeLinkInvoice[] invoices, OpmeLinkSlip[] slips)
    {
        var targets = invoices.SelectMany((n, i) => !int.TryParse(n.Number, out var number) ? [] :
            (n.Parts.Length > 0 ? n.Parts : [new(null, n.Total)]).Select(p => new Target(i, number, n, p))).ToList();
        var open = Enumerable.Range(0, slips.Length).ToList();
        var links = new List<OpmeSlipLink>();
        void Link(int slip, Target target, string level)
        {
            links.Add(new(slip, target.Invoice, level));
            open.Remove(slip);
            targets.Remove(target);
        }
        foreach (var s in open.Where(s => Cites(slips[s])).ToArray())
        {
            if (targets.FirstOrDefault(t => t.Number.ToString() == slips[s].Number && Fits(slips[s], t)) is { } target) Link(s, target, Exact);
            else open.Remove(s);
        }
        var free = open.ToDictionary(s => s, s => targets.Where(t => Fits(slips[s], t)).ToArray());
        foreach (var (s, options) in free)
            if (options.Length == 1 && free.Count(o => o.Value.Contains(options[0])) == 1) Link(s, options[0], Unique);

        // Pedidos e notas saem na mesma ordem: alinhe as duas sequências pelo maior número de pares compatíveis.
        // Só valem os boletos com número de pedido; os demais ficam para a pessoa escolher.
        var left = open.Where(s => int.TryParse(slips[s].Number, out _)).OrderBy(s => int.Parse(slips[s].Number!)).ThenBy(s => s).ToArray();
        var right = targets.OrderBy(t => t.Number).ThenBy(t => t.Part.Due).ToArray();
        var size = new int[left.Length + 1, right.Length + 1];
        for (var i = left.Length - 1; i >= 0; i--)
            for (var j = right.Length - 1; j >= 0; j--)
                size[i, j] = Math.Max(Math.Max(size[i + 1, j], size[i, j + 1]), Fits(slips[left[i]], right[j]) ? 1 + size[i + 1, j + 1] : 0);
        for (int i = 0, j = 0; i < left.Length && j < right.Length;)
        {
            if (Fits(slips[left[i]], right[j]) && size[i, j] == 1 + size[i + 1, j + 1]) Link(left[i++], right[j++], Sequence);
            else if (size[i + 1, j] >= size[i, j + 1]) i++;
            else j++;
        }
        return links.OrderBy(l => l.Invoice).ThenBy(l => l.Slip).ToArray();
    }
}
