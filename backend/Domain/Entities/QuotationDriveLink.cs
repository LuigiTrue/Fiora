namespace Fiora.Domain.Entities;

/// <summary>
/// Pasta do Google Drive confirmada para uma cotação. Guarda somente identificadores e nomes,
/// nunca o conteúdo dos arquivos. Source indica se o vínculo veio do índice ("Automático") ou de uma pessoa ("Manual").
/// </summary>
public sealed class QuotationDriveLink
{
    public int Id { get; set; }
    public int QuotationId { get; set; }
    public string FolderId { get; set; } = "";
    public string FolderName { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public string? ReportFileId { get; set; }
    public string? ReportFileName { get; set; }
    public string Source { get; set; } = "";
    public string? ConfirmedBy { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; }
}
