using System.ComponentModel.DataAnnotations;

namespace Fiora.Models;

// Credenciais do cliente OAuth e pasta raiz. O refresh token vem da conexão feita
// pelo Admin no Fiora (gravada protegida no disco) ou, se definido, da variável do servidor.
public sealed class GoogleDriveOptions
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public string RootFolderId { get; set; } = "";
    public string RedirectUri { get; set; } = "";
    public int IndexMinutes { get; set; } = 30;
}

public sealed record DriveIndexStatus(
    [property: Required] int Folders,
    [property: Required] int Quotations,
    DateTimeOffset? BuiltAt,
    [property: Required] bool Running,
    string? Error,
    string? RootName);

public sealed record DriveStatus(
    [property: Required] bool ClientConfigured,
    [property: Required] bool RootConfigured,
    [property: Required] bool Connected,
    string? TokenSource,
    string? Account,
    DateTimeOffset? ConnectedAt,
    [property: Required] string RedirectUri,
    [property: Required] DriveIndexStatus Index);

public sealed record DriveConnection(
    [property: Required] string Account,
    [property: Required] string RootName,
    [property: Required] int Folders,
    [property: Required] DateTimeOffset CheckedAt);

public sealed record DriveFolderMatch(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] string Path,
    [property: Required] bool Strong,
    [property: Required] string Url);

public sealed record DriveFileView(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] string MimeType,
    long? Size,
    [property: Required] string Kind,
    [property: Required] bool Signable,
    DateTimeOffset? Modified,
    [property: Required] string Url,
    [property: Required] string Folder);

public sealed record DriveSearch([Required, RegularExpression("^[0-9]{7}$")] string Quotation);
public sealed record DriveFolderQuery([Required, StringLength(128)] string FolderId,
    [RegularExpression("^[0-9]{7}$")] string? Quotation);
public sealed record DriveFileQuery([Required, StringLength(128)] string FileId);
