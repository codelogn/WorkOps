using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Models;

namespace WinWork.UI.ViewModels;

// Flat DTO used in the Parent ComboBox column
public class LinkItemFlat
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public int? ParentId { get; set; }

    public override string ToString() => DisplayName;
}

// One Excel-style sheet tab. The "All" tab has a null ParentId and shows every row;
// a parent tab filters the grid to that parent's direct children.
public class ParentTabViewModel
{
    public int? ParentId { get; init; }          // null = the always-present "All" tab
    public string Title { get; init; } = string.Empty;
    public bool IsClosable { get; init; }
    public bool IsAll => ParentId == null;
}

// One row in the BulkTodo DataGrid
public class BulkTodoRowViewModel : ViewModelBase
{
    private int? _id;
    private string _name = string.Empty;
    private LinkItemFlat? _selectedParent;
    private string _tagsString = string.Empty;
    private string _status = "Not Started";
    private int? _priority;
    private DateTime? _dueDate;
    private bool _isModified;
    private bool _isSelected;

    public int? Id
    {
        get => _id;
        set
        {
            if (SetProperty(ref _id, value))
            {
                OnPropertyChanged(nameof(IsNew));
                OnPropertyChanged(nameof(IsPendingSave));
                OnPropertyChanged(nameof(CanSelect));
            }
        }
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                IsModified = true;
                OnPropertyChanged(nameof(IsPendingSave));
                OnPropertyChanged(nameof(CanSelect));
            }
        }
    }

    // Bulk-selection checkbox state (not persisted, not a "modified" field)
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    // Blank placeholder rows can't be selected — there's nothing to bulk-act on yet
    public bool CanSelect => !(IsNew && string.IsNullOrWhiteSpace(_name));

    public LinkItemFlat? SelectedParent
    {
        get => _selectedParent;
        set
        {
            if (SetProperty(ref _selectedParent, value))
                IsModified = true;
        }
    }

    public string TagsString
    {
        get => _tagsString;
        set
        {
            if (SetProperty(ref _tagsString, value))
                IsModified = true;
        }
    }

    public string Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
                IsModified = true;
        }
    }

    public int? Priority
    {
        get => _priority;
        set
        {
            if (SetProperty(ref _priority, value))
                IsModified = true;
        }
    }

    public DateTime? DueDate
    {
        get => _dueDate;
        set
        {
            if (SetProperty(ref _dueDate, value))
                IsModified = true;
        }
    }

    public bool IsNew => _id == null;

    // Carried from the source link so updates don't clobber the original creation date
    public DateTime CreatedAt { get; set; }

    // Carried from the source link; refreshed on save. Drives the Recent Completed filter.
    public DateTime UpdatedAt { get; set; }

    public bool IsModified
    {
        get => _isModified;
        set
        {
            if (SetProperty(ref _isModified, value))
                OnPropertyChanged(nameof(IsPendingSave));
        }
    }

    // True when this row has content that hasn't been persisted yet (drives the * indicator)
    public bool IsPendingSave =>
        !string.IsNullOrWhiteSpace(_name) && (IsNew || _isModified);
}

public class BulkTodoViewModel : ViewModelBase
{
    private const int BlankRowPoolSize = 8;
    private const int RecentCompletedDays = 7;
    private const string OpenTabsSettingKey = "bulktodo.openParentTabs";

    private readonly ILinkService _linkService;
    private readonly ITagService _tagService;
    private readonly ISettingsService _settingsService;

    private ParentTabViewModel? _activeTab;

    private string _nameFilter = string.Empty;
    private string _parentFilter = string.Empty;
    private string _tagsFilter = string.Empty;
    private string _statusFilter = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isLoading;
    private bool _isGrouped;
    private bool _hideCompleted;
    private bool _recentCompletedOnly;

    // Bulk-action input values (the toolbar fields the user fills in before "Apply")
    private string _bulkStatusValue = ToDoStatus.ValidStatuses.FirstOrDefault() ?? "Not Started";
    private LinkItemFlat? _bulkParentValue;
    private int? _bulkPriorityValue;
    private DateTime? _bulkDueDateValue;
    private string _bulkTagsValue = string.Empty;

    // Debounced on-change auto-save
    private readonly DispatcherTimer _autoSaveTimer;
    private readonly HashSet<BulkTodoRowViewModel> _pendingRows = new();
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    public ObservableCollection<BulkTodoRowViewModel> AllRows { get; } = new();
    public ICollectionView Rows { get; }
    public ObservableCollection<LinkItemFlat> AvailableParents { get; } = new();

    // Excel-style bottom sheet tabs (index 0 is always the non-closable "All" tab)
    public ObservableCollection<ParentTabViewModel> Tabs { get; } = new();

    public ParentTabViewModel? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (SetProperty(ref _activeTab, value))
            {
                Rows.Refresh();
                _ = SaveOpenTabsAsync();
            }
        }
    }

    public IReadOnlyList<string> StatusOptions { get; } = ToDoStatus.ValidStatuses;
    public IReadOnlyList<string> StatusFilterOptions { get; } =
        new[] { "(All)" }.Concat(ToDoStatus.ValidStatuses).ToList();

    // Any row with unsaved content; drives the * indicators
    public bool HasPendingChanges => AllRows.Any(r => r.IsPendingSave);

    /// <summary>Persisted + named pending rows (excludes empty placeholder rows).</summary>
    public int PersistedRowCount => AllRows.Count(r => !IsBlankPlaceholder(r));

    public string TitleText => HasPendingChanges ? "📋 ToDo List *" : "📋 ToDo List";

    public event EventHandler? DataChanged;

    // Raised after a new blank row is appended so the view can focus it for editing
    public event EventHandler<BulkTodoRowViewModel>? RowAdded;

    public ICommand AddRowCommand { get; }
    public ICommand DeleteRowCommand { get; }
    public ICommand SaveAllCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ViewParentAsTabCommand { get; }
    public ICommand CloseTabCommand { get; }

    // Bulk-selection actions
    public ICommand DeleteSelectedCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand ApplyBulkStatusCommand { get; }
    public ICommand ApplyBulkParentCommand { get; }
    public ICommand ApplyBulkPriorityCommand { get; }
    public ICommand ApplyBulkDueDateCommand { get; }
    public ICommand ApplyBulkTagsCommand { get; }

    public BulkTodoViewModel(ILinkService linkService, ITagService tagService, ISettingsService settingsService)
    {
        _linkService = linkService;
        _tagService = tagService;
        _settingsService = settingsService;

        // Seed the always-present "All" tab and make it active by default.
        var allTab = new ParentTabViewModel { ParentId = null, Title = "All", IsClosable = false };
        Tabs.Add(allTab);
        _activeTab = allTab;

        Rows = CollectionViewSource.GetDefaultView(AllRows);
        Rows.Filter = RowFilter;

        // Enable live grouping so editing a row's Status re-buckets it immediately
        if (Rows is ICollectionViewLiveShaping live)
        {
            live.IsLiveGrouping = true;
            live.LiveGroupingProperties.Add(nameof(BulkTodoRowViewModel.Status));
        }

        AddRowCommand = new RelayCommand(() => AddRow());
        DeleteRowCommand = new AsyncRelayCommand<BulkTodoRowViewModel>(DeleteRowAsync);
        SaveAllCommand = new AsyncRelayCommand(SaveAllAsync);
        RefreshCommand = new AsyncRelayCommand(LoadAsync);
        ViewParentAsTabCommand = new RelayCommand<object>(ViewParentAsTab);
        CloseTabCommand = new RelayCommand<ParentTabViewModel>(CloseTab);

        DeleteSelectedCommand = new AsyncRelayCommand(DeleteSelectedAsync, () => HasSelection);
        ClearSelectionCommand = new RelayCommand(ClearSelection, () => HasSelection);
        ApplyBulkStatusCommand = new RelayCommand(ApplyBulkStatus, () => HasSelection);
        ApplyBulkParentCommand = new RelayCommand(ApplyBulkParent, () => HasSelection);
        ApplyBulkPriorityCommand = new RelayCommand(ApplyBulkPriority, () => HasSelection);
        ApplyBulkDueDateCommand = new RelayCommand(ApplyBulkDueDate, () => HasSelection);
        ApplyBulkTagsCommand = new RelayCommand(ApplyBulkTags, () => HasSelection && !string.IsNullOrWhiteSpace(_bulkTagsValue));

        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _autoSaveTimer.Tick += async (s, e) => await FlushPendingRowsAsync();
    }

    // ── Row change tracking + debounced auto-save ──────────────────────────

    private void Subscribe(BulkTodoRowViewModel row) => row.PropertyChanged += OnRowPropertyChanged;
    private void Unsubscribe(BulkTodoRowViewModel row) => row.PropertyChanged -= OnRowPropertyChanged;

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not BulkTodoRowViewModel row) return;

        // A persisted value changed → schedule an auto-save (debounced)
        if (e.PropertyName is nameof(BulkTodoRowViewModel.Name)
            or nameof(BulkTodoRowViewModel.Status)
            or nameof(BulkTodoRowViewModel.Priority)
            or nameof(BulkTodoRowViewModel.DueDate)
            or nameof(BulkTodoRowViewModel.TagsString)
            or nameof(BulkTodoRowViewModel.SelectedParent))
        {
            if (!_isLoading && row.IsPendingSave)
            {
                _pendingRows.Add(row);
                _autoSaveTimer.Stop();
                _autoSaveTimer.Start();
            }

            // Typing into a blank placeholder turns it into a real pending ToDo —
            // keep at least one empty row ready at the bottom (Excel-style).
            if (e.PropertyName == nameof(BulkTodoRowViewModel.Name) && !IsBlankPlaceholder(row))
            {
                // Excel behavior: a new row typed while a parent tab is active belongs to
                // that parent. Assign only once the row is real (not a blank placeholder),
                // so the blank-row pool isn't disturbed.
                if (row.SelectedParent == null && _activeTab?.ParentId is int activeParentId)
                {
                    var parent = AvailableParents.FirstOrDefault(p => p.Id == activeParentId);
                    if (parent != null)
                        row.SelectedParent = parent;
                }
                EnsureBlankRows();
            }
        }

        // Keep the * indicators in sync
        if (e.PropertyName is nameof(BulkTodoRowViewModel.IsPendingSave)
            or nameof(BulkTodoRowViewModel.Name)
            or nameof(BulkTodoRowViewModel.IsModified))
        {
            OnPropertyChanged(nameof(HasPendingChanges));
            OnPropertyChanged(nameof(TitleText));
            OnPropertyChanged(nameof(PersistedRowCount));
        }

        // Keep the bulk-selection toolbar / header checkbox in sync
        if (e.PropertyName is nameof(BulkTodoRowViewModel.IsSelected) or nameof(BulkTodoRowViewModel.CanSelect))
        {
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(IsAllSelected));
        }
    }

    private async Task FlushPendingRowsAsync()
    {
        _autoSaveTimer.Stop();
        var rows = _pendingRows.ToList();
        _pendingRows.Clear();
        foreach (var row in rows)
            await SaveRowAsync(row);
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(TitleText));
        OnPropertyChanged(nameof(PersistedRowCount));
    }

    // ── Filter properties ──────────────────────────────────────────────────

    public string NameFilter
    {
        get => _nameFilter;
        set { if (SetProperty(ref _nameFilter, value)) RefreshRowsView(); }
    }

    public string ParentFilter
    {
        get => _parentFilter;
        set { if (SetProperty(ref _parentFilter, value)) RefreshRowsView(); }
    }

    public string TagsFilter
    {
        get => _tagsFilter;
        set { if (SetProperty(ref _tagsFilter, value)) RefreshRowsView(); }
    }

    public string StatusFilter
    {
        get => _statusFilter;
        set { if (SetProperty(ref _statusFilter, value)) RefreshRowsView(); }
    }

    // Refreshes the filtered view and re-syncs the "select all" checkbox, whose
    // meaning (all *visible* rows selected) depends on which rows the filter shows.
    private void RefreshRowsView()
    {
        Rows.Refresh();
        OnPropertyChanged(nameof(IsAllSelected));
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsGrouped
    {
        get => _isGrouped;
        set
        {
            if (SetProperty(ref _isGrouped, value))
                ApplyGrouping();
        }
    }

    private void ApplyGrouping()
    {
        Rows.GroupDescriptions.Clear();
        if (_isGrouped)
            Rows.GroupDescriptions.Add(
                new PropertyGroupDescription(nameof(BulkTodoRowViewModel.Status)));
    }

    public bool HideCompleted
    {
        get => _hideCompleted;
        set { if (SetProperty(ref _hideCompleted, value)) RefreshRowsView(); }
    }

    public bool RecentCompletedOnly
    {
        get => _recentCompletedOnly;
        set { if (SetProperty(ref _recentCompletedOnly, value)) RefreshRowsView(); }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    // ── Bulk selection ───────────────────────────────────────────────────────

    public IReadOnlyList<BulkTodoRowViewModel> SelectedRows =>
        AllRows.Where(r => r.IsSelected && r.CanSelect).ToList();

    public int SelectedCount => AllRows.Count(r => r.IsSelected && r.CanSelect);

    public bool HasSelection => SelectedCount > 0;

    // Tri-state would be more precise, but a plain checkbox (checked only when every
    // currently visible row is selected) keeps the header control simple and predictable.
    public bool IsAllSelected
    {
        get
        {
            var visible = Rows.Cast<BulkTodoRowViewModel>().Where(r => r.CanSelect).ToList();
            return visible.Count > 0 && visible.All(r => r.IsSelected);
        }
        set
        {
            foreach (var row in Rows.Cast<BulkTodoRowViewModel>().Where(r => r.CanSelect).ToList())
                row.IsSelected = value;
        }
    }

    public string BulkStatusValue
    {
        get => _bulkStatusValue;
        set => SetProperty(ref _bulkStatusValue, value);
    }

    public LinkItemFlat? BulkParentValue
    {
        get => _bulkParentValue;
        set => SetProperty(ref _bulkParentValue, value);
    }

    public int? BulkPriorityValue
    {
        get => _bulkPriorityValue;
        set => SetProperty(ref _bulkPriorityValue, value);
    }

    public DateTime? BulkDueDateValue
    {
        get => _bulkDueDateValue;
        set => SetProperty(ref _bulkDueDateValue, value);
    }

    public string BulkTagsValue
    {
        get => _bulkTagsValue;
        set => SetProperty(ref _bulkTagsValue, value);
    }

    // ── Load ───────────────────────────────────────────────────────────────

    public async Task LoadAsync()
    {
        IsLoading = true;
        StatusMessage = "Loading…";
        try
        {
            _autoSaveTimer.Stop();
            _pendingRows.Clear();
            foreach (var existing in AllRows)
                Unsubscribe(existing);

            AllRows.Clear();
            AvailableParents.Clear();

            var allLinks = (await _linkService.GetAllLinksAsync()).ToList();
            var todos = allLinks.Where(l => l.Type == LinkType.ToDo).ToList();

            // Build flat parent list from all links
            BuildFlatParentList(allLinks);

            // Rebuild the Excel-style parent tabs from settings (reconciled against
            // parents that still exist), preserving the active tab where possible.
            await RestoreOpenTabsAsync();

            // Build rows
            foreach (var link in todos)
            {
                var tags = await _tagService.GetTagsForLinkAsync(link.Id);
                var row = new BulkTodoRowViewModel
                {
                    Id = link.Id,
                    Name = link.Name,
                    SelectedParent = AvailableParents.FirstOrDefault(p => p.Id == link.ParentId),
                    TagsString = string.Join(", ", tags.Select(t => t.Name)),
                    Status = ToDoStatus.Normalize(link.Status),
                    Priority = link.Priority,
                    DueDate = link.StartAt,
                    CreatedAt = link.CreatedAt,
                    UpdatedAt = link.UpdatedAt,
                    IsModified = false
                };
                AllRows.Add(row);
                Subscribe(row);
            }

            // Excel-style: precreated blank rows ready for click-and-type
            EnsureBlankRows(BlankRowPoolSize);

            StatusMessage = $"{todos.Count} item(s) loaded";
            OnPropertyChanged(nameof(HasPendingChanges));
            OnPropertyChanged(nameof(TitleText));
            OnPropertyChanged(nameof(PersistedRowCount));
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(IsAllSelected));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Save ───────────────────────────────────────────────────────────────

    private async Task SaveAllAsync()
    {
        IsLoading = true;
        StatusMessage = "Saving…";
        int created = 0, updated = 0;
        try
        {
            // Work on a snapshot so collection changes don't affect the iteration
            var rows = AllRows.ToList();
            foreach (var row in rows)
            {
                if (row.IsNew && !string.IsNullOrWhiteSpace(row.Name))
                {
                    var link = BuildLink(row);
                    var created_link = await _linkService.CreateLinkAsync(link);
                    await UpdateTagsAsync(created_link.Id, row.TagsString);
                    row.Id = created_link.Id;
                    row.IsModified = false;
                    row.UpdatedAt = link.UpdatedAt;
                    created++;
                }
                else if (!row.IsNew && row.IsModified && !string.IsNullOrWhiteSpace(row.Name))
                {
                    var link = BuildLink(row);
                    await _linkService.UpdateLinkAsync(link);
                    await UpdateTagsAsync(row.Id!.Value, row.TagsString);
                    row.IsModified = false;
                    row.UpdatedAt = link.UpdatedAt;
                    updated++;
                }
            }

            EnsureBlankRows();
            StatusMessage = $"Saved: {created} created, {updated} updated";
            DataChanged?.Invoke(this, EventArgs.Empty);
            OnPropertyChanged(nameof(PersistedRowCount));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error saving: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Auto-save a single row (Excel-style, on row commit) ────────────────

    public async Task SaveRowAsync(BulkTodoRowViewModel? row)
    {
        if (row == null || _isLoading) return;
        if (string.IsNullOrWhiteSpace(row.Name)) return; // skip blank rows

        // Serialize saves so a debounce tick and a row-commit can't double-create the same row
        await _saveLock.WaitAsync();
        try
        {
            _pendingRows.Remove(row);

            if (row.IsNew)
            {
                var link = BuildLink(row);
                var created = await _linkService.CreateLinkAsync(link);
                await UpdateTagsAsync(created.Id, row.TagsString);
                row.Id = created.Id;
                row.IsModified = false;
                row.UpdatedAt = link.UpdatedAt;
            }
            else if (row.IsModified)
            {
                // Load the existing link and mutate only the fields this grid owns, so we never
                // wipe values managed elsewhere (color, notes, url, favorite, sort order, …).
                var link = await _linkService.GetLinkAsync(row.Id!.Value);
                if (link == null)
                {
                    StatusMessage = $"Auto-save failed: \"{row.Name}\" no longer exists";
                    return;
                }
                ApplyRowToLink(row, link);
                await _linkService.UpdateLinkAsync(link);
                await UpdateTagsAsync(row.Id!.Value, row.TagsString);
                row.IsModified = false;
                row.UpdatedAt = link.UpdatedAt;
            }
            else
            {
                return; // nothing to persist
            }

            EnsureBlankRows();
            StatusMessage = $"Auto-saved \"{row.Name}\" at {DateTime.Now:HH:mm:ss}";
            DataChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Auto-save failed: {ex.Message}";
        }
        finally
        {
            _saveLock.Release();
            OnPropertyChanged(nameof(HasPendingChanges));
            OnPropertyChanged(nameof(TitleText));
            OnPropertyChanged(nameof(PersistedRowCount));
        }
    }

    // ── Row management ────────────────────────────────────────────────────

    public BulkTodoRowViewModel AddRow()
    {
        // Prefer focusing an existing blank placeholder; otherwise append one.
        var blank = AllRows.FirstOrDefault(IsBlankPlaceholder);
        if (blank != null)
        {
            RowAdded?.Invoke(this, blank);
            return blank;
        }

        var row = CreateBlankRow();
        AllRows.Add(row);
        Subscribe(row);
        EnsureBlankRows();
        RowAdded?.Invoke(this, row);
        return row;
    }

    /// <summary>
    /// Ensures there are enough empty placeholder rows at the bottom for click-and-type entry.
    /// Always keeps at least one blank row.
    /// </summary>
    public void EnsureBlankRows(int targetCount = 1)
    {
        if (targetCount < 1) targetCount = 1;

        var blankCount = AllRows.Count(IsBlankPlaceholder);
        while (blankCount < targetCount)
        {
            var row = CreateBlankRow();
            AllRows.Add(row);
            Subscribe(row);
            blankCount++;
        }

        OnPropertyChanged(nameof(PersistedRowCount));
    }

    private static BulkTodoRowViewModel CreateBlankRow()
    {
        var row = new BulkTodoRowViewModel();
        row.IsModified = false;
        return row;
    }

    private static bool IsBlankPlaceholder(BulkTodoRowViewModel row) =>
        row.IsNew && string.IsNullOrWhiteSpace(row.Name);

    private async Task DeleteRowAsync(BulkTodoRowViewModel? row)
    {
        if (row == null) return;
        if (!row.IsNew)
        {
            var result = System.Windows.MessageBox.Show(
                $"Delete \"{row.Name}\"?", "Confirm Delete",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question);
            if (result != System.Windows.MessageBoxResult.Yes) return;

            await _linkService.DeleteLinkAsync(row.Id!.Value);
            DataChanged?.Invoke(this, EventArgs.Empty);
        }
        Unsubscribe(row);
        _pendingRows.Remove(row);
        AllRows.Remove(row);
        EnsureBlankRows();
        StatusMessage = row.IsNew ? "Row removed" : $"\"{row.Name}\" deleted";
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(TitleText));
        OnPropertyChanged(nameof(PersistedRowCount));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsAllSelected));
    }

    // ── Bulk actions on selected rows ────────────────────────────────────────

    private async Task DeleteSelectedAsync()
    {
        var rows = SelectedRows;
        if (rows.Count == 0) return;

        var result = System.Windows.MessageBox.Show(
            $"Delete {rows.Count} selected item(s)?", "Confirm Delete",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question);
        if (result != System.Windows.MessageBoxResult.Yes) return;

        foreach (var row in rows)
        {
            if (!row.IsNew)
                await _linkService.DeleteLinkAsync(row.Id!.Value);
            Unsubscribe(row);
            _pendingRows.Remove(row);
            AllRows.Remove(row);
        }

        EnsureBlankRows();
        DataChanged?.Invoke(this, EventArgs.Empty);
        StatusMessage = $"{rows.Count} item(s) deleted";
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(TitleText));
        OnPropertyChanged(nameof(PersistedRowCount));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsAllSelected));
    }

    private void ClearSelection()
    {
        foreach (var row in AllRows.Where(r => r.IsSelected).ToList())
            row.IsSelected = false;
    }

    // Setting a row's persisted properties below reuses the existing auto-save
    // pipeline (OnRowPropertyChanged → debounced SaveRowAsync) — no separate save path needed.

    private void ApplyBulkStatus()
    {
        var rows = SelectedRows;
        if (rows.Count == 0 || string.IsNullOrWhiteSpace(BulkStatusValue)) return;
        foreach (var row in rows)
            row.Status = BulkStatusValue;
        StatusMessage = $"Status set to \"{BulkStatusValue}\" for {rows.Count} item(s)";
    }

    private void ApplyBulkParent()
    {
        var rows = SelectedRows;
        if (rows.Count == 0) return;
        foreach (var row in rows)
            row.SelectedParent = BulkParentValue;
        StatusMessage = $"Parent updated for {rows.Count} item(s)";
    }

    private void ApplyBulkPriority()
    {
        var rows = SelectedRows;
        if (rows.Count == 0) return;
        foreach (var row in rows)
            row.Priority = BulkPriorityValue;
        StatusMessage = $"Priority updated for {rows.Count} item(s)";
    }

    private void ApplyBulkDueDate()
    {
        var rows = SelectedRows;
        if (rows.Count == 0) return;
        foreach (var row in rows)
            row.DueDate = BulkDueDateValue;
        StatusMessage = $"Due date updated for {rows.Count} item(s)";
    }

    private void ApplyBulkTags()
    {
        var rows = SelectedRows;
        if (rows.Count == 0 || string.IsNullOrWhiteSpace(BulkTagsValue)) return;

        var tagsToAdd = BulkTagsValue.Split(',')
            .Select(t => t.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToList();
        if (tagsToAdd.Count == 0) return;

        foreach (var row in rows)
        {
            var existing = row.TagsString.Split(',')
                .Select(t => t.Trim())
                .Where(t => !string.IsNullOrWhiteSpace(t));
            row.TagsString = string.Join(", ", existing.Concat(tagsToAdd).Distinct(StringComparer.OrdinalIgnoreCase));
        }
        BulkTagsValue = string.Empty;
        StatusMessage = $"Tags added for {rows.Count} item(s)";
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static Link BuildLink(BulkTodoRowViewModel row)
    {
        return new Link
        {
            Id = row.Id ?? 0,
            Name = row.Name.Trim(),
            Type = LinkType.ToDo,
            ParentId = row.SelectedParent?.Id > 0 ? row.SelectedParent.Id : (int?)null,
            Status = row.Status,
            Priority = row.Priority,
            StartAt = row.DueDate,
            CreatedAt = row.IsNew ? DateTime.UtcNow : row.CreatedAt,
            UpdatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Copies only the grid-editable fields from a row onto an existing link, preserving every
    /// other persisted value (color, notes, url, favorite, sort order, …).
    /// </summary>
    private static void ApplyRowToLink(BulkTodoRowViewModel row, Link link)
    {
        link.Name = row.Name.Trim();
        link.Type = LinkType.ToDo;
        link.ParentId = row.SelectedParent?.Id > 0 ? row.SelectedParent.Id : (int?)null;
        link.Status = row.Status;
        link.Priority = row.Priority;
        link.StartAt = row.DueDate;
        link.UpdatedAt = DateTime.UtcNow;
    }

    private async Task UpdateTagsAsync(int linkId, string tagsString)
    {
        var currentTags = await _tagService.GetTagsForLinkAsync(linkId);
        var currentTagIds = currentTags.Select(t => t.Id).ToHashSet();
        var newTagIds = (await ConvertStringToTagIds(tagsString)).ToHashSet();

        foreach (var tagId in currentTagIds.Except(newTagIds))
            await _tagService.RemoveTagFromLinkAsync(linkId, tagId);

        foreach (var tagId in newTagIds.Except(currentTagIds))
            await _tagService.AddTagToLinkAsync(linkId, tagId);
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

        var allTags = (await _tagService.GetAllTagsAsync()).ToList();
        var tagIds = new List<int>();

        foreach (var tagName in tagNames)
        {
            var existing = allTags.FirstOrDefault(t =>
                string.Equals(t.Name, tagName, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                tagIds.Add(existing.Id);
            }
            else
            {
                var newTag = new Tag { Name = tagName, Color = GenerateRandomTagColor() };
                var created = await _tagService.CreateTagAsync(newTag);
                tagIds.Add(created.Id);
            }
        }
        return tagIds;
    }

    private static string GenerateRandomTagColor()
    {
        var colors = new[]
        {
            "#E74C3C", "#3498DB", "#2ECC71", "#F39C12", "#9B59B6",
            "#1ABC9C", "#E67E22", "#34495E", "#E91E63", "#009688"
        };
        return colors[new Random().Next(colors.Length)];
    }

    private void BuildFlatParentList(IList<Link> allLinks)
    {
        // Add a "(Root Level)" sentinel
        AvailableParents.Add(new LinkItemFlat { Id = 0, DisplayName = "📁 (Root Level)" });

        var roots = allLinks.Where(l => l.ParentId == null).OrderBy(l => l.SortOrder).ThenBy(l => l.Name);
        foreach (var root in roots)
            AddLinkFlatRecursive(root, allLinks, 0);
    }

    private void AddLinkFlatRecursive(Link link, IList<Link> allLinks, int level)
    {
        var indent = new string(' ', level * 3);
        var prefix = level > 0 ? $"{indent}├─ " : "";
        var icon = LinkTreeItemViewModel.GetIconForLink(link) + " ";
        AvailableParents.Add(new LinkItemFlat
        {
            Id = link.Id,
            DisplayName = $"{prefix}{icon}{link.Name}",
            ParentId = link.ParentId
        });

        var children = allLinks
            .Where(l => l.ParentId == link.Id)
            .OrderBy(l => l.SortOrder)
            .ThenBy(l => l.Name);
        foreach (var child in children)
            AddLinkFlatRecursive(child, allLinks, level + 1);
    }

    // ── Excel-style parent tabs ────────────────────────────────────────────

    private void ViewParentAsTab(object? param)
    {
        // The Parent-cell context menu passes the right-clicked row.
        var parent = (param as BulkTodoRowViewModel)?.SelectedParent ?? param as LinkItemFlat;
        if (parent == null || parent.Id <= 0)
        {
            StatusMessage = "No parent to view — assign a parent first.";
            return;
        }

        var existing = Tabs.FirstOrDefault(t => t.ParentId == parent.Id);
        if (existing == null)
        {
            existing = new ParentTabViewModel
            {
                ParentId = parent.Id,
                Title = CleanTabTitle(parent.DisplayName),
                IsClosable = true
            };
            Tabs.Add(existing);
            _ = SaveOpenTabsAsync();
        }

        ActiveTab = existing;   // triggers Rows.Refresh + persist
    }

    private void CloseTab(ParentTabViewModel? tab)
    {
        if (tab == null || !tab.IsClosable) return;

        var wasActive = ReferenceEquals(tab, ActiveTab);
        Tabs.Remove(tab);

        if (wasActive)
            ActiveTab = Tabs.FirstOrDefault();   // fall back to the "All" tab
        else
            _ = SaveOpenTabsAsync();
    }

    // Strips the tree indentation / branch glyphs used in the parent dropdown display.
    private static string CleanTabTitle(string displayName)
    {
        var cleaned = displayName.TrimStart(' ', '├', '─', '│', '\t');
        return string.IsNullOrWhiteSpace(cleaned) ? displayName.Trim() : cleaned;
    }

    private async Task SaveOpenTabsAsync()
    {
        try
        {
            var ids = Tabs.Where(t => t.ParentId is int).Select(t => t.ParentId!.Value);
            await _settingsService.SetSettingAsync(OpenTabsSettingKey, BulkTodoTabState.Format(ids));
        }
        catch { /* persistence is best-effort */ }
    }

    // Rebuilds parent tabs from settings, reconciled against parents that still exist.
    private async Task RestoreOpenTabsAsync()
    {
        var activeParentId = _activeTab?.ParentId;

        string? csv = null;
        try { csv = await _settingsService.GetSettingAsync(OpenTabsSettingKey); }
        catch { /* ignore */ }

        var existingIds = AvailableParents.Where(p => p.Id > 0).Select(p => p.Id).ToHashSet();
        var wanted = BulkTodoTabState.Reconcile(BulkTodoTabState.Parse(csv), existingIds);

        // Keep the "All" tab (index 0), drop the rest, then re-add reconciled tabs.
        for (int i = Tabs.Count - 1; i >= 1; i--)
            Tabs.RemoveAt(i);

        foreach (var id in wanted)
        {
            var flat = AvailableParents.FirstOrDefault(p => p.Id == id);
            if (flat == null) continue;
            Tabs.Add(new ParentTabViewModel
            {
                ParentId = id,
                Title = CleanTabTitle(flat.DisplayName),
                IsClosable = true
            });
        }

        // Restore the active tab (or fall back to "All") without re-persisting.
        _activeTab = Tabs.FirstOrDefault(t => t.ParentId == activeParentId) ?? Tabs.First();
        OnPropertyChanged(nameof(ActiveTab));
        Rows.Refresh();
    }

    private bool RowFilter(object obj)
    {
        if (obj is not BulkTodoRowViewModel row) return false;

        // Always show empty placeholder rows so the grid stays Excel-like for entry
        if (IsBlankPlaceholder(row))
            return true;

        // Active sheet tab: show only this parent's direct children
        if (_activeTab?.ParentId is int tabParentId && row.SelectedParent?.Id != tabParentId)
            return false;

        if (!string.IsNullOrEmpty(_nameFilter) &&
            !row.Name.Contains(_nameFilter, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(_parentFilter) &&
            !(row.SelectedParent?.DisplayName?.Contains(_parentFilter, StringComparison.OrdinalIgnoreCase) ?? false))
            return false;

        if (!string.IsNullOrEmpty(_tagsFilter) &&
            !row.TagsString.Contains(_tagsFilter, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!ToDoCompletedFilter.IsVisible(row.Status, row.UpdatedAt, _hideCompleted, _recentCompletedOnly, DateTime.Now, RecentCompletedDays))
            return false;

        // The Status header filter is superseded by Recent Completed while that view is active.
        if (!_recentCompletedOnly && !string.IsNullOrEmpty(_statusFilter) && _statusFilter != "(All)" &&
            row.Status != _statusFilter)
            return false;

        return true;
    }
}
