using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;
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

// One row in the BulkTodo DataGrid
public class BulkTodoRowViewModel : ViewModelBase
{
    private int? _id;
    private string _name = string.Empty;
    private LinkItemFlat? _selectedParent;
    private string _tagsString = string.Empty;
    private string _status = "Not Started";
    private DateTime? _dueDate;
    private bool _isModified;

    public int? Id
    {
        get => _id;
        set => SetProperty(ref _id, value);
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
                IsModified = true;
        }
    }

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

    public bool IsModified
    {
        get => _isModified;
        set => SetProperty(ref _isModified, value);
    }
}

public class BulkTodoViewModel : ViewModelBase
{
    private readonly ILinkService _linkService;
    private readonly ITagService _tagService;

    private string _nameFilter = string.Empty;
    private string _parentFilter = string.Empty;
    private string _tagsFilter = string.Empty;
    private string _statusFilter = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isLoading;

    public ObservableCollection<BulkTodoRowViewModel> AllRows { get; } = new();
    public ICollectionView Rows { get; }
    public ObservableCollection<LinkItemFlat> AvailableParents { get; } = new();

    public IReadOnlyList<string> StatusOptions { get; } = ToDoStatus.ValidStatuses;
    public IReadOnlyList<string> StatusFilterOptions { get; } =
        new[] { "(All)" }.Concat(ToDoStatus.ValidStatuses).ToList();

    public event EventHandler? DataChanged;

    public ICommand AddRowCommand { get; }
    public ICommand DeleteRowCommand { get; }
    public ICommand SaveAllCommand { get; }
    public ICommand RefreshCommand { get; }

    public BulkTodoViewModel(ILinkService linkService, ITagService tagService)
    {
        _linkService = linkService;
        _tagService = tagService;

        Rows = CollectionViewSource.GetDefaultView(AllRows);
        Rows.Filter = RowFilter;

        AddRowCommand = new RelayCommand(() => AddRow());
        DeleteRowCommand = new AsyncRelayCommand<BulkTodoRowViewModel>(DeleteRowAsync);
        SaveAllCommand = new AsyncRelayCommand(SaveAllAsync);
        RefreshCommand = new AsyncRelayCommand(LoadAsync);
    }

    // ── Filter properties ──────────────────────────────────────────────────

    public string NameFilter
    {
        get => _nameFilter;
        set { if (SetProperty(ref _nameFilter, value)) Rows.Refresh(); }
    }

    public string ParentFilter
    {
        get => _parentFilter;
        set { if (SetProperty(ref _parentFilter, value)) Rows.Refresh(); }
    }

    public string TagsFilter
    {
        get => _tagsFilter;
        set { if (SetProperty(ref _tagsFilter, value)) Rows.Refresh(); }
    }

    public string StatusFilter
    {
        get => _statusFilter;
        set { if (SetProperty(ref _statusFilter, value)) Rows.Refresh(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    // ── Load ───────────────────────────────────────────────────────────────

    public async Task LoadAsync()
    {
        IsLoading = true;
        StatusMessage = "Loading…";
        try
        {
            AllRows.Clear();
            AvailableParents.Clear();

            var allLinks = (await _linkService.GetAllLinksAsync()).ToList();
            var todos = allLinks.Where(l => l.Type == LinkType.ToDo).ToList();

            // Build flat parent list from all links
            BuildFlatParentList(allLinks);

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
                    DueDate = link.StartAt,
                    IsModified = false
                };
                AllRows.Add(row);
            }

            StatusMessage = $"{todos.Count} item(s) loaded";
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
                    created++;
                }
                else if (!row.IsNew && row.IsModified && !string.IsNullOrWhiteSpace(row.Name))
                {
                    var link = BuildLink(row);
                    await _linkService.UpdateLinkAsync(link);
                    await UpdateTagsAsync(row.Id!.Value, row.TagsString);
                    row.IsModified = false;
                    updated++;
                }
            }

            StatusMessage = $"Saved: {created} created, {updated} updated";
            DataChanged?.Invoke(this, EventArgs.Empty);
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

    // ── Row management ────────────────────────────────────────────────────

    private void AddRow()
    {
        AllRows.Add(new BulkTodoRowViewModel
        {
            Status = "Not Started"
        });
    }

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
        AllRows.Remove(row);
        StatusMessage = row.IsNew ? "Row removed" : $"\"{row.Name}\" deleted";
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
            StartAt = row.DueDate,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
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
        var icon = link.Type == LinkType.Folder ? "📁 " : string.Empty;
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

    private bool RowFilter(object obj)
    {
        if (obj is not BulkTodoRowViewModel row) return false;

        if (!string.IsNullOrEmpty(_nameFilter) &&
            !row.Name.Contains(_nameFilter, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(_parentFilter) &&
            !(row.SelectedParent?.DisplayName?.Contains(_parentFilter, StringComparison.OrdinalIgnoreCase) ?? false))
            return false;

        if (!string.IsNullOrEmpty(_tagsFilter) &&
            !row.TagsString.Contains(_tagsFilter, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(_statusFilter) && _statusFilter != "(All)" &&
            row.Status != _statusFilter)
            return false;

        return true;
    }
}
