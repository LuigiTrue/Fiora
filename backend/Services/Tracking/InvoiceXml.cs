using Fiora.Services.Interfaces;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Fiora.Models;
using Fiora.Services.Implementatios;

namespace Fiora.Services.Tracking;

public sealed class TrackingException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed record PartInput(DateOnly? Due, decimal? Amount);
public sealed record InvoiceInput(string? Key, string Number, string Series, string Supplier, string Cnpj, DateOnly Issued,
    decimal Total, string? Situation, FiscalFacts? Facts, PartInput[] Parts);

/// <summary>Item da NF-e (det/prod): código e descrição do fornecedor, unidade e quantidade comerciais.</summary>
public sealed record InvoiceXmlItem(string Code, string Description, string Unit, decimal Quantity, decimal? UnitPrice, decimal? Total);
public sealed record InvoiceXmlItems(string? Key, string Number, string Cnpj, string Supplier, InvoiceXmlItem[] Items);

public static class InvoiceXml
{
    private static XElement Info(byte[] bytes)
    {
        using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024 });
        var root = XDocument.Load(reader).Root ?? throw new TrackingException("XML vazio.");
        var ns = root.Name.Namespace;
        return (root.Name == ns + "nfeProc" ? root.Element(ns + "NFe") : root.Name == ns + "NFe" ? root : null)
            ?.Element(ns + "infNFe") ?? throw new TrackingException("Selecione um XML de NF-e.");
    }

    private static decimal? Quantity(string? value) => decimal.TryParse(value, NumberStyles.AllowDecimalPoint,
        CultureInfo.InvariantCulture, out var amount) && amount < 1000000000000m ? amount : null;

    /// <summary>Itens da NF-e para a conferência com a solicitação de compra. Itens sem quantidade válida ficam de fora.</summary>
    public static InvoiceXmlItems Items(byte[] bytes)
    {
        XElement info;
        try { info = Info(bytes); }
        catch (XmlException) { throw new TrackingException("Não foi possível ler o XML da NF-e."); }
        var ns = info.Name.Namespace;
        string? Value(XElement? parent, string field) => parent?.Element(ns + field)?.Value.Trim();
        var key = (string?)info.Attribute("Id");
        key = key?.StartsWith("NFe") == true ? key[3..] : key;
        var issuer = info.Element(ns + "emit");
        var number = int.TryParse(Value(info.Element(ns + "ide"), "nNF"), out var n) ? n.ToString() : "";
        var items = info.Elements(ns + "det").Select(d => d.Element(ns + "prod")).OfType<XElement>()
            .Select(p => (Code: Value(p, "cProd") ?? "", Description: Value(p, "xProd") ?? "", Unit: Value(p, "uCom") ?? "",
                Quantity: Quantity(Value(p, "qCom")), Price: Quantity(Value(p, "vUnCom")), Total: Money(Value(p, "vProd"))))
            .Where(p => p.Quantity > 0 && p.Description.Length > 0)
            .Select(p => new InvoiceXmlItem(Cut(p.Code, 60), Cut(p.Description, 500), Cut(p.Unit, 20), p.Quantity!.Value, p.Price, p.Total))
            .ToArray();
        return new(key, number, Value(issuer, "CNPJ") ?? "", Value(issuer, "xFant") is { Length: > 0 } fantasy ? fantasy : Value(issuer, "xNome") ?? "", items);
    }

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;

    private static decimal? Money(string? value) => decimal.TryParse(value, NumberStyles.AllowDecimalPoint,
        CultureInfo.InvariantCulture, out var amount) && amount < 10000000000000000m ? amount : null;

    public static InvoiceInput Read(byte[] bytes, CapturedInvoice? capture = null)
    {
        using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024 });
        var root = XDocument.Load(reader).Root ?? throw new TrackingException("XML vazio.");
        var ns = root.Name.Namespace;
        var info = (root.Name == ns + "nfeProc" ? root.Element(ns + "NFe") : root.Name == ns + "NFe" ? root : null)
            ?.Element(ns + "infNFe") ?? throw new TrackingException("Selecione um XML de NF-e.");
        var key = (string?)info.Attribute("Id");
        key = key?.StartsWith("NFe") == true ? key[3..] : key;
        var issuer = info.Element(ns + "emit");
        var ide = info.Element(ns + "ide");
        string? Value(XElement? parent, string field) => parent?.Element(ns + field)?.Value.Trim();
        string? Number(string field) => int.TryParse(Value(ide, field), out var number) ? number.ToString() : null;
        var cnpj = Value(issuer, "CNPJ") ?? capture?.Cnpj;
        var number = Number("nNF") ?? capture?.Numero.ToString();
        var series = Number("serie") ?? capture?.Serie.ToString();
        var name = new[] { capture?.Fornecedor, Value(issuer, "xFant"), Value(issuer, "xNome") }.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var issuance = Value(ide, "dhEmi") ?? Value(ide, "dEmi");
        var issued = capture?.Emissao ?? (issuance?.Length >= 10 && DateOnly.TryParseExact(issuance[..10], "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : default);
        var total = capture?.ValorTotal ?? Money(Value(info.Element(ns + "total")?.Element(ns + "ICMSTot"), "vNF"));
        if (cnpj?.Length != 14 || !cnpj.All(char.IsAsciiDigit) || number is null or "0" || number.Length > 9 || !number.All(char.IsAsciiDigit) ||
            series == null || series.Length > 3 || !series.All(char.IsAsciiDigit) ||
            string.IsNullOrWhiteSpace(name) || name.Length > 255 || issued == default || total == null)
            throw new TrackingException("Confira emitente, número, série, data de emissão e valor da NF-e.");
        var prot = root.Element(ns + "protNFe")?.Element(ns + "infProt");
        key ??= Value(prot, "chNFe");
        if (key != null)
        {
            try { PortalDanfeService.ValidateKey(key); }
            catch (CaptureException) { throw new TrackingException("A chave do XML é inválida."); }
            if (key[6..20] != cnpj || int.Parse(key[22..25]).ToString() != series || int.Parse(key[25..34]).ToString() != number ||
                Value(prot, "chNFe") is string other && other != key)
                throw new TrackingException("A chave diverge dos dados da NF-e.");
        }
        var billing = info.Element(ns + "cobr");
        var parts = billing?.Elements(ns + "dup").Select(p => new PartInput(
            DateOnly.TryParseExact(Value(p, "dVenc"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date : null, Money(Value(p, "vDup")))).ToArray() ?? [];
        var codes = info.Element(ns + "pag")?.Elements(ns + "detPag").Select(p => Value(p, "tPag"))
            .OfType<string>().Distinct().ToArray() ?? [];
        var text = Value(info.Element(ns + "infAdic"), "infCpl");
        var status = Value(prot, "cStat");
        var facts = InvoiceRules.Extract(text ?? "", codes, Value(billing?.Element(ns + "fat"), "nFat"),
            capture?.Irregular ?? (status != null && status is not ("100" or "150")));
        return new(key, number, series, name, cnpj, issued, total.Value, capture?.Situacao ??
            (status == null ? "Sem protocolo verificado" : "cStat " + status), facts, parts);
    }
}
