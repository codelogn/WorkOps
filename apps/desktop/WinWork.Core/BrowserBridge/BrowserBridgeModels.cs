namespace WinWork.Core.BrowserBridge;

/// <summary>A WorkOps folder as offered in the extension's folder picker.</summary>
public sealed record BridgeFolder(int Id, string Path);

/// <summary>A web link as returned to the browser extension.</summary>
public sealed record BridgeLink(
    int Id,
    string Name,
    string Url,
    string Description,
    int? FolderId,
    string FolderPath,
    bool IsFavorite);

/// <summary>GET /api/v1/links/export: every web link as CSV text, ready to download.</summary>
public sealed record BridgeExport(string FileName, int Count, string Csv);

/// <summary>
/// GET /api/v1/appearance: WorkOps colours for the extension's "Match WorkOps" theme.
/// <paramref name="Theme"/> is the WorkOps theme (dark/light/auto); <paramref name="Background"/>
/// is #RRGGBB or null; <paramref name="Palette"/> is the text palette readable on that background.
/// <paramref name="Opacity"/> is the WorkOps background opacity, from 10 to 100 percent.
/// </summary>
public sealed record BridgeAppearance(string Theme, string? Background, string Palette, int Opacity = 95);

/// <summary>Body of POST /api/v1/links (create) and PUT /api/v1/links/{id} (update).</summary>
public sealed class BridgeSaveRequest
{
    public string? Name { get; set; }
    public string? Url { get; set; }
    public string? Description { get; set; }

    /// <summary>Target folder; null saves into the default "Browser" folder (created on demand).</summary>
    public int? FolderId { get; set; }

    public bool IsFavorite { get; set; }
}

/// <summary>Raised for bad input; the HTTP layer maps it to 400 (or 404 when <see cref="NotFound"/>).</summary>
public sealed class BridgeRequestException : Exception
{
    public bool NotFound { get; }

    public BridgeRequestException(string message, bool notFound = false) : base(message)
    {
        NotFound = notFound;
    }
}
