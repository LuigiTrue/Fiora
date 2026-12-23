using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Tracking;

public sealed class TrackingFilter
{
    public string? Search { get; set; }
    public string? Supplier { get; set; }
    public string? Kind { get; set; }
    public string? Document { get; set; }
    public string? Operation { get; set; }
    public string? Priority { get; set; }
    public string? DateField { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? Until { get; set; }
    public string? Metric { get; set; }
    public string? Period { get; set; }
    public string? Sort { get; set; }
    public bool Descending { get; set; }
    public int Page { get; set; } = 1;
    public bool Text { get; set; }
}

public sealed record TrackingRow([property: Required] int Id,
    [property: Required] string Number,
    [property: Required] string Supplier, string? Quote,
    decimal? Total, DateOnly? Due,
    int? Days,
    [property: Required] string Priority,
    [property: Required] string Operation,
    [property: Required] string[] Issues,
    [property: Required] string Document, DateOnly? Forwarded,
    DateTimeOffset? Synced, string? Error,
    [property: Required] Problem[] Problems, string? CardUrl);
/// <summary>O que falta na nota, em poucas palavras. Unverified indica que o Fiora não conseguiu conferir.</summary>
public sealed record Problem([property: Required] string Label,
    [property: Required] bool Unverified);
public sealed record Metric([property: Required] string Id,
    [property: Required] string Label,
    [property: Required] decimal Value,
    [property: Required] bool Currency);
public sealed record ChartValue([property: Required] string Label,
    [property: Required] int Count);
public sealed record Timeline([property: Required] DateOnly Start,
    [property: Required] int Forwarded,
    [property: Required] int Opened,
    [property: Required] int Resolved);
public sealed record TrackingResult([property: Required] TrackingRow[] Rows,
    [property: Required] int Count,
    [property: Required] int Page,
    [property: Required] int Pages,
    [property: Required] Metric[] Metrics,
    [property: Required] ChartValue[] Categories,
    [property: Required] ChartValue[] Priorities,
    [property: Required] ChartValue[] Suppliers,
    [property: Required] Timeline[] Timeline,
    [property: Required] TrackingOptions Options,
    [property: Required] DateOnly Today,
    DateTimeOffset? Success, string? Failure, string? Text,
    [property: Required] int Stale);

public sealed class TrackingCache
{
    private long version;
    public long Version => Interlocked.Read(ref version);
    public void Invalidate() => Interlocked.Increment(ref version);
}

public sealed class TrackingDashboard(IDbContextFactory<AppDbContext> factory, TrackingClock clock, IMemoryCache memory, TrackingCache cache)
{
    private sealed record Flag(string Kind, string State, string Description, string Evidence)
    {
        public string Label => InvoiceRules.Label(Kind, Description, State, Evidence);
    }
    private sealed record Point(DateOnly Day, string Kind);
    private sealed record Summary(int Id, string Number, string Supplier, string? Quote, decimal? Total,
        DateOnly? Issued, DateTime? Entry, DateTime? LegacyDue, string? Operation, DateOnly? LastForward,
        DateTimeOffset? Synced, string? Error, DateOnly? Paid, string? CardUrl, Flag[] Flags, DateOnly?[] Dues, Point[] Events);
    private sealed record Item(TrackingRow Row, Summary Data);

    /// <summary>Notas do acompanhamento: as que passaram pela lista de origem escolhida, inclusive as já baixadas.</summary>
    public static IQueryable<Danfe> Listed(AppDbContext db, InvoiceSettings options)
    {
        var source = TrelloFlow.Source(options);
        var prefix = "origem/" + source + "/";
        return db.Danfes.AsNoTracking().Where(n => source != null && n.TrelloId != null && n.TrelloStage != null &&
            n.Events.Any(e => e.ExternalId == prefix + n.TrelloId));
    }

    public async Task<TrackingResult> Query(TrackingFilter f, CancellationToken ct)
    {
        if (f.Until?.Year < 2 || f.From > f.Until || f.Search?.Length > 128 || f.Supplier?.Length > 255)
            throw new TrackingException("Confira o período e os termos de pesquisa.");
        var snapshot = await memory.GetOrCreateAsync(("invoice-tracking",cache.Version),async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            await using var db = await factory.CreateDbContextAsync(ct);
            var options = await db.Set<InvoiceSettings>().AsNoTracking().SingleOrDefaultAsync(ct) ?? new();
            var summaries = await Listed(db,options).AsSplitQuery().Select(n => new Summary(n.Id,n.DanfeNumber,
                n.Supplier.Name, n.Quotation == null ? null : n.Quotation.QuotationNumber,
                n.Origin == CardAdoption.Origin && n.AccessKey == null && n.Value == 0 ? null : n.Value,n.Issued,n.ReceivedAt,
                n.PaymentDueAt,n.Operation,n.LastForward,n.SyncedAt,n.SyncError,n.Paid,n.TrelloUrl,
                n.Issues.Where(i => i.State != InvoiceRules.Closed).Select(i => new Flag(i.Kind,i.State,i.Description,i.Evidence)).ToArray(),
                n.Parts.Where(p => p.Paid == null).Select(p => p.Due).ToArray(),
                n.Events.Where(h => h.Kind == "Encaminhamento" || h.Kind == "Abertura" || h.Kind == "Resolução")
                    .Select(h => new Point(h.Day,h.Kind)).ToArray())).ToListAsync(ct);
            return (options,summaries);
        });
        var (options,data) = snapshot;
        var today = clock.Today;
        var search = InvoiceRules.Normalize(f.Search?.Trim() ?? "");
        var supplier = InvoiceRules.Normalize(f.Supplier?.Trim() ?? "");
        bool Within(DateOnly? d) => d != null && (f.From == null || d >= f.From) && (f.Until == null || d <= f.Until);
        var filtered = new List<Item>();
        foreach (var n in data)
        {
            ct.ThrowIfCancellationRequested();
            if (n.Operation == TrelloFlow.Paid && f.Operation != TrelloFlow.Paid) continue;
            if (search.Length > 0 && !InvoiceRules.Normalize($"{n.Number} {n.Supplier} {n.Quote}").Contains(search) ||
                supplier.Length > 0 && !InvoiceRules.Normalize(n.Supplier).Contains(supplier)) continue;
            var due = n.Paid != null ? null : n.Dues.Min() ?? (n.LegacyDue is DateTime d ? DateOnly.FromDateTime(d) : (DateOnly?)null);
            var days = due?.DayNumber - today.DayNumber;
            var priority = InvoiceRules.Priority(days,options);
            var issues = n.Operation is TrelloFlow.Analysis or TrelloFlow.Paid ? Array.Empty<Flag>() : n.Flags;
            var document = n.Operation is TrelloFlow.Analysis or TrelloFlow.Paid ? "Fora da lista" :
                issues.Any(x => x.State == InvoiceRules.Open) ? "Pendente" :
                issues.Length > 0 || n.Operation == null ? "Conferir" : "Regular";
            var operation = n.Operation ?? "Não encaminhada";
            if (!string.IsNullOrEmpty(f.Priority) && priority != f.Priority ||
                !string.IsNullOrEmpty(f.Document) && document != f.Document ||
                !string.IsNullOrEmpty(f.Operation) && operation != f.Operation ||
                !string.IsNullOrEmpty(f.Kind) && issues.All(i => i.Kind != f.Kind)) continue;
            if ((f.From != null || f.Until != null) && !(f.DateField switch {
                "Entrada" => Within(n.Entry is DateTime entry ? DateOnly.FromDateTime(entry) : null),
                "Vencimento" => Within(due),
                "Encaminhamento" => n.Events.Any(m => m.Kind == "Encaminhamento" && Within(m.Day)),
                _ => Within(n.Issued)
            })) continue;
            filtered.Add(new(new(n.Id,n.Number,n.Supplier,n.Quote,n.Total,due,days,priority,operation,
                issues.Select(i => i.Kind).ToArray(),document,n.LastForward,n.Synced,n.Error,
                issues.OrderBy(i => i.State == InvoiceRules.Unknown).Select(i => new Problem(i.Label,i.State == InvoiceRules.Unknown)).ToArray(),n.CardUrl),n with {Flags=issues}));
        }

        bool Has(Item x, string kind) => x.Row.Issues.Contains(kind);
        bool Pending(Item x) => x.Row.Issues.Length > 0;
        bool Sent(Item x) => x.Row.Forwarded != null;
        var metrics = new List<Metric>();
        var selection = filtered;
        void Count(string id, string label, Func<Item,bool> matches, bool money = false)
        {
            var items = filtered.Where(matches).ToList();
            metrics.Add(new(id,label,money ? items.Sum(x => x.Row.Total ?? 0) : items.Count,money));
            if (f.Metric == id) selection = items;
        }
        Count("all","Na lista", _ => true);
        Count("open","Faltando algo",Pending);
        Count("late","Vencidas",x => x.Row.Priority == "Vencida");
        Count("urgent","Vencendo",x => x.Row.Priority == "Crítica");
        Count("sent","Encaminhadas",Sent);
        Count("sentValue","Valor encaminhado",Sent,true);
        Count("openValue","Valor com pendências",Pending,true);
        Count("review","A conferir",x => x.Data.Operation == null || x.Data.Flags.Any(i => i.State != InvoiceRules.Open));
        Count("signed","NF assinada",x => Has(x,"NF assinada"));
        Count("slip","Boleto",x => Has(x,"Boleto"));
        Count("quote","Cotação",x => Has(x,"Cotação"));
        Count("number","Nº da cotação",x => x.Data.Flags.Any(i => i.Kind == "Número da cotação" && i.State == InvoiceRules.Open));
        Count("contract","Sem contrato",x => x.Data.Flags.Any(i => i.Kind == "Contrato" && i.Description == "Contrato ausente"));
        Count("divergent","Contrato errado",x => x.Data.Flags.Any(i => i.Description == "Contrato divergente"));
        Count("payment","Pagamento",x => Has(x,"Pagamento"));
        Count("correction","Carta de correção",x => Has(x,InvoiceRules.Correction));
        Count("checklist","Checklist incompleto",x => Has(x,InvoiceRules.Checklist));

        var end = f.Until ?? today;
        DateOnly Bucket(DateOnly day) => f.Period switch {
            "Semana" => day.AddDays(-(((int)day.DayOfWeek+6)%7)),
            "Mês" => new(day.Year,day.Month,1), _ => day };
        var points = selection.SelectMany(i => i.Data.Events.Where(e => e.Day <= end && (f.From == null || e.Day >= f.From))
            .Select(e => (i.Row.Id,e.Day,e.Kind))).ToLookup(e => Bucket(e.Day));
        var trend = Enumerable.Range(-11,12).Select(i => {
            var start = f.Period == "Mês" ? Bucket(end).AddMonths(i) : Bucket(end).AddDays(i*(f.Period == "Semana" ? 7 : 1));
            var group = points[start];
            return new Timeline(start,group.Where(x => x.Kind == "Encaminhamento").DistinctBy(x => x.Id).Count(),
                group.Count(x => x.Kind == "Abertura"),group.Count(x => x.Kind == "Resolução"));
        }).ToArray();
        var pageCount = Math.Max(1,(selection.Count+24)/25);
        var page = Math.Clamp(f.Page,1,pageCount);
        Func<Item,object?> order = f.Sort switch { "number" => x => long.TryParse(x.Row.Number,out var i) ? i : 0,
            "supplier" => x => x.Row.Supplier, "total" => x => x.Row.Total, "forward" => x => x.Row.Forwarded,
            "issues" => x => x.Row.Issues.Length, "status" => x => x.Row.Operation, _ => x => x.Row.Due ?? DateOnly.MaxValue };
        var ordered = (f.Descending ? selection.OrderByDescending(order) : selection.OrderBy(order)).ThenBy(x => x.Row.Id);
        var text = !f.Text ? null : string.Join("\n",ordered.Where(Pending).Select(x =>
            $"NF {x.Row.Number} · {x.Row.Supplier} · venc. {x.Row.Due?.ToString("dd/MM/yyyy") ?? "a conferir"} — " +
            string.Join(" / ",x.Row.Problems.Select(p => p.Label))));
        return new(ordered.Skip((page-1)*25).Take(25).Select(x => x.Row).ToArray(),selection.Count,page,pageCount,metrics.ToArray(),
            selection.SelectMany(x => x.Row.Issues).GroupBy(k => k).Select(g => new ChartValue(g.Key,g.Count())).OrderByDescending(x => x.Count).ToArray(),
            selection.GroupBy(x => x.Row.Priority).Select(g => new ChartValue(g.Key,g.Count())).ToArray(),
            selection.Where(Pending).GroupBy(x => x.Row.Supplier).Select(g => new ChartValue(g.Key,g.Sum(x => x.Row.Issues.Length)))
                .OrderByDescending(x => x.Count).Take(6).ToArray(),trend,
            new(options.Critical,options.High,options.Moderate, System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(options.ListStages)!,options.Revision),
            today,options.Success,options.Failure,text,selection.Count(x => x.Row.Synced == null || x.Row.Synced < clock.Now.AddHours(-24) || x.Row.Error != null));
    }
}
