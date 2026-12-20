using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows;
using WinWork.Models;
using WinWork.UI.Utils;
using WinWork.Core.Scheduling;
using System;
using System.IO;
using System.Text.Json;

namespace WinWork.UI.ViewModels;

/// <summary>
/// ViewModel for the Add/Edit Link dialog
/// </summary>
public class LinkDialogViewModel : ViewModelBase
{
    public bool CanSave => CanSaveInternal();
    private string _name = string.Empty;
    private string _url = string.Empty;
    private string _description = string.Empty;
    private string _notes = string.Empty;
    private bool _isNotesRichText;
    private string _command = string.Empty;
    private string _tagsString = string.Empty;
    private LinkType _selectedLinkType = LinkType.WebUrl;
    // SelectedLinkTypeItem removed: selection is driven by SelectedLinkType enum
    private bool _isEditMode;
    private Link? _originalLink;
    public string CreatedTimestamp => WinWork.Core.Utils.ItemTimestampFormatter.Format(_originalLink?.CreatedAt ?? DateTime.MinValue);
    public string UpdatedTimestamp => WinWork.Core.Utils.ItemTimestampFormatter.Format(_originalLink?.UpdatedAt ?? DateTime.MinValue);
    private LinkTreeItemViewModel? _parentItem;
    private LinkTreeItemViewModel? _selectedParent;
    private string _terminalShell = string.Empty;
    private string _terminalType = string.Empty;
    private string _cronSchedule = string.Empty;
    private bool _enableCronSchedule = false;
    private string _cronValidationMessage = string.Empty;
    private bool _isHotclick = false;
    private bool _isWinStartEnabled = false;
    private string _trayMenuPlacement = "";
    private string _menuPlacement = "";
    private bool _openWithExplorer = true;
    private bool _openWithPowerShell = false;
    private bool _openWithGitBash = false;
    private bool _openWithCmd = false;
    private string _validationMessage = string.Empty;
    private int _sortOrder = 0;
    // Time dialog fields
    private DateTime? _timeStartDate = null;
    private TimeSpan _timeStartTime = TimeSpan.Zero;
    private string _timeStartString = string.Empty;
    private int _recurrenceKind = 0;
    private int _notifyBeforeSeconds = 15 * 60;
    private string _timeStatus = "Active";

    // Outlook-style recurrence builder fields
    private int _recurrenceInterval = 1;
    private readonly bool[] _recurWeekdays = new bool[7]; // 0=Sun .. 6=Sat
    private bool _monthlyByNthWeekday = false;
    private int _monthlyNth = 1;        // 1..5, -1 = last
    private int _monthlyWeekday = 1;    // 0=Sun .. 6=Sat
    private int _endModeSelection = 0;  // 0 Never, 1 After N, 2 Until
    private int _endCount = 10;
    private DateTime? _endDate = null;

    // Slideshow fields
    private SlideshowLayout _slideshowLayout = SlideshowLayout.FullScreen;
    private ObservableCollection<SlideshowPanelViewModel> _slideshowPanels = new();

    // Sticky Note fields
    private string _stickyNoteColor = "#FFFACD";
    private string _stickyNoteFontColor = "#333311";
    private string _stickyNoteFontFamily = "Segoe UI";
    private double _stickyNoteFontSize = 14;

    public ObservableCollection<LinkTypeItem> LinkTypes { get; }
    public ObservableCollection<LinkTreeItemViewModel> AvailableParents { get; }
    public ObservableCollection<KeyValuePair<int, string>> RecurrenceKindOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "None"),
        new KeyValuePair<int, string>(1, "Hourly"),
        new KeyValuePair<int, string>(2, "Daily"),
        new KeyValuePair<int, string>(3, "Weekly"),
        new KeyValuePair<int, string>(4, "Monthly"),
        new KeyValuePair<int, string>(5, "Yearly"),
    });

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand BrowseFileCommand { get; }
    public ICommand BrowseFolderCommand { get; }
    public ICommand BrowseApplicationCommand { get; }
    public ICommand TestCommand { get; private set; }
    public ICommand TestNotificationCommand { get; }


    public string DialogTitle 
    {
        get
        {
            if (_isEditMode)
                return "Edit Item";
            
            string itemType = _selectedLinkType switch
            {
                LinkType.Folder => "Folder",
                LinkType.Notes => "Note", 
                LinkType.WebUrl => "Web Link",
                LinkType.FilePath => "File",
                LinkType.Application => "Application",
                LinkType.FolderPath => "Folder Link",
                LinkType.WindowsStoreApp => "Store App",
                LinkType.SystemLocation => "System Location",
                LinkType.Terminal => "Terminal Command",
                LinkType.ToDo => "To Do Task",
                LinkType.WebView => "Web View",
                LinkType.Slideshow => "Slideshow",
                LinkType.StickyNote => "Sticky Note",
                LinkType.EventAutomation => "Event Automation",
                LinkType.WebService => "Web Service",
                LinkType.Terminals => "Terminal Workspace",
                LinkType.Server => "Server",
                LinkType.Whiteboard => "Whiteboard",
                LinkType.Spreadsheet => "Spreadsheet",
                _ => "Item"
            };
            
            if (_parentItem != null)
                return $"Add New {itemType} to '{_parentItem.Name}'";
            
            return $"Add New {itemType}";
        }
    }
    
    public string Name
    {
        get => _name;
        set 
        { 
            if (SetProperty(ref _name, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string Url
    {
        get => _url;
        set 
        { 
            if (SetProperty(ref _url, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public string Notes
    {
        get => _notes;
        set
        {
            if (SetProperty(ref _notes, value))
            {
                // Trigger validation update when Notes changes
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>
    /// True when the loaded Notes content is the dedicated Notes/Sticky Note window's rich-text
    /// format (Base64 XamlPackage) rather than this quick editor's Markdown/plain text. Drives
    /// LinkEditFormControl's DataTrigger that hides the Markdown editor and shows a
    /// "open the full editor instead" message, so this control never displays raw Base64 as
    /// garbled text or silently overwrites someone's formatting.
    /// </summary>
    public bool IsNotesRichText
    {
        get => _isNotesRichText;
        private set => SetProperty(ref _isNotesRichText, value);
    }

    public string Command
    {
        get => _command;
        set
        {
            if (SetProperty(ref _command, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    // Time dialog properties
    public DateTime? TimeStartDate
    {
        get => _timeStartDate;
        set => SetProperty(ref _timeStartDate, value);
    }

    public string TimeStartString
    {
        get => _timeStartString;
        set
        {
            if (SetProperty(ref _timeStartString, value))
            {
                if (TimeSpan.TryParse(_timeStartString, out var ts))
                {
                    _timeStartTime = ts;
                }
            }
        }
    }

    public int RecurrenceKind
    {
        get => _recurrenceKind;
        set
        {
            if (SetProperty(ref _recurrenceKind, value))
            {
                OnPropertyChanged(nameof(ShowRecurrenceOptions));
                OnPropertyChanged(nameof(ShowWeeklyOptions));
                OnPropertyChanged(nameof(ShowMonthlyOptions));
            }
        }
    }

    // ── Outlook-style recurrence builder ─────────────────────────────────────
    public int RecurrenceInterval
    {
        get => _recurrenceInterval;
        set => SetProperty(ref _recurrenceInterval, Math.Max(1, value));
    }

    public bool RecurSunday    { get => _recurWeekdays[0]; set { _recurWeekdays[0] = value; OnPropertyChanged(); } }
    public bool RecurMonday    { get => _recurWeekdays[1]; set { _recurWeekdays[1] = value; OnPropertyChanged(); } }
    public bool RecurTuesday   { get => _recurWeekdays[2]; set { _recurWeekdays[2] = value; OnPropertyChanged(); } }
    public bool RecurWednesday { get => _recurWeekdays[3]; set { _recurWeekdays[3] = value; OnPropertyChanged(); } }
    public bool RecurThursday  { get => _recurWeekdays[4]; set { _recurWeekdays[4] = value; OnPropertyChanged(); } }
    public bool RecurFriday    { get => _recurWeekdays[5]; set { _recurWeekdays[5] = value; OnPropertyChanged(); } }
    public bool RecurSaturday  { get => _recurWeekdays[6]; set { _recurWeekdays[6] = value; OnPropertyChanged(); } }

    public bool MonthlyByNthWeekday
    {
        get => _monthlyByNthWeekday;
        set => SetProperty(ref _monthlyByNthWeekday, value);
    }

    public ObservableCollection<KeyValuePair<int, string>> MonthlyNthOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(1, "First"),
        new KeyValuePair<int, string>(2, "Second"),
        new KeyValuePair<int, string>(3, "Third"),
        new KeyValuePair<int, string>(4, "Fourth"),
        new KeyValuePair<int, string>(-1, "Last"),
    });

    public ObservableCollection<KeyValuePair<int, string>> WeekdayOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "Sunday"),
        new KeyValuePair<int, string>(1, "Monday"),
        new KeyValuePair<int, string>(2, "Tuesday"),
        new KeyValuePair<int, string>(3, "Wednesday"),
        new KeyValuePair<int, string>(4, "Thursday"),
        new KeyValuePair<int, string>(5, "Friday"),
        new KeyValuePair<int, string>(6, "Saturday"),
    });

    public int MonthlyNth { get => _monthlyNth; set => SetProperty(ref _monthlyNth, value); }
    public int MonthlyWeekday { get => _monthlyWeekday; set => SetProperty(ref _monthlyWeekday, value); }

    public ObservableCollection<KeyValuePair<int, string>> EndModeOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "No end date"),
        new KeyValuePair<int, string>(1, "End after N occurrences"),
        new KeyValuePair<int, string>(2, "End by date"),
    });

    public int EndModeSelection
    {
        get => _endModeSelection;
        set
        {
            if (SetProperty(ref _endModeSelection, value))
            {
                OnPropertyChanged(nameof(ShowEndCount));
                OnPropertyChanged(nameof(ShowEndDate));
            }
        }
    }

    public int EndCount { get => _endCount; set => SetProperty(ref _endCount, Math.Max(1, value)); }
    public DateTime? EndDate { get => _endDate; set => SetProperty(ref _endDate, value); }

    // Visibility helpers for the recurrence sub-panels
    public bool ShowRecurrenceOptions => _recurrenceKind != 0;
    public bool ShowWeeklyOptions => _recurrenceKind == 3; // Weekly
    public bool ShowMonthlyOptions => _recurrenceKind == 4; // Monthly
    public bool ShowEndCount => _endModeSelection == 1;
    public bool ShowEndDate => _endModeSelection == 2;

    public int NotifyBeforeMinutes
    {
        get => _notifyBeforeSeconds / 60;
        set
        {
            var seconds = Math.Max(0, value) * 60;
            _notifyBeforeSeconds = seconds;
            OnPropertyChanged(nameof(NotifyBeforeMinutes));
        }
    }

    /// <summary>
    /// Active / Dismissed / Completed — drives StartAt/SnoozedUntil mutations at save time for Time-type items.
    /// </summary>
    public string TimeStatus
    {
        get => _timeStatus;
        set => SetProperty(ref _timeStatus, value);
    }

    public string TerminalShell
    {
        get => _terminalShell;
        set => SetProperty(ref _terminalShell, value);
    }

    public string TerminalType
    {
        get => _terminalType;
        set => SetProperty(ref _terminalType, value);
    }

    public string CronSchedule
    {
        get => _cronSchedule;
        set
        {
            if (SetProperty(ref _cronSchedule, value))
            {
                ValidateCronExpression();
            }
        }
    }

    public bool EnableCronSchedule
    {
        get => _enableCronSchedule;
        set => SetProperty(ref _enableCronSchedule, value);
    }

    public string CronValidationMessage
    {
        get => _cronValidationMessage;
        set => SetProperty(ref _cronValidationMessage, value);
    }

    private void ValidateCronExpression()
    {
        if (string.IsNullOrWhiteSpace(_cronSchedule))
        {
            CronValidationMessage = string.Empty;
            return;
        }

        var isValid = WinWork.Core.Services.CronSchedulerService.ValidateCronExpression(_cronSchedule, out var errorMessage);
        CronValidationMessage = isValid ? "✓ Valid cron expression" : $"❌ {errorMessage}";
    }

    // Normalize a potentially malformed terminal type string stored in DB
    private string NormalizeTerminalType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var s = raw.Trim();

        // e.g. "System.Windows.Controls.ComboBoxItem: Git Bash" -> take text after colon
        var idx = s.IndexOf(':');
        if (idx >= 0 && idx < s.Length - 1)
        {
            var after = s.Substring(idx + 1).Trim();
            if (!string.IsNullOrEmpty(after)) s = after;
        }

        // Strip quotes
        s = s.Trim('"', '\'');

        // Canonicalize common values
        if (s.Equals("powershell", StringComparison.OrdinalIgnoreCase) || s.Equals("power shell", StringComparison.OrdinalIgnoreCase)) return "PowerShell";
        if (s.IndexOf("git", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf("bash", StringComparison.OrdinalIgnoreCase) >= 0) return "Git Bash";
        if (s.Equals("cmd", StringComparison.OrdinalIgnoreCase) || s.Equals("command", StringComparison.OrdinalIgnoreCase)) return "CMD";

        var match = TerminalOptions.FirstOrDefault(t => string.Equals(t, s, StringComparison.OrdinalIgnoreCase));
        if (match != null) return match;

        return s;
    }

    public string TagsString
    {
        get => _tagsString;
        set => SetProperty(ref _tagsString, value);
    }

    public LinkType SelectedLinkType
    {
        get => _selectedLinkType;
        set
        {
            try
            {
                if (SetProperty(ref _selectedLinkType, value))
                {
                    
                    try
                    {
                        // Keep LinkTypes in sync for any UI display; selection logic is driven by SelectedLinkType
                        // No SelectedLinkTypeItem field to update here
                        
                        UpdateUrlPlaceholder();
                        OnPropertyChanged(nameof(IsFolderType));
                        OnPropertyChanged(nameof(IsNotesType));
                        OnPropertyChanged(nameof(IsTerminalType));
                        OnPropertyChanged(nameof(IsToDoType));
                        OnPropertyChanged(nameof(HasScheduleFields));
                        OnPropertyChanged(nameof(ShowNotificationFields));
                        // Notify visibility properties so UI shows/hides panels immediately when type changes
                        OnPropertyChanged(nameof(TerminalPanelVisibility));
                        OnPropertyChanged(nameof(UrlPanelVisibility));
                        OnPropertyChanged(nameof(RequiresUrl));
                        // Notify browse button visibility properties so buttons update immediately
                        OnPropertyChanged(nameof(BrowseFileVisibility));
                        OnPropertyChanged(nameof(BrowseFolderVisibility));
                        OnPropertyChanged(nameof(BrowseApplicationVisibility));
                        OnPropertyChanged(nameof(ShowBrowseControls));
                        OnPropertyChanged(nameof(DialogTitle));
                        OnPropertyChanged(nameof(IsSlideshowType));
                        OnPropertyChanged(nameof(IsStickyNoteType));
                        OnPropertyChanged(nameof(IsEventAutomationType));
                        OnPropertyChanged(nameof(IsWebServiceType));
                        OnPropertyChanged(nameof(IsTerminalsType));
                        OnPropertyChanged(nameof(IsServerType));
                        OnPropertyChanged(nameof(IsFolderPathType));
                        OnPropertyChanged(nameof(FolderOpenTargetsPanelVisibility));

                        // Initialize slideshow panels when switching to Slideshow type
                        if (value == LinkType.Slideshow && _slideshowPanels.Count == 0)
                        {
                            RebuildSlideshowPanels();
                        }

                        // New Folder Path links default to Explorer; keep existing checkbox state when switching away/back in edit
                        if (value == LinkType.FolderPath && _originalLink == null
                            && !_openWithExplorer && !_openWithPowerShell && !_openWithGitBash && !_openWithCmd)
                        {
                            OpenWithExplorer = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        FileLogger.LogException(ex, "SelectedLinkType property notifications error");
                    }
                    
                    // If user switched to Terminal while in the Add form, ensure a default terminal type is selected
                    if (IsTerminalType && string.IsNullOrWhiteSpace(TerminalType))
                    {
                        try
                        {
                            if (_uiSettingsService != null)
                            {
                                var def = _uiSettingsService.GetDefaultTerminalAsync().GetAwaiter().GetResult();
                                if (!string.IsNullOrWhiteSpace(def)) TerminalType = def;
                            }
                        }
                        catch (Exception ex)
                        {
                        }
                        if (string.IsNullOrWhiteSpace(TerminalType))
                            TerminalType = "PowerShell";
                        OnPropertyChanged(nameof(TerminalType));
                    }
                    
                    try
                    {
                        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
                    }
                    catch (Exception ex)
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "SelectedLinkType setter error");
                // Still try to set the backing field as a fallback
                try
                {
                    _selectedLinkType = value;
                }
                catch (Exception fallbackEx)
                {
                    FileLogger.LogException(fallbackEx, "SelectedLinkType setter fallback error");
                    // If even this fails, just ignore it
                }
            }
        }
    }

    // Visibility helpers for Browse buttons (keeps UI logic simple and works in Add and Edit modes)
    public Visibility BrowseFileVisibility => SelectedLinkType == LinkType.FilePath ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BrowseFolderVisibility => SelectedLinkType == LinkType.FolderPath ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BrowseApplicationVisibility => SelectedLinkType == LinkType.Application ? Visibility.Visible : Visibility.Collapsed;

    public bool IsFolderPathType => SelectedLinkType == LinkType.FolderPath;
    public Visibility FolderOpenTargetsPanelVisibility => IsFolderPathType ? Visibility.Visible : Visibility.Collapsed;

    public bool IsTerminalType => SelectedLinkType == LinkType.Terminal;
    public Visibility TerminalPanelVisibility => IsTerminalType ? Visibility.Visible : Visibility.Collapsed;
    public Visibility UrlPanelVisibility => (RequiresUrl && !IsTerminalType && SelectedLinkType != LinkType.WebUrl) ? Visibility.Visible : Visibility.Collapsed;

    // Combined helper to control the browse buttons container visibility
    public bool ShowBrowseControls =>
        (SelectedLinkType == LinkType.FilePath || SelectedLinkType == LinkType.FolderPath || SelectedLinkType == LinkType.Application)
        && UrlPanelVisibility == Visibility.Visible;

    // SelectedLinkTypeItem removed. The UI ComboBox should bind SelectedValue to SelectedLinkType (enum).

    public string UrlPlaceholder { get; private set; } = "https://example.com";

    public bool IsFolderType => SelectedLinkType == LinkType.Folder;
    
    public bool IsNotesType 
    { 
        get 
        { 
            bool result = SelectedLinkType == LinkType.Notes;
            return result;
        } 
    }
    
    public bool IsToDoType => SelectedLinkType == LinkType.ToDo;
    // ToDo absorbed the former Time type, so ToDo items carry the schedule/reminder fields.
    public bool HasScheduleFields => SelectedLinkType == LinkType.ToDo;
    public bool ShowNotificationFields => IsToDoType;
    
    public bool IsSlideshowType => SelectedLinkType == LinkType.Slideshow;
    public bool IsStickyNoteType => SelectedLinkType == LinkType.StickyNote;
    public bool IsEventAutomationType => SelectedLinkType == LinkType.EventAutomation;
    public bool IsWebServiceType => SelectedLinkType == LinkType.WebService;

    // Event Automation fields
    private EventAutomationConfig? _eventAutomationConfig;
    private string _eventAutomationSummary = "No configuration set. Click Configure to set up.";

    public EventAutomationConfig? EventAutomationConfig
    {
        get => _eventAutomationConfig;
        set
        {
            if (SetProperty(ref _eventAutomationConfig, value))
            {
                UpdateEventAutomationSummary();
            }
        }
    }

    public string EventAutomationSummary
    {
        get => _eventAutomationSummary;
        set => SetProperty(ref _eventAutomationSummary, value);
    }

    private void UpdateEventAutomationSummary()
    {
        if (_eventAutomationConfig == null)
        {
            EventAutomationSummary = "No configuration set. Click Configure to set up.";
            return;
        }
        var c = _eventAutomationConfig;
        var source = c.SourceType.ToString();
        var condCount = c.Conditions.Count;
        var actCount = c.Actions.Count;
        EventAutomationSummary = $"Source: {source} | {condCount} condition(s) | {actCount} action(s)";
    }

    // Web Service fields
    private WebServiceConfig? _webServiceConfig;
    private string _webServiceSummary = "No configuration set. Click Configure to set up.";

    // Terminals fields
    private TerminalsConfig? _terminalsConfig;
    private string _terminalsSummary = "No profiles configured. Click Configure to set up.";

    public WebServiceConfig? WebServiceConfig
    {
        get => _webServiceConfig;
        set
        {
            if (SetProperty(ref _webServiceConfig, value))
            {
                UpdateWebServiceSummary();
            }
        }
    }

    public string WebServiceSummary
    {
        get => _webServiceSummary;
        set => SetProperty(ref _webServiceSummary, value);
    }

    private void UpdateWebServiceSummary()
    {
        if (_webServiceConfig == null)
        {
            WebServiceSummary = "No configuration set. Click Configure to set up.";
            return;
        }
        var c = _webServiceConfig;
        var headerCount = c.Headers.Count;
        var auth = c.AuthType != HttpAuthType.None ? $" | Auth: {c.AuthType}" : "";
        WebServiceSummary = $"{c.Method} | {headerCount} header(s) | Body: {c.BodyType}{auth}";
    }

    public bool IsTerminalsType => SelectedLinkType == LinkType.Terminals;

    public TerminalsConfig? TerminalsConfig
    {
        get => _terminalsConfig;
        set
        {
            if (SetProperty(ref _terminalsConfig, value))
                UpdateTerminalsSummary();
        }
    }

    public string TerminalsSummary
    {
        get => _terminalsSummary;
        set => SetProperty(ref _terminalsSummary, value);
    }

    private void UpdateTerminalsSummary()
    {
        if (_terminalsConfig == null || _terminalsConfig.Profiles.Count == 0)
        {
            TerminalsSummary = "No profiles configured. Click Configure to set up.";
            return;
        }
        var ssh = _terminalsConfig.Profiles.Count(p => p.Mode == TerminalProfileMode.SSH);
        var local = _terminalsConfig.Profiles.Count(p => p.Mode == TerminalProfileMode.Local);
        var serverRef = _terminalsConfig.Profiles.Count(p => p.Mode == TerminalProfileMode.ServerRef);
        var parts = new List<string>();
        if (ssh > 0) parts.Add($"{ssh} SSH");
        if (local > 0) parts.Add($"{local} local");
        if (serverRef > 0) parts.Add($"{serverRef} saved server");
        TerminalsSummary = $"{_terminalsConfig.Profiles.Count} profile(s) ({string.Join(", ", parts)})";
    }

    // Server fields
    private ServerConfig? _serverConfig;
    private string _serverSummary = "No connection configured. Click Configure to set up.";

    public bool IsServerType => SelectedLinkType == LinkType.Server;

    public ServerConfig? ServerConfig
    {
        get => _serverConfig;
        set
        {
            if (SetProperty(ref _serverConfig, value))
                UpdateServerSummary();
        }
    }

    public string ServerSummary
    {
        get => _serverSummary;
        set => SetProperty(ref _serverSummary, value);
    }

    private void UpdateServerSummary()
    {
        if (_serverConfig == null || string.IsNullOrWhiteSpace(_serverConfig.Host))
        {
            ServerSummary = "No connection configured. Click Configure to set up.";
            return;
        }
        var c = _serverConfig;
        var osIcon = c.OS == ServerOS.Windows ? "🪟 Windows" : "🐧 Linux";
        var who = string.IsNullOrWhiteSpace(c.Username) ? c.Host : $"{c.Username}@{c.Host}";
        ServerSummary = $"{osIcon} · {who}:{c.Port}";
    }

    public string StickyNoteColor
    {
        get => _stickyNoteColor;
        set => SetProperty(ref _stickyNoteColor, value);
    }

    public string StickyNoteFontColor
    {
        get => _stickyNoteFontColor;
        set => SetProperty(ref _stickyNoteFontColor, value);
    }

    public string StickyNoteFontFamily
    {
        get => _stickyNoteFontFamily;
        set => SetProperty(ref _stickyNoteFontFamily, value);
    }

    public double StickyNoteFontSize
    {
        get => _stickyNoteFontSize;
        set => SetProperty(ref _stickyNoteFontSize, value);
    }

    public ObservableCollection<string> StickyNoteColorOptions { get; } = new()
    {
        "#FFFACD", "#FFB6C1", "#98FB98", "#ADD8E6", "#DDA0DD", "#FFE4B5", "#FFFFFF"
    };

    public ObservableCollection<string> StickyNoteColorNames { get; } = new()
    {
        "Yellow", "Pink", "Green", "Blue", "Purple", "Orange", "White"
    };

    public ObservableCollection<string> StickyNoteFontOptions { get; } = new()
    {
        "Segoe UI", "Consolas", "Arial", "Times New Roman", "Comic Sans MS", "Calibri", "Verdana"
    };

    public ObservableCollection<double> StickyNoteFontSizeOptions { get; } = new()
    {
        10, 12, 14, 16, 18, 20, 24
    };

    public bool RequiresUrl => SelectedLinkType != LinkType.Folder && SelectedLinkType != LinkType.Notes && SelectedLinkType != LinkType.ToDo && SelectedLinkType != LinkType.Slideshow && SelectedLinkType != LinkType.StickyNote && SelectedLinkType != LinkType.EventAutomation && SelectedLinkType != LinkType.WebService && SelectedLinkType != LinkType.Terminals && SelectedLinkType != LinkType.Server && SelectedLinkType != LinkType.Whiteboard && SelectedLinkType != LinkType.Spreadsheet;

    public int GetOriginalLinkId() => _originalLink?.Id ?? 0;

    public bool IsEditMode
    {
        get => _isEditMode;
        private set
        {
            SetProperty(ref _isEditMode, value);
            OnPropertyChanged(nameof(DeleteButtonVisibility));
        }
    }

    public System.Windows.Visibility DeleteButtonVisibility
    {
        get 
        {
            var visibility = IsEditMode ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            return visibility;
        }
    }

    public LinkTreeItemViewModel? SelectedParent
    {
        get => _selectedParent;
        set => SetProperty(ref _selectedParent, value);
    }

    public bool IsHotclick
    {
        get => _isHotclick;
        set => SetProperty(ref _isHotclick, value);
    }

    public bool IsWinStartEnabled
    {
        get => _isWinStartEnabled;
        set => SetProperty(ref _isWinStartEnabled, value);
    }

    public string TrayMenuPlacement
    {
        get => _trayMenuPlacement;
        set => SetProperty(ref _trayMenuPlacement, value);
    }

    public string MenuPlacement
    {
        get => _menuPlacement;
        set
        {
            if (SetProperty(ref _menuPlacement, value))
                OnPropertyChanged(nameof(ShowInDock));
        }
    }

    public bool ShowInDock
    {
        get
        {
            var placements = (_menuPlacement ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return placements.Contains("Dock", StringComparer.OrdinalIgnoreCase);
        }
        set
        {
            var placements = (_menuPlacement ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (value && !placements.Contains("Dock", StringComparer.OrdinalIgnoreCase))
                placements.Add("Dock");
            else if (!value)
                placements.RemoveAll(p => p.Equals("Dock", StringComparison.OrdinalIgnoreCase));
            MenuPlacement = string.Join(",", placements);
        }
    }

    public bool OpenWithExplorer
    {
        get => _openWithExplorer;
        set => SetProperty(ref _openWithExplorer, value);
    }

    public bool OpenWithPowerShell
    {
        get => _openWithPowerShell;
        set => SetProperty(ref _openWithPowerShell, value);
    }

    public bool OpenWithGitBash
    {
        get => _openWithGitBash;
        set => SetProperty(ref _openWithGitBash, value);
    }

    public bool OpenWithCmd
    {
        get => _openWithCmd;
        set => SetProperty(ref _openWithCmd, value);
    }

    public int SortOrder
    {
        get => _sortOrder;
        set => SetProperty(ref _sortOrder, value);
    }

    // Notification properties (generic reminder fields)
    private bool _enableReminder = false;
    private int _minutesInterval = 30;
    private int _notificationType = 0;
    private string? _status = null;

    public bool EnableReminder
    {
        get => _enableReminder;
        set => SetProperty(ref _enableReminder, value);
    }

    public int MinutesInterval
    {
        get => _minutesInterval;
        set => SetProperty(ref _minutesInterval, value);
    }

    public int NotificationType
    {
        get => _notificationType;
        set => SetProperty(ref _notificationType, value);
    }

    public string? Status
    {
        get => _status;
        set 
        { 
            if (SetProperty(ref _status, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    // Slideshow properties
    public ObservableCollection<KeyValuePair<int, string>> SlideshowLayoutOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "Full Screen (1 panel)"),
        new KeyValuePair<int, string>(1, "Two Columns (side by side)"),
        new KeyValuePair<int, string>(2, "Two Rows (stacked)"),
        new KeyValuePair<int, string>(3, "Four Squares (2×2 grid)"),
    });

    public SlideshowLayout SlideshowLayoutSelection
    {
        get => _slideshowLayout;
        set
        {
            if (SetProperty(ref _slideshowLayout, value))
            {
                RebuildSlideshowPanels();
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public int SlideshowLayoutInt
    {
        get => (int)_slideshowLayout;
        set
        {
            SlideshowLayoutSelection = (SlideshowLayout)value;
            OnPropertyChanged(nameof(SlideshowLayoutInt));
        }
    }

    public ObservableCollection<SlideshowPanelViewModel> SlideshowPanels
    {
        get => _slideshowPanels;
        set => SetProperty(ref _slideshowPanels, value);
    }

    private void RebuildSlideshowPanels()
    {
        int required = _slideshowLayout switch
        {
            SlideshowLayout.FullScreen => 1,
            SlideshowLayout.TwoColumns => 2,
            SlideshowLayout.TwoRows => 2,
            SlideshowLayout.FourSquares => 4,
            _ => 1
        };

        // Preserve existing panel data where possible
        var existing = _slideshowPanels.ToList();
        _slideshowPanels.Clear();

        for (int i = 0; i < required; i++)
        {
            if (i < existing.Count)
                _slideshowPanels.Add(existing[i]);
            else
                _slideshowPanels.Add(new SlideshowPanelViewModel(i + 1));
        }

        OnPropertyChanged(nameof(SlideshowPanels));
    }

    public string ValidationMessage
    {
        get => _validationMessage;
        set => SetProperty(ref _validationMessage, value);
    }

    // Events
    public event EventHandler<LinkSaveEventArgs>? LinkSaved;
    public event EventHandler? DialogCancelled;
    public event EventHandler<LinkDeleteEventArgs>? LinkDeleted;
    public event EventHandler<TerminalTestEventArgs>? TestRequested;

    private readonly WinWork.Core.Services.ISettingsService? _uiSettingsService;

    public ObservableCollection<string> TerminalOptions { get; } = new ObservableCollection<string>();

    public ObservableCollection<KeyValuePair<string, string>> TrayMenuPlacementOptions { get; } = new(new[]
    {
        new KeyValuePair<string, string>("", "None"),
        new KeyValuePair<string, string>("MainMenu", "Main System Tray Menu"),
        new KeyValuePair<string, string>("QuickLaunch", "Quick Launch Menu"),
    });

    public LinkDialogViewModel(WinWork.Core.Services.ISettingsService? settingsService = null)
    {
        _uiSettingsService = settingsService;
        // Initialize link types from a single provider so Add/Edit always use the same options
        LinkTypes = new ObservableCollection<LinkTypeItem>(LinkTypeProvider.DefaultLinkTypes);

        AvailableParents = new ObservableCollection<LinkTreeItemViewModel>();

        // Initialize commands
        SaveCommand = new RelayCommand(() => {
            Save();
        }, () => {
            bool result = CanSave;
            return result;
        });
        CancelCommand = new RelayCommand(Cancel);
        DeleteCommand = new RelayCommand(Delete, CanDelete);
        DuplicateCommand = new RelayCommand(Duplicate, CanDelete);
        BrowseFileCommand = new RelayCommand(BrowseFile);
        BrowseFolderCommand = new RelayCommand(BrowseFolder);
        BrowseApplicationCommand = new RelayCommand(BrowseApplication);
        TestCommand = new RelayCommand(() => OnTestRequested(), () => IsTerminalType && !string.IsNullOrWhiteSpace(Command));
        TestNotificationCommand = new RelayCommand(ShowTestNotification);

        UpdateUrlPlaceholder();

        // Terminal options (static list of types; paths come from app settings when launching)
        TerminalOptions.Add("PowerShell");
        TerminalOptions.Add("Git Bash");
        TerminalOptions.Add("CMD");

        // Ensure Command change reevaluates TestCommand availability
        PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(Command) || e.PropertyName == nameof(TerminalType) || e.PropertyName == nameof(SelectedLinkType))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        };

    // Note: do not force SelectedLinkTypeItem here; SetEditMode will assign it when editing

        // If settings provided, set TerminalType default
        try
        {
            if (_uiSettingsService != null)
            {
                var def = _uiSettingsService.GetDefaultTerminalAsync().GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(def))
                {
                    TerminalType = def;
                }
            }
        }
        catch
        {
            // ignore settings errors; fall back to PowerShell
            if (string.IsNullOrWhiteSpace(TerminalType)) TerminalType = "PowerShell";
        }

        try
        {
            if (_uiSettingsService != null)
            {
                var defaultNotificationType = _uiSettingsService.GetDefaultNotificationTypeAsync().GetAwaiter().GetResult();
                NotificationType = defaultNotificationType;
            }
        }
        catch
        {
            // ignore errors; retain existing default
        }
    }

    public void SetInitialType(LinkType linkType)
    {
        SelectedLinkType = linkType;
        OnPropertyChanged(nameof(IsTerminalType));
        if (linkType == LinkType.Folder)
        {
            Name = "New Folder";
        }
        // If starting a new Terminal, ensure terminal fields have sensible defaults
        if (linkType == LinkType.Terminal)
        {
            // Use configured default if available, otherwise fall back to PowerShell
            if (string.IsNullOrWhiteSpace(TerminalType))
            {
                try
                {
                    if (_uiSettingsService != null)
                    {
                        var def = _uiSettingsService.GetDefaultTerminalAsync().GetAwaiter().GetResult();
                        if (!string.IsNullOrWhiteSpace(def)) TerminalType = def;
                    }
                }
                catch
                {
                    // ignore
                }
                if (string.IsNullOrWhiteSpace(TerminalType)) TerminalType = "PowerShell";
            }
        }

        if (linkType == LinkType.FolderPath)
            ApplyFolderOpenTargets(null);
    }

    public void SetEditMode(Link link)
    {
        var startMessage = "DEBUG: SetEditMode called";
        FileLogger.Log(startMessage);
        
        var linkTypeMessage = $"DEBUG: Link type = {link.Type}";
        FileLogger.Log(linkTypeMessage);
        
        var linkIdMessage = $"DEBUG: Link ID = {link.Id}";
        FileLogger.Log(linkIdMessage);
        
        var linkNameMessage = $"DEBUG: Link Name = '{link.Name}'";
        FileLogger.Log(linkNameMessage);
        
        var linkNotesMessage = $"DEBUG: Link Notes = '{link.Notes ?? "null"}'";
        FileLogger.Log(linkNotesMessage);
        
        // First set edit state and selected type so UI bindings react immediately
        _originalLink = link;
        OnPropertyChanged(nameof(CreatedTimestamp));
        OnPropertyChanged(nameof(UpdatedTimestamp));
        IsEditMode = true;

        // Set the SelectedLinkType early to drive UI visibility and ComboBox selection
        var settingTypeMessage = $"DEBUG: Setting SelectedLinkType to {link.Type}";
        FileLogger.Log(settingTypeMessage);
        SelectedLinkType = link.Type;

    // Ensure browse visibility properties are also refreshed and log their values for diagnostics
    OnPropertyChanged(nameof(BrowseFileVisibility));
    OnPropertyChanged(nameof(BrowseFolderVisibility));
    OnPropertyChanged(nameof(BrowseApplicationVisibility));
    FileLogger.Log($"DEBUG: BrowseFileVisibility={BrowseFileVisibility}, BrowseFolderVisibility={BrowseFolderVisibility}, BrowseApplicationVisibility={BrowseApplicationVisibility}");

        // Now populate fields that depend on type
        Name = link.Name;
        Url = link.Url ?? string.Empty;
        // For Terminal items, TerminalType is stored per-item (do not reuse Url)
        TerminalType = NormalizeTerminalType(link.TerminalType ?? link.Url ?? string.Empty);
        CronSchedule = link.CronSchedule ?? string.Empty;
        EnableCronSchedule = link.EnableCronSchedule;
        Description = link.Description ?? string.Empty;
        Notes = link.Notes ?? string.Empty;
        IsNotesRichText = WinWork.UI.Utils.NotesContentFormat.IsRichText(link.Notes);
        Command = link.Command ?? string.Empty;
        IsHotclick = link.IsHotclick;
        IsWinStartEnabled = link.IsWinStartEnabled;
        TrayMenuPlacement = link.TrayMenuPlacement ?? "";
        MenuPlacement = link.MenuPlacement ?? "";
        ApplyFolderOpenTargets(link.FolderOpenTargets);
        SortOrder = link.SortOrder;

        // Load schedule/reminder fields into the dialog when editing a ToDo (absorbed the Time type)
        if (link.Type == LinkType.ToDo)
        {
            TimeStartDate = link.StartAt?.Date;
            _timeStartTime = link.StartAt?.TimeOfDay ?? TimeSpan.Zero;
            TimeStartString = (_timeStartTime == TimeSpan.Zero) ? string.Empty : _timeStartTime.ToString(@"hh\:mm");
            LoadRecurrenceRule(RecurrenceRule.Resolve(link.RecurrenceRuleJson, link.RecurrenceKind));
            _notifyBeforeSeconds = Math.Max(0, link.NotifyBeforeMinutes) * 60;
            OnPropertyChanged(nameof(NotifyBeforeMinutes));

            // Derive the UI status selector from the stored fields
            _timeStatus = (link.StartAt == null && link.SnoozedUntil == null) ? "Completed"
                        : link.SnoozedUntil.HasValue ? "Dismissed"
                        : "Active";
            OnPropertyChanged(nameof(TimeStatus));
        }
        else
        {
            _timeStatus = "Active";
        }

        // Load notification fields (generic reminder fields for Time and ToDo)
        EnableReminder = link.EnableReminder;
        MinutesInterval = link.MinutesInterval;
        NotificationType = link.NotificationType;
        Status = link.Status;

        // Load Sticky Note configuration
        if (link.Type == LinkType.StickyNote)
        {
            StickyNoteColor = link.StickyNoteColor ?? "#FFFACD";
            StickyNoteFontColor = link.StickyNoteFontColor ?? "#333311";
            StickyNoteFontFamily = link.StickyNoteFontFamily ?? "Segoe UI";
            StickyNoteFontSize = link.StickyNoteFontSize ?? 14;
        }

        // Load Event Automation configuration
        if (link.Type == LinkType.EventAutomation)
        {
            _eventAutomationConfig = EventAutomationConfig.FromJson(link.EventAutomationConfigJson);
            UpdateEventAutomationSummary();
            CronSchedule = link.CronSchedule ?? string.Empty;
            EnableCronSchedule = link.EnableCronSchedule;
        }

        // Load Web Service configuration
        if (link.Type == LinkType.WebService)
        {
            _webServiceConfig = WebServiceConfig.FromJson(link.WebServiceConfigJson);
            UpdateWebServiceSummary();
        }

        // Load Terminals configuration
        if (link.Type == LinkType.Terminals)
        {
            _terminalsConfig = TerminalsConfig.FromJson(link.TerminalsConfigJson);
            UpdateTerminalsSummary();
        }

        // Load Server configuration
        if (link.Type == LinkType.Server)
        {
            _serverConfig = ServerConfig.FromJson(link.ServerConfigJson);
            UpdateServerSummary();
        }

        // Load Slideshow configuration
        if (link.Type == LinkType.Slideshow)
        {
            var config = SlideshowConfig.FromJson(link.SlideshowConfigJson) ?? SlideshowConfig.CreateDefault();
            _slideshowLayout = config.Layout;
            OnPropertyChanged(nameof(SlideshowLayoutSelection));
            OnPropertyChanged(nameof(SlideshowLayoutInt));
            
            _slideshowPanels.Clear();
            for (int i = 0; i < config.Panels.Count; i++)
            {
                var panel = config.Panels[i];
                var vm = new SlideshowPanelViewModel(i + 1);
                vm.RefreshIntervalSeconds = panel.RefreshIntervalSeconds;
                vm.TransitionEffect = panel.TransitionEffect;
                vm.Urls.Clear();
                foreach (var url in panel.Urls)
                {
                    vm.Urls.Add(new UrlItem(url));
                }
                if (vm.Urls.Count == 0) vm.Urls.Add(new UrlItem());
                _slideshowPanels.Add(vm);
            }
            OnPropertyChanged(nameof(SlideshowPanels));
        }

        // Ensure visibility properties and terminal selection bind correctly
        OnPropertyChanged(nameof(IsTerminalType));
        OnPropertyChanged(nameof(TerminalPanelVisibility));
        OnPropertyChanged(nameof(UrlPanelVisibility));
        OnPropertyChanged(nameof(IsToDoType));
        OnPropertyChanged(nameof(HasScheduleFields));
        OnPropertyChanged(nameof(ShowNotificationFields));
        OnPropertyChanged(nameof(IsSlideshowType));
        OnPropertyChanged(nameof(IsEventAutomationType));
        OnPropertyChanged(nameof(IsWebServiceType));
        OnPropertyChanged(nameof(IsTerminalsType));
        OnPropertyChanged(nameof(IsFolderPathType));
        OnPropertyChanged(nameof(FolderOpenTargetsPanelVisibility));

        // Force command re-evaluation after all properties are loaded
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    // Determine the display name for the selected LinkType for logging
    var matchingItem = LinkTypes.FirstOrDefault(x => x.Type == link.Type);

        // If terminal, try to select the corresponding TerminalOptions entry
        if (link.Type == LinkType.Terminal && !string.IsNullOrWhiteSpace(TerminalType))
        {
            var canonical = NormalizeTerminalType(TerminalType);
            if (!string.IsNullOrWhiteSpace(canonical))
            {
                // If TerminalOptions contains it, set TerminalType to the canonical value
                var opt = TerminalOptions.FirstOrDefault(t => string.Equals(t, canonical, StringComparison.OrdinalIgnoreCase));
                if (opt != null)
                {
                    TerminalType = opt;
                }
                else
                {
                    TerminalType = canonical;
                }
                OnPropertyChanged(nameof(TerminalType));
            }
        }
    var selectedItemMessage = $"DEBUG: SelectedLinkType display = {matchingItem?.DisplayName ?? "(none)"}";
    FileLogger.Log(selectedItemMessage);
        
        var finalTypeMessage = $"DEBUG: SelectedLinkType is now {SelectedLinkType}";
        FileLogger.Log(finalTypeMessage);
        
        var isNotesMessage = $"DEBUG: IsNotesType is now {IsNotesType}";
        FileLogger.Log(isNotesMessage);
        
        var notesPropertyMessage = $"DEBUG: Notes property is now '{Notes}'";
        FileLogger.Log(notesPropertyMessage);
        
        var editModeMessage = $"DEBUG: IsEditMode is now {IsEditMode}";
        FileLogger.Log(editModeMessage);

        // Load tags as comma-separated string
        if (link.LinkTags != null && link.LinkTags.Any())
        {
            TagsString = string.Join(", ", link.LinkTags.Select(lt => lt.Tag?.Name).Where(n => !string.IsNullOrEmpty(n)));
        }
        else
        {
            TagsString = string.Empty;
        }
    }
    
    public void SetParentContext(LinkTreeItemViewModel? parentItem)
    {
        _parentItem = parentItem;

        int parentId = parentItem?.Link?.Id ?? 0;
        var matchingParent = AvailableParents.FirstOrDefault(p => p?.Link?.Id == parentId);
        if (matchingParent != null)
        {
            SelectedParent = matchingParent;
        }
        else
        {
            // Fallback to root if not found
            var rootOption = AvailableParents.FirstOrDefault(p => p?.Link?.Id == 0);
            SelectedParent = rootOption;
        }

        OnPropertyChanged(nameof(DialogTitle));
    }

    private void AddItemsToAvailableParentsWithHierarchy(LinkTreeItemViewModel item, IEnumerable<LinkTreeItemViewModel>? allItems, int level)
    {
        // Don't add the item being edited as a potential parent of itself
        if (_originalLink != null && item.Link.Id == _originalLink.Id)
        {
            return;
        }
            
        // Don't add descendants of the item being edited (prevent circular references)
        if (_originalLink != null && allItems != null && IsDescendantOf(item, _originalLink.Id, allItems))
        {
            return;
        }

        var indentation = new string(' ', level * 3); // 3 spaces per level
        var prefix = level > 0 ? $"{indentation}├─ " : "";

        var displayItem = new LinkTreeItemViewModel(new Link
        {
            Id = item.Link.Id,
            Name = $"{prefix}{item.Link.Name}",
            Type = item.Link.Type,
            Url = item.Link.Url,
            Description = item.Link.Description,
            ParentId = item.Link.ParentId,
            SortOrder = item.Link.SortOrder,
            CreatedAt = item.Link.CreatedAt,
            UpdatedAt = item.Link.UpdatedAt
        });
        AvailableParents.Add(displayItem);

        // Find and add children
        var children = allItems?.Where(child => child?.Link?.ParentId == item.Link.Id) ?? Enumerable.Empty<LinkTreeItemViewModel>();
        foreach (var child in children)
        {
            if (child != null)
            {
                AddItemsToAvailableParentsWithHierarchy(child, allItems, level + 1);
            }
        }
    }

    private bool IsDescendantOf(LinkTreeItemViewModel item, int ancestorId, IEnumerable<LinkTreeItemViewModel> allItems)
    {
        // Check if 'item' is a descendant of 'ancestorId'
        var current = item;
        while (current != null && current.Link.ParentId != null)
        {
            if (current.Link.ParentId == ancestorId)
            {
                return true;
            }
            // Find the parent in allItems
            current = allItems?.FirstOrDefault(i => i?.Link?.Id == current.Link.ParentId);
        }
        return false;
    }

    public void SetAvailableParents(IEnumerable<LinkTreeItemViewModel> allItems)
    {
        try
        {
            AvailableParents.Clear();
            
            // Add "Root Level" option (null parent)
            var rootOption = new LinkTreeItemViewModel(new Link 
            { 
                Id = 0, 
                Name = "🏠 Root Level", 
                Type = LinkType.Folder 
            });
            AvailableParents.Add(rootOption);
            
            // Add items hierarchically with proper indentation
            var rootItems = allItems?.Where(f => f?.Link != null && 
                                                 f.Link.ParentId == null &&
                                                 f.Link.Id != _originalLink?.Id) ?? Enumerable.Empty<LinkTreeItemViewModel>();
            
            foreach (var rootItem in rootItems)
            {
                if (rootItem != null)
                {
                    AddItemsToAvailableParentsWithHierarchy(rootItem, allItems, 0);
                }
            }
            
            
            // Set selected parent based on existing link's ParentId (for edit mode)
            if (IsEditMode && _originalLink != null)
            {
                if (_originalLink.ParentId == null)
                {
                    SelectedParent = rootOption; // Root level
                }
                else
                {
                    SelectedParent = AvailableParents.FirstOrDefault(p => p?.Link?.Id == _originalLink.ParentId);
                }
            }
            else
            {
                // For new items, default to root level if no parent context was set
                // But don't override if SelectedParent was already set by SetParentContext
                if (SelectedParent == null)
                {
                    SelectedParent = rootOption;
                }
                else
                {
                    // Respect SelectedParent set by SetParentContext
                    System.Diagnostics.Debug.WriteLine($"SetAvailableParents: Keeping existing SelectedParent: {SelectedParent?.Name ?? "null"}");
                }
            }
        }
    catch (Exception)
        {
        }
    }



    private void UpdateUrlPlaceholder()
    {
        UrlPlaceholder = _selectedLinkType switch
        {
            LinkType.WebUrl => "https://example.com",
            LinkType.FilePath => @"C:\path\to\file.txt",
            LinkType.FolderPath => @"C:\path\to\folder",
            LinkType.Application => @"C:\Program Files\App\app.exe",
            LinkType.WindowsStoreApp => "ms-windows-store://pdp/?productid=...",
            LinkType.SystemLocation => "ms-settings:display",
            _ => "Enter URL or path..."
        };
        OnPropertyChanged(nameof(UrlPlaceholder));
    }

    private bool CanSaveInternal()
    {
        
        // Name is always required for all types
        if (string.IsNullOrWhiteSpace(_name)) 
        {
            return false;
        }
        
        // Type-specific validation
        switch (_selectedLinkType)
        {
            case LinkType.Folder:
                // Folders only need a name
                return true;
                
            case LinkType.Notes:
                // Notes require both name and notes content
                bool hasNotes = !string.IsNullOrWhiteSpace(_notes);
                return hasNotes;
                
            case LinkType.Terminal:
                return !string.IsNullOrWhiteSpace(_command);
            case LinkType.ToDo:
                // ToDo items (incl. reminders) don't need a URL; just a name
                return true;
            case LinkType.Slideshow:
                // Every panel must have at least 1 URL
                return _slideshowPanels.Count > 0 && _slideshowPanels.All(p => p.Urls.Count > 0 && p.Urls.Any(u => !string.IsNullOrWhiteSpace(u.Value)));
            case LinkType.StickyNote:
                // Sticky notes only need a name
                return true;
            case LinkType.EventAutomation:
                // Event Automation just needs a name; config is optional at save time
                return true;
            case LinkType.WebService:
                // Web Service just needs a name; config is set via the editor
                return true;
            case LinkType.Terminals:
                // Terminals just needs a name; profiles are configured via the editor
                return true;
            case LinkType.Server:
                // Server just needs a name; connection details are configured via the editor
                return true;
            case LinkType.Whiteboard:
                // Whiteboard just needs a name; the board content is saved from the whiteboard window
                return true;
            case LinkType.Spreadsheet:
                // Spreadsheet just needs a name; grid content is saved from the spreadsheet window
                return true;
            default:
                // Other types require URL
                bool hasUrl = !string.IsNullOrWhiteSpace(_url);
                return hasUrl;
        }
    }

    private async void Save()
    {
        
    if (!CanSave) 
        {
            return;
        }

        var link = _originalLink ?? new Link();
        
        link.Name = _name.Trim();
        link.Url = string.IsNullOrWhiteSpace(_url) ? null : _url.Trim();
        link.Description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim();
        // Rich-text notes (IsNotesRichText) are never edited through this control, so _notes still
        // holds the original Base64 XamlPackage untouched — this just writes it back as-is.
        link.Notes = string.IsNullOrWhiteSpace(_notes) ? null : _notes.Trim();
        link.NotesSearchText = WinWork.UI.Utils.NotesContentFormat.ExtractSearchText(link.Notes);
        link.Type = _selectedLinkType;
        link.IsHotclick = _isHotclick;
        link.IsWinStartEnabled = _isWinStartEnabled;
        link.TrayMenuPlacement = _trayMenuPlacement ?? "";
        link.MenuPlacement = _menuPlacement ?? "";
        if (_selectedLinkType == LinkType.FolderPath)
            link.FolderOpenTargets = BuildFolderOpenTargetsCsv();
        else if (_originalLink == null || _originalLink.Type != LinkType.FolderPath)
            link.FolderOpenTargets = null;
        link.SortOrder = _sortOrder;
        if (_selectedLinkType == LinkType.Terminal)
        {
            // Store chosen terminal type/profile in TerminalType and store commands in Command
            link.TerminalType = string.IsNullOrWhiteSpace(_terminalType) ? null : _terminalType.Trim();
            // For backward compatibility, don't overwrite Url unless TerminalType is empty
            if (string.IsNullOrWhiteSpace(link.TerminalType))
            {
                link.Url = string.IsNullOrWhiteSpace(_terminalShell) ? null : _terminalShell.Trim();
            }
            link.Command = string.IsNullOrWhiteSpace(_command) ? null : _command.Trim();
            link.CronSchedule = string.IsNullOrWhiteSpace(_cronSchedule) ? null : _cronSchedule.Trim();
            link.EnableCronSchedule = _enableCronSchedule;
        }
        else
        {
            // Ensure non-terminal types don't accidentally keep Command or cron fields
            if (_originalLink == null || _originalLink.Type != LinkType.Terminal)
            {
                link.Command = null;
                link.CronSchedule = null;
                link.EnableCronSchedule = false;
            }
        }
        
        // Set parent ID based on selected parent (including for edits)
        if (SelectedParent != null && SelectedParent.Link.Id > 0)
        {
            link.ParentId = SelectedParent.Link.Id;
        }
        else
        {
            link.ParentId = null; // Root level
            System.Diagnostics.Debug.WriteLine($"Save: Setting ParentId = null (root level) for link '{link.Name}'");
        }
        
        // Schedule/reminder persistence into dedicated columns (ToDo absorbed the Time type)
        if (_selectedLinkType == LinkType.ToDo)
        {
            if (_timeStartDate.HasValue)
            {
                var startDate = _timeStartDate.Value.Date;
                var time = _timeStartTime;
                link.StartAt = startDate + time;
            }
            else
            {
                link.StartAt = null;
            }
            link.RecurrenceKind = _recurrenceKind;
            link.NotifyBeforeMinutes = Math.Max(0, _notifyBeforeSeconds / 60);

            // Persist the full Outlook-style recurrence rule (null when one-time, to keep rows clean)
            var rule = BuildRecurrenceRule();
            link.RecurrenceRuleJson = rule.IsOneTime ? null : rule.ToJson();

            // Apply Active/Dismissed/Completed status selector
            switch (_timeStatus)
            {
                case "Dismissed":
                    link.SnoozedUntil = null;
                    if (rule.IsOneTime)
                        link.StartAt = null;
                    else if (link.StartAt.HasValue)
                        link.StartAt = RecurrenceCalculator.GetNextOccurrence(rule, link.StartAt.Value, link.StartAt.Value) ?? link.StartAt;
                    break;
                case "Completed":
                    link.StartAt = null;
                    link.SnoozedUntil = null;
                    break;
                default: // Active
                    link.SnoozedUntil = null;
                    if (!link.StartAt.HasValue && _timeStartDate.HasValue)
                        link.StartAt = _timeStartDate.Value.Date + _timeStartTime;
                    break;
            }
        }

        // Save generic notification/reminder fields (for Time and ToDo types)
        link.EnableReminder = _enableReminder;
        link.MinutesInterval = Math.Max(1, _minutesInterval);
        link.NotificationType = _notificationType;
        link.Status = _status;

        // Save Sticky Note configuration
        if (_selectedLinkType == LinkType.StickyNote)
        {
            link.StickyNoteColor = _stickyNoteColor;
            link.StickyNoteFontColor = _stickyNoteFontColor;
            link.StickyNoteFontFamily = _stickyNoteFontFamily;
            link.StickyNoteFontSize = _stickyNoteFontSize;
        }

        // Save Event Automation configuration
        if (_selectedLinkType == LinkType.EventAutomation)
        {
            link.EventAutomationConfigJson = _eventAutomationConfig?.ToJson();
            link.CronSchedule = string.IsNullOrWhiteSpace(_cronSchedule) ? null : _cronSchedule.Trim();
            link.EnableCronSchedule = _enableCronSchedule;
        }
        else
        {
            if (_originalLink == null || _originalLink.Type != LinkType.EventAutomation)
            {
                link.EventAutomationConfigJson = null;
            }
        }

        // Save Web Service configuration
        if (_selectedLinkType == LinkType.WebService)
        {
            link.WebServiceConfigJson = _webServiceConfig?.ToJson();
        }
        else
        {
            if (_originalLink == null || _originalLink.Type != LinkType.WebService)
            {
                link.WebServiceConfigJson = null;
            }
        }

        // Save Terminals configuration
        if (_selectedLinkType == LinkType.Terminals)
        {
            link.TerminalsConfigJson = _terminalsConfig?.ToJson();
        }
        else
        {
            if (_originalLink == null || _originalLink.Type != LinkType.Terminals)
            {
                link.TerminalsConfigJson = null;
            }
        }

        // Save Server configuration
        if (_selectedLinkType == LinkType.Server)
        {
            link.ServerConfigJson = _serverConfig?.ToJson();
        }
        else
        {
            if (_originalLink == null || _originalLink.Type != LinkType.Server)
            {
                link.ServerConfigJson = null;
            }
        }

        // Save Slideshow configuration
        if (_selectedLinkType == LinkType.Slideshow)
        {
            var config = new SlideshowConfig
            {
                Layout = _slideshowLayout,
                Panels = _slideshowPanels.Select(p => new SlideshowPanelConfig
                {
                    Urls = p.GetUrlStrings().Where(u => !string.IsNullOrWhiteSpace(u)).ToList(),
                    RefreshIntervalSeconds = p.RefreshIntervalSeconds,
                    TransitionEffect = p.TransitionEffect
                }).ToList()
            };
            link.SlideshowConfigJson = config.ToJson();
        }
        else
        {
            // Clear slideshow config for non-slideshow types
            if (_originalLink == null || _originalLink.Type != LinkType.Slideshow)
            {
                link.SlideshowConfigJson = null;
            }
        }

        if (!IsEditMode)
        {
            link.CreatedAt = DateTime.UtcNow;
        }
        link.UpdatedAt = DateTime.UtcNow;

        LinkSaved?.Invoke(this, new LinkSaveEventArgs(link, TagsString, IsEditMode));

        // Refresh tray menu to reflect TrayMenuPlacement changes
        try
        {
            if (System.Windows.Application.Current is App app)
            {
                var trayService = app.Services?.GetService(typeof(WinWork.Core.Services.UnifiedTrayService)) as WinWork.Core.Services.UnifiedTrayService;
                if (trayService != null)
                {
                    await trayService.RefreshTrayMenuAsync();
                }
            }
        }
        catch { /* Ignore errors during tray menu refresh */ }
    }

    private void Cancel()
    {
        DialogCancelled?.Invoke(this, EventArgs.Empty);
    }

    private bool CanDelete()
    {
        return IsEditMode && _originalLink != null;
    }

    private void Delete()
    {
        if (_originalLink != null)
        {
            LinkDeleted?.Invoke(this, new LinkDeleteEventArgs(_originalLink));
        }
    }

    private void Duplicate()
    {
        if (_originalLink == null) return;

        var copy = new Link
        {
            Name = Name + " (Copy)",
            Url = Url,
            Description = Description,
            Notes = Notes,
            Type = SelectedLinkType,
            Command = Command,
            TerminalType = TerminalType,
            CronSchedule = CronSchedule,
            EnableCronSchedule = EnableCronSchedule,
            IsHotclick = IsHotclick,
            IsWinStartEnabled = IsWinStartEnabled,
            TrayMenuPlacement = TrayMenuPlacement,
            SortOrder = SortOrder,
            FolderOpenTargets = SelectedLinkType == LinkType.FolderPath ? BuildFolderOpenTargetsCsv() : _originalLink.FolderOpenTargets,
            EnableReminder = EnableReminder,
            MinutesInterval = MinutesInterval,
            NotificationType = NotificationType,
            StickyNoteColor = StickyNoteColor,
            StickyNoteFontFamily = StickyNoteFontFamily,
            StickyNoteFontSize = StickyNoteFontSize,
            StartAt = _originalLink.StartAt,
            RecurrenceKind = _originalLink.RecurrenceKind,
            RecurrenceRuleJson = _originalLink.RecurrenceRuleJson,
            NotifyBeforeMinutes = _originalLink.NotifyBeforeMinutes,
            ParentId = _originalLink.ParentId,
            SlideshowConfigJson = _originalLink.SlideshowConfigJson,
            EventAutomationConfigJson = _originalLink.EventAutomationConfigJson,
            WebServiceConfigJson = _originalLink.WebServiceConfigJson,
            TerminalsConfigJson = CloneTerminalsConfigJson(_originalLink.TerminalsConfigJson),
            ServerConfigJson = CloneServerConfigJson(_originalLink.ServerConfigJson),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        LinkSaved?.Invoke(this, new LinkSaveEventArgs(copy, TagsString, false));
    }

    private void ApplyFolderOpenTargets(string? value)
    {
        // Null/empty → Explorer only (legacy default for existing Folder Path links)
        var targets = FolderOpenTargetsHelper.ResolveForOpen(value);
        OpenWithExplorer = targets.Contains(FolderOpenTargetsHelper.Explorer, StringComparer.OrdinalIgnoreCase);
        OpenWithPowerShell = targets.Contains(FolderOpenTargetsHelper.PowerShell, StringComparer.OrdinalIgnoreCase);
        OpenWithGitBash = targets.Contains(FolderOpenTargetsHelper.GitBash, StringComparer.OrdinalIgnoreCase);
        OpenWithCmd = targets.Contains(FolderOpenTargetsHelper.Cmd, StringComparer.OrdinalIgnoreCase);
    }

    private string BuildFolderOpenTargetsCsv()
    {
        var selected = new List<string>();
        if (OpenWithExplorer) selected.Add(FolderOpenTargetsHelper.Explorer);
        if (OpenWithPowerShell) selected.Add(FolderOpenTargetsHelper.PowerShell);
        if (OpenWithGitBash) selected.Add(FolderOpenTargetsHelper.GitBash);
        if (OpenWithCmd) selected.Add(FolderOpenTargetsHelper.Cmd);
        return FolderOpenTargetsHelper.Normalize(selected);
    }

    /// <summary>Build an Outlook-style recurrence rule from the current builder fields.</summary>
    private RecurrenceRule BuildRecurrenceRule()
    {
        // RecurrenceFrequency values align with the legacy RecurrenceKind integers (0..5).
        var rule = new RecurrenceRule
        {
            Frequency = (RecurrenceFrequency)_recurrenceKind,
            Interval = Math.Max(1, _recurrenceInterval),
        };

        if (rule.Frequency == RecurrenceFrequency.Weekly)
        {
            for (int i = 0; i < 7; i++)
                if (_recurWeekdays[i]) rule.Weekdays.Add(i);
        }

        if (rule.Frequency == RecurrenceFrequency.Monthly || rule.Frequency == RecurrenceFrequency.Yearly)
        {
            if (_monthlyByNthWeekday)
            {
                rule.MonthMode = MonthMode.NthWeekday;
                rule.Nth = _monthlyNth;
                rule.NthWeekday = _monthlyWeekday;
            }
            else
            {
                rule.MonthMode = MonthMode.DayOfMonth; // DayOfMonth = 0 means "use the anchor's day"
            }
        }

        switch (_endModeSelection)
        {
            case 1: rule.EndMode = RecurrenceEndMode.Count; rule.Count = Math.Max(1, _endCount); break;
            case 2: rule.EndMode = RecurrenceEndMode.Until; rule.Until = _endDate; break;
            default: rule.EndMode = RecurrenceEndMode.Never; break;
        }

        return rule;
    }

    /// <summary>Populate the recurrence builder fields from a stored rule.</summary>
    private void LoadRecurrenceRule(RecurrenceRule rule)
    {
        RecurrenceKind = (int)rule.Frequency;
        RecurrenceInterval = rule.EffectiveInterval;

        for (int i = 0; i < 7; i++)
            _recurWeekdays[i] = rule.Weekdays.Contains(i);
        OnPropertyChanged(nameof(RecurSunday));
        OnPropertyChanged(nameof(RecurMonday));
        OnPropertyChanged(nameof(RecurTuesday));
        OnPropertyChanged(nameof(RecurWednesday));
        OnPropertyChanged(nameof(RecurThursday));
        OnPropertyChanged(nameof(RecurFriday));
        OnPropertyChanged(nameof(RecurSaturday));

        MonthlyByNthWeekday = rule.MonthMode == MonthMode.NthWeekday;
        MonthlyNth = rule.Nth == 0 ? 1 : rule.Nth;
        MonthlyWeekday = rule.NthWeekday;

        switch (rule.EndMode)
        {
            case RecurrenceEndMode.Count: EndModeSelection = 1; EndCount = Math.Max(1, rule.Count); break;
            case RecurrenceEndMode.Until: EndModeSelection = 2; EndDate = rule.Until; break;
            default: EndModeSelection = 0; break;
        }
    }

    private static string? CloneTerminalsConfigJson(string? json)
    {
        var config = TerminalsConfig.FromJson(json);
        if (config == null) return null;
        foreach (var profile in config.Profiles)
        {
            profile.Id = Guid.NewGuid().ToString();
            profile.CredentialKey = null;
            if (profile.Ssh != null) profile.Ssh.CredentialKey = null;
        }
        return config.ToJson();
    }

    private static string? CloneServerConfigJson(string? json)
    {
        var config = ServerConfig.FromJson(json);
        if (config == null) return null;
        config.CredentialKey = null;
        return config.ToJson();
    }

    private void BrowseFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select File",
            Filter = "All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            Url = dialog.FileName;
            if (string.IsNullOrWhiteSpace(_name))
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
            }
        }
    }

    private void BrowseFolder()
    {
        try
        {
            using var dialog = new Microsoft.WindowsAPICodePack.Dialogs.CommonOpenFileDialog
            {
                Title = "Select Folder",
                IsFolderPicker = true
            };

            if (dialog.ShowDialog() == Microsoft.WindowsAPICodePack.Dialogs.CommonFileDialogResult.Ok)
            {
                Url = dialog.FileName;
                if (string.IsNullOrWhiteSpace(_name))
                {
                    Name = System.IO.Path.GetFileName(dialog.FileName);
                }
            }
        }
    catch (Exception)
        {
            // Fallback to simple text input
        }
    }

    private void BrowseApplication()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Application",
            Filter = "Executable Files (*.exe)|*.exe|Batch Files (*.bat)|*.bat|Command Files (*.cmd)|*.cmd|All Files (*.*)|*.*",
            FilterIndex = 1
        };

        if (dialog.ShowDialog() == true)
        {
            Url = dialog.FileName;
            if (string.IsNullOrWhiteSpace(_name))
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
            }
        }
    }

    private void OnTestRequested()
    {
        // Raise an event so the UI host can execute the terminal without saving
        TestRequested?.Invoke(this, new TerminalTestEventArgs(TerminalType, Command));
    }

    private void ShowTestNotification()
    {
        try
        {
            var title = string.IsNullOrWhiteSpace(Name) ? "Test Item" : Name;
            var desc = "This is a test notification overlay";
            var targetTime = DateTime.Now.AddMinutes(NotifyBeforeMinutes > 0 ? NotifyBeforeMinutes : 5);
            
            var overlay = new WinWork.UI.Views.NotificationOverlayWindow(_uiSettingsService, title, desc, targetTime);
            overlay.Owner = Application.Current.MainWindow;
            overlay.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to show test notification: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public class TerminalTestEventArgs : EventArgs
    {
        public string TerminalType { get; }
        public string Command { get; }

        public TerminalTestEventArgs(string terminalType, string command)
        {
            TerminalType = terminalType ?? string.Empty;
            Command = command ?? string.Empty;
        }
    }


}

/// <summary>
/// Represents a link type option in the UI
/// </summary>
public class LinkTypeItem
{
    public LinkType Type { get; }
    public string DisplayName { get; }
    public string Description { get; }

    public LinkTypeItem(LinkType type, string displayName, string description)
    {
        Type = type;
        DisplayName = displayName;
        Description = description;
    }
}

/// <summary>
/// Event arguments for link save operation
/// </summary>
public class LinkSaveEventArgs : EventArgs
{
    public Link Link { get; }
    public string TagsString { get; }
    public bool IsEditMode { get; }

    public LinkSaveEventArgs(Link link, string tagsString, bool isEditMode)
    {
        Link = link;
        TagsString = tagsString;
        IsEditMode = isEditMode;
    }
}

public class LinkDeleteEventArgs : EventArgs
{
    public Link Link { get; }

    public LinkDeleteEventArgs(Link link)
    {
        Link = link;
    }
}

/// <summary>
/// Generic relay command with parameter
/// </summary>
public class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke((T?)parameter) ?? true;

    public void Execute(object? parameter) => _execute((T?)parameter);
}
