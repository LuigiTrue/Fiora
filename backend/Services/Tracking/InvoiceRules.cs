using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Fiora.Domain.Entities;
using Fiora.Models;

namespace Fiora.Services.Tracking;

public sealed record FiscalFacts(string? Text,
    [property: Required] string[] PaymentCodes, string? Billing, string? Bank, string? Branch,
    string? Account, string? Pix, string? Mode,
    [property: Required] string[] Contracts,
    [property: Required] string[] Quotes,
    [property: Required] bool Ambiguous, bool? Irregular);

public sealed class TrackingClock(TimeProvider time, IConfiguration config)
{
    private readonly TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(config["Tracking:TimeZone"] ?? "America/Sao_Paulo");
    public DateTimeOffset Now => time.GetUtcNow();
    public DateOnly Day(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, zone).DateTime);
    public DateOnly Today => Day(Now);
    public void Log(Danfe n, string kind, string detail, string actor, string source = "Manual",
        DateOnly? day = null, string? externalId = null) =>
        n.Events.Add(new() { Kind = kind, Source = source, Author = actor, Created = Now,
            Day = day ?? Today, Detail = detail, ExternalId = externalId });
}

public sealed class InvoiceRules(TrackingClock clock)
{
    public const string Open = "Confirmada", Possible = "Possível", Unknown = "Não verificada", Closed = "Resolvida";
    public static string Normalize(string text) => string.Concat(text.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToUpperInvariant();

    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    public const string ExpectedContract = "45/2022";
    // Palavra-chave (colada ou não ao número), "de gestão" e "nº" opcionais e o número como o fornecedor escreveu:
    // 45/2022, 45-2022, 45 2022, 45 de 2022, 45/22, 452022 ou 0452022.
    private static readonly Regex Contract = Rx(@"\b(?:CONTRATO|CONTR|CONT|CTO|C\.?G)\.?(?:\s*DE)?(?:\s*GESTAO)?[\s.:#,;º°ª-]*" +
        @"(?:(?:NUMERO|NUM|NRO|NR|NO|N)(?![A-Z])[\s.:#º°ª-]*)?(\d{1,8}(?:\s*[/.\\-]\s*|\s+DE\s+)\d{2,4}(?!\d)|\d{1,6}\s20\d\d(?!\d)|\d{4,10}(?!\d))");
    // Sem palavra-chave, só a grafia do próprio 45/2022 conta, para não confundir com datas e outros números.
    private static readonly Regex Bare = Rx(@"(?<![\d/.,-])0*45\s*(?:/\s*(?:20)?22|[.\\-]\s*2022)(?![\d/.,])");
    private static readonly Regex Quote = Rx(@"(?<![0-9])[0-9]{7}(?![0-9])");

    private static readonly Regex Bank = Rx(@"\b(?:BANCO|BCO)\.?\s*[:=-]?\s*(\d{3}\b|[A-Z][A-Z ]{1,50}?)(?=\s*(?:[,;/.\n]|AG(?:ENCIA)?\b|CONTA\b|$))");
    private static readonly Regex Branch = Rx(@"\bAG(?:ENCIA)?\.?[\s:=-]*(\d{1,6}(?:-[\dX])?)\b");
    private static readonly Regex Account = Rx(@"\b(?:CONTA(?:\s+CORRENTE)?|C/C|CC)\.?(?:\s+N[º°.]?)?[\s:=-]*([\d.]{2,18}(?:-[\dX])?)\b");
    private static readonly Regex Pix = Rx(@"\bPIX(?:\s*\((?:CPF|CNPJ|EMAIL|TELEFONE)\)|\s+(?:CPF|CNPJ|EMAIL|TELEFONE))?[\s:=\-]*(\S+@\S+\.\w+|[0-9A-F]{8}-(?:[0-9A-F]{4}-){3}[0-9A-F]{12}|[+\d(][\d.() /-]{8,22}\d)\b");

    public static FiscalFacts Extract(string? text, string[] codes, string? billing, bool? irregular)
    {
        var value = Normalize(text ?? "");
        string? Read(Regex regex) => regex.Match(value) is { Success: true } m ? m.Groups[1].Value.Trim() : null;
        var found = Contract.Matches(value).Select(m => (m, number: ContractNumber(m.Groups[1].Value))).Where(x => x.number != null).ToList();
        var contracts = found.Select(x => x.number!).Distinct().ToArray();
        if (contracts.Length == 0 && Bare.IsMatch(value)) contracts = [ExpectedContract];
        // O contrato escrito tudo junto (0452022) tem sete dígitos e não pode virar candidato a cotação.
        var rest = found.Aggregate(value, (acc, x) => acc.Remove(x.m.Groups[1].Index, x.m.Groups[1].Length)
            .Insert(x.m.Groups[1].Index, new string(' ', x.m.Groups[1].Length)));
        var numbers = Quote.Matches(rest).Select(m => m.Value).Distinct().ToArray();
        var modes = codes.Select(c => c switch { "15" => "Boleto", "17" or "20" => "Pix",
            "16" or "18" => "Transferência", _ => null }).OfType<string>().Distinct().ToList();
        if (modes.Count == 0)
        {
            if (Regex.IsMatch(value, @"\bBOLETOS?\b")) modes.Add("Boleto");
            if (Regex.IsMatch(value, @"\bPIX\b")) modes.Add("Pix");
            if (Regex.IsMatch(value, @"\b(?:TRANSFERENCIA|TED|DOC|DEPOSITO BANCARIO)\b")) modes.Add("Transferência");
        }
        return new(text, codes, billing, Read(Bank), Read(Branch), Read(Account), Read(Pix),
            modes.Count == 1 ? modes[0] : null, contracts, numbers,
            numbers.Length > 1, irregular);
    }

    /// <summary>Lê "45/2022", "45 2022", "45/22", "452022" e variações como número/ano, sem zeros à esquerda.</summary>
    public static string? ContractNumber(string raw)
    {
        var parts = Regex.Split(raw.Trim(), @"\s*[/.\\-]\s*|\s+DE\s+|\s+");
        string number, year;
        if (parts.Length == 2) (number, year) = (parts[0], parts[1]);
        else if (Regex.Match(parts[0], @"^0*(\d{1,6}?)(20\d\d)$") is { Success: true } joined)
            (number, year) = (joined.Groups[1].Value, joined.Groups[2].Value);
        // Quatro dígitos só valem como número e ano curto (4522) quando o ano é plausível.
        else if (parts[0].Length == 4 && !parts[0].StartsWith("20") && parts[0][2..] is var tail && string.CompareOrdinal(tail, "15") >= 0 && string.CompareOrdinal(tail, "35") <= 0)
            (number, year) = (parts[0][..2], tail);
        else return null;
        number = number.TrimStart('0');
        if (year.Length == 2) year = "20" + year;
        return number.Length is 0 or > 6 || !Regex.IsMatch(year, @"^20\d\d$") ? null : number + "/" + year;
    }

    /// <summary>
    /// O que falta, em poucas palavras, para quem vai corrigir no Trello. A descrição e a evidência gravadas continuam
    /// sendo a referência; este texto é só apresentação e não entra no histórico.
    /// </summary>
    public static string Label(string kind, string description, string state, string evidence)
    {
        var unverified = state == Unknown;
        return (kind, description) switch
        {
            ("Contrato", "Contrato ausente") => "Sem contrato " + ExpectedContract,
            ("Contrato", "Contrato divergente") => "Contrato " + evidence.Replace("Identificado ", "") + ", não " + ExpectedContract,
            ("Contrato", "Conferir contratos") => "Mais de um contrato: " + evidence,
            ("Contrato", _) => "Contrato não conferido",
            ("Número da cotação", "Conferir números candidatos") => "Nº de cotação ambíguo: " + evidence,
            ("Número da cotação", "Número não identificado na nota") => "Sem nº de cotação na nota",
            ("Número da cotação", _) => "Nº de cotação não conferido",
            ("NF assinada", _) => "Falta NF assinada",
            ("Cotação", _) => unverified ? "Cotação não conferida" : "Falta a cotação",
            ("Boleto", _) => unverified ? "Boleto não conferido" : "Falta o boleto",
            (Checklist, _) => "Falta no checklist: " + evidence,
            (Correction, _) => "Carta de correção: " + evidence.ToLowerInvariant(),
            ("Pagamento", "Chave Pix não identificada") => "Sem chave Pix",
            ("Pagamento", "Dados bancários incompletos") => "Dados bancários incompletos",
            ("Pagamento", _) => "Forma de pagamento indefinida",
            ("Cartão", _) => "Cartão não vinculado",
            ("Identificação", _) => evidence.StartsWith("Ficha criada pelo cartão") ? "Falta o XML" : "Sem chave de acesso",
            ("Situação fiscal", _) => "Situação fiscal irregular",
            _ => description
        };
    }

    /// <summary>Pendência das etiquetas do cartão que só a carta de correção do fornecedor resolve.</summary>
    public const string Correction = "Carta de correção";
    /// <summary>Itens do checklist sem marcação, além de NF assinada, Cotação e Boleto, que têm pendência própria.</summary>
    public const string Checklist = "Checklist";
    /// <summary>
    /// A pendência do checklist inclui a entrada no sistema. O nome do item é o do cartão no Trello ("Entrada no sistema",
    /// "Dar entrada no Soul MV"), por isso basta citar a entrada.
    /// </summary>
    public static bool AwaitsEntry(string evidence) => Normalize(evidence).Contains("ENTRADA");
    private const string ByLabel = "Etiqueta do Trello";
    // Etiqueta do quadro, como aparece no cartão, e a pendência do XML que ela já responde.
    private static readonly (string Label, string Text, string Kind)[] CorrectionLabels =
        [("SEM COTACAO", "SEM COTAÇÃO", "Número da cotação"), ("SEM CONTRATO", "SEM CONTRATO DE GESTÃO", "Contrato")];

    public static string Priority(int? days, InvoiceSettings settings) =>
        days is null ? "Indeterminada" : days < 0 ? "Vencida" : days <= settings.Critical ? "Crítica"
        : days <= settings.High ? "Alta" : days <= settings.Moderate ? "Moderada" : "Normal";

    public void Evaluate(Danfe n, FiscalFacts? facts, CardTask[]? tasks = null, string[]? labels = null)
    {
        if (n.TrelloStage is TrelloFlow.Analysis or TrelloFlow.Paid)
        {
            n.Operation = n.TrelloStage;
            return;
        }
        var current = new HashSet<string>();
        var inList = n.TrelloStage is TrelloFlow.InList or TrelloFlow.Returned;
        var known = n.Issues.SingleOrDefault(x => x.Kind == Correction && (x.State != Closed || x.Reviewed));
        bool Had(string text) => known?.Evidence.Contains(text) == true;
        // Sem leitura do cartão (edição local), valem as etiquetas da última sincronização, guardadas na própria pendência.
        bool On((string Label, string Text, string Kind) c) => labels == null ? inList && Had(c.Text)
            : labels.Any(l => Regex.Replace(Normalize(l), @"\s+", " ").Contains(c.Label));
        // Etiqueta retirada do cartão: a carta chegou. O XML continua sem o dado, mas a pendência dele não volta.
        foreach (var c in CorrectionLabels.Where(c => labels != null && Had(c.Text) && !On(c)))
        {
            var issue = n.Issues.SingleOrDefault(x => x.Kind == c.Kind);
            // Já baixada antes, ou reaberta por alguém depois disso.
            if (issue?.Reviewed == true || known!.State == Closed && issue?.Source == ByLabel) continue;
            if (issue == null) n.Issues.Add(issue = new() { Kind = c.Kind, Identified = clock.Now });
            issue.Description = "Resolvido por carta de correção";
            issue.Evidence = $"Etiqueta {c.Text} retirada do cartão";
            issue.Source = ByLabel;
            issue.State = Closed;
            issue.Reviewed = true;
            issue.Resolved = clock.Now;
            issue.Resolver = "Fiora";
        }
        // Contrato ou número resolvido à mão (carta registrada no Fiora) não volta por causa da etiqueta.
        var marked = CorrectionLabels.Where(c => On(c) &&
            !n.Issues.Any(x => x.Kind == c.Kind && x.Reviewed && x.State == Closed && x.Resolver != "Fiora")).ToArray();
        void Flag(string kind, string description, string state, string evidence, string source = "XML")
        {
            // A etiqueta já diz o que fazer: uma pendência só, a carta de correção.
            if (marked.Any(c => c.Kind == kind)) return;
            current.Add(kind);
            var issue = n.Issues.SingleOrDefault(x => x.Kind == kind);
            if (issue == null)
            {
                issue = new() { Kind = kind };
                n.Issues.Add(issue);
            }
            if (issue.Reviewed || issue.State == state && issue.Evidence == evidence && issue.Description == description) return;
            if (issue.State is "" or Closed)
            {
                issue.Identified = clock.Now;
                clock.Log(n, "Abertura", kind + " · " + description, "Fiora", source);
            }
            else clock.Log(n, "Reavaliação", $"{kind} · {issue.State} → {state} · {issue.Evidence} → {evidence}", "Fiora", source);
            issue.Description = description;
            issue.State = state;
            issue.Evidence = evidence;
            issue.Source = source;
            issue.Resolved = null;
            issue.Resolver = null;
        }
        if (facts == null)
        {
            Flag("Contrato", "Conferir dizeres do contrato", Unknown, "Sem XML", "Cadastro");
            if (n.QuotationId == null && n.Quotation == null) Flag("Número da cotação", "Conferir número na nota", Unknown, "Sem XML", "Cadastro");
        }
        else
        {
            if (facts.Irregular == true) Flag("Situação fiscal", "Verificar situação fiscal", Open, n.FiscalState ?? "Irregular");
            if (facts.Contracts.Length == 0)
                Flag("Contrato", "Contrato ausente", Open, ExpectedContract + " não identificado em infCpl");
            else if (facts.Contracts.Length > 1)
                Flag("Contrato", "Conferir contratos", Possible, string.Join(", ", facts.Contracts));
            else if (facts.Contracts[0] != ExpectedContract)
                Flag("Contrato", "Contrato divergente", Open, "Identificado " + facts.Contracts[0]);
            if (n.QuotationId == null && n.Quotation == null && facts.Ambiguous)
                Flag("Número da cotação", "Conferir números candidatos", Possible, string.Join(", ", facts.Quotes));
            else if (n.QuotationId == null && n.Quotation == null && facts.Quotes.Length == 0)
                Flag("Número da cotação", "Número não identificado na nota", Open, "Sem referência inequívoca de 7 dígitos em infCpl");
        }
        bool? Checked(string name)
        {
            var items = tasks?.Where(t => Normalize(t.Name.Trim()) == name).ToArray();
            return items?.Length > 0 ? items.All(t => t.Complete) : null;
        }
        const string checklist = "Checklist do Trello";
        if (tasks == null && inList)
        {
            // Uma edição local não substitui a evidência do checklist da última sincronização.
            current.Add("NF assinada");
            current.Add("Cotação");
            current.Add(Checklist);
            if (n.PaymentMode is not ("Pix" or "Transferência")) current.Add("Boleto");
        }
        if (marked.Length > 0)
            Flag(Correction, "Pedir carta de correção ao fornecedor", Open, string.Join(" e ", marked.Select(c => c.Text)), ByLabel);
        var others = tasks?.Where(t => !t.Complete && Normalize(t.Name.Trim()) is not ("NF ASSINADA" or "COTACAO" or "BOLETO"))
            .Select(t => t.Name.Trim()).Where(t => t.Length > 0).Distinct().ToArray();
        if (others is { Length: > 0 })
            Flag(Checklist, "Completar o checklist do cartão", Possible, string.Join(", ", others), checklist);
        if (Checked("NF ASSINADA") == false)
            Flag("NF assinada","Conferir NF assinada",Open,"Item NF assinada desmarcado",checklist);
        if (Checked("COTACAO") == false)
            Flag("Cotação","Conferir documento da cotação",Possible,"Item Cotação desmarcado",checklist);
        else if (Checked("COTACAO") == null && n.QuoteState != "Localizada" && !current.Contains("Cotação"))
            Flag("Cotação", "Conferir documento da cotação", n.QuoteState switch
            { "Não localizada" => Open, "Aguardando conferência" => Possible, _ => Unknown },
                n.QuoteState ?? "Acervo não consultado", n.QuoteState == null ? "Fiora" : "Manual");

        var mode = n.PaymentMode;
        if (mode is not ("Pix" or "Transferência") && Checked("BOLETO") == false)
            Flag("Boleto","Verificar boleto",Possible,"Item Boleto desmarcado",checklist);
        if (mode == "Boleto" || mode == null && Checked("BOLETO") == true)
        {
            if (!current.Contains("Boleto") && Checked("BOLETO") != true && n.HasSlip != true)
                Flag("Boleto", "Verificar boleto", n.HasSlip == false ? Possible : Unknown,
                    n.HasSlip == false ? "Nenhum anexo com nome e metadados de boleto" : "Anexos não verificados", "Trello");
        }
        else if (mode == "Pix" && facts?.Pix == null)
            Flag("Pagamento", "Chave Pix não identificada", facts == null ? Unknown : Possible, "Conferir a chave com fonte autorizada");
        else if (mode == "Transferência" && (facts?.Bank == null || facts.Branch == null || facts.Account == null))
            Flag("Pagamento", "Dados bancários incompletos", facts == null ? Unknown : Possible,
                "Conferir banco, agência e conta");
        else if (mode == null)
            Flag("Pagamento", "Modalidade não determinada", facts == null ? Unknown : Possible,
                "Conferir cobrança e dados de pagamento");
        if (n.TrelloId == null)
            Flag("Cartão", "Conferir vínculo do cartão", n.TrelloStage == "Ambíguo" ? Possible : Unknown,
                n.TrelloStage ?? "Quadro não verificado", "Trello");
        if (n.AccessKey == null)
            Flag("Identificação", "Conferir chave e possíveis duplicidades", Possible,
                n.Origin == CardAdoption.Origin ? "Ficha criada pelo cartão do Trello. Importe o XML" : "Cadastro sem chave de acesso", "Cadastro");
        foreach (var issue in n.Issues.Where(i => !current.Contains(i.Kind) && !i.Reviewed && i.State != Closed))
        {
            issue.State = Closed;
            issue.Resolved = clock.Now;
            issue.Resolver = "Fiora";
            clock.Log(n, "Resolução", issue.Kind + (marked.Any(c => c.Kind == issue.Kind) ? " · passou para carta de correção"
                : " · condição regularizada"), "Fiora", issue.Source);
        }
        n.Operation = Status(n);
    }

    public static string Status(Danfe n)
    {
        if (n.TrelloStage is TrelloFlow.Analysis or TrelloFlow.Paid or TrelloFlow.Returned) return n.TrelloStage;
        if (n.TrelloStage == TrelloFlow.InList)
            return n.Issues.Any(i => i.State is Open or Possible) ? "Regularização" :
                n.Issues.Any(i => i.State == Unknown) ? TrelloFlow.InList : "Apta";
        if (n.Paid != null) return "Pago";
        var movement = n.Events.Where(e => e.Kind is "Encaminhamento" or "Devolução")
            .OrderByDescending(e => e.Day).ThenByDescending(e => e.Created).ThenByDescending(e => e.Id == 0 ? long.MaxValue : e.Id).FirstOrDefault();
        if (movement?.Kind == "Encaminhamento") return "Encaminhada";
        if (movement != null) return "Devolvida";
        if (n.Issues.Any(i => i.State is Open or Possible)) return "Regularização";
        return n.Issues.Any(i => i.State == Unknown) ? "Não encaminhada" : "Apta";
    }
}
