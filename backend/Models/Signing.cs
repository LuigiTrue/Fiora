using System.ComponentModel.DataAnnotations;

namespace Fiora.Models;

public sealed record Responsible
{
    public required string Field { get; init; }
    public required string Name { get; init; }
    public required string Email { get; init; }
    public required string Role { get; init; }
}
public sealed record SigningDefaults
{
    public required Responsible[] Signers { get; init; }
}
public sealed record SigningSettings([property: Required] bool Enabled, [property: Required] bool Configured,
    [property: Required] bool Sandbox, [property: Required] Responsible[] Signers);
public sealed record SignaturePosition(string X, string Y, int Z, double Scale, string Element, int Angle = 0);
public sealed record SigningBox(double X, double Y, double Width, double Height);
public sealed record StampRegion(string Id, int Page, double PageWidth, double PageHeight, int Rotation,
    string System, double X, double Y, double Width, double Height, SigningBox Signature);
public sealed record SigningRequest(string Key, string Title, bool? Sandbox, Responsible[] Signers, StampRegion[] Regions);
/// <summary>Envio de documento de apoio da NF (cotação ou entrada) com um só signatário: o recebimento.</summary>
public sealed record SupportingSigningRequest(string Kind, string Key, string Title, bool? Sandbox, Responsible Signer);
public sealed record SigningLookup
{
    public required string Key { get; init; }
    public required bool Sandbox { get; init; }
}
public sealed record SignatureReceipt([property: Required] Responsible Person, string? PublicId, string? Link,
    [property: Required] string Status);
public sealed record SigningReceipt([property: Required] string Title, [property: Required] bool Sandbox,
    [property: Required] string Status, [property: Required] DateTimeOffset SentAt, string? DocumentId,
    string? DocumentUrl, [property: Required] SignatureReceipt[] Signers);
public sealed record SignedVersion(int Signed, int Signers, byte[]? Pdf);
public sealed class SigningException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
