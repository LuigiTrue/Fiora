using Fiora.Models;

namespace Fiora.Services.Interfaces;

public interface IPortalDanfeService
{
    Task<CapturedInvoice> CaptureAsync(string key, CancellationToken token);
}

public sealed class CaptureException(int status, string message, int? retryAfter = null) : Exception(message)
{
    public int Status { get; } = status;
    public int? RetryAfter { get; } = retryAfter;
}
