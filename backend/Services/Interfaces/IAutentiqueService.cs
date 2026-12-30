using Fiora.Models;

namespace Fiora.Services.Interfaces;

public interface IAutentiqueService
{
    SigningSettings Settings();
    Task<byte[]?> LatestAsync(string owner, string key, CancellationToken token);
    void Configure(SigningDefaults defaults);
    SigningReceipt? Registered(string owner, string key);
    /// <summary>Desconsidera o envio atual da NF para liberar outro. <paramref name="documentId"/> é o envio que a pessoa viu na tela.</summary>
    void Discard(string owner, string key, string? documentId);
    Task<SigningReceipt> SendAsync(string owner, SigningRequest input, byte[] pdf, CancellationToken token);
    Task<SigningReceipt> CheckAsync(string owner, SigningLookup lookup, CancellationToken token);
    Task<SigningReceipt> SendSupportingAsync(string owner, SupportingSigningRequest input, byte[] pdf, StampRegion region, CancellationToken token);
    SigningReceipt? RegisteredSupporting(string owner, string kind, string key);
    Task<SigningReceipt> CheckSupportingAsync(string owner, string kind, SigningLookup lookup, CancellationToken token);
    Task<byte[]?> LatestSupportingAsync(string owner, string kind, string key, CancellationToken token);
    /// <summary>Quantas pessoas já assinaram. Nulo sem envio confirmado. O PDF só é baixado com mais assinaturas que <paramref name="known"/>.</summary>
    Task<SignedVersion?> VersionAsync(string owner, string? kind, string key, int known, CancellationToken token);
}
