using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Tracking;

/// <summary>
/// Versão assinada de um documento no cartão. O nome é "&lt;base&gt; - ASSINADA &lt;resumo&gt;.pdf": o resumo do conteúdo separa as
/// versões, e a base liga a versão assinada ao original que ela substitui.
/// </summary>
public static class SignedAttachment
{
    private static readonly Regex SignedName = new(@"^(?<base>.+?) - ASSINADA(?: [0-9a-f]{16})?\.pdf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool Same(string a, string b) => a.Normalize().Equals(b.Normalize(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Nome sem a extensão e sem a marca de assinatura.</summary>
    public static string Stem(string name) => SignedName.Match(name) is { Success: true } m ? m.Groups["base"].Value.Trim()
        : name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    public static string NameOf(string stem, byte[] pdf) =>
        stem + " - ASSINADA " + Convert.ToHexString(SHA256.HashData(pdf))[..16].ToLowerInvariant() + ".pdf";

    /// <summary>Anexa a versão mais recente e só então retira do cartão as que ela substitui. <c>previous</c> é o anexo registrado antes.</summary>
    public static async Task<(TrelloAttachment File, bool Added)> ReplaceAsync(ITrelloService trello, TrackingCard card, string stem, string name,
        byte[] pdf, string? previous, CancellationToken token)
    {
        var uploads = card.Attachments.Where(a => a.IsUpload).ToArray();
        var same = uploads.FirstOrDefault(a => Same(a.Name, name) && a.Bytes == pdf.LongLength);
        var current = same ?? await trello.AttachAsync(card.Id, name, pdf, "application/pdf", token);
        foreach (var old in uploads.Where(a => a.Id != current.Id && (a.Id == previous || Same(a.Name, name) || Same(a.Name, stem + ".pdf") ||
            SignedName.IsMatch(a.Name) && Same(Stem(a.Name), stem))))
        {
            // Sem permissão para excluir, o cartão fica com as duas versões. A nova já está lá.
            try { await trello.DeleteAttachmentAsync(card.Id, old.Id, token); }
            catch (TrelloException e) when (e.Rejected) { break; }
        }
        return (current, same == null);
    }
}
