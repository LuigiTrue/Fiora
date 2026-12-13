using Fiora.Models;

namespace Fiora.Services.Interfaces;

public interface IAutentiqueService
{
    SigningSettings Settings();
    Task<byte[]?> LatestAsync(string owner, string key, CancellationToken token);
    void Configure(SigningDefaults defaults);
    SigningReceipt? Registered(string owner, string key);
    Task<SigningReceipt> SendAsync(string owner, SigningRequest input, byte[] pdf, CancellationToken token);
    Task<SigningReceipt> CheckAsync(string owner, SigningLookup lookup, CancellationToken token);
}
