using Fiora.Models;

namespace Fiora.Services.Tracking;

// Uma indisponibilidade da central não deve invalidar a captura ou repetir uma operação externa.
public sealed class TrackingBridge(InvoiceRegister register, TrackingCache cache, ILogger<TrackingBridge> logger)
{
    public Task<bool> Capture(CapturedInvoice invoice, string actor, CancellationToken ct) =>
        Try(async () => await register.Import(InvoiceXml.Read(invoice.Xml,invoice),actor,"Portal Danfe",ct));

    public Task<bool> Register(InvoiceInput invoice, string actor, CancellationToken ct) => Try(() => register.Import(invoice,actor,"PDF da nota",ct));

    public Task<bool> Refresh(string key, DateOnly? due = null, string? quotation = null) => Try(() => register.Refresh(key,null,CancellationToken.None,due,quotation));

    private async Task<bool> Try(Func<Task> action)
    {
        try { await action(); cache.Invalidate(); return true; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning("Acompanhamento indisponível. Reimporte o XML ou sincronize a nota.");
            return false;
        }
    }
}
