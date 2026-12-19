namespace WinWork.Models;

/// <summary>
/// Represents a link item in the hierarchical tree structure
/// </summary>
public class Link
{
    public int Id { get; set; }
    
    /// <summary>
    /// Display name of the link or folder
    /// </summary>
    public string Name { get; set; } = string.Empty;
    
    /// <summary>
    /// URL, file path, or application path
    /// </summary>
    public string? Url { get; set; }
    
    /// <summary>
    /// Type of link: Folder, WebUrl, FilePath, Application
    /// </summary>
    public LinkType Type { get; set; }

    /// <summary>
    /// Optional command(s) to execute for Terminal type items
    /// </summary>
    public string? Command { get; set; }

    /// <summary>
    /// The terminal profile/type for Terminal items (e.g. PowerShell, Git Bash, CMD)
    /// Stored per-item so each Terminal link can choose its shell/profile.
    /// </summary>
    public string? TerminalType { get; set; }

    /// <summary>
    /// Cron schedule expression for Terminal items (e.g., "*/5 * * * *" for every 5 minutes)
    /// </summary>
    public string? CronSchedule { get; set; }

    /// <summary>
    /// Whether the cron schedule is enabled for this Terminal item
    /// </summary>
    public bool EnableCronSchedule { get; set; } = false;
    
    /// <summary>
    /// Optional description
    /// </summary>
    public string? Description { get; set; }
    
    /// <summary>
    /// Notes content for Notes type items — either plain/Markdown text (the quick-edit dialog) or
    /// a Base64 XamlPackage-serialized FlowDocument (the dedicated Notes/Sticky Note rich-text
    /// windows). See <see cref="WinWork.UI.Utils.NotesContentFormat"/> (WinWork.UI) for detection.
    /// </summary>
    public string? Notes { get; set; }

    /// <summary>
    /// Plain-text extract of <see cref="Notes"/>, regenerated on every save so global search can
    /// match rich-text (XamlPackage) note content without scanning the raw serialized format.
    /// Mirrors <see cref="WhiteboardSearchText"/>/<see cref="SpreadsheetSearchText"/>.
    /// </summary>
    public string? NotesSearchText { get; set; }

    /// <summary>
    /// Parent folder ID (null for root items)
    /// </summary>
    public int? ParentId { get; set; }
    
    /// <summary>
    /// Order within the parent folder
    /// </summary>
    public int SortOrder { get; set; }
    
    /// <summary>
    /// Icon path or identifier
    /// </summary>
    public string? IconPath { get; set; }
    
    /// <summary>
    /// Creation timestamp
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    /// <summary>
    /// Last modified timestamp
    /// </summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    
    /// <summary>
    /// Last accessed timestamp
    /// </summary>
    public DateTime? LastAccessedAt { get; set; }
    
    /// <summary>
    /// Number of times this link has been accessed
    /// </summary>
    public int AccessCount { get; set; }
    
    /// <summary>
    /// Whether the item is expanded in the tree view
    /// </summary>
    public bool IsExpanded { get; set; }
    
    /// <summary>
    /// Whether the item is currently selected
    /// </summary>
    public bool IsSelected { get; set; }
    
    /// <summary>
    /// Whether this item is marked as a favorite (appears in Favorites bar)
    /// </summary>
    public bool IsFavorite { get; set; }

    /// <summary>
    /// Whether this item should appear in Hotclicks (quick access)
    /// </summary>
    public bool IsHotclick { get; set; }
    
    /// <summary>
    /// Whether this item should be automatically opened when Windows starts
    /// </summary>
    public bool IsWinStartEnabled { get; set; }

    // Schedule/reminder properties (ToDo items; formerly the Time type, now merged into ToDo)
    public DateTime? StartAt { get; set; }
    public DateTime? PreviousStartAt { get; set; }
    public int RecurrenceKind { get; set; } // Legacy: 0 None, 1 Hourly, 2 Daily, 3 Weekly, 4 Monthly, 5 Yearly. Superseded by RecurrenceRuleJson.
    public int NotifyBeforeMinutes { get; set; }
    public DateTime? SnoozedUntil { get; set; }

    /// <summary>
    /// JSON-serialized Outlook-style recurrence rule (see WinWork.Core.Scheduling.RecurrenceRule).
    /// When null/empty the item is one-time, or — for back-compat — derives from <see cref="RecurrenceKind"/>.
    /// </summary>
    public string? RecurrenceRuleJson { get; set; }

    // Generic reminder fields
    public bool EnableReminder { get; set; } = false;
    public int MinutesInterval { get; set; } = 30;
    public int NotificationType { get; set; } = 0; // 0 = Balloon, 1 = Toast, 2 = Custom, 3 = Text-to-Speech
    
    /// <summary>
    /// Status for ToDo items (e.g., "Not Started", "In Progress", "Completed", "On Hold")
    /// Can also be used for explicit Time item status tracking
    /// </summary>
    public string? Status { get; set; }

    /// <summary>Priority for ToDo items. Lower number = higher priority (e.g. 1 = highest). Null = unset.</summary>
    public int? Priority { get; set; }
    
    /// <summary>
    /// Placement in system tray menu: "" (None), "MainMenu" (Main system tray menu), "QuickLaunch" (Quick Launch submenu)
    /// </summary>
    public string TrayMenuPlacement { get; set; } = "";

    /// <summary>
    /// Comma-separated menu/window placements: "" (None), "Dock" (Dock sidebar), etc.
    /// Supports multiple placements, e.g. "Dock,Future".
    /// </summary>
    public string MenuPlacement { get; set; } = "";

    /// <summary>
    /// Comma-separated open targets for Folder Path links (e.g. "Explorer,PowerShell,Git Bash,CMD").
    /// Null/empty means Explorer only (legacy default). See <see cref="FolderOpenTargetsHelper"/>.
    /// </summary>
    public string? FolderOpenTargets { get; set; }

    /// <summary>
    /// JSON-serialized slideshow configuration (layout, panels with URLs and refresh intervals).
    /// Only used when Type == LinkType.Slideshow.
    /// </summary>
    public string? SlideshowConfigJson { get; set; }

    /// <summary>
    /// Background color for Sticky Note items (hex format, e.g. "#FFFACD"). Default light yellow.
    /// </summary>
    public string? StickyNoteColor { get; set; }

    /// <summary>
    /// Font/text color for Sticky Note items (hex format, e.g. "#333311"). Default dark.
    /// </summary>
    public string? StickyNoteFontColor { get; set; }

    /// <summary>
    /// Font family for Sticky Note items (e.g. "Segoe UI", "Comic Sans MS").
    /// </summary>
    public string? StickyNoteFontFamily { get; set; }

    /// <summary>
    /// Font size for Sticky Note items.
    /// </summary>
    public double? StickyNoteFontSize { get; set; }

    /// <summary>
    /// Whether this Sticky Note window should stay topmost (always-on-top). Persists across reopen.
    /// </summary>
    public bool StickyNotePinned { get; set; } = false;

    /// <summary>
    /// JSON-serialized event automation configuration (source type, conditions, actions).
    /// Only used when Type == LinkType.EventAutomation.
    /// </summary>
    public string? EventAutomationConfigJson { get; set; }

    /// <summary>
    /// JSON-serialized web service configuration (method, headers, body, auth).
    /// Only used when Type == LinkType.WebService.
    /// </summary>
    public string? WebServiceConfigJson { get; set; }

    /// <summary>
    /// JSON-serialized terminals configuration (profiles, SSH/local settings).
    /// Only used when Type == LinkType.Terminals.
    /// </summary>
    public string? TerminalsConfigJson { get; set; }

    /// <summary>
    /// JSON-serialized server connection configuration (SSH/RDP host, OS, username, auth).
    /// Only used when Type == LinkType.Server.
    /// </summary>
    public string? ServerConfigJson { get; set; }

    /// <summary>
    /// JSON-serialized whiteboard configuration (Excalidraw scene + checklist items).
    /// Only used when Type == LinkType.Whiteboard.
    /// </summary>
    public string? WhiteboardConfigJson { get; set; }

    /// <summary>
    /// Plain-text content extracted from the whiteboard (text elements + checklist items),
    /// regenerated on every save so global search can match board content without
    /// scanning the raw scene JSON. Only used when Type == LinkType.Whiteboard.
    /// </summary>
    public string? WhiteboardSearchText { get; set; }

    /// <summary>
    /// JSON-serialized spreadsheet configuration (sheets + sparse cells).
    /// Only used when Type == LinkType.Spreadsheet.
    /// </summary>
    public string? SpreadsheetConfigJson { get; set; }

    /// <summary>
    /// Plain-text content extracted from spreadsheet cells, regenerated on every save
    /// so global search can match cell values without scanning SpreadsheetConfigJson.
    /// Only used when Type == LinkType.Spreadsheet.
    /// </summary>
    public string? SpreadsheetSearchText { get; set; }

    // Navigation properties
    public virtual Link? Parent { get; set; }
    public virtual ICollection<Link> Children { get; set; } = new List<Link>();
    public virtual ICollection<LinkTag> LinkTags { get; set; } = new List<LinkTag>();
}
