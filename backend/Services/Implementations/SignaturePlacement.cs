using System.Globalization;
using System.Security.Cryptography;
using Fiora.Models;
using UglyToad.PdfPig;

namespace Fiora.Services.Implementatios;

public static class SignaturePlacement
{
    // SHA-256 dos JPEGs institucionais distribuídos com o editor.
    private const string Stamp = "09A821B73AB2D5C5DB73CAE3CD8A41226FBEFA2E7691313C177D7A2FB8F286FB";
    private const string Received = "7BE440196FF7ECF5D32533A67C713655C1018DD4141A42E58C1ECD6AC6DF7B2C";
    public static bool ValidFields(IEnumerable<string?> ids) =>
        ids.Order(StringComparer.Ordinal).SequenceEqual(["ATESTO_1", "ATESTO_2", "RECEBIMENTO"]);

    public static void Validate(byte[] pdf, StampRegion[] fields)
    {
        static SigningException Invalid() => new(400, "Confira o PDF com atestos e a posição dos três campos.");
        if (!pdf.AsSpan().StartsWith("%PDF-"u8) || pdf.Length > 20 * 1024 * 1024 ||
            fields is not { Length: 3 } || !ValidFields(fields.Select(x => x?.Id))) throw Invalid();
        try
        {
            using var doc = PdfDocument.Open(pdf);
            var remaining = fields.ToList();
            foreach (var page in doc.GetPages())
            {
                foreach (var image in page.GetImages())
                {
                    if ((image.WidthInSamples, image.HeightInSamples) is not ((364,170) or (282,120))) continue;
                    var hash = Convert.ToHexString(SHA256.HashData(image.RawBytes.ToArray()));
                    if (hash is not (Stamp or Received)) continue;
                    var b = image.Bounds;
                    var f = remaining.SingleOrDefault(r => r.Page == page.Number && r.Rotation == page.Rotation.Value &&
                        (r.Id == "RECEBIMENTO") == (hash == Received) && Near(r.PageWidth, page.Width) &&
                        Near(r.PageHeight, page.Height) && Near(r.Width, b.Width) && Near(r.Height, b.Height) &&
                        Near(r.X, b.Left) && Near(r.Y, page.Height - b.Top));
                    if (f == null) throw Invalid();
                    remaining.Remove(f);
                }
            }
            if (remaining.Count != 0) throw Invalid();
            foreach (var f in fields)
            {
                var receipt = f.Id == "RECEBIMENTO";
                var k = f.Width / (receipt ? 282 : 364);
                var s = f.Signature;
                if (f.System != "visible-page-pt-top-left-x-right-y-down" || f.X < 0 || f.Y < 0 ||
                    f.X + f.Width > f.PageWidth + .001 || f.Y + f.Height > f.PageHeight + .001 ||
                    !Near(f.Height, k * (receipt ? 120 : 170)) || s is null || s.Width < 96 || s.Height < 36 ||
                    !Near(s.X, f.X + k * (receipt ? 9 : 12)) || !Near(s.Y, f.Y + k * (receipt ? 23 : 55)) ||
                    !Near(s.Width, k * (receipt ? 264 : 340)) || !Near(s.Height, k * (receipt ? 89 : 74)) ||
                    fields.Any(o => o.Id != f.Id && o.Page == f.Page && o.X < f.X + f.Width && f.X < o.X + o.Width &&
                        o.Y < f.Y + f.Height && f.Y < o.Y + o.Height)) throw Invalid();
            }
        }
        catch (Exception ex) when (ex is not SigningException) { throw Invalid(); }
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < .05;

    // O editor e o PdfPig já aplicaram a rotação e o recorte. X e Y indicam a
    // origem de posicionamento do provedor em percentuais da página visível.
    private static SignaturePosition Position(StampRegion field, string element, double x, double y, double scale)
    {
        static string Percent(double value, double size) =>
            (100 * value / size).ToString("0.000000", CultureInfo.InvariantCulture);
        return new(Percent(x, field.PageWidth), Percent(y, field.PageHeight), field.Page, scale, element);
    }

    public static SignaturePosition[] Positions(StampRegion field, IConfiguration config)
    {
        // Dimensões estimadas do conteúdo visível no estilo simples, em pontos.
        var signatureWidth = config.GetValue("Autentique:Position:SignatureWidth", 144d);
        var signatureHeight = config.GetValue("Autentique:Position:SignatureHeight", 39d);
        var dateWidth = config.GetValue("Autentique:Position:DateWidth", 130d);
        var dateHeight = config.GetValue("Autentique:Position:DateHeight", 11d);
        if (!(signatureWidth > 0 && signatureHeight > 0 && dateWidth > 0 && dateHeight > 0))
            throw new SigningException(503, "Confira as dimensões da assinatura e da data configuradas no servidor.");

        const double margin = 2, gap = 1.25;
        var area = field.Signature;
        var width = area.Width - 2 * margin;
        var height = area.Height - 2 * margin;
        static double Scale(double value) => Math.Floor(Math.Min(4, value) * 1000) / 1000;
        static SigningException Invalid() => new(400, "Amplie o carimbo ou afaste-o da borda para acomodar a assinatura e a data.");

        // Conserve o tamanho da data e do recebimento (escala 1 em 64 pt úteis).
        // Amplie os atestos somente até onde couberem as duas linhas completas.
        var dateScale = Scale(Math.Min(width / dateWidth, height / 64));
        var dateSize = dateHeight * dateScale;
        var target = field.Id == "RECEBIMENTO" ? dateScale : dateScale * 1.3;
        var signatureScale = Scale(Math.Min(target, Math.Min(width / signatureWidth,
            (height - dateSize - gap) / signatureHeight)));
        if (!(signatureScale >= .5 && dateScale >= .5)) throw Invalid();

        // A posição enviada não coincide com o início da tinta. No PDF de
        // referência o centro visível fica deslocado da origem mesmo com zoom
        // diferente. Centralize primeiro o conteúdo, depois compense cada origem.
        var signatureSize = signatureHeight * signatureScale;
        var top = area.Y + (area.Height - signatureSize - gap - dateSize) / 2;
        var middle = area.X + area.Width / 2;
        SignaturePosition Place(string element, double scale, double w, double h, double y, double dx, double dy)
        {
            var x = Math.Max(0, middle - dx);
            var originY = y - dy;
            if (originY < 0 || x + dx + w / 2 > area.X + area.Width - margin + .00001 ||
                y - h / 2 < area.Y + margin - .00001 || y + h / 2 > area.Y + area.Height - margin + .00001)
                throw Invalid();
            return Position(field, element, x, originY, scale);
        }
        return [
            Place("SIGNATURE", signatureScale, signatureWidth * signatureScale, signatureSize,
                top + signatureSize / 2, 64, 23.5),
            Place("DATE", dateScale, dateWidth * dateScale, dateSize,
                top + signatureSize + gap + dateSize / 2, 64, 15.5)
        ];
    }

    // Reservas anteriores à inclusão da data não armazenavam os elementos enviados.
    // Reconstituir a posição antiga somente para conciliar um retorno indeterminado.
    public static SignaturePosition LegacyPosition(StampRegion field, IConfiguration config)
    {
        var area = field.Signature;
        var width = config.GetValue("Autentique:Position:Width", 144d);
        var height = config.GetValue("Autentique:Position:Height", 48d);
        var offset = config.GetValue("Autentique:Position:Anchor", .5d) - .5;
        var scale = Math.Floor(Math.Min(4, Math.Min((area.Width - 4) / width, (area.Height - 4) / height)) * 1000) / 1000;
        var x = area.X + area.Width / 2 + offset * width * scale;
        var y = area.Y + area.Height / 2 + offset * height * scale;
        return Position(field, "SIGNATURE", x, config.GetValue<bool>("Autentique:Position:FromBottom") ? field.PageHeight - y : y, scale);
    }
}
