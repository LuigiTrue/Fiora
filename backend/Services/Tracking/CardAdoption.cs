using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Interfaces;
using Fiora.Services.Implementatios;

namespace Fiora.Services.Tracking;

// Cria fichas para cartões da lista de origem que ainda não têm nota no Fiora.
// O cartão traz só indícios: número, fornecedor, cotação e, quando o Fiora o criou, emissão e total.
public static class CardAdoption
{
    public const string Origin = "Cartão do Trello";

    public sealed record CardData(string Number, string Supplier, string? Series, string? Key, string? Quote,
        DateOnly? Issued, decimal? Total);

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Regex Number = new(@"\bNF(?:-?E)?[\s#.:º°Nº-]*0*(\d{1,9})(?!\d)");
    private static readonly Regex Key = new(@"(?<!\d)\d{44}(?!\d)");
    private static readonly Regex Quote = new(@"(?<![0-9])[0-9]{7}(?![0-9])");

    /// <summary>Lê os dados do cartão. Retorna nulo sem um único número de NF e um fornecedor identificável.</summary>
    public static CardData? Read(TrackingCard card)
    {
        var description = card.Description.Replace("\r", "");
        var text = InvoiceRules.Normalize(card.Title + "\n" + description);
        var numbers = Number.Matches(text).Select(m => m.Groups[1].Value).Distinct().ToArray();
        var keys = Key.Matches(text).Select(m => m.Value).Distinct().ToArray();
        string? key = null;
        if (keys.Length == 1)
        {
            try { PortalDanfeService.ValidateKey(keys[0]); key = keys[0]; }
            catch (CaptureException) { }
        }
        var number = key != null ? int.Parse(key[25..34]).ToString() : numbers.Length == 1 ? numbers[0] : null;
        if (number == null || numbers.Length > 1 || numbers.Length == 1 && numbers[0] != number) return null;

        // O título do cartão é a fonte do fornecedor. A descrição do Fiora só cobre títulos sem ele.
        var supplier = TitleParts(card.Title)?.Supplier ??
            (Regex.Match(description, @"(?im)^\s*Fornecedor\s*:\s*([^\n]{1,255})$") is { Success: true } line
                ? line.Groups[1].Value.Trim() : null);
        if (supplier is not { Length: >= 2 and <= 255 }) return null;

        var series = Regex.Match(text, @"\bSERIE[\s.:#-]*0*(\d{1,3})\b") is { Success: true } s ? s.Groups[1].Value : null;
        if (key != null) series = int.Parse(key[22..25]).ToString();
        var quotes = Quote.Matches(Number.Replace(Key.Replace(text, " "), " ")).Select(m => m.Value).Distinct().ToArray();
        DateOnly? issued = Regex.Match(description, @"(?im)^\s*Emiss[aã]o\s*:\s*(\d{2}/\d{2}/\d{4})") is { Success: true } e &&
            DateOnly.TryParseExact(e.Groups[1].Value, "dd/MM/yyyy", Br, DateTimeStyles.None, out var day) ? day : null;
        decimal? total = Regex.Match(description, @"(?im)^\s*Total\s*:\s*R\$\s*([0-9.]+,\d{2})\s*$") is { Success: true } t &&
            decimal.TryParse(t.Groups[1].Value, NumberStyles.Number, Br, out var value) && value > 0 ? value : null;
        return new(number, supplier, series, key, quotes.Length == 1 ? quotes[0] : null, issued, total);
    }

    private static readonly Regex TitleStart = new(@"\bNF(?:-?E)?\b", RegexOptions.IgnoreCase);
    private static readonly Regex TitleEnd = new(@"\b(?:VENCIMENTO|VALIDADE)\b[^-–—]*", RegexOptions.IgnoreCase);

    /// <summary>
    /// Título do cartão a partir da NF até o vencimento: "NF 123 - FORNECEDOR - 1234567 - VENCIMENTO 10/01/2027".
    /// O que vem antes da NF e depois do vencimento é descartado. Sem NF, devolve o título inteiro.
    /// </summary>
    public static string Title(string raw)
    {
        var title = raw.Trim();
        var start = TitleStart.Match(title);
        if (start.Success) title = title[start.Index..];
        var end = TitleEnd.Match(title);
        if (end.Success) title = title[..(end.Index + end.Length)];
        return Regex.Replace(title, @"\s+", " ").Trim().TrimEnd('-', '–', '—', ' ');
    }

    /// <summary>Título exibido nos cards do Fiora, limitado à coluna.</summary>
    public static string CardTitle(string raw) => Title(raw) is { Length: > 512 } t ? t[..512] : Title(raw);

    /// <summary>Número e fornecedor do título do cartão, que definem a pasta FORNECEDOR NÚMERO.</summary>
    public static (string Number, string Supplier)? TitleParts(string raw)
    {
        var title = Title(raw);
        var numbers = Number.Matches(InvoiceRules.Normalize(title)).Select(m => m.Groups[1].Value).Distinct().ToArray();
        return numbers.Length == 1 && TitleSupplier(title) is { Length: >= 2 and <= 255 } supplier ? (numbers[0], supplier) : null;
    }

    // Modelo do quadro: "NF 123 - FORNECEDOR - 1234567 - VENCIMENTO 10/01/2027". O fornecedor é o
    // primeiro segmento que não é NF, cotação, vencimento, validade ou um marcador de pendência.
    private static string? TitleSupplier(string title)
    {
        foreach (var raw in Regex.Split(title, @"\s+[-–—]\s+"))
        {
            var part = raw.Trim();
            var normal = InvoiceRules.Normalize(part);
            if (part.Length < 2 || Number.IsMatch(normal) || Quote.IsMatch(normal) && !Regex.IsMatch(normal, "[A-Z]{3}") ||
                Regex.IsMatch(normal, @"^(?:VENCIMENTO|VALIDADE|VENC\.?|COTACAO|R\$)\b") || !Regex.IsMatch(normal, "[A-Z]{2}"))
                continue;
            return part;
        }
        return null;
    }

    public static bool SameSupplier(string a, string b)
    {
        static string Clean(string s) => Regex.Replace(InvoiceRules.Normalize(s), @"[^A-Z0-9]+", " ").Trim();
        var (x, y) = (Clean(a), Clean(b));
        if (x.Length < 3 || y.Length < 3) return x == y && x.Length > 0;
        return x == y || Regex.IsMatch(x, @"(?<!\w)" + Regex.Escape(y) + @"(?!\w)") ||
            Regex.IsMatch(y, @"(?<!\w)" + Regex.Escape(x) + @"(?!\w)");
    }

    /// <summary>
    /// Registra os cartões ativos da lista sem nota vinculada. Um cartão que alguma nota já reconhece,
    /// ou que repete NF e fornecedor de outra ficha, fica para a associação normal. Retorna os cartões ignorados.
    /// </summary>
    public static async Task<int> Adopt(AppDbContext db, TrackingCard[] cards, TrackingClock clock, CancellationToken ct)
    {
        var ids = cards.Select(c => c.Id).ToArray();
        var linked = (await db.Danfes.Where(n => n.TrelloId != null && ids.Contains(n.TrelloId))
            .Select(n => n.TrelloId!).ToListAsync(ct)).ToHashSet();
        var pending = cards.Where(c => !c.Closed && !linked.Contains(c.Id)).DistinctBy(c => c.Id).ToArray();
        if (pending.Length == 0) return 0;

        var parsed = pending.Select(c => (Card: c, Data: Read(c))).ToArray();
        var skipped = parsed.Count(p => p.Data == null);
        var valid = parsed.Where(p => p.Data != null).ToArray();
        var numbers = valid.Select(p => p.Data!.Number).Distinct().ToArray();
        var keys = valid.Select(p => p.Data!.Key).OfType<string>().ToArray();
        var known = await db.Danfes.Include(n => n.Supplier)
            .Where(n => numbers.Contains(n.DanfeNumber) || n.AccessKey != null && keys.Contains(n.AccessKey)).ToListAsync(ct);
        var suppliers = await db.Suppliers.ToListAsync(ct);
        // Várias notas podem compartilhar a cotação, cujo número é único no banco.
        var quoteNumbers = valid.Select(p => p.Data!.Quote).OfType<string>().Distinct().ToArray();
        var quotes = await db.Quotations.Where(q => quoteNumbers.Contains(q.QuotationNumber))
            .ToDictionaryAsync(q => q.QuotationNumber, ct);
        var repeated = valid.GroupBy(p => p.Data!.Number).Where(g => g.Count() > 1)
            .SelectMany(g => g.Where(p => g.Any(o => o != p && SameSupplier(o.Data!.Supplier, p.Data!.Supplier))))
            .Select(p => p.Card.Id).ToHashSet();
        foreach (var (card, data) in valid)
        {
            var index = new InvoiceSync.BoardIndex([card]);
            if (repeated.Contains(card.Id) || known.Any(n =>
                    data!.Key != null && n.AccessKey == data.Key ||
                    n.TrelloId == null && index.Match(n) is { Card: not null } or { Ambiguous: true } ||
                    n.DanfeNumber == data.Number && (data.Key != null && n.Supplier.Cnpj == data.Key[6..20] ||
                        SameSupplier(n.Supplier.Name, data.Supplier))))
            {
                skipped++;
                continue;
            }
            var cnpj = data!.Key?[6..20];
            var supplier = cnpj != null ? suppliers.FirstOrDefault(s => s.Cnpj == cnpj) : null;
            supplier ??= suppliers.Where(s => cnpj == null || s.Cnpj == null)
                .FirstOrDefault(s => InvoiceRules.Normalize(s.Name).Trim() == InvoiceRules.Normalize(data.Supplier).Trim());
            var newSupplier = supplier == null;
            supplier ??= new() { Name = data.Supplier, Cnpj = cnpj };
            Quotation? quote = null;
            var newQuote = data.Quote != null && !quotes.TryGetValue(data.Quote, out quote);
            if (newQuote) quote = new() { QuotationNumber = data.Quote! };
            var n = new Danfe { Supplier = supplier, DanfeNumber = data.Number, Series = data.Series, AccessKey = data.Key,
                Issued = data.Issued, Value = data.Total ?? 0, Origin = Origin, TrelloId = card.Id, TrelloUrl = card.Url, TrelloTitle = CardTitle(card.Title),
                Quotation = quote, Revision = 1 };
            clock.Log(n, "Cadastro", "Ficha criada a partir do cartão do Trello. Importe o XML para completar os dados fiscais.",
                "Fiora", "Trello");
            db.Danfes.Add(n);
            try
            {
                // Grava um cartão por vez: um conflito isolado não impede os demais nem a sincronização.
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Descarta só o que este cartão acrescentou e mantém as demais alterações do lote.
                db.Entry(n).State = EntityState.Detached;
                foreach (var e in n.Events) db.Entry(e).State = EntityState.Detached;
                if (newSupplier) db.Entry(supplier).State = EntityState.Detached;
                if (newQuote) db.Entry(quote!).State = EntityState.Detached;
                skipped++;
                continue;
            }
            if (newSupplier) suppliers.Add(supplier);
            if (newQuote) quotes[quote!.QuotationNumber] = quote;
            known.Add(n);
        }
        return skipped;
    }

    /// <summary>Indica se o total da ficha ainda não foi informado pelo cartão nem pelo XML.</summary>
    public static bool UnknownTotal(string? origin, string? key, decimal value) => origin == Origin && key == null && value == 0;
}
