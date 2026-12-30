using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Tracking;

public sealed record TrackingOptions(int Critical, int High, int Moderate, Dictionary<string,string> Lists, int Revision);
public sealed record SyncResult([property: Required] int Updated,
    [property: Required] int Failed, string? Message);
public sealed class SyncGate { public SemaphoreSlim Mutex { get; } = new(1); }

public sealed class InvoiceSync(IDbContextFactory<AppDbContext> factory, ITrelloService trello, TrackingClock clock,
    InvoiceRegister register, InvoiceRules rules, SyncGate gate, IConfiguration? configuration = null)
{
    public static bool LooksLikeSlip(TrelloAttachment a) => a.IsUpload && a.Bytes is > 0 &&
        (a.MimeType == "application/pdf" || a.MimeType == null && a.Name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)) &&
        Regex.IsMatch(InvoiceRules.Normalize(a.Name), @"(?:^|[^A-Z])BOLETOS?(?:[^A-Z]|$)") &&
        !Regex.IsMatch(InvoiceRules.Normalize(a.Name), @"COMPROVANTE|CANCELAD|EXEMPLO|MODELO");

    public sealed record CardMatch(TrackingCard? Card, bool Ambiguous = false, bool Exact = false);

    public sealed class BoardIndex(IEnumerable<TrackingCard> cards)
    {
        private sealed record Indexed(TrackingCard Card, string Text, string[] Keys);
        private static Indexed Index(TrackingCard card)
        {
            var text = InvoiceRules.Normalize(card.Title + "\n" + card.Description);
            var keys = Regex.Matches(text, @"(?<!\d)\d{44}(?!\d)").Select(m => m.Value).Distinct().ToArray();
            return new(card,text,keys);
        }
        private readonly Indexed[] entries = cards.Select(Index).ToArray();

        public CardMatch Match(Danfe n)
        {
            if (n.TrelloId != null)
                return new(entries.FirstOrDefault(c => c.Card.Id == n.TrelloId)?.Card, Exact:true);
            if (n.AccessKey != null)
            {
                var exact = entries.Where(c => !c.Card.Closed && c.Keys.Contains(n.AccessKey)).Take(2).ToArray();
                if (exact.Length > 0)
                    return exact.Length == 1 && exact[0].Keys.Length == 1
                        ? new(exact[0].Card,Exact:true) : new(null,Ambiguous:true);
            }

            // Só tenta o número e fornecedor nos cartões sem outra chave explícita.
            var pattern = new Regex(@"\bNF(?:-?E)?[\s#.:º-]*0*" + Regex.Escape(n.DanfeNumber) + @"(?!\d)");
            var supplier = InvoiceRules.Normalize(n.Supplier.Name).Trim();
            var matches = entries.Where(c => {
                if (c.Card.Closed || c.Keys.Length > 0 || !pattern.IsMatch(c.Text)) return false;
                if (n.Series != null && Regex.Matches(c.Text,@"\bSERIE[\s.:#-]*0*(\d{1,3})\b")
                    .Any(m => m.Groups[1].Value != n.Series)) return false;
                var ids = Regex.Matches(c.Text, @"(?<!\d)\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}(?!\d)");
                return ids.Count > 0 ? ids.All(i => Regex.Replace(i.Value, @"\D","") == n.Supplier.Cnpj)
                    : supplier.Length >= 3 && Regex.IsMatch(c.Text, @"(?<!\w)" + Regex.Escape(supplier) + @"(?!\w)");
            }).Take(2).ToArray();
            return matches.Length > 1 ? new(null,Ambiguous:true) : new(matches.FirstOrDefault()?.Card);
        }
    }

    public async Task<TrelloList[]> Lists(CancellationToken ct) => (await trello.CurrentBoardAsync(ct)).Lists;
    internal static async Task<InvoiceSettings> Settings(AppDbContext db, CancellationToken ct)
    {
        var options = await db.Set<InvoiceSettings>().SingleOrDefaultAsync(ct);
        if (options != null) return options;
        options = new() { Id = 1 };
        db.Add(options);
        return options;
    }

    public async Task<TrackingOptions> Options(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var options = await db.Set<InvoiceSettings>().AsNoTracking().SingleOrDefaultAsync(ct) ?? new();
        return new(options.Critical,options.High,options.Moderate,JsonSerializer.Deserialize<Dictionary<string,string>>(options.ListStages)!,options.Revision);
    }

    public async Task Configure(TrackingOptions input, CancellationToken ct)
    {
        if (input.Critical < 0 || input.High <= input.Critical || input.Moderate <= input.High || input.Moderate > 365 ||
            input.Lists == null || input.Lists.Count != 1 || input.Lists.Any(p => !Regex.IsMatch(p.Key,"^[a-f0-9]{24}$") ||
                p.Value != "Origem"))
            throw new TrackingException("Confira os limites em ordem crescente e o mapeamento das listas.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var options = await Settings(db, ct);
        if (input.Revision != options.Revision) throw new TrackingException("Configuração alterada. Atualize a página.",409);
        if (TrelloFlow.Source(options) != input.Lists.Keys.Single() &&
            !(await Lists(ct)).Any(l => !l.Closed && input.Lists.ContainsKey(l.Id)))
            throw new TrackingException("Selecione uma lista ativa do quadro.");
        options.Critical = input.Critical;
        options.High = input.High;
        options.Moderate = input.Moderate;
        options.ListStages = JsonSerializer.Serialize(input.Lists);
        options.Revision++;
        await db.SaveChangesAsync(ct);
    }

    public async Task<SyncResult> Run(int? id, CancellationToken ct)
    {
        if (!await gate.Mutex.WaitAsync(0,ct)) throw new TrackingException("Sincronização em andamento.",409);
        try { return await Batch(id, ct); }
        finally { gate.Mutex.Release(); }
    }

    private static async Task<T> Retry<T>(Func<Task<T>> read, CancellationToken ct)
    {
        try { return await read(); }
        catch (TrelloException ex) when (ex.Status is 503 or 504)
        {
            await Task.Delay(500,ct);
            return await read();
        }
    }

    private async Task<SyncResult> Batch(int? id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var settings = await Settings(db, ct);
        var source = TrelloFlow.Source(settings) ?? configuration?["Tracking:SourceListId"];
        if (string.IsNullOrEmpty(source)) throw new TrackingException("Configure a lista de origem do Trello.");
        var errors = 0;
        var updated = 0;
        var ignored = 0;
        var boardFailed = false;
        var departed = 0;
        string? failure = null;
        try
        {
            if (!trello.Status().CredentialsConfigured || !trello.Status().BoardConfigured)
                throw new TrelloException(503,"Configure o Trello para consultar o quadro.");
            var board = await Retry(() => trello.CurrentBoardAsync(ct),ct);
            if (board.Board.Closed || !board.Lists.Any(l => !l.Closed && l.Id == source))
                throw new TrelloException(409,"A lista de origem não está ativa no quadro configurado.");
            var cards = await Retry(() => trello.TrackingCardsAsync(board.Board.Id,source,ct),ct);
            if (id == null)
            {
                await register.RecoverCards(board.Board.Id,cards,ct);
                ignored = await CardAdoption.Adopt(db,cards,clock,ct);
            }
            settings.ListStages = JsonSerializer.Serialize(new Dictionary<string,string> { [source] = "Origem" });
            var index = new BoardIndex(cards);
            var selected = cards.Select(c => c.Id).ToArray();
            var numbers = cards.SelectMany(c => Regex.Matches(InvoiceRules.Normalize(c.Title+"\n"+c.Description),
                @"\bNF(?:-?E)?[\s#.:º-]*0*(\d{1,9})(?!\d)").Select(m => m.Groups[1].Value)).Distinct().ToArray();
            var keys = cards.SelectMany(c => Regex.Matches(c.Description+"\n"+c.Title,@"(?<!\d)\d{44}(?!\d)")
                .Select(m => m.Value)).Distinct().ToArray();
            var prefix = "origem/" + source + "/";
            if (id == null && cards.Length > 0) departed = await Departures(db,index,selected,prefix,ct);
            var batch = await InvoiceRegister.Full(db).Where(n => (id == null || n.Id == id) &&
                (n.TrelloId != null && (selected.Contains(n.TrelloId) || n.Events.Any(e => e.ExternalId == prefix + n.TrelloId)) ||
                 n.TrelloId == null && (numbers.Contains(n.DanfeNumber) || keys.Contains(n.AccessKey!))))
                .OrderBy(n => n.AttemptedAt != null).ThenBy(n => n.AttemptedAt).ThenBy(n => n.Id).Take(40).ToListAsync(ct);
            foreach (var n in batch)
            {
                register.ReadLinks(n);
                var match = index.Match(n);
                var known = n.TrelloId != null && n.Events.Any(e => e.ExternalId == TrelloFlow.Marker(source,n.TrelloId));
                if (!known && match.Card == null && !match.Ambiguous)
                {
                    n.AttemptedAt = clock.Now;
                    continue;
                }
                n.AttemptedAt = clock.Now;
                n.Revision++;
                try
                {
                    if (match.Ambiguous || match.Card is { } candidate && n.TrelloId == null &&
                        (batch.Any(b => b != n && b.TrelloId == candidate.Id) ||
                        await db.Danfes.AnyAsync(o => o.Id != n.Id && (o.TrelloId == candidate.Id ||
                        !match.Exact && o.DanfeNumber == n.DanfeNumber && (o.SupplierId == n.SupplierId || o.Supplier.Name == n.Supplier.Name)),ct)))
                    {
                        n.TrelloStage = "Ambíguo";
                        throw new TrelloException(409,"Mais de um vínculo possível. Confira o cartão antes de associá-lo.");
                    }
                    var card = match.Card;
                    // O painel copia a lista de origem: o índice só tem os cartões abertos dela. Cartão vinculado fora
                    // da lista (movido, arquivado ou excluído) dá baixa na nota, salvo se a NF tiver outro cartão na lista.
                    if (card == null && known)
                    {
                        // Cartão vinculado excluído, recriado ou levado para outro quadro: procura um único cartão
                        // da mesma NF na lista de origem, ainda sem outra ficha, e refaz o vínculo.
                        var old = n.TrelloId;
                        n.TrelloId = null;
                        var other = index.Match(n);
                        n.TrelloId = old;
                        if (other is { Ambiguous: false, Card: { } replacement } && replacement.Id != old &&
                            !batch.Any(b => b != n && b.TrelloId == replacement.Id) &&
                            !await db.Danfes.AnyAsync(o => o.Id != n.Id && o.TrelloId == replacement.Id, ct))
                        {
                            clock.Log(n,"Vínculo refeito",$"Cartão {old} não encontrado. Novo cartão {replacement.Id} na lista de origem.","Fiora","Trello");
                            card = replacement;
                        }
                    }
                    if (card == null && known && n.TrelloStage == TrelloFlow.Paid)
                    {
                        n.SyncedAt = clock.Now;
                        n.SyncError = null;
                        updated++;
                        continue;
                    }
                    if (card == null)
                    {
                        if (cards.Length == 0) throw new TrelloException(409,TrelloFlow.EmptyList);
                        TrelloFlow.Departed(n,clock);
                    }
                    else
                    {
                        var history = await Retry(() => trello.MovesAsync(board.Board.Id,card.Id,ct),ct);
                        TrelloFlow.Observe(n,card,source,board.Lists,history,clock);
                        rules.Evaluate(n,register.Facts(n),card.ListId == source ? card.Tasks : null,card.ListId == source ? card.Labels : null);
                    }
                    n.SyncedAt = clock.Now;
                    n.SyncError = null;
                    updated++;
                }
                catch (TrelloException ex)
                {
                    n.SyncError = failure = ex.Message;
                    errors++;
                    if (ex.Status is 429 or 503 or 504) { boardFailed = true; failure = ex.Message; break; }
                }
            }
        }
        catch (TrelloException ex)
        {
            failure = ex.Message;
            errors++;
            boardFailed = true;
        }
        // Falha de uma nota fica na própria nota; o quadro foi lido e a leitura conta como feita.
        if (!boardFailed && errors > 0)
            failure = errors == 1 ? "1 nota com problema no cartão do Trello. Abra a nota para ver o motivo."
                : $"{errors} notas com problema no cartão do Trello. Abra cada nota para ver o motivo.";
        settings.LastTry = clock.Now;
        settings.Failure = failure;
        if (!boardFailed) settings.Success = clock.Now;
        settings.Revision++;
        await db.SaveChangesAsync(ct);
        var skipped = ignored == 0 ? null : ignored == 1
            ? "1 cartão sem NF e fornecedor identificáveis, ou com outra ficha possível, ficou para conferência."
            : $"{ignored} cartões sem NF e fornecedor identificáveis, ou com outra ficha possível, ficaram para conferência.";
        var gone = departed == 0 ? null : departed == 1 ? "1 nota saiu da lista de origem e foi dada como paga."
            : $"{departed} notas saíram da lista de origem e foram dadas como pagas.";
        return new(updated + departed,errors,failure ?? skipped ?? gone ?? (updated == 0 ? "Nenhuma nota vinculada à lista de origem." : null));
    }

    /// <summary>
    /// Baixa de uma vez as notas do painel cujo cartão não está mais na lista de origem, sem esperar o lote de 40 nem
    /// consultar o cartão. Fica para o lote a nota cuja NF tem outro cartão livre na lista (o vínculo é refeito lá).
    /// </summary>
    private async Task<int> Departures(AppDbContext db, BoardIndex index, string[] inList, string prefix, CancellationToken ct)
    {
        var gone = await InvoiceRegister.Full(db).Where(n => n.TrelloId != null && n.TrelloStage != null && n.TrelloStage != TrelloFlow.Paid &&
            !inList.Contains(n.TrelloId) && n.Events.Any(e => e.ExternalId == prefix + n.TrelloId)).ToListAsync(ct);
        var count = 0;
        foreach (var n in gone)
        {
            var old = n.TrelloId;
            n.TrelloId = null;
            var other = index.Match(n);
            n.TrelloId = old;
            if (other is { Ambiguous: false, Card: { } replacement } &&
                !await db.Danfes.AnyAsync(o => o.Id != n.Id && o.TrelloId == replacement.Id, ct)) continue;
            TrelloFlow.Departed(n,clock);
            n.Revision++;
            n.SyncedAt = n.AttemptedAt = clock.Now;
            n.SyncError = null;
            count++;
        }
        return count;
    }
}

public sealed class InvoiceWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<InvoiceWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = config.GetValue<int>("Tracking:IntervalMinutes");
        if (minutes <= 0) return;
        // A primeira leitura ocorre em segundo plano, depois da inicialização do servidor.
        await Task.Delay(TimeSpan.FromSeconds(30),stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Clamp(minutes,5,1440)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<InvoiceSync>().Run(null,stoppingToken);
                scope.ServiceProvider.GetRequiredService<TrackingCache>().Invalidate();
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            { log.LogWarning("Sincronização de notas interrompida. Nova tentativa no próximo intervalo."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
