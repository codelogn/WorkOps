using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Timers;
using WinWork.Core.Services;
using WinWork.Core.Interfaces;
using WinWork.Models;
using WinWork.UI.Utils;
using Microsoft.Extensions.DependencyInjection;

namespace WinWork.UI.ViewModels;

/// <summary>
/// Options for handling import operations
/// </summary>
public enum DuplicateHandling
{
    Skip,
    Rename,
    UpdateExisting
}

public class ImportOptions
{
    public bool CreateContainer { get; set; } = true;
    public DuplicateHandling HandleDuplicates { get; set; } = DuplicateHandling.Skip;
}

/// <summary>
/// Base class for ViewModels with INotifyPropertyChanged implementation
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    

    protected bool SetProperty<T>(ref T backingStore, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(backingStore, value))
            return false;

        backingStore = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}

/// <summary>
/// ViewModel for the main window
/// </summary>
public class MainWindowViewModel : ViewModelBase
{
    private readonly WinWork.Core.Interfaces.ILinkService _linkService;
    private readonly ITagService _tagService;
    private readonly ISettingsService _settingsService;
    private readonly ILinkOpenerService _linkOpenerService;
    private readonly IImportExportService _importExportService;
    private readonly IHotNavService _hotNavService;
    private readonly INotificationService _notificationService;

    // Expose services to allow other UI windows to reuse them
    public WinWork.Core.Interfaces.ILinkService LinkService => _linkService;
    public ITagService TagService => _tagService;
    public ISettingsService SettingsService => _settingsService;
    public ILinkOpenerService LinkOpenerService => _linkOpenerService;

    // UI state backing fields
    private string _title = "WinWork";
    private bool _isLoading;
    private string _searchText = string.Empty;
    private LinkTreeItemViewModel? _selectedLink;
    private string _statusMessage = string.Empty;
    private bool _showSuccessMessage;
    private bool _showErrorMessage;
    private int _unreadCount;
    
    // Edit form properties
    private string _editName = string.Empty;
    private string _editUrl = string.Empty;
    private string _editDescription = string.Empty;
    private string _editTags = string.Empty;
    private string _editNotes = string.Empty;
    private LinkType _editType = LinkType.WebUrl;
    // Time type fields
    private DateTime? _editStartDate = null;
    private string _editStartTimeText = string.Empty; // e.g., "14:30"
    private int _editRecurrenceKind = 0; // 0 None, 1 Hourly, 2 Daily, 3 Weekly, 4 Monthly, 5 Yearly
    private int _editNotifyBeforeMinutes = 0; // mapped to seconds in persistence layer later
    private string _editCommand = string.Empty;
    private string _editTerminalType = string.Empty;
    private bool _editIsHotclick = false;
    private bool _editIsWinStartEnabled = false;
    private string _editTrayMenuPlacement = "";
    private int _editSortOrder = 0;
    private bool _isEditingItem = false;
    private Link? _originalLinkForEdit;
    private LinkTreeItemViewModel? _editParentItem;
    private string _editTimeStatus = "Active";
    private bool _editEnableReminder = false;
    private int _editMinutesInterval = 30;
    private int _editNotificationType = 0;
    private string? _editStatus = null;
    private bool _editEnableCronSchedule = false;
    private string _editCronSchedule = string.Empty;

    // Sticky Note edit fields
    private string _editStickyNoteColor = "#FFFACD";
    private string _editStickyNoteFontColor = "#333311";
    private string _editStickyNoteFontFamily = "Segoe UI";
    private double _editStickyNoteFontSize = 14;

    // Menu Placement (Show in Dock) edit field
    private bool _editShowInDock = false;

    // Slideshow edit fields
    private SlideshowLayout _editSlideshowLayout = SlideshowLayout.FullScreen;
    private ObservableCollection<SlideshowPanelViewModel> _editSlideshowPanels = new();

    // Terminal Workspace inline-edit fields
    private TerminalsConfig? _editTerminalsConfig;
    private string _editTerminalsSummary = "No profiles configured. Click Configure to set up.";

    // Web Service inline-edit fields
    private WebServiceConfig? _editWebServiceConfig;
    private string _editWebServiceSummary = "No configuration set. Click Configure to set up.";

    // Reminder polling
    private System.Timers.Timer? _reminderTimer;
    private bool _isCheckingReminders;
    private System.Timers.Timer? _notificationRefreshTimer;

    public ObservableCollection<LinkTreeItemViewModel> RootLinks { get; }
    public ObservableCollection<LinkTypeItem> LinkTypes { get; }
    public ObservableCollection<LinkTreeItemViewModel> AvailableParentItems { get; }
    public ObservableCollection<string> TerminalOptions { get; }
    public ObservableCollection<Link> FavoriteLinks { get; } = new();
    public ObservableCollection<Link> RecentLinks { get; } = new();
    public ObservableCollection<KeyValuePair<string, string>> TrayMenuPlacementOptions { get; } = new(new[]
    {
        new KeyValuePair<string, string>("", "None"),
        new KeyValuePair<string, string>("MainMenu", "Main System Tray Menu"),
        new KeyValuePair<string, string>("QuickLaunch", "Quick Launch Menu"),
    });
    public ObservableCollection<KeyValuePair<int, string>> RecurrenceKindOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "None"),
        new KeyValuePair<int, string>(1, "Hourly"),
        new KeyValuePair<int, string>(2, "Daily"),
        new KeyValuePair<int, string>(3, "Weekly"),
        new KeyValuePair<int, string>(4, "Monthly"),
        new KeyValuePair<int, string>(5, "Yearly"),
    });

    // Commands

    public bool EditEnableReminder
    {
        get => _editEnableReminder;
        set => SetProperty(ref _editEnableReminder, value);
    }

    public int EditMinutesInterval
    {
        get => _editMinutesInterval;
        set => SetProperty(ref _editMinutesInterval, value);
    }

    public int EditNotificationType
    {
        get => _editNotificationType;
        set => SetProperty(ref _editNotificationType, value);
    }

    public bool EditEnableCronSchedule
    {
        get => _editEnableCronSchedule;
        set => SetProperty(ref _editEnableCronSchedule, value);
    }

    public string EditCronSchedule
    {
        get => _editCronSchedule;
        set => SetProperty(ref _editCronSchedule, value);
    }

    public ICommand AddLinkCommand { get; }
    public ICommand AddFolderCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand EditLinkCommand { get; }
    public ICommand SaveEditCommand { get; }
    public ICommand CancelEditCommand { get; }
    public ICommand DeleteEditCommand { get; }
    public ICommand TestEditCommand { get; }
    public ICommand TestTimeNotificationCommand { get; }
    public ICommand DuplicateEditCommand { get; }
    // Inline edit browse commands
    public ICommand BrowseFileForEditCommand { get; }
    public ICommand BrowseFolderForEditCommand { get; }
    public ICommand BrowseApplicationForEditCommand { get; }
    public ICommand ExportDataCommand { get; }
    public ICommand ImportDataCommand { get; }
    public ICommand OpenNotificationsCommand { get; }
    public ICommand ToggleFavoriteCommand { get; }

    public MainWindowViewModel(
        WinWork.Core.Interfaces.ILinkService linkService,
        ITagService tagService,
        ISettingsService settingsService,
        ILinkOpenerService linkOpenerService,
        IImportExportService importExportService,
        IHotNavService hotNavService,
        INotificationService notificationService)
    {
        _linkService = linkService;
        _tagService = tagService;
        _settingsService = settingsService;
        _linkOpenerService = linkOpenerService;
        _importExportService = importExportService;
        _hotNavService = hotNavService;
        _notificationService = notificationService;

        RootLinks = new ObservableCollection<LinkTreeItemViewModel>();
    AvailableParentItems = new ObservableCollection<LinkTreeItemViewModel>();
        // Use the centralized provider so all UI places show the same LinkType options
        LinkTypes = new ObservableCollection<LinkTypeItem>(LinkTypeProvider.DefaultLinkTypes);
        TerminalOptions = new ObservableCollection<string>
        {
            "PowerShell",
            "Git Bash",
            "CMD"
        };

        // Initialize commands
        AddLinkCommand = new AsyncRelayCommand(AddLinkAsync);
        AddFolderCommand = new AsyncRelayCommand(AddFolderAsync);
        RefreshCommand = new AsyncRelayCommand(LoadLinksAsync);
        EditLinkCommand = new RelayCommand<LinkTreeItemViewModel>(EditLink);
        SaveEditCommand = new AsyncRelayCommand(SaveEditAsync, CanSaveEdit);
        CancelEditCommand = new RelayCommand(CancelEdit);
        DeleteEditCommand = new AsyncRelayCommand(DeleteEditAsync, CanDeleteEdit);
        DuplicateEditCommand = new AsyncRelayCommand(DuplicateEditAsync, CanDuplicateEdit);
    TestEditCommand = new RelayCommand(async () => await RunTestForEditAsync(), () => CanRunTestForEdit());
    TestTimeNotificationCommand = new RelayCommand(ShowTestTimeOverlay, () => EditType == LinkType.Time);
        ExportDataCommand = new AsyncRelayCommand(ExportDataAsync);
        ImportDataCommand = new AsyncRelayCommand(ImportDataAsync);
    BrowseFileForEditCommand = new RelayCommand(BrowseFileForEdit);
    BrowseFolderForEditCommand = new RelayCommand(BrowseFolderForEdit);
    BrowseApplicationForEditCommand = new RelayCommand(BrowseApplicationForEdit);
        OpenNotificationsCommand = new AsyncRelayCommand(OpenNotificationsAsync);
        ToggleFavoriteCommand = new AsyncRelayCommand<int>(ToggleFavoriteAsync);
        
        _ = LoadDataAsync();

        // Start reminder polling every 30 seconds
        _reminderTimer = new System.Timers.Timer(30_000);
        _reminderTimer.AutoReset = true;
        _reminderTimer.Elapsed += async (_, __) => await CheckRemindersAsync();
        _reminderTimer.Start();

        _notificationRefreshTimer = new System.Timers.Timer(30_000);
        _notificationRefreshTimer.AutoReset = true;
        _notificationRefreshTimer.Elapsed += async (_, __) => await RefreshUnreadCountAsync();
        _notificationRefreshTimer.Start();

        _ = RefreshUnreadCountAsync();
    }

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public int UnreadCount
    {
        get => _unreadCount;
        set => SetProperty(ref _unreadCount, value);
    }

    private async Task OpenNotificationsAsync()
    {
        try
        {
            System.Diagnostics.Debug.WriteLine("OpenNotificationsAsync: Starting...");
            var app = Application.Current as WinWork.UI.App;
            var services = app?.Services;
            System.Diagnostics.Debug.WriteLine($"OpenNotificationsAsync: Services = {services != null}");
            
            if (services != null)
            {
                var scope = services.CreateScope();
                System.Diagnostics.Debug.WriteLine("OpenNotificationsAsync: Scope created");
                
                try
                {
                    var viewModel = scope.ServiceProvider.GetService(typeof(WinWork.UI.ViewModels.NotificationsViewModel)) as WinWork.UI.ViewModels.NotificationsViewModel;
                    System.Diagnostics.Debug.WriteLine($"OpenNotificationsAsync: ViewModel = {viewModel != null}");
                    
                    if (viewModel != null)
                    {
                        var win = new WinWork.UI.Views.NotificationsWindow(viewModel);
                        System.Diagnostics.Debug.WriteLine("OpenNotificationsAsync: Window created");
                        win.Closed += async (_, __) => await RefreshUnreadCountAsync();
                        win.Closed += (_, __) => scope.Dispose();
                        win.Show();
                        System.Diagnostics.Debug.WriteLine("OpenNotificationsAsync: Window shown");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("OpenNotificationsAsync: ViewModel is null, disposing scope");
                        System.Windows.MessageBox.Show("Failed to create NotificationsViewModel. Check debug output for details.", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                        scope.Dispose();
                    }
                }
                catch (Exception innerEx)
                {
                    System.Diagnostics.Debug.WriteLine($"OpenNotificationsAsync: Inner exception: {innerEx.Message}");
                    System.Diagnostics.Debug.WriteLine($"OpenNotificationsAsync: Stack trace: {innerEx.StackTrace}");
                    System.Windows.MessageBox.Show($"Failed to open Notifications window: {innerEx.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    scope.Dispose();
                    throw;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"OpenNotificationsAsync: Outer exception: {ex.Message}");
            FileLogger.LogException(ex, "OpenNotificationsAsync");
            System.Windows.MessageBox.Show($"Failed to open Notifications window: {ex.Message}\n\nSee log file for details.", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }

        await Task.CompletedTask;
    }

    private async Task RefreshUnreadCountAsync()
    {
        try
        {
            UnreadCount = await _notificationService.GetUnreadCountAsync();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "RefreshUnreadCountAsync");
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                _ = PerformSearchAsync(value);
            }
        }
    }

    // Helper property used by MainWindow.xaml to show inline browse controls for edit panel
    public bool ShowBrowseControlsEdit =>
        (EditType == LinkType.FilePath || EditType == LinkType.FolderPath || EditType == LinkType.Application)
        && (EditType != LinkType.Folder && EditType != LinkType.Notes && EditType != LinkType.Terminal);

    // Sticky Note edit properties
    public bool IsEditStickyNoteType => EditType == LinkType.StickyNote;

    public string EditStickyNoteColor
    {
        get => _editStickyNoteColor;
        set => SetProperty(ref _editStickyNoteColor, value);
    }

    public string EditStickyNoteFontColor
    {
        get => _editStickyNoteFontColor;
        set => SetProperty(ref _editStickyNoteFontColor, value);
    }

    public string EditStickyNoteFontFamily
    {
        get => _editStickyNoteFontFamily;
        set => SetProperty(ref _editStickyNoteFontFamily, value);
    }

    public double EditStickyNoteFontSize
    {
        get => _editStickyNoteFontSize;
        set => SetProperty(ref _editStickyNoteFontSize, value);
    }

    public bool EditShowInDock
    {
        get => _editShowInDock;
        set => SetProperty(ref _editShowInDock, value);
    }

    public ObservableCollection<string> EditStickyNoteColorOptions { get; } = new()
    {
        "#FFFACD", "#FFB6C1", "#98FB98", "#ADD8E6", "#DDA0DD", "#FFE4B5", "#FFFFFF"
    };

    public ObservableCollection<string> EditStickyNoteFontOptions { get; } = new()
    {
        "Segoe UI", "Consolas", "Arial", "Times New Roman", "Comic Sans MS", "Calibri", "Verdana"
    };

    public ObservableCollection<double> EditStickyNoteFontSizeOptions { get; } = new()
    {
        10, 12, 14, 16, 18, 20, 24
    };

    // Slideshow edit properties
    public bool IsEditSlideshowType => EditType == LinkType.Slideshow;
    public bool IsEditTerminalsType => EditType == LinkType.Terminals;
    public bool IsEditWebServiceType => EditType == LinkType.WebService;
    public int EditingLinkId => _originalLinkForEdit?.Id ?? 0;

    public string EditTerminalsSummary
    {
        get => _editTerminalsSummary;
        set => SetProperty(ref _editTerminalsSummary, value);
    }

    public TerminalsConfig? EditTerminalsConfig
    {
        get => _editTerminalsConfig;
        set
        {
            if (SetProperty(ref _editTerminalsConfig, value))
                UpdateEditTerminalsSummary();
        }
    }

    private void UpdateEditTerminalsSummary()
    {
        if (_editTerminalsConfig == null || _editTerminalsConfig.Profiles.Count == 0)
        {
            EditTerminalsSummary = "No profiles configured. Click Configure to set up.";
            return;
        }
        var ssh = _editTerminalsConfig.Profiles.Count(p => p.Mode == TerminalProfileMode.SSH);
        var local = _editTerminalsConfig.Profiles.Count(p => p.Mode == TerminalProfileMode.Local);
        var parts = new List<string>();
        if (ssh > 0) parts.Add($"{ssh} SSH");
        if (local > 0) parts.Add($"{local} local");
        EditTerminalsSummary = $"{_editTerminalsConfig.Profiles.Count} profile(s) ({string.Join(", ", parts)})";
    }

    public string EditWebServiceSummary
    {
        get => _editWebServiceSummary;
        set => SetProperty(ref _editWebServiceSummary, value);
    }

    public WebServiceConfig? EditWebServiceConfig
    {
        get => _editWebServiceConfig;
        set
        {
            if (SetProperty(ref _editWebServiceConfig, value))
                UpdateEditWebServiceSummary();
        }
    }

    private void UpdateEditWebServiceSummary()
    {
        if (_editWebServiceConfig == null)
        {
            EditWebServiceSummary = "No configuration set. Click Configure to set up.";
            return;
        }
        var c = _editWebServiceConfig;
        var auth = c.AuthType != HttpAuthType.None ? $" | Auth: {c.AuthType}" : "";
        EditWebServiceSummary = $"{c.Method} | {c.Headers.Count} header(s) | Body: {c.BodyType}{auth}";
    }

    public ObservableCollection<KeyValuePair<int, string>> EditSlideshowLayoutOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "Full Screen (1 panel)"),
        new KeyValuePair<int, string>(1, "Two Columns (side by side)"),
        new KeyValuePair<int, string>(2, "Two Rows (stacked)"),
        new KeyValuePair<int, string>(3, "Four Squares (2×2 grid)"),
    });

    public int EditSlideshowLayoutInt
    {
        get => (int)_editSlideshowLayout;
        set
        {
            _editSlideshowLayout = (SlideshowLayout)value;
            OnPropertyChanged(nameof(EditSlideshowLayoutInt));
            RebuildEditSlideshowPanels();
        }
    }

    public ObservableCollection<SlideshowPanelViewModel> EditSlideshowPanels
    {
        get => _editSlideshowPanels;
        set => SetProperty(ref _editSlideshowPanels, value);
    }

    private void RebuildEditSlideshowPanels()
    {
        int required = _editSlideshowLayout switch
        {
            SlideshowLayout.FullScreen => 1,
            SlideshowLayout.TwoColumns => 2,
            SlideshowLayout.TwoRows => 2,
            SlideshowLayout.FourSquares => 4,
            _ => 1
        };

        var existing = _editSlideshowPanels.ToList();
        _editSlideshowPanels.Clear();

        for (int i = 0; i < required; i++)
        {
            if (i < existing.Count)
                _editSlideshowPanels.Add(existing[i]);
            else
                _editSlideshowPanels.Add(new SlideshowPanelViewModel(i + 1));
        }

        OnPropertyChanged(nameof(EditSlideshowPanels));
    }

    public LinkTreeItemViewModel? SelectedLink
    {
        get => _selectedLink;
        set 
        { 
            if (SetProperty(ref _selectedLink, value))
            {
                LoadSelectedItemForEdit();
            }
        }
    }

    // Edit form properties
    public string EditName
    {
        get => _editName;
        set 
        { 
            if (SetProperty(ref _editName, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string EditUrl
    {
        get => _editUrl;
        set => SetProperty(ref _editUrl, value);
    }

    public string EditTimeStatus
    {
        get => _editTimeStatus;
        set => SetProperty(ref _editTimeStatus, value);
    }

    public string? EditStatus
    {
        get => _editStatus;
        set 
        { 
            if (SetProperty(ref _editStatus, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private async System.Threading.Tasks.Task SetTimeStatusAsync(Link link)
    {
        if (link == null) return;

        try
        {
            switch (EditTimeStatus)
            {
                case "Active":
                    // Restore StartAt if it was cleared; keep SnoozedUntil null
                    if (!link.StartAt.HasValue && _editStartDate.HasValue)
                    {
                        link.StartAt = _editStartDate;
                    }
                    link.SnoozedUntil = null;
                    break;
                case "Dismissed":
                    // For non-recurring, clear StartAt to dismiss; for recurring, advance to next occurrence
                    link.SnoozedUntil = null;
                    if (link.RecurrenceKind == 0)
                    {
                        link.StartAt = null;
                    }
                    else
                    {
                        // Advance by a simple heuristic depending on recurrence kind
                        if (link.StartAt.HasValue)
                        {
                            var dt = link.StartAt.Value;
                            link.StartAt = link.RecurrenceKind switch
                            {
                                1 => dt.AddHours(1),
                                2 => dt.AddDays(1),
                                3 => dt.AddDays(7),
                                4 => dt.AddMonths(1),
                                5 => dt.AddYears(1),
                                _ => dt
                            };
                        }
                    }
                    break;
                case "Completed":
                    // Mark as completed by clearing StartAt and SnoozedUntil
                    link.StartAt = null;
                    link.SnoozedUntil = null;
                    break;
            }

            await _linkService.UpdateLinkAsync(link);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SetTimeStatusAsync error: {ex.Message}");
        }
    }

    private bool CanDuplicateEdit()
    {
        return _isEditingItem && _originalLinkForEdit != null;
    }

    private async System.Threading.Tasks.Task DuplicateEditAsync()
    {
        if (_originalLinkForEdit == null) return;

        try
        {
            var newLink = new Link
            {
                Name = EditName + " (Copy)",
                Url = EditUrl,
                Description = _editDescription,
                Notes = _editNotes,
                Type = EditType,
                StartAt = _editStartDate,
                Command = _editCommand,
                TerminalType = _editTerminalType,
                IsHotclick = _editIsHotclick,
                IsWinStartEnabled = _editIsWinStartEnabled,
                TrayMenuPlacement = _editTrayMenuPlacement,
                SortOrder = _editSortOrder,
                RecurrenceKind = _editRecurrenceKind,
                NotifyBeforeMinutes = _editNotifyBeforeMinutes,
                ParentId = _editParentItem?.Link?.Id
            };

            var created = await _linkService.CreateLinkAsync(newLink);
            // Refresh the tree and select the new item
            await LoadLinksAsync();
            // Try to find the created item in RootLinks and select it
            var found = FindLinkTreeItemById(created.Id);
            if (found != null)
            {
                SelectedLink = found;
            }
            StatusMessage = "Duplicate created";
            ShowSuccessMessage = true;
        }
        catch (Exception ex)
        {
            StatusMessage = "Failed to duplicate item";
            ShowErrorMessage = true;
            System.Diagnostics.Debug.WriteLine($"DuplicateEditAsync error: {ex.Message}");
        }
    }

    private LinkTreeItemViewModel? FindLinkTreeItemById(int id)
    {
        foreach (var root in RootLinks)
        {
            var found = FindInTree(root, id);
            if (found != null) return found;
        }
        return null;
    }

    private LinkTreeItemViewModel? FindInTree(LinkTreeItemViewModel node, int id)
    {
        if (node.Link?.Id == id) return node;
        if (node.Children != null)
        {
            foreach (var child in node.Children)
            {
                var f = FindInTree(child, id);
                if (f != null) return f;
            }
        }
        return null;
    }

    private void BrowseFileForEdit()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select File",
            Filter = "All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            EditUrl = dialog.FileName;
            if (string.IsNullOrWhiteSpace(EditName))
            {
                EditName = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
            }
        }
    }

    private void BrowseFolderForEdit()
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
                EditUrl = dialog.FileName;
                if (string.IsNullOrWhiteSpace(EditName))
                {
                    EditName = System.IO.Path.GetFileName(dialog.FileName);
                }
            }
        }
        catch
        {
            // ignore
        }
    }

    private void BrowseApplicationForEdit()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Application",
            Filter = "Executable Files (*.exe)|*.exe|Batch Files (*.bat)|*.bat|Command Files (*.cmd)|*.cmd|All Files (*.*)|*.*",
            FilterIndex = 1
        };

        if (dialog.ShowDialog() == true)
        {
            EditUrl = dialog.FileName;
            if (string.IsNullOrWhiteSpace(EditName))
            {
                EditName = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
            }
        }
    }

    public string EditCommand
    {
        get => _editCommand;
        set
        {
            if (SetProperty(ref _editCommand, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private bool CanRunTestForEdit()
    {
        return !string.IsNullOrWhiteSpace(EditCommand) && EditType == LinkType.Terminal;
    }

    private async Task RunTestForEditAsync()
    {
        try
        {
            // Construct a temporary Link to pass to the opener
            var tempLink = new Link
            {
                Type = LinkType.Terminal,
                TerminalType = EditTerminalType,
                Command = EditCommand
            };

            await _linkOpenerService.OpenAsync(tempLink);
        }
        catch (Exception ex)
        {
            DisplayErrorMessage($"Failed to run test: {ex.Message}");
        }
    }

    private void ShowTestTimeOverlay()
    {
        try
        {
            var title = string.IsNullOrWhiteSpace(EditName) ? "Reminder" : EditName;
            var desc = string.IsNullOrWhiteSpace(EditDescription) ? "" : EditDescription;
            var date = EditStartDate ?? DateTime.Today;
            TimeSpan time;
            if (!TimeSpan.TryParse(EditStartTimeText, out time))
                time = TimeSpan.Zero;
            var target = date.Date + time;
            if (target <= DateTime.Now)
                target = DateTime.Now.AddMinutes(1);
            var win = new WinWork.UI.Views.NotificationOverlayWindow(_settingsService, title, desc, target);
            win.Owner = System.Windows.Application.Current.MainWindow;
            win.Show();
        }
        catch (Exception ex)
        {
            DisplayErrorMessage($"Failed to show test overlay: {ex.Message}");
        }
    }

    public string EditTerminalType
    {
        get => _editTerminalType;
        set => SetProperty(ref _editTerminalType, value);
    }

    public string EditDescription
    {
        get => _editDescription;
        set => SetProperty(ref _editDescription, value);
    }

    public string EditTags
    {
        get => _editTags;
        set => SetProperty(ref _editTags, value);
    }

    public string EditNotes
    {
        get => _editNotes;
        set => SetProperty(ref _editNotes, value);
    }

    // Time type properties
    public DateTime? EditStartDate
    {
        get => _editStartDate;
        set => SetProperty(ref _editStartDate, value);
    }

    public string EditStartTimeText
    {
        get => _editStartTimeText;
        set => SetProperty(ref _editStartTimeText, value);
    }

    public int EditRecurrenceKind
    {
        get => _editRecurrenceKind;
        set => SetProperty(ref _editRecurrenceKind, value);
    }

    public int EditNotifyBeforeMinutes
    {
        get => _editNotifyBeforeMinutes;
        set => SetProperty(ref _editNotifyBeforeMinutes, value);
    }

    public LinkType EditType
    {
        get => _editType;
        set
        {
            if (SetProperty(ref _editType, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
                // Notify dependent computed properties so the UI updates (e.g., ShowBrowseControlsEdit)
                OnPropertyChanged(nameof(ShowBrowseControlsEdit));
                OnPropertyChanged(nameof(IsEditSlideshowType));
                OnPropertyChanged(nameof(IsEditStickyNoteType));
                OnPropertyChanged(nameof(IsEditTerminalsType));
                OnPropertyChanged(nameof(IsEditWebServiceType));

                // Initialize slideshow panels when switching to Slideshow type
                if (value == LinkType.Slideshow && _editSlideshowPanels.Count == 0)
                {
                    RebuildEditSlideshowPanels();
                }
            }
        }
    }

    public bool EditIsHotclick
    {
        get => _editIsHotclick;
        set => SetProperty(ref _editIsHotclick, value);
    }

    public bool EditIsWinStartEnabled
    {
        get => _editIsWinStartEnabled;
        set => SetProperty(ref _editIsWinStartEnabled, value);
    }

    public string EditTrayMenuPlacement
    {
        get => _editTrayMenuPlacement;
        set => SetProperty(ref _editTrayMenuPlacement, value);
    }

    public int EditSortOrder
    {
        get => _editSortOrder;
        set => SetProperty(ref _editSortOrder, value);
    }

    public bool IsEditingItem
    {
        get => _isEditingItem;
        set => SetProperty(ref _isEditingItem, value);
    }

    public LinkTreeItemViewModel? EditParentItem
    {
        get => _editParentItem;
        set => SetProperty(ref _editParentItem, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool ShowSuccessMessage
    {
        get => _showSuccessMessage;
        set => SetProperty(ref _showSuccessMessage, value);
    }

    public bool ShowErrorMessage
    {
        get => _showErrorMessage;
        set => SetProperty(ref _showErrorMessage, value);
    }

    private async Task LoadDataAsync()
    {
        IsLoading = true;
        
        try
        {
            await LoadLinksAsync();
            await LoadFavoritesAndRecentAsync();
        }
        catch (Exception ex)
        {
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task LoadLinksAsync()
    {
        try
        {
            var rootLinks = await _linkService.GetRootLinksAsync();
            
            // Ensure UI updates happen on UI thread
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                RootLinks.Clear();
            });
            
            foreach (var link in rootLinks)
            {
                var viewModel = await CreateLinkTreeItemAsync(link);
                
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    RootLinks.Add(viewModel);
                });
            }
        }
        catch (Exception ex)
        {
        }
    }

    /// <summary>
    /// Load favorite links and recent links for the top bar
    /// </summary>
    public async Task LoadFavoritesAndRecentAsync()
    {
        try
        {
            var favorites = await _linkService.GetFavoritesAsync();
            var recent = await _linkService.GetRecentLinksAsync(20);

            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                FavoriteLinks.Clear();
                foreach (var fav in favorites)
                    FavoriteLinks.Add(fav);

                RecentLinks.Clear();
                foreach (var r in recent)
                    RecentLinks.Add(r);
            });
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Error loading favorites/recent: {ex.Message}");
        }
    }

    /// <summary>
    /// Toggle favorite status for a link
    /// </summary>
    public async Task ToggleFavoriteAsync(int linkId)
    {
        try
        {
            await _linkService.ToggleFavoriteAsync(linkId);
            await LoadFavoritesAndRecentAsync();
            await LoadLinksAsync();
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Error toggling favorite: {ex.Message}");
        }
    }

    /// <summary>
    /// Open a link by ID (from favorites or recent items bar)
    /// </summary>
    public async Task OpenLinkByIdAsync(int linkId)
    {
        try
        {
            await _linkService.OpenLinkAsync(linkId);
            await LoadFavoritesAndRecentAsync();
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Error opening link by ID {linkId}: {ex.Message}");
        }
    }

    private async Task CheckRemindersAsync()
    {
        if (_isCheckingReminders) return;
        _isCheckingReminders = true;
        try
        {
            var allLinks = await _linkService.GetAllLinksAsync();
            var now = DateTime.Now;
            foreach (var link in allLinks)
            {
                if (link.Type != LinkType.Time) continue;
                if (!link.StartAt.HasValue) continue;

                var notifyAt = link.StartAt.Value.AddMinutes(-Math.Max(0, link.NotifyBeforeMinutes));
                var snoozedUntil = link.SnoozedUntil;
                var effectiveNotifyTime = snoozedUntil.HasValue && snoozedUntil.Value > notifyAt
                    ? snoozedUntil.Value
                    : notifyAt;

                // Show if within the last minute or overdue without being acknowledged
                if (now >= effectiveNotifyTime && (now - effectiveNotifyTime).TotalMinutes <= 1)
                {
                    await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        ShowReminderOverlayForLink(link);
                    });
                }
            }
        }
        catch
        {
            // ignore
        }
        finally
        {
            _isCheckingReminders = false;
        }
    }

    private void ShowReminderOverlayForLink(Link link)
    {
        try
        {
            var title = string.IsNullOrWhiteSpace(link.Name) ? "Reminder" : link.Name;
            var desc = string.IsNullOrWhiteSpace(link.Description) ? (link.Notes ?? string.Empty) : link.Description!;
            var target = link.StartAt ?? DateTime.Now.AddMinutes(1);

            var win = new WinWork.UI.Views.NotificationOverlayWindow(_settingsService, title, desc, target);
            win.Owner = System.Windows.Application.Current.MainWindow;

            // Wire up Snooze and Dismiss via window events if exposed; fallback: buttons call static methods via Tag
            win.Snoozed += async (s, minutes) =>
            {
                link.SnoozedUntil = DateTime.Now.AddMinutes(Math.Max(1, minutes));
                await _linkService.UpdateLinkAsync(link);
                win.Close();
            };
            win.DismissedAction += async (s, e) =>
            {
                // Clear snooze and, for non-recurring, mark as done by moving StartAt forward to avoid re-trigger
                link.SnoozedUntil = null;
                if (link.RecurrenceKind <= 0)
                {
                    // Push StartAt to future to avoid immediate retrigger
                    link.StartAt = null;
                }
                else
                {
                    // Compute next StartAt for recurrence
                    link.StartAt = GetNextOccurrence(link.StartAt ?? DateTime.Now, link.RecurrenceKind);
                }
                await _linkService.UpdateLinkAsync(link);
                win.Close();
            };
            _ = _notificationService.LogAsync(title, desc, link.NotificationType, link.Id, "Due");
            _ = RefreshUnreadCountAsync();
            win.Show();
        }
        catch (Exception ex)
        {
            DisplayErrorMessage($"Failed to show reminder overlay: {ex.Message}");
        }
    }

    private static DateTime GetNextOccurrence(DateTime from, int recurrenceKind)
    {
        return recurrenceKind switch
        {
            1 => from.AddHours(1),
            2 => from.AddDays(1),
            3 => from.AddDays(7),
            4 => from.AddMonths(1),
            5 => from.AddYears(1),
            _ => from
        };
    }

    private async Task<LinkTreeItemViewModel> CreateLinkTreeItemAsync(Link link)
    {
        var children = await _linkService.GetChildLinksAsync(link.Id);
        
        var childViewModels = new List<LinkTreeItemViewModel>();
        
        foreach (var child in children)
        {
            var childViewModel = await CreateLinkTreeItemAsync(child);
            childViewModel.Parent = null; // will set below
            childViewModels.Add(childViewModel);
        }
        
        var treeItem = new LinkTreeItemViewModel(link, childViewModels);
        
        // Hook up expansion state change event
        treeItem.ExpansionStateChanged += OnTreeItemExpansionChanged;
        
        // Assign parent for all children (events are already hooked up from recursive calls)
        foreach (var childVM in treeItem.Children)
        {
            childVM.Parent = treeItem;
        }
        
        return treeItem;
    }

    // Command implementations
    private async Task AddLinkAsync()
    {
        await ShowLinkDialog();
    }

    public async Task AddLinkAsync(LinkTreeItemViewModel? parentItem)
    {
        Console.WriteLine($"AddLinkAsync: Received parentItem = {parentItem?.Name ?? "null"} (ID: {parentItem?.Link?.Id ?? 0})");
        await ShowLinkDialog(parentItem: parentItem);
    }

    private async Task AddFolderAsync()
    {
        await ShowLinkDialog(initialType: LinkType.Folder);
    }

    private void EditLink(LinkTreeItemViewModel? linkTreeItem)
    {
        if (linkTreeItem?.Link != null)
        {
            FileLogger.Log($"EditLink called for link: {linkTreeItem.Link.Name}, Type: {linkTreeItem.Link.Type}, ID: {linkTreeItem.Link.Id}");
            // Log current LinkTypes known to the MainWindow (should include Terminal)
            try
            {
                FileLogger.Log($"LinkTypes count: {LinkTypes?.Count}");
                foreach (var lt in LinkTypes ?? Enumerable.Empty<LinkTypeItem>())
                {
                    FileLogger.Log($"LinkType entry: Type={lt.Type}, Display='{lt.DisplayName}'");
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"Error logging LinkTypes: {ex.Message}");
            }
            // Pass parent item for correct selection in edit dialog
            _ = ShowLinkDialog(linkTreeItem.Link, null, linkTreeItem.Parent);
            
            // Track access when editing/viewing an item
            if (linkTreeItem.Link.Id > 0)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _linkService.UpdateAccessInfoAsync(linkTreeItem.Link.Id);
                        await LoadFavoritesAndRecentAsync();
                    }
                    catch { }
                });
            }
        }
        else
        {
            FileLogger.Log("EditLink called but linkTreeItem or Link is null");
        }
    }

    public async Task EditLinkById(int linkId)
    {
        try
        {
            var link = await _linkService.GetLinkAsync(linkId);
            if (link != null)
            {
                await ShowLinkDialog(link);
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Error editing link by ID {linkId}: {ex.Message}");
        }
    }

    public async Task<bool> DeleteLinkAsync(int linkId)
    {
        try
        {
            IsLoading = true;
            return await _linkService.DeleteLinkAsync(linkId);
        }
        catch (Exception ex)
        {
            DisplayErrorMessage($"Failed to delete link: {ex.Message}");
            return false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static async Task CleanTerminalsCredentialsAsync(Link link)
    {
        var secrets = (System.Windows.Application.Current as App)?.Services?
            .GetService(typeof(WinWork.Core.Interfaces.ISecretStorage)) as WinWork.Core.Interfaces.ISecretStorage;
        if (secrets == null) return;

        var config = WinWork.Models.TerminalsConfig.FromJson(link.TerminalsConfigJson);
        if (config == null) return;

        foreach (var profile in config.Profiles)
        {
            await secrets.DeleteAsync($"WinWork:terminal:{link.Id}:{profile.Id}:password");
            await secrets.DeleteAsync($"WinWork:terminal:{link.Id}:{profile.Id}:passphrase");
        }
    }

    /// <summary>
    /// Moves a link to a new parent (for drag & drop functionality)
    /// </summary>
    public async Task<bool> MoveLinkAsync(int linkId, int? newParentId, int? newSortOrder = null)
    {
        try
        {
            IsLoading = true;

            int sortOrderToUse;
            if (newSortOrder.HasValue)
            {
                sortOrderToUse = newSortOrder.Value;
            }
            else
            {
                // Determine new sort order: append to end of target parent
                var maxOrder = await _linkService.GetMaxSortOrderAsync(newParentId);
                sortOrderToUse = maxOrder + 1;
            }

            var success = await _linkService.MoveLinkAsync(linkId, newParentId, sortOrderToUse);
            if (!success)
            {
                DisplayErrorMessage($"Failed to move link (data layer move failed)");
                return false;
            }

            // Refresh the tree to reflect changes
            await LoadLinksAsync();

            DisplaySuccessMessage($"Moved item successfully");
            return true;
        }
        catch (Exception ex)
        {
            DisplayErrorMessage($"Failed to move link: {ex.Message}");
            return false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void DisplaySuccessMessage(string message)
    {
        StatusMessage = message;
        ShowSuccessMessage = true;
        ShowErrorMessage = false;
        
        // Auto-hide after 3 seconds
        Task.Delay(3000).ContinueWith(_ =>
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                ShowSuccessMessage = false;
                StatusMessage = string.Empty;
            });
        });
    }

    public void DisplayErrorMessage(string message)
    {
        StatusMessage = message;
        ShowErrorMessage = true;
        ShowSuccessMessage = false;
        
        // Auto-hide after 5 seconds
        Task.Delay(5000).ContinueWith(_ =>
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                ShowErrorMessage = false;
                StatusMessage = string.Empty;
            });
        });
    }

    public async Task HandleItemDoubleClick(LinkTreeItemViewModel item)
    {
        try
        {
            // Handle Time type items specially - show notification instead of opening
            if (item.Link.Type == LinkType.Time)
            {
                ShowTimeNotification(item.Link);
                // Still track access for time items
                if (item.Link.Id > 0)
                    await _linkService.UpdateAccessInfoAsync(item.Link.Id);
                await LoadFavoritesAndRecentAsync();
                return;
            }
            
            await _linkOpenerService.OpenAsync(item.Link);
            
            // Track access for recently opened items
            if (item.Link.Id > 0)
                await _linkService.UpdateAccessInfoAsync(item.Link.Id);
            await LoadFavoritesAndRecentAsync();
        }
        catch (Exception ex)
        {
        }
    }
    
    private void ShowTimeNotification(Link timeLink)
    {
        try
        {
            var title = timeLink.Name ?? "Time Reminder";
            var desc = timeLink.Description ?? "Time notification";
            var targetTime = DateTime.Now.AddMinutes(timeLink.NotifyBeforeMinutes > 0 ? timeLink.NotifyBeforeMinutes : 5);
            
            var overlay = new WinWork.UI.Views.NotificationOverlayWindow(_settingsService, title, desc, targetTime);
            overlay.Owner = Application.Current.MainWindow;
            overlay.Show();
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Failed to show time notification: {ex.Message}");
        }
    }

    // Dialog methods
    public async Task ShowLinkDialog(Link? linkToEdit = null, LinkType? initialType = null, LinkTreeItemViewModel? parentItem = null)
    {
        try
        {
            FileLogger.Log($"ShowLinkDialog called - linkToEdit: {linkToEdit?.Name ?? "null"} (ID: {linkToEdit?.Id ?? 0}), Type: {linkToEdit?.Type}, initialType: {initialType}, parentItem: {parentItem?.Name ?? "null"}");
            
            if (linkToEdit != null)
            {
                FileLogger.Log($"Link details - Name: '{linkToEdit.Name}', Type: {linkToEdit.Type}, URL: '{linkToEdit.Url}', Notes: '{linkToEdit.Notes}'");
            }
            
            // This will be called from the UI layer
            LinkDialogRequested?.Invoke(this, new LinkDialogRequestEventArgs(linkToEdit, initialType, parentItem));
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Error in ShowLinkDialog: {ex.Message}");
        }
    }

    public async Task HandleLinkSaved(Link link, string tagsString, bool isEditMode)
    {
        try
        {
            string actionType = link.Type == LinkType.Folder ? "folder" : 
                              link.Type == LinkType.Notes ? "note" : "link";
            string action = isEditMode ? "updated" : "created";

            if (isEditMode)
            {
                Console.WriteLine($"HandleLinkSaved: Updating existing {actionType} - ID: {link.Id}, Name: '{link.Name}', Type: {link.Type}");
                await _linkService.UpdateLinkAsync(link);
                Console.WriteLine($"HandleLinkSaved: Update completed successfully for {actionType} '{link.Name}'");
            }
            else
            {
                Console.WriteLine($"HandleLinkSaved: Creating new {actionType} - Name: '{link.Name}', Type: {link.Type}");
                await _linkService.CreateLinkAsync(link);
                Console.WriteLine($"HandleLinkSaved: Creation completed successfully for {actionType} '{link.Name}'");
            }

            // Handle tags after saving the link
            await UpdateLinkTagsAsync(link.Id, tagsString);

            await LoadLinksAsync();
            await LoadFavoritesAndRecentAsync();
            DisplaySuccessMessage($"{char.ToUpper(actionType[0])}{actionType.Substring(1)} '{link.Name}' {action} successfully!");
        }
        catch (ArgumentException argEx)
        {
            // Show a friendly error message for validation errors
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                System.Windows.MessageBox.Show(argEx.Message, "Invalid Input", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR in HandleLinkSaved: {ex.Message}");
            Console.WriteLine($"Stack trace: {ex.StackTrace}");
            if (ex.InnerException != null)
            {
                Console.WriteLine($"Inner Exception: {ex.InnerException.Message}");
                Console.WriteLine($"Inner Stack trace: {ex.InnerException.StackTrace}");
            }

            string actionType = link.Type == LinkType.Folder ? "folder" : 
                              link.Type == LinkType.Notes ? "note" : "link";

            // Build inner exception details
            string innerExceptionInfo = "";
            if (ex.InnerException != null)
            {
                innerExceptionInfo = $"\n\nInner Exception:\n" +
                                   $"Type: {ex.InnerException.GetType().Name}\n" +
                                   $"Message: {ex.InnerException.Message}\n" +
                                   $"Stack Trace:\n{ex.InnerException.StackTrace}";
            }

            // Show detailed error information
            string errorDetails = $"Exception Type: {ex.GetType().Name}\n" +
                                $"Message: {ex.Message}\n" +
                                $"Link Details:\n" +
                                $"  - Name: {link.Name}\n" +
                                $"  - Type: {link.Type}\n" +
                                $"  - ParentId: {link.ParentId}\n" +
                                $"  - URL: {link.Url}\n" +
                                $"  - IsEditMode: {isEditMode}\n" +
                                $"Stack Trace:\n{ex.StackTrace}" +
                                innerExceptionInfo;

            // Use App's ShowErrorDialog for better error display
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                App.ShowErrorDialog($"Failed to Save {char.ToUpper(actionType[0])}{actionType.Substring(1)}", 
                                  $"An error occurred while saving the {actionType} '{link.Name}'.", 
                                  errorDetails);
            });
        }
    }

    public async Task<IEnumerable<Tag>> GetAllTagsAsync()
    {
        return await _tagService.GetAllTagsAsync();
    }

    public async Task<Tag> CreateTagAsync(Tag tag)
    {
        return await _tagService.CreateTagAsync(tag);
    }

    public async Task<Tag> UpdateTagAsync(Tag tag)
    {
        return await _tagService.UpdateTagAsync(tag);
    }

    public async Task<bool> DeleteTagAsync(int tagId)
    {
        return await _tagService.DeleteTagAsync(tagId);
    }

    // Search functionality
    private async Task PerformSearchAsync(string searchTerm)
    {
        IsLoading = true;
        try
        {
            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                // Show all links
                await LoadLinksAsync();
            }
            else
            {
                // Search links
                var searchResults = await _linkService.SearchLinksAsync(searchTerm);
                RootLinks.Clear();
                foreach (var link in searchResults)
                {
                    var viewModel = await CreateLinkTreeItemAsync(link);
                    RootLinks.Add(viewModel);
                }
            }
        }
        catch (Exception ex)
        {
        }
        finally
        {
            IsLoading = false;
        }
    }

    // Edit form methods
    private void LoadSelectedItemForEdit()
    {
        if (_selectedLink?.Link != null)
        {
            _originalLinkForEdit = _selectedLink.Link;
            EditName = _selectedLink.Link.Name;
            EditUrl = _selectedLink.Link.Url ?? string.Empty;
            EditDescription = _selectedLink.Link.Description ?? string.Empty;
            EditTags = ConvertTagsToString(_selectedLink.Link.LinkTags);
            EditNotes = _selectedLink.Link.Notes ?? string.Empty;
            EditType = _selectedLink.Link.Type;
            EditIsHotclick = _selectedLink.Link.IsHotclick;
            EditIsWinStartEnabled = _selectedLink.Link.IsWinStartEnabled;
            EditTrayMenuPlacement = _selectedLink.Link.TrayMenuPlacement ?? "";
            EditSortOrder = _selectedLink.Link.SortOrder;
            // If terminal, load terminal-specific fields
            EditTerminalType = _selectedLink.Link.TerminalType ?? string.Empty;
            EditCommand = _selectedLink.Link.Command ?? string.Empty;
            
            // Load reminder/notification fields
            EditEnableReminder = _selectedLink.Link.EnableReminder;
            EditMinutesInterval = _selectedLink.Link.MinutesInterval;
            EditNotificationType = _selectedLink.Link.NotificationType;
            EditStatus = _selectedLink.Link.Status;
            
            // Load cron schedule fields
            EditEnableCronSchedule = _selectedLink.Link.EnableCronSchedule;
            EditCronSchedule = _selectedLink.Link.CronSchedule ?? string.Empty;
            
            IsEditingItem = true;
            
            // Populate available parents and set current parent
            Console.WriteLine($"DEBUG: LoadSelectedItemForEdit - Selected item: {_selectedLink.Link.Name} (ID: {_selectedLink.Link.Id})");
            Console.WriteLine($"DEBUG: LoadSelectedItemForEdit - Item's ParentId: {_selectedLink.Link.ParentId}");
            PopulateAvailableParents();
            EditParentItem = FindParentInAvailableParents(_selectedLink.Link.ParentId);
            Console.WriteLine($"DEBUG: LoadSelectedItemForEdit - Final EditParentItem: {EditParentItem?.Link.Name} (ID: {EditParentItem?.Link.Id})");

            // Load Sticky Note fields
            if (_selectedLink.Link.Type == LinkType.StickyNote)
            {
                EditStickyNoteColor = _selectedLink.Link.StickyNoteColor ?? "#FFFACD";
                EditStickyNoteFontColor = _selectedLink.Link.StickyNoteFontColor ?? "#333311";
                EditStickyNoteFontFamily = _selectedLink.Link.StickyNoteFontFamily ?? "Segoe UI";
                EditStickyNoteFontSize = _selectedLink.Link.StickyNoteFontSize ?? 14;
            }

            // Load Menu Placement (Show in Dock)
            EditShowInDock = !string.IsNullOrEmpty(_selectedLink.Link.MenuPlacement) && _selectedLink.Link.MenuPlacement.Contains("Dock");

            // Load Time-type fields into inline edit form
            if (_selectedLink.Link.Type == LinkType.Time)
            {
                EditStartDate = _selectedLink.Link.StartAt?.Date;
                var ts = _selectedLink.Link.StartAt?.TimeOfDay ?? TimeSpan.Zero;
                EditStartTimeText = ts == TimeSpan.Zero ? string.Empty : ts.ToString(@"hh\:mm");
                EditRecurrenceKind = _selectedLink.Link.RecurrenceKind;
                EditNotifyBeforeMinutes = Math.Max(0, _selectedLink.Link.NotifyBeforeMinutes);
            }

            // Load Slideshow configuration
            if (_selectedLink.Link.Type == LinkType.Slideshow)
            {
                var config = SlideshowConfig.FromJson(_selectedLink.Link.SlideshowConfigJson) ?? SlideshowConfig.CreateDefault();
                _editSlideshowLayout = config.Layout;
                OnPropertyChanged(nameof(EditSlideshowLayoutInt));

                _editSlideshowPanels.Clear();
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
                    _editSlideshowPanels.Add(vm);
                }
                OnPropertyChanged(nameof(EditSlideshowPanels));
            }
            else
            {
                _editSlideshowPanels.Clear();
                _editSlideshowLayout = SlideshowLayout.FullScreen;
                OnPropertyChanged(nameof(EditSlideshowLayoutInt));
                OnPropertyChanged(nameof(EditSlideshowPanels));
            }

            // Load Terminal Workspace configuration
            if (_selectedLink.Link.Type == LinkType.Terminals)
            {
                _editTerminalsConfig = TerminalsConfig.FromJson(_selectedLink.Link.TerminalsConfigJson);
                UpdateEditTerminalsSummary();
            }
            else
            {
                _editTerminalsConfig = null;
                UpdateEditTerminalsSummary();
            }

            // Load Web Service configuration
            if (_selectedLink.Link.Type == LinkType.WebService)
            {
                _editWebServiceConfig = WebServiceConfig.FromJson(_selectedLink.Link.WebServiceConfigJson);
                UpdateEditWebServiceSummary();
            }
            else
            {
                _editWebServiceConfig = null;
                UpdateEditWebServiceSummary();
            }
        }
        else
        {
            ClearEditForm();
        }
    }

    private void ClearEditForm()
    {
        _originalLinkForEdit = null;
        EditName = string.Empty;
        EditUrl = string.Empty;
        EditDescription = string.Empty;
        EditTags = string.Empty;
        EditNotes = string.Empty;
        EditType = LinkType.WebUrl;
        EditIsHotclick = false;
        EditIsWinStartEnabled = false;
        EditTrayMenuPlacement = "";
        EditSortOrder = 0;
        EditParentItem = null;
        EditCommand = string.Empty;
        EditTerminalType = string.Empty;
        IsEditingItem = false;
        
        // Clear cron schedule fields
        EditEnableCronSchedule = false;
        EditCronSchedule = string.Empty;

        // Default Sticky Note fields
        EditStickyNoteColor = "#FFFACD";
        EditStickyNoteFontColor = "#333311";
        EditStickyNoteFontFamily = "Segoe UI";
        EditStickyNoteFontSize = 14;

        // Default Menu Placement (Show in Dock)
        EditShowInDock = false;

        // Default Time-type fields
        EditStartDate = null;
        EditStartTimeText = string.Empty;
        EditRecurrenceKind = 0;
        EditNotifyBeforeMinutes = 15;

        // Clear Slideshow fields
        _editSlideshowPanels.Clear();
        _editSlideshowLayout = SlideshowLayout.FullScreen;
        OnPropertyChanged(nameof(EditSlideshowLayoutInt));
        OnPropertyChanged(nameof(EditSlideshowPanels));
    }

    private void PopulateAvailableParents()
    {
    AvailableParentItems.Clear();
        
        // Add "No Parent" option
        AvailableParentItems.Add(new LinkTreeItemViewModel(new Link 
        { 
            Id = 0, 
            Name = "🏠 Root Level", 
            Type = LinkType.Folder 
        }));
        
        // Add all items as potential parents with hierarchical indentation
        foreach (var rootItem in RootLinks)
        {
            AddItemsToAvailableParentItems(rootItem, 0);
        }
    }

    private void AddItemsToAvailableParentItems(LinkTreeItemViewModel item, int level)
    {
        // Don't add the item being edited as a potential parent of itself
        if (_originalLinkForEdit != null && item.Link.Id == _originalLinkForEdit.Id)
        {
            Console.WriteLine($"DEBUG: Excluding item being edited: {item.Link.Name} (ID: {item.Link.Id})");
            return;
        }
            
        // Don't add descendants of the item being edited (prevent circular references)
        if (_originalLinkForEdit != null && IsDescendantOf(item, _originalLinkForEdit.Id))
        {
            Console.WriteLine($"DEBUG: Excluding descendant of edited item: {item.Link.Name} (ID: {item.Link.Id})");
            return;
        }

        var indentation = new string(' ', level * 3); // 3 spaces per level
        var prefix = level > 0 ? $"{indentation}+- " : "";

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
        AvailableParentItems.Add(displayItem);

        foreach (var child in item.Children)
        {
            AddItemsToAvailableParentItems(child, level + 1);
        }
    }

    private bool IsDescendantOf(LinkTreeItemViewModel item, int ancestorId)
    {
        // Check if 'item' is a descendant of 'ancestorId'
        // We need to walk up the parent chain of 'item' to see if we find 'ancestorId'
        var current = item;
        while (current != null && current.Link.ParentId != null)
        {
            if (current.Link.ParentId == ancestorId)
            {
                Console.WriteLine($"DEBUG: {item.Link.Name} (ID: {item.Link.Id}) IS a descendant of {ancestorId}");
                return true;
            }
            // Find the parent in the tree to continue walking up
            current = FindItemInTree(current.Link.ParentId.Value);
        }
        
        Console.WriteLine($"DEBUG: {item.Link.Name} (ID: {item.Link.Id}) is NOT a descendant of {ancestorId}");
        return false;
    }

    private LinkTreeItemViewModel? FindParentInAvailableParents(int? parentId)
    {
        Console.WriteLine($"DEBUG: FindParentInAvailableParents called with parentId: {parentId}");
        Console.WriteLine($"DEBUG: AvailableParentItems count: {AvailableParentItems.Count}");
        Console.WriteLine($"DEBUG: Available parent IDs: {string.Join(", ", AvailableParentItems.Select(p => p.Link.Id))}");
        
        if (parentId == null)
        {
            Console.WriteLine("DEBUG: ParentId is null, returning Root Level");
            return AvailableParentItems.FirstOrDefault(p => p.Link.Id == 0); // Root level
        }
        
        // First try to find the parent in available parents
        var result = AvailableParentItems.FirstOrDefault(p => p.Link.Id == parentId);
        
        if (result != null)
        {
            Console.WriteLine($"DEBUG: Found parent directly: {result.Link.Name} (ID: {result.Link.Id})");
            return result;
        }
        
        Console.WriteLine($"DEBUG: Parent ID {parentId} not found in available parents");
        
        // If parent not found in available parents, it might be excluded to prevent circular reference
        // Let's find the actual parent in the tree and see if we can find a safe alternative
        var actualParent = FindItemInTree(parentId.Value);
        if (actualParent != null)
        {
            Console.WriteLine($"DEBUG: Found actual parent in tree: {actualParent.Link.Name} (ID: {actualParent.Link.Id}, ParentId: {actualParent.Link.ParentId})");
            
            // If the actual parent exists, try to find its parent (grandparent) as the selection
            // This provides a more intelligent fallback than always going to root
            if (actualParent.Link.ParentId != null)
            {
                var grandParent = AvailableParentItems.FirstOrDefault(p => p.Link.Id == actualParent.Link.ParentId);
                if (grandParent != null)
                {
                    Console.WriteLine($"DEBUG: Using grandparent as fallback: {grandParent.Link.Name} (ID: {grandParent.Link.Id})");
                    return grandParent;
                }
                else
                {
                    Console.WriteLine($"DEBUG: Grandparent with ID {actualParent.Link.ParentId} not found in available parents");
                }
            }
            else
            {
                Console.WriteLine("DEBUG: Actual parent has no parent (is root level)");
            }
        }
        else
        {
            Console.WriteLine($"DEBUG: Could not find parent with ID {parentId} in tree");
        }
        
        // Last resort: default to Root Level
        Console.WriteLine("DEBUG: Defaulting to Root Level");
        return AvailableParentItems.FirstOrDefault(p => p.Link.Id == 0);
    }
    
    private LinkTreeItemViewModel? FindItemInTree(int itemId)
    {
        foreach (var rootItem in RootLinks)
        {
            var found = FindItemInSubtree(rootItem, itemId);
            if (found != null)
                return found;
        }
        return null;
    }
    
    private LinkTreeItemViewModel? FindItemInSubtree(LinkTreeItemViewModel item, int itemId)
    {
        if (item.Link.Id == itemId)
            return item;
            
        foreach (var child in item.Children)
        {
            var found = FindItemInSubtree(child, itemId);
            if (found != null)
                return found;
        }
        
        return null;
    }

    private void LoadEditFromLink(Link link)
    {
        EditName = link.Name;
        EditUrl = link.Url ?? string.Empty;
        EditDescription = link.Description ?? string.Empty;
        EditNotes = link.Notes ?? string.Empty;
        EditType = link.Type;
        EditIsHotclick = link.IsHotclick;
        EditIsWinStartEnabled = link.IsWinStartEnabled;
        EditSortOrder = link.SortOrder;
        EditEnableReminder = link.EnableReminder;
        EditMinutesInterval = link.MinutesInterval;
        EditNotificationType = link.NotificationType;
        EditStatus = link.Status;
        if (EditType == LinkType.Time)
        {
            EditStartDate = link.StartAt?.Date;
            EditStartTimeText = link.StartAt?.ToString("HH:mm") ?? string.Empty;
            EditRecurrenceKind = link.RecurrenceKind;
            EditNotifyBeforeMinutes = link.NotifyBeforeMinutes;
        }

        // Load Slideshow configuration
        if (link.Type == LinkType.Slideshow)
        {
            var config = SlideshowConfig.FromJson(link.SlideshowConfigJson) ?? SlideshowConfig.CreateDefault();
            _editSlideshowLayout = config.Layout;
            OnPropertyChanged(nameof(EditSlideshowLayoutInt));

            _editSlideshowPanels.Clear();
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
                _editSlideshowPanels.Add(vm);
            }
            OnPropertyChanged(nameof(EditSlideshowPanels));
        }
        else
        {
            _editSlideshowPanels.Clear();
            _editSlideshowLayout = SlideshowLayout.FullScreen;
            OnPropertyChanged(nameof(EditSlideshowLayoutInt));
            OnPropertyChanged(nameof(EditSlideshowPanels));
        }

        _originalLinkForEdit = link;
        _isEditingItem = true;
    }

    private async Task SaveEditAsync()
    {
        if (_originalLinkForEdit == null) return;

        try
        {
            // Update the existing entity's properties directly to avoid tracking issues
            _originalLinkForEdit.Name = EditName.Trim();
            _originalLinkForEdit.Url = EditType == LinkType.Folder || EditType == LinkType.Notes || EditType == LinkType.Slideshow ? null : EditUrl.Trim();
            _originalLinkForEdit.Description = string.IsNullOrWhiteSpace(EditDescription) ? null : EditDescription.Trim();
            _originalLinkForEdit.Notes = EditType == LinkType.Notes ? (string.IsNullOrWhiteSpace(EditNotes) ? null : EditNotes.Trim()) : null;
            _originalLinkForEdit.Type = EditType;
            _originalLinkForEdit.IsHotclick = EditIsHotclick;
            _originalLinkForEdit.IsWinStartEnabled = EditIsWinStartEnabled;
            _originalLinkForEdit.TrayMenuPlacement = EditTrayMenuPlacement ?? "";
            _originalLinkForEdit.SortOrder = EditSortOrder;
            _originalLinkForEdit.EnableReminder = EditEnableReminder;
            _originalLinkForEdit.MinutesInterval = Math.Max(1, EditMinutesInterval);
            _originalLinkForEdit.NotificationType = EditNotificationType;
            _originalLinkForEdit.Status = EditStatus;
            
            // Update cron schedule fields
            _originalLinkForEdit.EnableCronSchedule = EditEnableCronSchedule;
            _originalLinkForEdit.CronSchedule = string.IsNullOrWhiteSpace(EditCronSchedule) ? null : EditCronSchedule.Trim();
            
            if (EditType == LinkType.Terminal)
            {
                _originalLinkForEdit.Command = string.IsNullOrWhiteSpace(EditCommand) ? null : EditCommand.Trim();
                _originalLinkForEdit.TerminalType = string.IsNullOrWhiteSpace(EditTerminalType) ? null : EditTerminalType.Trim();
            }
            else
            {
                // Clear terminal fields when not terminal
                _originalLinkForEdit.Command = null;
                _originalLinkForEdit.TerminalType = null;
            }
            // Save Slideshow configuration
            if (EditType == LinkType.Slideshow)
            {
                var config = new SlideshowConfig
                {
                    Layout = _editSlideshowLayout,
                    Panels = _editSlideshowPanels.Select(p => new SlideshowPanelConfig
                    {
                        Urls = p.GetUrlStrings().Where(u => !string.IsNullOrWhiteSpace(u)).ToList(),
                        RefreshIntervalSeconds = p.RefreshIntervalSeconds,
                        TransitionEffect = p.TransitionEffect
                    }).ToList()
                };
                _originalLinkForEdit.SlideshowConfigJson = config.ToJson();
                _originalLinkForEdit.Url = null; // Slideshow doesn't use URL
            }
            else
            {
                _originalLinkForEdit.SlideshowConfigJson = null;
            }

            // Save Sticky Note configuration
            if (EditType == LinkType.StickyNote)
            {
                _originalLinkForEdit.StickyNoteColor = _editStickyNoteColor;
                _originalLinkForEdit.StickyNoteFontColor = _editStickyNoteFontColor;
                _originalLinkForEdit.StickyNoteFontFamily = _editStickyNoteFontFamily;
                _originalLinkForEdit.StickyNoteFontSize = _editStickyNoteFontSize;
            }

            // Save Terminal Workspace configuration
            if (EditType == LinkType.Terminals)
                _originalLinkForEdit.TerminalsConfigJson = _editTerminalsConfig?.ToJson();
            else
                _originalLinkForEdit.TerminalsConfigJson = null;

            // Save Web Service configuration
            if (EditType == LinkType.WebService)
                _originalLinkForEdit.WebServiceConfigJson = _editWebServiceConfig?.ToJson();
            else
                _originalLinkForEdit.WebServiceConfigJson = null;

            // Save Menu Placement (Show in Dock)
            _originalLinkForEdit.MenuPlacement = EditShowInDock ? "Dock" : "";

            _originalLinkForEdit.ParentId = EditParentItem?.Link.Id == 0 ? null : EditParentItem?.Link.Id;
            _originalLinkForEdit.UpdatedAt = DateTime.UtcNow;

            // Persist Time-type fields when editing inline
            if (EditType == LinkType.Time)
            {
                var date = EditStartDate;
                TimeSpan ts;
                if (!TimeSpan.TryParse(EditStartTimeText, out ts)) ts = TimeSpan.Zero;
                _originalLinkForEdit.StartAt = date.HasValue ? date.Value.Date + ts : null;
                _originalLinkForEdit.RecurrenceKind = EditRecurrenceKind;
                _originalLinkForEdit.NotifyBeforeMinutes = Math.Max(0, EditNotifyBeforeMinutes);
                // Apply status changes (Active/Dismissed/Completed)
                await SetTimeStatusAsync(_originalLinkForEdit);
            }
            else
            {
                // Clear time fields for non-Time types
                _originalLinkForEdit.StartAt = null;
                _originalLinkForEdit.RecurrenceKind = 0;
                _originalLinkForEdit.NotifyBeforeMinutes = 0;
                _originalLinkForEdit.SnoozedUntil = null;
            }

            await _linkService.UpdateLinkAsync(_originalLinkForEdit);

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

            // Handle tags after updating the link
            await UpdateLinkTagsAsync(_originalLinkForEdit.Id, EditTags);
            await LoadLinksAsync(); // Refresh the tree
            DisplaySuccessMessage("Link updated successfully!");
        }
        catch (Exception ex)
        {
            DisplayErrorMessage($"Failed to update link: {ex.Message}");
        }
    }

    private bool CanSaveEdit()
    {
        if (_originalLinkForEdit == null) return false;
        if (string.IsNullOrWhiteSpace(EditName)) return false;
        
        // Type-specific validation
        switch (EditType)
        {
            case LinkType.Folder:
                // Folders only need a name
                return true;
                
            case LinkType.Notes:
                // Notes require both name and notes content
                return !string.IsNullOrWhiteSpace(EditNotes);
                
            case LinkType.Terminal:
                // Terminal requires a command
                return !string.IsNullOrWhiteSpace(EditCommand);

            case LinkType.Time:
            case LinkType.ToDo:
                // Time and ToDo items require name; other fields optional
                return true;

            case LinkType.Slideshow:
                // Slideshow requires at least one panel with at least one URL
                return _editSlideshowPanels.Count > 0 && _editSlideshowPanels.All(p => p.Urls.Count > 0 && p.Urls.Any(u => !string.IsNullOrWhiteSpace(u.Value)));

            case LinkType.StickyNote:
                // Sticky notes only need a name
                return true;

            case LinkType.EventAutomation:
            case LinkType.WebService:
            case LinkType.Terminals:
                // These types configure via dedicated editors; only a name is required
                return true;

            default:
                // All other link types require a URL
                return !string.IsNullOrWhiteSpace(EditUrl);
        }
    }

    private void CancelEdit()
    {
        LoadSelectedItemForEdit(); // Reset to original values
    }

    private async Task DeleteEditAsync()
    {
        if (_originalLinkForEdit == null) return;

        try
        {
            // Capture the name before deletion since the object might become invalid
            var linkName = _originalLinkForEdit.Name;
            var linkId = _originalLinkForEdit.Id;

            Console.WriteLine($"DEBUG: About to delete link '{linkName}' with ID {linkId}");

            // Show confirmation dialog
            var result = System.Windows.MessageBox.Show(
                $"Are you sure you want to delete '{linkName}'?\n\nThis action cannot be undone.",
                "Confirm Delete",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No);

            if (result == System.Windows.MessageBoxResult.Yes)
            {
                // Clean up Credential Manager entries for Terminals links before deleting
                try
                {
                    if (_originalLinkForEdit.Type == LinkType.Terminals)
                        await CleanTerminalsCredentialsAsync(_originalLinkForEdit);
                }
                catch { /* Credential cleanup is best-effort */ }

                Console.WriteLine("DEBUG: User confirmed deletion, calling DeleteLinkRecursiveAsync...");
                var deletedItems = await _linkService.DeleteLinkRecursiveAsync(linkId);

                Console.WriteLine("DEBUG: DeleteLinkRecursiveAsync completed, clearing edit form...");
                ClearEditForm(); // Clear the edit form first

                Console.WriteLine("DEBUG: Edit form cleared, refreshing tree...");
                await LoadLinksAsync(); // Refresh the tree

                // Build summary string
                var summary = "The following items were deleted:\n\n" + string.Join("\n", deletedItems.Select(x => $"- {x.Name} ({x.Type})"));

                System.Windows.MessageBox.Show(summary, "Delete Summary", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);

                Console.WriteLine("DEBUG: Tree refreshed, showing success message...");
                DisplaySuccessMessage($"{deletedItems.Count} item(s) deleted successfully!");
                Console.WriteLine("DEBUG: Delete operation completed successfully");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"DEBUG: Exception in DeleteEditAsync: {ex}");
            DisplayErrorMessage($"Failed to delete link: {ex.Message}");
        }
    }

    private bool CanDeleteEdit()
    {
        return _originalLinkForEdit != null && IsEditingItem;
    }

    private string ConvertTagsToString(ICollection<LinkTag>? linkTags)
    {
        if (linkTags == null || !linkTags.Any())
            return string.Empty;

        return string.Join(", ", linkTags.Select(lt => lt.Tag.Name));
    }

    private async Task<List<int>> ConvertStringToTagIds(string tagsString)
    {
        if (string.IsNullOrWhiteSpace(tagsString))
            return new List<int>();

        var tagNames = tagsString.Split(',')
            .Select(t => t.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var tagIds = new List<int>();
        var allTags = await _tagService.GetAllTagsAsync();
        
        foreach (var tagName in tagNames)
        {
            var existingTag = allTags.FirstOrDefault(t => 
                string.Equals(t.Name, tagName, StringComparison.OrdinalIgnoreCase));

            if (existingTag != null)
            {
                tagIds.Add(existingTag.Id);
            }
            else
            {
                // Create new tag if it doesn't exist
                var newTag = new Tag
                {
                    Name = tagName,
                    Color = GenerateRandomTagColor()
                };
                var createdTag = await _tagService.CreateTagAsync(newTag);
                tagIds.Add(createdTag.Id);
            }
        }

        return tagIds;
    }

    private async Task UpdateLinkTagsAsync(int linkId, string tagsString)
    {
        // Get current tags for the link
        var currentTags = await _tagService.GetTagsForLinkAsync(linkId);
        var currentTagIds = currentTags.Select(t => t.Id).ToHashSet();

        // Get new tag IDs from the string
        var newTagIds = (await ConvertStringToTagIds(tagsString)).ToHashSet();

        // Remove tags that are no longer needed
        foreach (var tagId in currentTagIds.Except(newTagIds))
        {
            await _tagService.RemoveTagFromLinkAsync(linkId, tagId);
        }

        // Add new tags
        foreach (var tagId in newTagIds.Except(currentTagIds))
        {
            await _tagService.AddTagToLinkAsync(linkId, tagId);
        }
    }

    private string GenerateRandomTagColor()
    {
        var colors = new[]
        {
            "#E74C3C", "#3498DB", "#2ECC71", "#F39C12", "#9B59B6",
            "#1ABC9C", "#E67E22", "#34495E", "#E91E63", "#009688"
        };
        
        var random = new Random();
        return colors[random.Next(colors.Length)];
    }

    private async Task ExportDataAsync()
    {
        var exportStartTime = DateTime.Now;
        try
        {
            var saveDialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export WinWork Data",
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                DefaultExt = "json",
                FileName = $"WinWork_Export_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json"
            };

            if (saveDialog.ShowDialog() == true)
            {
                // Get all data and convert to clean export format (avoiding circular references)
                var allLinks = await _linkService.GetAllLinksAsync();
                var allTags = await _tagService.GetAllTagsAsync();
                var allHotNavs = await _hotNavService.GetAllAsync();
                var allSettings = await _settingsService.GetAllSettingsAsync();
                
                // Create clean export models without circular references
                var exportLinks = allLinks.Select(link => new
                {
                    Id = link.Id,
                    Name = link.Name,
                    Url = link.Url,
                    Type = link.Type.ToString(),
                    Command = link.Command,
                    TerminalType = link.TerminalType,
                    ParentId = link.ParentId,
                    Description = link.Description,
                    Notes = link.Notes,
                    SortOrder = link.SortOrder,
                    IconPath = link.IconPath,
                    CreatedAt = link.CreatedAt,
                    UpdatedAt = link.UpdatedAt,
                    LastAccessedAt = link.LastAccessedAt,
                    AccessCount = link.AccessCount,
                    IsExpanded = link.IsExpanded,
                    IsSelected = link.IsSelected,
                    IsHotclick = link.IsHotclick,
                    IsWinStartEnabled = link.IsWinStartEnabled,
                    // Time-type fields
                    StartAt = link.StartAt,
                    PreviousStartAt = link.PreviousStartAt,
                    RecurrenceKind = link.RecurrenceKind,
                    NotifyBeforeMinutes = link.NotifyBeforeMinutes,
                    SnoozedUntil = link.SnoozedUntil,
                    // Generic reminder fields
                    EnableReminder = link.EnableReminder,
                    MinutesInterval = link.MinutesInterval,
                    NotificationType = link.NotificationType,
                    Status = link.Status,
                    TagIds = link.LinkTags?.Select(lt => lt.TagId).ToList() ?? new List<int>()
                }).ToList();

                var exportTags = allTags.Select(tag => new
                {
                    Id = tag.Id,
                    Name = tag.Name,
                    Color = tag.Color,
                    Description = tag.Description
                }).ToList();

                var exportHotNavs = allHotNavs.Select(hn => new
                {
                    Id = hn.Id,
                    Name = hn.Name,
                    IncludeFiles = hn.IncludeFiles,
                    MaxDepth = hn.MaxDepth,
                    SortOrder = hn.SortOrder,
                    CreatedAt = hn.CreatedAt,
                    UpdatedAt = hn.UpdatedAt,
                    Roots = hn.Roots?.Select(r => (object)new
                    {
                        Id = r.Id,
                        Path = r.Path,
                        SortOrder = r.SortOrder,
                        CreatedAt = r.CreatedAt,
                        UpdatedAt = r.UpdatedAt
                    }).ToList() ?? new List<object>()
                }).ToList();

                var exportSettings = allSettings.Select(s => new
                {
                    Key = s.Key,
                    Value = s.Value,
                    Description = s.Description
                }).ToList();

                var exportData = new
                {
                    ExportDate = DateTime.UtcNow,
                    ExportDateLocal = DateTime.Now,
                    ExportTimezone = TimeZoneInfo.Local.DisplayName,
                    Version = "2.0",
                    Application = "WinWork",
                    Links = exportLinks,
                    Tags = exportTags,
                    HotNavs = exportHotNavs,
                    Settings = exportSettings,
                    Statistics = new
                    {
                        TotalLinks = exportLinks.Count,
                        TotalTags = exportTags.Count,
                        TotalHotNavs = exportHotNavs.Count,
                        TotalSettings = exportSettings.Count,
                        ExportDurationMs = (DateTime.Now - exportStartTime).TotalMilliseconds
                    }
                };

                var jsonOptions = new System.Text.Json.JsonSerializerOptions 
                { 
                    WriteIndented = true,
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                };
                
                var json = System.Text.Json.JsonSerializer.Serialize(exportData, jsonOptions);
                await System.IO.File.WriteAllTextAsync(saveDialog.FileName, json);

                var exportDuration = DateTime.Now - exportStartTime;
                var exportTimeFormatted = exportStartTime.ToString("yyyy-MM-dd HH:mm:ss");
                DisplaySuccessMessage($"Data exported successfully to {System.IO.Path.GetFileName(saveDialog.FileName)}!\n" +
                                    $"📊 {exportLinks.Count} links, {exportTags.Count} tags, {exportHotNavs.Count} hotnavs, {exportSettings.Count} settings\n" +
                                    $"🕒 Exported on {exportTimeFormatted}\n" +
                                    $"⚡ Completed in {exportDuration.TotalMilliseconds:F0}ms");
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Export error: {ex.Message}");
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                App.ShowErrorDialog("Export Failed", 
                    "An error occurred while exporting data.", 
                    ex.ToString());
            });
        }
    }

    private async Task ImportDataAsync()
    {
        try
        {
            var openDialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import WinWork Data",
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                DefaultExt = "json"
            };

            if (openDialog.ShowDialog() == true)
            {
                var json = await System.IO.File.ReadAllTextAsync(openDialog.FileName);
                
                // Basic validation
                if (string.IsNullOrWhiteSpace(json))
                {
                    throw new InvalidOperationException("File is empty or invalid.");
                }

                // Parse the JSON to validate structure
                using var jsonDoc = System.Text.Json.JsonDocument.Parse(json);
                var root = jsonDoc.RootElement;

                if (!root.TryGetProperty("links", out var linksElement) || 
                    !root.TryGetProperty("tags", out var tagsElement))
                {
                    throw new InvalidOperationException("Invalid import file format. Expected WinWork export format with 'links' and 'tags' properties.");
                }

                // Show import options dialog
                var importOptions = await ShowImportOptionsDialog();
                if (importOptions == null)
                    return;

                IsLoading = true;
                StatusMessage = "Importing data...";

                // Build a mapping from exported tag ids to the local/new tag ids (based on tag name)
                var oldTagIdToNewId = new Dictionary<int, int>();

                // Import tags first
                var importedTagsCount = 0;
                if (tagsElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var existingTags = (await _tagService.GetAllTagsAsync()).ToList();
                    var existingByName = existingTags
                        .Where(t => !string.IsNullOrWhiteSpace(t.Name))
                        .ToDictionary(t => t.Name, t => t, StringComparer.OrdinalIgnoreCase);

                    foreach (var tagElement in tagsElement.EnumerateArray())
                    {
                        if (tagElement.TryGetProperty("name", out var nameElement) &&
                            tagElement.TryGetProperty("color", out var colorElement))
                        {
                            var oldId = tagElement.TryGetProperty("id", out var idElement) ? idElement.GetInt32() : 0;
                            var tagName = nameElement.GetString();
                            var tagColor = colorElement.GetString();

                            if (!string.IsNullOrEmpty(tagName))
                            {
                                // Check if tag already exists
                                existingByName.TryGetValue(tagName, out var existingTag);
                                
                                if (existingTag == null)
                                {
                                    var newTag = new Tag
                                    {
                                        Name = tagName,
                                        Color = tagColor ?? "#007ACC"
                                    };
                                    var created = await _tagService.CreateTagAsync(newTag);
                                    importedTagsCount++;

                                    existingByName[tagName] = created;
                                    if (oldId > 0) oldTagIdToNewId[oldId] = created.Id;
                                }
                                else if (importOptions.HandleDuplicates == DuplicateHandling.UpdateExisting)
                                {
                                    // Update existing tag color if different
                                    if (existingTag.Color != tagColor)
                                    {
                                        existingTag.Color = tagColor ?? "#007ACC";
                                        await _tagService.UpdateTagAsync(existingTag);
                                    }

                                    if (oldId > 0) oldTagIdToNewId[oldId] = existingTag.Id;
                                }
                                else
                                {
                                    if (oldId > 0) oldTagIdToNewId[oldId] = existingTag.Id;
                                }
                            }
                        }
                    }
                }

                // Create container folder if needed
                Link? containerFolder = null;
                if (importOptions.CreateContainer)
                {
                    var fileName = System.IO.Path.GetFileNameWithoutExtension(openDialog.FileName);
                    var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm");
                    var containerName = $"📁 Import: {fileName} ({timestamp})";
                    
                    containerFolder = new Link
                    {
                        Name = containerName,
                        Description = $"Imported data from {fileName} on {DateTime.Now:yyyy-MM-dd HH:mm}",
                        Type = LinkType.Folder,
                        ParentId = null,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    containerFolder = await _linkService.CreateLinkAsync(containerFolder);
                }

                // Import links with smart ID mapping
                var importedLinksCount = 0;
                if (linksElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var importedLinks = new List<(Link ImportedLink, int OriginalId, int? OriginalParentId)>();
                    var oldIdToNewId = new Dictionary<int, int>(); // Maps original IDs to new IDs

                    // First pass: Create all links and build ID mapping
                    foreach (var linkElement in linksElement.EnumerateArray())
                    {
                        var link = new Link();
                        
                        // Get original ID for mapping
                        var originalId = linkElement.TryGetProperty("id", out var idEl) ? idEl.GetInt32() : 0;
                        
                        if (linkElement.TryGetProperty("title", out var titleEl))
                            link.Name = titleEl.GetString() ?? "";
                        else if (linkElement.TryGetProperty("name", out var nameEl))
                            link.Name = nameEl.GetString() ?? "";
                        
                        if (linkElement.TryGetProperty("url", out var urlEl))
                            link.Url = urlEl.GetString();
                        
                        if (linkElement.TryGetProperty("description", out var descEl))
                            link.Description = descEl.GetString();
                        
                        if (linkElement.TryGetProperty("notes", out var notesEl))
                            link.Notes = notesEl.GetString();
                        
                        if (linkElement.TryGetProperty("linkType", out var linkTypeEl))
                        {
                            var typeStr = linkTypeEl.GetString();
                            link.Type = typeStr?.ToLower() switch
                            {
                                "website" => LinkType.WebUrl,
                                "folder" => LinkType.Folder,
                                "application" => LinkType.Application,
                                "document" => LinkType.FilePath,
                                "file" => LinkType.FilePath,
                                _ => LinkType.WebUrl
                            };
                        }
                        else if (linkElement.TryGetProperty("type", out var typeEl))
                        {
                            if (Enum.TryParse<LinkType>(typeEl.GetString(), true, out var linkType))
                                link.Type = linkType;
                        }
                        
                        if (linkElement.TryGetProperty("sortOrder", out var sortEl))
                            link.SortOrder = sortEl.GetInt32();
                        
                        // Import additional fields added in Version 2.0
                        if (linkElement.TryGetProperty("command", out var cmdEl))
                            link.Command = cmdEl.GetString();
                        
                        if (linkElement.TryGetProperty("terminalType", out var termTypeEl))
                            link.TerminalType = termTypeEl.GetString();
                        
                        if (linkElement.TryGetProperty("isHotclick", out var hotclickEl))
                            link.IsHotclick = hotclickEl.GetBoolean();
                        
                        if (linkElement.TryGetProperty("isWinStartEnabled", out var winStartEl))
                            link.IsWinStartEnabled = winStartEl.GetBoolean();
                        
                        if (linkElement.TryGetProperty("iconPath", out var iconEl))
                            link.IconPath = iconEl.GetString();
                        
                        // Time-related fields
                        if (linkElement.TryGetProperty("startAt", out var startAtEl) && 
                            startAtEl.ValueKind != System.Text.Json.JsonValueKind.Null)
                            link.StartAt = startAtEl.GetDateTime();
                        
                        if (linkElement.TryGetProperty("previousStartAt", out var prevStartEl) && 
                            prevStartEl.ValueKind != System.Text.Json.JsonValueKind.Null)
                            link.PreviousStartAt = prevStartEl.GetDateTime();
                        
                        if (linkElement.TryGetProperty("recurrenceKind", out var recurEl))
                        {
                            if (recurEl.ValueKind == System.Text.Json.JsonValueKind.Number && recurEl.TryGetInt32(out var rk))
                                link.RecurrenceKind = rk;
                            else if (recurEl.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(recurEl.GetString(), out rk))
                                link.RecurrenceKind = rk;
                        }
                        
                        if (linkElement.TryGetProperty("notifyBeforeMinutes", out var notifyBeforeEl))
                            link.NotifyBeforeMinutes = notifyBeforeEl.GetInt32();
                        
                        if (linkElement.TryGetProperty("snoozedUntil", out var snoozeEl) && 
                            snoozeEl.ValueKind != System.Text.Json.JsonValueKind.Null)
                            link.SnoozedUntil = snoozeEl.GetDateTime();
                        
                        // Reminder fields
                        if (linkElement.TryGetProperty("enableReminder", out var reminderEl))
                            link.EnableReminder = reminderEl.GetBoolean();
                        
                        if (linkElement.TryGetProperty("minutesInterval", out var intervalEl))
                            link.MinutesInterval = intervalEl.GetInt32();
                        
                        if (linkElement.TryGetProperty("notificationType", out var notifTypeEl))
                        {
                            if (notifTypeEl.ValueKind == System.Text.Json.JsonValueKind.Number && notifTypeEl.TryGetInt32(out var nt))
                                link.NotificationType = nt;
                            else if (notifTypeEl.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(notifTypeEl.GetString(), out nt))
                                link.NotificationType = nt;
                        }
                        
                        if (linkElement.TryGetProperty("status", out var statusEl))
                            link.Status = statusEl.GetString();

                        // Handle naming conflicts
                        if (importOptions.HandleDuplicates == DuplicateHandling.Rename)
                        {
                            link.Name = await GetUniqueNameAsync(link.Name, link.Type);
                        }

                        // Set container as parent for root-level items if using container
                        var originalParentId = 0;
                        if (linkElement.TryGetProperty("parentId", out var parentEl) && 
                            parentEl.ValueKind != System.Text.Json.JsonValueKind.Null)
                        {
                            originalParentId = parentEl.GetInt32();
                        }

                        // If no parent and using container, set container as parent
                        if (originalParentId == 0 && containerFolder != null)
                        {
                            link.ParentId = containerFolder.Id;
                        }

                        link.CreatedAt = DateTime.UtcNow;
                        link.UpdatedAt = DateTime.UtcNow;

                        // Create the link
                        var createdLink = await _linkService.CreateLinkAsync(link);
                        importedLinks.Add((createdLink, originalId, originalParentId == 0 ? null : originalParentId));
                        importedLinksCount++;

                        // Build ID mapping
                        if (originalId > 0)
                        {
                            oldIdToNewId[originalId] = createdLink.Id;
                        }

                        // Handle tags
                        if (linkElement.TryGetProperty("tagIds", out var tagIdsEl) && tagIdsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var tagIdEl in tagIdsEl.EnumerateArray())
                            {
                                if (tagIdEl.ValueKind == System.Text.Json.JsonValueKind.Number && tagIdEl.TryGetInt32(out var oldTagId))
                                {
                                    if (oldTagIdToNewId.TryGetValue(oldTagId, out var newTagId))
                                    {
                                        await _tagService.AddTagToLinkAsync(createdLink.Id, newTagId);
                                    }
                                }
                            }
                        }

                        if (linkElement.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            var tagNames = new List<string>();
                            foreach (var tagEl in tagsEl.EnumerateArray())
                            {
                                if (tagEl.ValueKind == System.Text.Json.JsonValueKind.String)
                                {
                                    var tagName = tagEl.GetString();
                                    if (!string.IsNullOrEmpty(tagName))
                                        tagNames.Add(tagName);
                                }
                            }
                            
                            if (tagNames.Any())
                            {
                                await UpdateLinkTagsAsync(createdLink.Id, string.Join(", ", tagNames));
                            }
                        }
                    }

                    // Second pass: Update parent relationships using new IDs
                    foreach (var (importedLink, originalId, originalParentId) in importedLinks)
                    {
                        if (originalParentId.HasValue && oldIdToNewId.ContainsKey(originalParentId.Value))
                        {
                            var newParentId = oldIdToNewId[originalParentId.Value];
                            importedLink.ParentId = newParentId;
                            await _linkService.UpdateLinkAsync(importedLink);
                        }
                    }
                }

                // Import HotNavs (navigation items)
                var importedHotNavsCount = 0;
                if (root.TryGetProperty("hotNavs", out var hotNavsEl) || 
                    root.TryGetProperty("hotnavs", out hotNavsEl))
                {
                    if (hotNavsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var hotNavElement in hotNavsEl.EnumerateArray())
                        {
                            var hotNav = new HotNav();
                            
                            if (hotNavElement.TryGetProperty("name", out var hnNameEl))
                                hotNav.Name = hnNameEl.GetString() ?? "";

                            if (hotNavElement.TryGetProperty("includeFiles", out var hnIncludeFilesEl) &&
                                (hnIncludeFilesEl.ValueKind == System.Text.Json.JsonValueKind.True || hnIncludeFilesEl.ValueKind == System.Text.Json.JsonValueKind.False))
                            {
                                hotNav.IncludeFiles = hnIncludeFilesEl.GetBoolean();
                            }

                            if (hotNavElement.TryGetProperty("maxDepth", out var hnMaxDepthEl))
                            {
                                if (hnMaxDepthEl.ValueKind == System.Text.Json.JsonValueKind.Number && hnMaxDepthEl.TryGetInt32(out var md))
                                    hotNav.MaxDepth = md;
                                else if (hnMaxDepthEl.ValueKind == System.Text.Json.JsonValueKind.Null)
                                    hotNav.MaxDepth = null;
                            }
                            
                            if (hotNavElement.TryGetProperty("sortOrder", out var hnSortEl))
                                hotNav.SortOrder = hnSortEl.GetInt32();

                            if (hotNavElement.TryGetProperty("roots", out var rootsEl) && rootsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                            {
                                foreach (var rootEl in rootsEl.EnumerateArray())
                                {
                                    if (rootEl.TryGetProperty("path", out var pathEl))
                                    {
                                        var path = pathEl.GetString();
                                        if (!string.IsNullOrWhiteSpace(path))
                                        {
                                            var hotNavRoot = new HotNavRoot { Path = path };
                                            if (rootEl.TryGetProperty("sortOrder", out var rSortEl) && rSortEl.ValueKind == System.Text.Json.JsonValueKind.Number)
                                            {
                                                hotNavRoot.SortOrder = rSortEl.GetInt32();
                                            }
                                            hotNav.Roots.Add(hotNavRoot);
                                        }
                                    }
                                }
                            }

                            hotNav.CreatedAt = DateTime.UtcNow;
                            hotNav.UpdatedAt = DateTime.UtcNow;
                            
                            await _hotNavService.CreateAsync(hotNav);
                            importedHotNavsCount++;
                        }
                    }
                }

                // Import Settings (application settings)
                var importedSettingsCount = 0;
                if (root.TryGetProperty("settings", out var settingsEl))
                {
                    if (settingsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        var existingSettings = await _settingsService.GetAllSettingsAsync();
                        var existingKeys = new HashSet<string>(
                            existingSettings.Select(s => s.Key ?? ""),
                            StringComparer.OrdinalIgnoreCase);
                        
                        foreach (var settingElement in settingsEl.EnumerateArray())
                        {
                            string? key = null;
                            string? value = null;
                            string? description = null;
                            
                            if (settingElement.TryGetProperty("key", out var keyEl))
                                key = keyEl.GetString();
                            
                            if (settingElement.TryGetProperty("value", out var valueEl))
                                value = valueEl.GetString();
                            
                            if (settingElement.TryGetProperty("description", out var descEl))
                                description = descEl.GetString();
                            
                            if (!string.IsNullOrEmpty(key))
                            {
                                // Only import if setting doesn't already exist
                                if (!existingKeys.Contains(key))
                                {
                                    if (!string.IsNullOrEmpty(value))
                                    {
                                        await _settingsService.SetSettingAsync(key, value);
                                    }
                                    importedSettingsCount++;
                                }
                            }
                        }
                    }
                }

                await LoadLinksAsync();
                
                var containerMessage = importOptions.CreateContainer ? $" All items were placed under '{containerFolder?.Name}'." : "";
                var importSummary = $"Imported {importedLinksCount} links, {importedTagsCount} tags";
                if (importedHotNavsCount > 0)
                    importSummary += $", {importedHotNavsCount} hotnavs";
                if (importedSettingsCount > 0)
                    importSummary += $", {importedSettingsCount} settings";
                
                DisplaySuccessMessage($"Import completed! {importSummary}.{containerMessage}");
                FileLogger.Log($"Successfully {importSummary} from {openDialog.FileName}");
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Import error: {ex.Message}");
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                App.ShowErrorDialog("Import Failed", 
                    "An error occurred while importing data.", 
                    ex.ToString());
            });
        }
        finally
        {
            IsLoading = false;
            StatusMessage = string.Empty;
        }
    }

    private async Task<ImportOptions?> ShowImportOptionsDialog()
    {
        var options = new ImportOptions();
        
        var dialog = new System.Windows.Window
        {
            Title = "Import Options",
            Width = 500,
            Height = 400,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Owner = System.Windows.Application.Current.MainWindow,
            ResizeMode = System.Windows.ResizeMode.NoResize
        };

        var stackPanel = new System.Windows.Controls.StackPanel
        {
            Margin = new System.Windows.Thickness(20)
        };

        // Title
        var title = new System.Windows.Controls.TextBlock
        {
            Text = "Choose Import Options",
            FontSize = 16,
            FontWeight = System.Windows.FontWeights.Bold,
            Margin = new System.Windows.Thickness(0, 0, 0, 20)
        };
        stackPanel.Children.Add(title);

        // Container option
        var containerCheckBox = new System.Windows.Controls.CheckBox
        {
            Content = "📁 Create import container folder",
            IsChecked = true,
            Margin = new System.Windows.Thickness(0, 0, 0, 10)
        };
        var containerDesc = new System.Windows.Controls.TextBlock
        {
            Text = "   Groups all imported items under a timestamped folder to keep them organized",
            FontSize = 11,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new System.Windows.Thickness(0, 0, 0, 15),
            TextWrapping = System.Windows.TextWrapping.Wrap
        };
        stackPanel.Children.Add(containerCheckBox);
        stackPanel.Children.Add(containerDesc);

        // Duplicate handling
        var duplicateLabel = new System.Windows.Controls.TextBlock
        {
            Text = "Handle duplicate names:",
            FontWeight = System.Windows.FontWeights.SemiBold,
            Margin = new System.Windows.Thickness(0, 0, 0, 5)
        };
        stackPanel.Children.Add(duplicateLabel);

        var skipRadio = new System.Windows.Controls.RadioButton
        {
            Content = "🚫 Skip duplicates",
            IsChecked = true,
            GroupName = "duplicates",
            Margin = new System.Windows.Thickness(20, 0, 0, 5)
        };
        var renameRadio = new System.Windows.Controls.RadioButton
        {
            Content = "📝 Rename duplicates (add number suffix)",
            GroupName = "duplicates",
            Margin = new System.Windows.Thickness(20, 0, 0, 5)
        };
        var updateRadio = new System.Windows.Controls.RadioButton
        {
            Content = "🔄 Update existing items",
            GroupName = "duplicates",
            Margin = new System.Windows.Thickness(20, 0, 0, 15)
        };

        stackPanel.Children.Add(skipRadio);
        stackPanel.Children.Add(renameRadio);
        stackPanel.Children.Add(updateRadio);

        // Buttons
        var buttonPanel = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new System.Windows.Thickness(0, 20, 0, 0)
        };

        var importButton = new System.Windows.Controls.Button
        {
            Content = "📥 Import",
            Width = 80,
            Height = 30,
            Margin = new System.Windows.Thickness(0, 0, 10, 0),
            IsDefault = true
        };

        var cancelButton = new System.Windows.Controls.Button
        {
            Content = "❌ Cancel",
            Width = 80,
            Height = 30,
            IsCancel = true
        };

        buttonPanel.Children.Add(importButton);
        buttonPanel.Children.Add(cancelButton);
        stackPanel.Children.Add(buttonPanel);

        dialog.Content = stackPanel;

        bool? result = null;
        importButton.Click += (s, e) => { result = true; dialog.Close(); };
        cancelButton.Click += (s, e) => { result = false; dialog.Close(); };

        dialog.ShowDialog();

        if (result == true)
        {
            options.CreateContainer = containerCheckBox.IsChecked == true;
            options.HandleDuplicates = skipRadio.IsChecked == true ? DuplicateHandling.Skip :
                                     renameRadio.IsChecked == true ? DuplicateHandling.Rename :
                                     DuplicateHandling.UpdateExisting;
            return options;
        }

        return null;
    }

    private async Task<string> GetUniqueNameAsync(string baseName, LinkType linkType)
    {
        var allLinks = await _linkService.GetAllLinksAsync();
        var existingNames = allLinks.Where(l => l.Type == linkType)
                                  .Select(l => l.Name)
                                  .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!existingNames.Contains(baseName))
            return baseName;

        var counter = 1;
        string uniqueName;
        do
        {
            uniqueName = $"{baseName} ({counter})";
            counter++;
        } while (existingNames.Contains(uniqueName));

        return uniqueName;
    }

    private async void OnTreeItemExpansionChanged(object? sender, bool isExpanded)
    {
        if (sender is LinkTreeItemViewModel treeItem)
        {
            try
            {
                // Update the Link in the database
                await _linkService.UpdateLinkAsync(treeItem.Link);
                Console.WriteLine($"Tree expansion state saved: {treeItem.Name} = {isExpanded}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving tree expansion state: {ex.Message}");
            }
        }
    }

    // Events
    public event EventHandler<LinkDialogRequestEventArgs>? LinkDialogRequested;
}

/// <summary>
/// Event arguments for requesting link dialog
/// </summary>
public class LinkDialogRequestEventArgs : EventArgs
{
    public Link? LinkToEdit { get; }
    public LinkType? InitialType { get; }
    public LinkTreeItemViewModel? ParentItem { get; }

    public LinkDialogRequestEventArgs(Link? linkToEdit, LinkType? initialType = null, LinkTreeItemViewModel? parentItem = null)
    {
        LinkToEdit = linkToEdit;
        InitialType = initialType;
        ParentItem = parentItem;
    }
}
