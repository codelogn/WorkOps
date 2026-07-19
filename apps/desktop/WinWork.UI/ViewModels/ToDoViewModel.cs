using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;
using WinWork.Models;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Core.Scheduling;

namespace WinWork.UI.ViewModels;

public class ToDoViewModel : ViewModelBase
{
    private const string SortColumnSettingKey = "ToDo.SortColumn";
    private const string SortAscendingSettingKey = "ToDo.SortAscending";

    private readonly ILinkService _linkService;
    private readonly ISettingsService _settingsService;
    private ObservableCollection<ToDoItemViewModel> _allToDoItems;
    private string _selectedFilter = "All";
    private string _selectedStatusFilter = "All Status";
    private string _searchText = string.Empty;
    private string _newTaskTitle = string.Empty;
    private DateTime? _newTaskDueDate;
    private string _newTaskDueTimeStr = "09:00";
    private string _newTaskStatus = "Not Started";
    private ICollectionView? _filteredToDoItems;
    private bool _isLoading;
    private int _totalCount;
    private int _filteredCount;
    private string _sortColumn = "Updated";
    private bool _sortAscending = false;

    private static readonly Dictionary<string, string> SortColumnProperties = new()
    {
        ["Status"] = nameof(ToDoItemViewModel.Status),
        ["Name"] = nameof(ToDoItemViewModel.Name),
        ["Due"] = nameof(ToDoItemViewModel.DueDate),
        ["Created"] = nameof(ToDoItemViewModel.CreatedAt),
        ["Updated"] = nameof(ToDoItemViewModel.UpdatedAt),
        ["Reminder"] = nameof(ToDoItemViewModel.EnableReminder),
    };

    public ObservableCollection<ToDoItemViewModel> AllToDoItems
    {
        get => _allToDoItems;
        set
        {
            if (SetProperty(ref _allToDoItems, value))
            {
                _filteredToDoItems = CollectionViewSource.GetDefaultView(_allToDoItems);
                _filteredToDoItems.Filter = FilterToDoItems;
                ApplySort();
                OnPropertyChanged(nameof(FilteredToDoItems));
            }
        }
    }

    public ICollectionView FilteredToDoItems
    {
        get
        {
            if (_filteredToDoItems == null && _allToDoItems != null)
            {
                _filteredToDoItems = CollectionViewSource.GetDefaultView(_allToDoItems);
                _filteredToDoItems.Filter = FilterToDoItems;
                ApplySort();
            }
            return _filteredToDoItems!;
        }
    }

    /// <summary>Column key currently sorted by the ToDo list headers (e.g. "Name", "Due").</summary>
    public string SortColumn => _sortColumn;

    /// <summary>True when <see cref="SortColumn"/> is sorted ascending.</summary>
    public bool SortAscending => _sortAscending;

    /// <summary>
    /// Handles a header click: toggles direction on the same column, or selects a
    /// new column ascending. Re-applies immediately and survives list reloads
    /// since the underlying <see cref="ICollectionView"/> instance is reused.
    /// </summary>
    public void SortBy(string columnKey)
    {
        if (!SortColumnProperties.ContainsKey(columnKey)) return;

        (_sortColumn, _sortAscending) = ToDoSort.NextState(_sortColumn, _sortAscending, columnKey);
        ApplySort();
        OnPropertyChanged(nameof(SortColumn));
        OnPropertyChanged(nameof(SortAscending));

        _ = _settingsService.SetSettingAsync(SortColumnSettingKey, _sortColumn);
        _ = _settingsService.SetSettingAsync(SortAscendingSettingKey, _sortAscending);
    }

    private void ApplySort()
    {
        if (_filteredToDoItems == null) return;
        if (!SortColumnProperties.TryGetValue(_sortColumn, out var property)) return;

        _filteredToDoItems.SortDescriptions.Clear();
        _filteredToDoItems.SortDescriptions.Add(new SortDescription(
            property, _sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending));
    }

    public string SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (SetProperty(ref _selectedFilter, value))
            {
                RefreshFilter();
            }
        }
    }

    public string SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (SetProperty(ref _selectedStatusFilter, value))
            {
                RefreshFilter();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                RefreshFilter();
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public int TotalCount
    {
        get => _totalCount;
        set => SetProperty(ref _totalCount, value);
    }

    public int FilteredCount
    {
        get => _filteredCount;
        set => SetProperty(ref _filteredCount, value);
    }

    public ICommand RefreshCommand { get; }
    public ICommand EditItemCommand { get; }
    public ICommand MarkCompletedCommand { get; }
    public ICommand MarkActiveCommand { get; }
    public ICommand NewToDoCommand { get; }
    public ICommand AddQuickToDoCommand { get; }
    public ICommand MarkAllCompleteCommand { get; }
    public ICommand ClearCompletedCommand { get; }

    public event EventHandler<ToDoEditRequestEventArgs>? EditRequested;
    public event EventHandler? NewToDoRequested;

    public ToDoViewModel(ILinkService linkService, ISettingsService settingsService)
    {
        _linkService = linkService ?? throw new ArgumentNullException(nameof(linkService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _allToDoItems = new ObservableCollection<ToDoItemViewModel>();

        RefreshCommand = new AsyncRelayCommand(LoadToDoItemsAsync);
        EditItemCommand = new RelayCommand<ToDoItemViewModel>(item =>
        {
            if (item != null)
            {
                EditRequested?.Invoke(this, new ToDoEditRequestEventArgs(item.Id));
            }
        });
        MarkCompletedCommand = new AsyncRelayCommand<ToDoItemViewModel>(MarkAsCompletedAsync);
        MarkActiveCommand = new AsyncRelayCommand<ToDoItemViewModel>(MarkAsActiveAsync);
        NewToDoCommand = new RelayCommand(() => NewToDoRequested?.Invoke(this, EventArgs.Empty));
        AddQuickToDoCommand = new AsyncRelayCommand(AddQuickToDoAsync);
        MarkAllCompleteCommand = new AsyncRelayCommand(MarkAllCompleteAsync);
        ClearCompletedCommand = new AsyncRelayCommand(ClearCompletedAsync);

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadSortPreferenceAsync();
        await LoadToDoItemsAsync();
    }

    private async Task LoadSortPreferenceAsync()
    {
        try
        {
            var column = await _settingsService.GetSettingAsync(SortColumnSettingKey);
            if (!string.IsNullOrWhiteSpace(column) && SortColumnProperties.ContainsKey(column))
                _sortColumn = column;

            var ascending = await _settingsService.GetSettingAsync<bool>(SortAscendingSettingKey);
            if (ascending.HasValue)
                _sortAscending = ascending.Value;
        }
        catch
        {
            // Fall back to the compiled-in default (Updated, descending) on any settings failure.
        }
    }

    public string NewTaskTitle
    {
        get => _newTaskTitle;
        set => SetProperty(ref _newTaskTitle, value);
    }

    public DateTime? NewTaskDueDate
    {
        get => _newTaskDueDate;
        set => SetProperty(ref _newTaskDueDate, value);
    }

    public string NewTaskDueTimeStr
    {
        get => _newTaskDueTimeStr;
        set => SetProperty(ref _newTaskDueTimeStr, value);
    }

    // Pre-built half-hour time slots for the time picker ComboBox.
    public static IReadOnlyList<string> TimeSlots { get; } = Enumerable
        .Range(0, 48)
        .Select(i => $"{i / 2:D2}:{(i % 2 == 0 ? "00" : "30")}")
        .ToList();

    public string NewTaskStatus
    {
        get => _newTaskStatus;
        set => SetProperty(ref _newTaskStatus, value);
    }

    private async Task AddQuickToDoAsync()
    {
        if (string.IsNullOrWhiteSpace(NewTaskTitle))
            return;

        try
        {
            // Combine date + time and store as UTC
            DateTime? startAt = null;
            if (NewTaskDueDate.HasValue)
            {
                var time = TimeSpan.Zero;
                if (TimeSpan.TryParse(NewTaskDueTimeStr, out var parsed))
                    time = parsed;
                var localDt = NewTaskDueDate.Value.Date + time;
                startAt = DateTime.SpecifyKind(localDt, DateTimeKind.Local).ToUniversalTime();
            }

            var link = new Link
            {
                Name = NewTaskTitle.Trim(),
                Type = LinkType.ToDo,
                Status = ToDoStatus.Normalize(NewTaskStatus),
                StartAt = startAt,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                EnableReminder = false
            };

            await _linkService.CreateLinkAsync(link);
            NewTaskTitle = string.Empty;
            NewTaskDueDate = null;
            NewTaskDueTimeStr = "09:00";
            NewTaskStatus = "Not Started";
            await LoadToDoItemsAsync();
        }
        catch (Exception ex)
        {
        }
    }

    public async Task LoadToDoItemsAsync()
    {
        IsLoading = true;
        try
        {
            var allLinks = await _linkService.GetAllLinksAsync();
            var todoLinks = allLinks.Where(l => l.Type == LinkType.ToDo)
                                   .OrderByDescending(l => l.UpdatedAt)
                                   .ToList();

            AllToDoItems.Clear();
            foreach (var link in todoLinks)
            {
                // Self-heal corrupted status values from old ComboBoxItem binding bug
                var normalized = ToDoStatus.Normalize(link.Status);
                if (!string.Equals(link.Status, normalized, StringComparison.Ordinal))
                {
                    link.Status = normalized;
                    try { await _linkService.UpdateLinkAsync(link); } catch { }
                }
                AllToDoItems.Add(new ToDoItemViewModel(link));
            }

            TotalCount = AllToDoItems.Count;
            RefreshFilter();
        }
        catch (Exception ex)
        {
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RefreshFilter()
    {
        FilteredToDoItems?.Refresh();
        UpdateFilteredCount();
    }

    private void UpdateFilteredCount()
    {
        if (FilteredToDoItems != null)
        {
            FilteredCount = FilteredToDoItems.Cast<object>().Count();
        }
    }

    private bool FilterToDoItems(object item)
    {
        if (item is not ToDoItemViewModel todoItem)
            return false;

        // Apply search filter
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var searchLower = SearchText.ToLowerInvariant();
            if (!todoItem.Name.ToLowerInvariant().Contains(searchLower) &&
                !(todoItem.Description?.ToLowerInvariant().Contains(searchLower) ?? false) &&
                !todoItem.Status.ToLowerInvariant().Contains(searchLower) &&
                !todoItem.DueIn.ToLowerInvariant().Contains(searchLower) &&
                !todoItem.DueDateDisplay.ToLowerInvariant().Contains(searchLower))
            {
                return false;
            }
        }

        // Apply status filter
        if (SelectedStatusFilter != "All Status")
        {
            if (todoItem.Status != SelectedStatusFilter)
                return false;
        }

        // Apply time-based filter
        return SelectedFilter switch
        {
            "Active" => todoItem.Status != "Completed",
            "This Week" => todoItem.Status == "Completed" && todoItem.UpdatedAt >= DateTime.Now.AddDays(-7),
            "Last Week" => todoItem.Status == "Completed" && todoItem.UpdatedAt >= DateTime.Now.AddDays(-14) && todoItem.UpdatedAt < DateTime.Now.AddDays(-7),
            "This Month" => todoItem.Status == "Completed" && todoItem.UpdatedAt.Month == DateTime.Now.Month && todoItem.UpdatedAt.Year == DateTime.Now.Year,
            _ => true // "All"
        };
    }

    private async Task MarkAsCompletedAsync(ToDoItemViewModel? item)
    {
        if (item == null) return;

        try
        {
            var link = await _linkService.GetLinkAsync(item.Id);
            if (link != null)
            {
                link.Status = "Completed";
                link.UpdatedAt = DateTime.UtcNow;
                await _linkService.UpdateLinkAsync(link);
                await LoadToDoItemsAsync();
            }
        }
        catch (Exception ex)
        {
        }
    }

    private async Task MarkAsActiveAsync(ToDoItemViewModel? item)
    {
        if (item == null) return;

        try
        {
            var link = await _linkService.GetLinkAsync(item.Id);
            if (link != null)
            {
                link.Status = "Active";
                link.UpdatedAt = DateTime.UtcNow;
                await _linkService.UpdateLinkAsync(link);
                await LoadToDoItemsAsync();
            }
        }
        catch (Exception ex)
        {
        }
    }

    private async Task MarkAllCompleteAsync()
    {
        try
        {
            var activeItems = AllToDoItems.Where(i => i.Status != "Completed").ToList();
            foreach (var item in activeItems)
            {
                var link = await _linkService.GetLinkAsync(item.Id);
                if (link != null)
                {
                    link.Status = "Completed";
                    link.UpdatedAt = DateTime.UtcNow;
                    await _linkService.UpdateLinkAsync(link);
                }
            }
            await LoadToDoItemsAsync();
        }
        catch (Exception ex)
        {
        }
    }

    private async Task ClearCompletedAsync()
    {
        try
        {
            var completedItems = AllToDoItems.Where(i => i.Status == "Completed").ToList();
            foreach (var item in completedItems)
            {
                await _linkService.DeleteLinkAsync(item.Id);
            }
            await LoadToDoItemsAsync();
        }
        catch (Exception ex)
        {
        }
    }
}

public class ToDoItemViewModel : ViewModelBase
{
    public int Id { get; }
    public string Name { get; }
    public string? Description { get; }
    public string Status { get; }
    public DateTime UpdatedAt { get; }
    public DateTime CreatedAt { get; }
    public bool EnableReminder { get; }
    public int MinutesInterval { get; }
    public DateTime? DueDate { get; }
    public string? RecurrenceSummary { get; }
    public bool HasRecurrence => RecurrenceSummary != null;
    /// <summary>Due date plus a recurrence marker, e.g. "Due in 2h  🔁 Weekly".</summary>
    public string DueWithRecurrence => HasRecurrence ? $"{DueIn}  🔁 {RecurrenceSummary}" : DueIn;
    public bool IsCompleted => Status == "Completed";
    public bool IsOverdue => DueDate.HasValue && !IsCompleted && DueDate.Value < DateTime.Now;
    public bool IsUrgent => DueDate.HasValue && !IsCompleted && !IsOverdue && DueDate.Value <= DateTime.Now.AddHours(24);
    public string DueDateDisplay => DueDate.HasValue ? DueDate.Value.ToLocalTime().ToString("MMM d HH:mm") : "No due date";
    public string DueIn
    {
        get
        {
            if (!DueDate.HasValue)
                return "No due date";

            var timeUntil = DueDate.Value - DateTime.Now;
            if (IsOverdue)
                return "Overdue";
            if (timeUntil.TotalMinutes < 60)
                return $"Due in {Math.Max(1, (int)timeUntil.TotalMinutes)}m";
            if (timeUntil.TotalHours < 24)
                return $"Due in {Math.Max(1, (int)timeUntil.TotalHours)}h";
            if (timeUntil.TotalDays < 7)
                return $"Due in {Math.Ceiling(timeUntil.TotalDays)}d";
            return DueDateDisplay;
        }
    }
    public string StatusIcon => Status switch
    {
        "Completed" => "✅",
        "In Progress" => "🔄",
        "On Hold" => "⏸️",
        "Not Started" => "⭕",
        _ => "📌"
    };

    public ToDoItemViewModel(Link link)
    {
        Id = link.Id;
        Name = ParseName(link.Name);
        Description = link.Description;
        Status = ToDoStatus.Normalize(link.Status);
        UpdatedAt = link.UpdatedAt;
        CreatedAt = link.CreatedAt;
        EnableReminder = link.EnableReminder;
        MinutesInterval = link.MinutesInterval;
        DueDate = link.StartAt;

        var rule = RecurrenceRule.Resolve(link.RecurrenceRuleJson, link.RecurrenceKind);
        RecurrenceSummary = rule.IsOneTime ? null : rule.Frequency.ToString();
    }

    private static string ParseName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        // Check if name is JSON (starts with { and contains "title")
        if (name.TrimStart().StartsWith("{") && name.Contains("\"title\""))
        {
            try
            {
                // Simple JSON parsing to extract title value
                var titleIndex = name.IndexOf("\"title\"");
                if (titleIndex >= 0)
                {
                    var colonIndex = name.IndexOf(":", titleIndex);
                    if (colonIndex >= 0)
                    {
                        var startQuote = name.IndexOf("\"", colonIndex);
                        if (startQuote >= 0)
                        {
                            var endQuote = name.IndexOf("\"", startQuote + 1);
                            if (endQuote >= 0)
                            {
                                return name.Substring(startQuote + 1, endQuote - startQuote - 1);
                            }
                        }
                    }
                }
            }
            catch
            {
                // If parsing fails, return the original name
            }
        }

        return name;
    }
}

public class ToDoEditRequestEventArgs : EventArgs
{
    public int LinkId { get; }

    public ToDoEditRequestEventArgs(int linkId)
    {
        LinkId = linkId;
    }
}
