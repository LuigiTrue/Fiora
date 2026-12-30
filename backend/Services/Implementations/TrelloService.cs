using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Fiora.Models;
using Fiora.Services.Interfaces;
using Fiora.Services.Tracking;

namespace Fiora.Services.Implementatios;

public sealed class TrelloService(HttpClient http, IOptions<TrelloOptions> options, TrelloState state, TimeProvider clock)
    : ITrelloService
{
    private readonly TrelloOptions settings = options.Value;
    private const int PageSize = 100;
    private static bool Id(string value) => value.Length == 24 && value.All(char.IsAsciiHexDigit);
    private static bool ShortLink(string value) => value.Length == 8 && value.All(char.IsAsciiLetterOrDigit);
    private static bool Credential(string value) => !string.IsNullOrWhiteSpace(value) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~' or '=' or '+' or '/');
    private bool Configured => Credential(settings.ApiKey) && Credential(settings.ApiToken);
    private bool BoardConfigured => Id(settings.BoardId) || ShortLink(settings.BoardId);
    // Aceita "APROVAÇÃO", "APROVAÇAO" ou "APROVACAO": o título do modelo nem sempre tem os acentos.
    private static readonly Regex PaymentModel = new(@"APROVA[CÇ][AÃÁ]O\s+DE\s+PAGAMENTO",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public TrelloStatus Status() => new(Configured, BoardConfigured, state.Connection.Read());

    public Task<TrelloMember> AccountAsync(CancellationToken token) => Account(token, false);
    private Task<TrelloMember> Account(CancellationToken token, bool refresh) =>
        state.Account.GetAsync(() => Get("members/me?fields=username,fullName", Member, token), token, refresh);

    public Task<TrelloBoard[]> BoardsAsync(CancellationToken token) =>
        state.Boards.GetAsync(() => Get("members/me/boards?filter=all&fields=name,shortLink,closed",
            data => data.EnumerateArray().Select(Board).ToArray(), token), token);

    public Task<TrelloStructure> BoardAsync(CancellationToken token) => Structure(token, false);

    public Task<TrelloStructure> CurrentBoardAsync(CancellationToken token) => Structure(token, true);

    private Task<TrelloStructure> Structure(CancellationToken token, bool refresh) =>
        state.Structure.GetAsync(() =>
        {
            if (!BoardConfigured) throw new TrelloException(503, "Configure o ID ou o shortLink do quadro no servidor.");
            return Get($"boards/{settings.BoardId}?fields=name,shortLink,closed&lists=all&list_fields=name,closed" +
                "&labels=all&members=all&member_fields=username,fullName&customFields=true", data =>
            {
                var board = Board(data);
                if (!Id(board.Id) || (ShortLink(settings.BoardId) ? board.ShortLink != settings.BoardId :
                    !board.Id.Equals(settings.BoardId, StringComparison.OrdinalIgnoreCase))) throw Invalid();
                return new TrelloStructure(board,
                    data.GetProperty("lists").EnumerateArray().Select(l =>
                        new TrelloList(Text(l, "id"), Text(l, "name"), l.GetProperty("closed").GetBoolean())).ToArray(),
                    data.GetProperty("labels").EnumerateArray().Select(l =>
                        new TrelloLabel(Text(l, "id"), Text(l, "name"), Optional(l, "color"))).ToArray(),
                    data.GetProperty("members").EnumerateArray().Select(Member).ToArray(),
                    data.GetProperty("customFields").EnumerateArray().Select(Field).ToArray());
            }, token);
        }, token, refresh);

    public Task<TrelloConnection> TestAsync(CancellationToken token) =>
        state.Connection.GetAsync(async () =>
        {
            var account = await Account(token, true);
            var structure = await Structure(token, true);
            return new TrelloConnection(account, structure, clock.GetUtcNow());
        }, token, true);

    private TrelloCardLink Link(JsonElement card, string boardId)
    {
        var id = Text(card, "id");
        var url = Text(card, "shortUrl");
        if (!Id(id) || Text(card, "idBoard") != boardId ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "trello.com" || !uri.IsDefaultPort || uri.UserInfo != "" ||
            !uri.AbsolutePath.StartsWith("/c/", StringComparison.Ordinal) || !ShortLink(uri.AbsolutePath[3..]))
            throw Invalid();
        return new(id, uri.GetLeftPart(UriPartial.Path));
    }

    private CardTask[] Tasks(JsonElement card)
    {
        var items = card.GetProperty("checklists").EnumerateArray().OrderBy(l => l.GetProperty("pos").GetDouble())
            .SelectMany(list => list.GetProperty("checkItems").EnumerateArray().OrderBy(i => i.GetProperty("pos").GetDouble())
                .Select(item => new CardTask(Text(item, "id"), Text(list, "name"), Text(item, "name"),
                    Text(item, "state") switch { "complete" => true, "incomplete" => false, _ => throw Invalid() })))
            .ToArray();
        if (items.Length == 0 || items.Any(i => !Id(i.Id)) || items.DistinctBy(i => (i.Checklist, i.Name)).Count() != items.Length)
            throw new TrelloException(409, "Confira se o modelo de pagamento contém um checklist com itens distintos.");
        return items;
    }

    private const string WithChecklist = "?fields=idBoard,name,desc,closed,idLabels,isTemplate&checklists=all&checkItem_fields=name,state,pos";

    private const int MaxTemplates = 20, CardPage = 1000, MaxArchivedPages = 20;

    private static bool Named(string name, string word) => InvoiceRules.Normalize(name).Contains(word, StringComparison.Ordinal);

    // Lista os modelos do quadro. O de “APROVAÇÃO DE PAGAMENTO” vem primeiro e serve de sugestão. Com `word`, o modelo que traz
    // essa palavra no nome passa à frente e, se não estiver à vista, é procurado entre os ocultos.
    public async Task<PaymentTemplate[]> TemplatesAsync(string boardId, CancellationToken token, string? word = null)
    {
        var found = (await Get($"boards/{boardId}/cards?filter=open&fields=isTemplate,name&limit={CardPage}", Models, token)).Models;
        if (word != null && !found.Any(c => Named(c.Name, word)))
        {
            // Sem os ocultos, os modelos à vista continuam disponíveis e a tela avisa que falta o esperado.
            try { found = [.. await state.Hidden.GetAsync(() => HiddenAsync(boardId, word, token), token), .. found]; }
            catch (TrelloException) { }
        }
        var ids = found.OrderBy(c => word != null && Named(c.Name, word) ? 0 : 1).ThenBy(c => PaymentModel.IsMatch(c.Name) ? 0 : 1)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Take(MaxTemplates).Select(c => c.Id).ToArray();
        if (ids.Length == 0) throw new TrelloException(409,
            "O quadro não tem modelos de cartão ativos. No Trello, abra o cartão base e escolha “Tornar modelo”.");
        var templates = new List<PaymentTemplate>();
        foreach (var id in ids)
        {
            // Um modelo sem checklist válido não impede o uso dos demais.
            try { templates.Add(await TemplateAsync(boardId, id, token)); }
            catch (TrelloException e) when (e.Status is 404 or 409) { }
        }
        return templates.Count > 0 ? templates.ToArray() : throw new TrelloException(409,
            "Nenhum modelo do quadro tem um checklist com itens distintos. Confira os modelos no Trello.");
    }

    private (TrelloModel[] Models, int Count, string? Last) Models(JsonElement data)
    {
        var cards = data.EnumerateArray().ToArray();
        return (cards.Where(c => c.GetProperty("isTemplate").GetBoolean()).Select(c => new TrelloModel(Text(c, "id"), Text(c, "name"))).ToArray(),
            cards.Length, cards.Length > 0 ? Text(cards[^1], "id") : null);
    }

    // “Ocultar da lista” arquiva o modelo no Trello, mas ele continua valendo para criar cartões. O quadro guarda anos de
    // cartões arquivados: lê do mais novo para o mais antigo e para na página em que o modelo aparece.
    private async Task<TrelloModel[]> HiddenAsync(string boardId, string word, CancellationToken token)
    {
        string? before = null;
        for (var page = 0; page < MaxArchivedPages; page++)
        {
            var (models, count, last) = await Get($"boards/{boardId}/cards?filter=closed&sort=-id&fields=isTemplate,name&limit={CardPage}" +
                (before == null ? "" : "&before=" + before), Models, token);
            var matches = models.Where(c => Named(c.Name, word)).ToArray();
            if (matches.Length > 0) return matches;
            if (count < CardPage) break;
            if (last == null || !Id(last) || last == before) throw Invalid();
            before = last;
        }
        throw new TrelloException(404, "O quadro não tem modelo com " + word + " no nome.");
    }

    public async Task<PaymentTemplate> TemplateAsync(string boardId, string templateId, CancellationToken token)
    {
        if (!Id(templateId)) throw new TrelloException(400, "Escolha um modelo do quadro.");
        return await Get($"cards/{templateId}{WithChecklist}", card =>
        {
            if (Text(card, "id") != templateId || Text(card, "idBoard") != boardId ||
                !card.GetProperty("isTemplate").GetBoolean()) throw Invalid();
            return new PaymentTemplate(templateId, Text(card, "name"), Text(card, "desc"),
                card.GetProperty("idLabels").EnumerateArray().Select(l => l.GetString() ?? throw Invalid()).ToArray(), Tasks(card));
        }, token);
    }

    public async Task ApplyChecklistAsync(string boardId, string cardId, string marker, CardTask[] tasks, CancellationToken token)
    {
        // A cópia recebe IDs novos. Nunca use os IDs do modelo para gravar.
        var copied = await Get($"cards/{cardId}{WithChecklist}", card =>
        {
            if (Text(card, "id") != cardId || Text(card, "idBoard") != boardId ||
                card.GetProperty("isTemplate").GetBoolean() || card.GetProperty("closed").GetBoolean() ||
                !Text(card, "desc").EndsWith(marker, StringComparison.Ordinal)) throw Invalid();
            return Tasks(card);
        }, token);
        var targets = copied.ToDictionary(i => (i.Checklist, i.Name));
        if (copied.Length != tasks.Length || tasks.Any(t => !targets.ContainsKey((t.Checklist, t.Name))) ||
            copied.Any(c => tasks.Any(t => t.Id == c.Id))) throw Invalid();
        foreach (var task in tasks)
        {
            var copy = targets[(task.Checklist, task.Name)];
            if (!task.Complete || copy.Complete) continue;
            var status = task.Complete ? "complete" : "incomplete";
            await Send($"cards/{cardId}/checkItem/{copy.Id}", data =>
            {
                if (Text(data, "id") != copy.Id || Text(data, "state") != status) throw Invalid();
                return true;
            }, token, JsonContent.Create(new { state = status }), HttpMethod.Put);
        }
    }

    public async Task<TrelloCardLink> CreateCardAsync(string boardId, InvoiceCardRequest input, string marker, CancellationToken token)
    {
        var payload = new Dictionary<string, object>
        {
            ["name"] = input.Title.Trim(), ["desc"] = input.Description.Trim() + "\n\n" + marker,
            ["idList"] = input.ListId, ["pos"] = "bottom",
            ["idCardSource"] = input.TemplateId, ["keepFromSource"] = "checklists"
        };
        if (input.LabelIds is { Length: > 0 }) payload["idLabels"] = input.LabelIds;
        payload["due"] = input.Due.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            + "T23:59:00-03:00";
        var (link, archived) = await Send("cards", card => (Link(card, boardId), card.TryGetProperty("closed", out var closed) && closed.ValueKind == JsonValueKind.True),
            token, JsonContent.Create(payload));
        // O modelo pode estar arquivado (oculto). A cópia precisa aparecer na lista.
        if (archived)
            await Send($"cards/{link.Id}", card => Text(card, "id") == link.Id && !card.GetProperty("closed").GetBoolean() ? true : throw Invalid(),
                token, JsonContent.Create(new { closed = false }), HttpMethod.Put);
        return link;
    }

    public Task<TrelloCardLink?> FindCardAsync(string boardId, string marker, CancellationToken token) =>
        Get<TrelloCardLink?>($"boards/{boardId}/cards?filter=all&sort=-id&limit=1000&fields=idBoard,desc,shortUrl", data =>
        {
            var matches = data.EnumerateArray().Where(c => Text(c, "desc").Contains(marker, StringComparison.Ordinal))
                .Take(2).ToArray();
            return matches.Length == 1 ? Link(matches[0], boardId) : null;
        }, token);

    public async Task<TrelloPage<TrelloCard>> CardsAsync(string? before, CancellationToken token)
    {
        var page = Paging(before);
        var board = (await BoardAsync(token)).Board;
        return await Get($"boards/{board.Id}/cards?filter=all&sort=-id&fields=name,idBoard,idList,closed" +
            $"&attachments=true&attachment_fields=name,mimeType,bytes,isUpload&{page}", data =>
        {
            var cards = data.EnumerateArray().Select(card =>
            {
                if (Text(card, "idBoard") != board.Id) throw Invalid();
                var attachments = card.GetProperty("attachments").EnumerateArray().Select(a =>
                    new TrelloAttachment(Text(a, "id"), Text(a, "name"), Optional(a, "mimeType"),
                        a.TryGetProperty("bytes", out var bytes) && bytes.ValueKind == JsonValueKind.Number ? bytes.GetInt64() : null,
                        a.GetProperty("isUpload").GetBoolean())).ToArray();
                return new TrelloCard(Text(card, "id"), Text(card, "name"), Text(card, "idList"),
                    card.GetProperty("closed").GetBoolean(), attachments);
            }).ToArray();
            return new TrelloPage<TrelloCard>(cards, cards.Length == PageSize ? cards[^1].Id : null);
        }, token);
    }

    public async Task<TrelloPage<TrelloComment>> CommentsAsync(string cardId, string? before, CancellationToken token)
    {
        if (!Id(cardId)) throw new TrelloException(400, "Informe o ID completo do cartão.");
        var page = Paging(before);
        var board = (await BoardAsync(token)).Board;
        // Não consulte o histórico de cartões de outros quadros acessíveis ao token.
        var owner = await Get($"cards/{cardId}?fields=idBoard", data => Text(data, "idBoard"), token);
        if (owner != board.Id) throw new TrelloException(404, "Cartão indisponível neste quadro.");
        return await Get($"cards/{cardId}/actions?filter=commentCard&fields=data,date,type,idMemberCreator&memberCreator=false&{page}", data =>
        {
            var comments = data.EnumerateArray().Select(action =>
            {
                var body = action.GetProperty("data");
                if (Text(action, "type") != "commentCard" || Text(body.GetProperty("card"), "id") != cardId ||
                    Text(body.GetProperty("board"), "id") != board.Id) throw Invalid();
                return new TrelloComment(Text(action, "id"), Text(body, "text"),
                    action.GetProperty("date").GetDateTimeOffset(), Text(action, "idMemberCreator"));
            }).ToArray();
            return new TrelloPage<TrelloComment>(comments, comments.Length == PageSize ? comments[^1].Id : null);
        }, token);
    }

    public async Task<TrelloAttachment> AttachAsync(string cardId, string name, byte[] bytes, string mime, CancellationToken token)
    {
        if (!Id(cardId)) throw Invalid();
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(name), "name");
        content.Add(new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue(mime) } }, "file", name);
        return await Send($"cards/{cardId}/attachments", item => {
            if (!Id(Text(item,"id")) || !item.GetProperty("isUpload").GetBoolean() ||
                Text(item,"name") != name || item.GetProperty("bytes").GetInt64() != bytes.LongLength) throw Invalid();
            return new TrelloAttachment(Text(item,"id"), name, mime, bytes.LongLength, true);
        },token,content);
    }

    /// <summary>Remove um anexo enviado pelo Fiora. Recusas do Trello chegam como 422 com <c>Rejected</c>.</summary>
    public async Task DeleteAttachmentAsync(string cardId, string attachmentId, CancellationToken token)
    {
        if (!Id(cardId) || !Id(attachmentId)) throw Invalid();
        try { await Send($"cards/{cardId}/attachments/{attachmentId}", _ => true, token, null, HttpMethod.Delete); }
        // A leitura do cartão acabou de funcionar: recusa genérica aqui indica token sem permissão de escrita.
        // Chave ou token inválidos continuam como erro de configuração.
        catch (TrelloException ex) when (ex.Status is 502 or 404 && !ex.Message.Contains("chave da API", StringComparison.Ordinal)
            && !ex.Message.Contains("recusou o token", StringComparison.Ordinal))
        { throw new TrelloException(422, "O Trello não permitiu remover o anexo anterior. Confira a permissão de escrita do token.", rejected: true); }
    }

    /// <summary>
    /// Baixa um anexo enviado ao cartão. O endereço da API exige o token no cabeçalho; se o Trello encaminhar para o armazenamento,
    /// a segunda leitura segue sem o token.
    /// </summary>
    public async Task<byte[]> DownloadAsync(string cardId, TrelloAttachment file, int maxBytes, CancellationToken token)
    {
        if (!Id(cardId) || !Id(file.Id) || !file.IsUpload) throw Invalid();
        var large = new TrelloException(413, "O anexo passa do tamanho aceito para leitura.");
        if (file.Bytes > maxBytes) throw large;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var request = Authorized(HttpMethod.Get, $"cards/{cardId}/attachments/{file.Id}/download/{Uri.EscapeDataString(file.Name)}");
            state.Reserve(false);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var target = response.Headers.Location;
                response.Dispose();
                if (target is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" } || !FileHost(target.Host)) throw Invalid();
                response = await http.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            }
            using (response)
            {
                if (response.StatusCode == HttpStatusCode.TooManyRequests) throw state.Pause(response.Headers.RetryAfter?.Delta);
                if (!response.IsSuccessStatusCode)
                    throw new TrelloException((int)response.StatusCode >= 500 ? 503 : 404, "O Trello não entregou o anexo do cartão.");
                using var data = new MemoryStream();
                await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
                var buffer = new byte[81920];
                for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
                {
                    if (data.Length + read > maxBytes) throw large;
                    data.Write(buffer, 0, read);
                }
                return data.ToArray();
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw Timeout(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        { throw new TrelloException(503, "Falha na comunicação com o Trello. Confira a conexão e tente novamente."); }
    }

    private static bool FileHost(string host) => host is "trello.com" or "s3.amazonaws.com" ||
        host.EndsWith(".trello.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".amazonaws.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Marca ou desmarca um item do checklist do cartão.</summary>
    public async Task CheckItemAsync(string cardId, string itemId, bool complete, CancellationToken token)
    {
        if (!Id(cardId) || !Id(itemId)) throw new TrelloException(400, "Item do checklist inválido.");
        var status = complete ? "complete" : "incomplete";
        try
        {
            await Send($"cards/{cardId}/checkItem/{itemId}", data => Text(data, "id") == itemId && Text(data, "state") == status ? true : throw Invalid(),
                token, JsonContent.Create(new { state = status }), HttpMethod.Put);
        }
        catch (TrelloException ex) when (ex.Rejected)
        { throw new TrelloException(422, "O Trello não aceitou a marcação. Confira se o item ainda existe e a permissão de escrita do token.", rejected: true); }
    }

    public async Task UpdateDescriptionAsync(string cardId, string description, CancellationToken token)
    {
        if (!Id(cardId) || description.Length > 16384) throw Invalid();
        await Send($"cards/{cardId}", card => Text(card, "id") == cardId ? true : throw Invalid(), token,
            JsonContent.Create(new { desc = description }), HttpMethod.Put);
    }

    private const string TrackingFields = "fields=name,idBoard,desc,idList,shortUrl,closed,isTemplate,due,labels" +
        "&attachments=true&attachment_fields=name,mimeType,bytes,isUpload&checklists=all&checkItem_fields=name,state,pos";

    private TrackingCard ReadTrackingCard(JsonElement c, string boardId)
    {
        var link = Link(c, boardId);
        // A ordem é a do cartão. Sem posição na resposta, vale a ordem recebida.
        static double Position(JsonElement item) => item.TryGetProperty("pos",out var pos) && pos.ValueKind == JsonValueKind.Number ? pos.GetDouble() : 0;
        var tasks = c.GetProperty("checklists").EnumerateArray().OrderBy(Position)
            .SelectMany(list => list.GetProperty("checkItems").EnumerateArray().OrderBy(Position).Select(item =>
                new CardTask(Text(item,"id"), Text(list,"name"), Text(item,"name"),
                    Text(item,"state") switch { "complete" => true, "incomplete" => false, _ => throw Invalid() }))).ToArray();
        return new(link.Id, Text(c,"name"), Text(c,"desc"), Text(c,"idList"), link.Url,
            c.GetProperty("closed").GetBoolean() || c.GetProperty("isTemplate").GetBoolean(),
            c.GetProperty("attachments").EnumerateArray().Select(a => new TrelloAttachment(
                Text(a,"id"),Text(a,"name"),Optional(a,"mimeType"),
                a.TryGetProperty("bytes",out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : null,
                a.GetProperty("isUpload").GetBoolean())).ToArray(), tasks,
            c.TryGetProperty("due",out var due) && due.ValueKind == JsonValueKind.String ? due.GetDateTimeOffset() : null,
            c.TryGetProperty("labels",out var labels) && labels.ValueKind == JsonValueKind.Array
                ? labels.EnumerateArray().Select(l => Optional(l,"name") ?? "").Where(l => l.Length > 0).ToArray() : null);
    }

    public async Task<TrackingCard[]> TrackingCardsAsync(string boardId, string listId, CancellationToken token)
    {
        var board = await BoardAsync(token);
        if (!Id(boardId) || !Id(listId) || board.Board.Id != boardId || !board.Lists.Any(l => l.Id == listId && !l.Closed))
            throw Invalid();
        var all = new Dictionary<string,TrackingCard>();
        var before = "";
        while (true)
        {
            var cards = await Get($"lists/{listId}/cards?filter=open&sort=-id&limit=1000{before}&{TrackingFields}",
                d => d.EnumerateArray().Select(c => ReadTrackingCard(c,boardId)).ToArray(), token);
            foreach (var card in cards)
                if (card.ListId != listId || !all.TryAdd(card.Id,card)) throw Invalid();
            if (cards.Length < 1000) return all.Values.Where(c => !c.Closed).ToArray();
            before = "&before=" + cards[^1].Id;
        }
    }

    // Apenas o GET individual pode comprovar perda de acesso. Falhas de quadro e de histórico são erros.
    public async Task<TrackingCard?> TrackedCardAsync(string boardId, string cardId, CancellationToken token)
    {
        if (!Id(cardId) || (await BoardAsync(token)).Board.Id != boardId) throw Invalid();
        try
        {
            var card = await Send($"cards/{cardId}?{TrackingFields}", c => ReadTrackingCard(c,boardId),
                token,null,probeCard:true);
            return card.Id == cardId ? card : throw Invalid();
        }
        catch (TrelloException e) when (e.Status == 404) { return null; }
    }

    public async Task<ListMove[]> MovesAsync(string boardId, string cardId, CancellationToken token)
    {
        if (!Id(cardId) || (await BoardAsync(token)).Board.Id != boardId) throw Invalid();
        var history = new List<ListMove>();
        var cursor = "";
        while (true)
        {
            var page = await Get($"cards/{cardId}/actions?filter=updateCard:idList&limit=1000&memberCreator=false{cursor}",
                data => data.EnumerateArray().Select(a =>
                {
                    var d = a.GetProperty("data");
                    if (Text(d.GetProperty("card"),"id") != cardId || Text(d.GetProperty("board"),"id") != boardId) throw Invalid();
                    return new ListMove(Text(a,"id"), Text(d.GetProperty("listBefore"),"id"),
                        Text(d.GetProperty("listAfter"),"id"), a.GetProperty("date").GetDateTimeOffset());
                }).ToArray(), token);
            history.AddRange(page);
            if (page.Length < 1000) return history.ToArray();
            if (!Id(page[^1].Id) || cursor == "&before=" + page[^1].Id) throw Invalid();
            cursor = "&before=" + page[^1].Id;
        }
    }

    private static string Paging(string? before) => before == null ? $"limit={PageSize}" :
        Id(before) ? $"limit={PageSize}&before={before}" : throw new TrelloException(400, "Cursor de consulta inválido.");

    private TrelloMember Member(JsonElement item) => new(Text(item, "id"), Text(item, "username"), Text(item, "fullName"));
    private TrelloBoard Board(JsonElement item) => new(Text(item, "id"), Text(item, "name"),
        Text(item, "shortLink"), item.GetProperty("closed").GetBoolean());

    private TrelloCustomField Field(JsonElement field) => new(Text(field, "id"), Text(field, "name"), Text(field, "type"),
        field.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array ?
            options.EnumerateArray().Select(o => new TrelloOption(Text(o, "id"), Text(o.GetProperty("value"), "text"))).ToArray() : []);

    private string? Optional(JsonElement item, string property)
    {
        var text = item.TryGetProperty(property, out var value) ? value.GetString() : null;
        // Bloqueia também texto livre que reflita as credenciais.
        if (text != null && (text.Contains(settings.ApiKey, StringComparison.Ordinal) ||
            text.Contains(settings.ApiToken, StringComparison.Ordinal))) throw Invalid();
        return text;
    }

    private string Text(JsonElement item, string property) => Optional(item, property) ?? throw Invalid();
    private static TrelloException Invalid() => new(502, "O Trello devolveu dados inesperados. Tente novamente.");

    private HttpRequestMessage Authorized(HttpMethod method, string path)
    {
        if (!Configured) throw new TrelloException(503, "Configure as credenciais do Trello no servidor.");
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("OAuth",
            $"oauth_consumer_key=\"{settings.ApiKey}\", oauth_token=\"{settings.ApiToken}\"");
        return request;
    }

    private Task<T> Get<T>(string path, Func<JsonElement, T> read, CancellationToken token) =>
        Send(path, read, token, null);

    private async Task<T> Send<T>(string path, Func<JsonElement, T> read, CancellationToken token, HttpContent? content, HttpMethod? method = null, bool probeCard = false)
    {
        token.ThrowIfCancellationRequested();
        using var request = Authorized(method ?? (content == null ? HttpMethod.Get : HttpMethod.Post), path);
        request.Content = content;
        request.Headers.Accept.Add(new("application/json"));
        state.Reserve(path.StartsWith("members/", StringComparison.Ordinal));
        try
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                if (content != null && (int)response.StatusCode is 400 or 401 or 403 or 404 or 422)
                {
                    var message = content is MultipartFormDataContent
                        ? "O Trello recusou o anexo. Confira o tamanho do arquivo e a permissão de escrita."
                        : response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized
                        ? "O Trello recusou a criação. Confira a permissão de escrita do token e da conta no quadro."
                        : "O Trello recusou o cartão. Confira a lista e os campos e tente novamente.";
                    throw new TrelloException(422, message, rejected: true);
                }
                if (probeCard && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    var reason = (await response.Content.ReadAsStringAsync(token)).Trim();
                    if (reason.Equals("unauthorized card permission requested",StringComparison.OrdinalIgnoreCase))
                        throw new TrelloException(404,"Acesso a este cartão indisponível.");
                }
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    var reason = (await response.Content.ReadAsStringAsync(token)).Trim();
                    if (reason.Equals("invalid key", StringComparison.OrdinalIgnoreCase))
                        throw new TrelloException(502, "O Trello recusou a chave da API. Confira a chave do Power-Up no servidor.");
                    if (reason.Equals("invalid token", StringComparison.OrdinalIgnoreCase))
                        throw new TrelloException(502, "O Trello recusou o token. Confira a validade e se ele pertence à chave configurada.");
                }
                var retry = response.Headers.RetryAfter;
                throw response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => new TrelloException(502, "O Trello recusou as credenciais. Verifique a chave e a validade do token."),
                    HttpStatusCode.Forbidden => new TrelloException(502, "A conta do Trello não tem permissão de leitura. Confira o acesso ao quadro."),
                    HttpStatusCode.NotFound => new TrelloException(404, "Recurso não encontrado no Trello. Confira o identificador e o acesso da conta."),
                    HttpStatusCode.TooManyRequests => state.Pause(retry?.Delta ?? retry?.Date - clock.GetUtcNow()),
                    HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => Timeout(),
                    _ => new TrelloException(503, "O Trello está indisponível. Tente novamente mais tarde.")
                };
            }
            var body = await response.Content.ReadAsByteArrayAsync(token);
            // DELETE pode responder sem corpo. As leituras de dados recusam o elemento vazio.
            if (body.Length == 0) return read(default);
            using var json = JsonDocument.Parse(body);
            return read(json.RootElement);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw Timeout(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        { throw new TrelloException(503, "Falha na comunicação com o Trello. Confira a conexão e tente novamente."); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        { throw Invalid(); }
    }

    private static TrelloException Timeout() => new(504, "O Trello demorou para responder. Tente novamente.");
}
