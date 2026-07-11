using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.ViewModels;

/// <summary>
/// One editable cell in the in-memory spreadsheet matrix.
/// </summary>
public class SpreadsheetCellViewModel : INotifyPropertyChanged
{
    private string _value = string.Empty;

    public SpreadsheetCellViewModel(int rowIndex, int colIndex, string value = "")
    {
        RowIndex = rowIndex;
        ColIndex = colIndex;
        _value = value ?? string.Empty;
    }

    public int RowIndex { get; private set; }
    public int ColIndex { get; private set; }

    public string Value
    {
        get => _value;
        set
        {
            var next = value ?? string.Empty;
            if (_value == next) return;
            _value = next;
            OnPropertyChanged();
            ValueChanged?.Invoke(this);
        }
    }

    internal void Reindex(int rowIndex, int colIndex)
    {
        RowIndex = rowIndex;
        ColIndex = colIndex;
    }

    public event Action<SpreadsheetCellViewModel>? ValueChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// One grid row (1-based display number + cell VMs).
/// </summary>
public class SpreadsheetRowViewModel
{
    public SpreadsheetRowViewModel(int rowIndex, int columnCount, Action<SpreadsheetCellViewModel> onCellChanged)
    {
        RowIndex = rowIndex;
        RowNumber = rowIndex + 1;
        Cells = new ObservableCollection<SpreadsheetCellViewModel>();
        for (int c = 0; c < columnCount; c++)
        {
            var cell = new SpreadsheetCellViewModel(rowIndex, c);
            cell.ValueChanged += onCellChanged;
            Cells.Add(cell);
        }
    }

    public int RowIndex { get; private set; }
    public int RowNumber { get; private set; }
    public ObservableCollection<SpreadsheetCellViewModel> Cells { get; }

    internal void Reindex(int rowIndex)
    {
        RowIndex = rowIndex;
        RowNumber = rowIndex + 1;
        for (int c = 0; c < Cells.Count; c++)
            Cells[c].Reindex(rowIndex, c);
    }
}

/// <summary>
/// Sheet tab shown in the bottom strip.
/// </summary>
public class SpreadsheetSheetTabViewModel : ViewModelBase
{
    private string _name;
    private bool _isActive;

    public SpreadsheetSheetTabViewModel(string id, string name, bool isActive)
    {
        Id = id;
        _name = name;
        _isActive = isActive;
    }

    public string Id { get; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}

/// <summary>
/// One distinct value option in a column filter dropdown.
/// </summary>
public class ColumnFilterOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public ColumnFilterOptionViewModel(string display, string? valueKey, bool isSelected, Action onChanged)
    {
        Display = display;
        ValueKey = valueKey;
        _isSelected = isSelected;
        _onChanged = onChanged;
    }

    private readonly Action _onChanged;

    public string Display { get; }
    /// <summary>null = blank cells.</summary>
    public string? ValueKey { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
                _onChanged();
        }
    }
}

/// <summary>
/// ViewModel for SpreadsheetWindow — Excel-like grid with sheet tabs and debounced autosave.
/// </summary>
public class SpreadsheetViewModel : ViewModelBase
{
    private readonly ILinkService _linkService;
    private readonly Link _link;
    private SpreadsheetConfig _config;
    private readonly DispatcherTimer _autosaveTimer;
    private bool _isDirty;
    private bool _isSaving;
    private string _statusText = "Ready";
    private string _windowTitle;
    private SpreadsheetSheetTabViewModel? _selectedTab;
    private int _columnCount = SpreadsheetSheet.DefaultColumnCount;
    private int _rowCount = SpreadsheetSheet.DefaultRowCount;
    private bool _suppressDirty;

    // Find (always-visible field; Ctrl+F focuses it)
    private string _findText = string.Empty;
    private string _findStatus = string.Empty;
    private int _findIndex = -1;
    private List<SpreadsheetCellMatch> _findMatches = new();

    // Column filters: colIndex → selected value keys (null key = blanks). Missing entry = no filter.
    private readonly Dictionary<int, HashSet<string?>> _columnFilters = new();
    private int _filterPopupColumn = -1;

    // Undo / redo (active-sheet matrix snapshots)
    private const int MaxUndoLevels = 20;
    private readonly Stack<SheetSnapshot> _undoStack = new();
    private readonly Stack<SheetSnapshot> _redoStack = new();
    private bool _cellEditSnapshotPushed;

    private string _activeRibbonTab = "Home";
    private string _selectionStatsText = string.Empty;

    /// <summary>Optional themed prompt: (title, prompt, default) → result or null if cancelled.</summary>
    public Func<string, string, string, string?>? PromptForText { get; set; }

    /// <summary>Optional themed confirm: (title, message) → true if Yes.</summary>
    public Func<string, string, bool>? ConfirmAction { get; set; }

    /// <summary>Optional Find/Replace dialog: (findText) → runs replace via callback.</summary>
    public Action<string>? ShowReplaceDialog { get; set; }

    /// <summary>Optional import file picker: returns path or null.</summary>
    public Func<string?>? PickImportCsvPath { get; set; }

    public SpreadsheetViewModel(ILinkService linkService, Link link, SpreadsheetConfig config)
    {
        _linkService = linkService;
        _link = link;
        _config = config ?? SpreadsheetConfig.CreateDefault();
        _windowTitle = $"{link.Name}: Spreadsheet";

        Rows = new ObservableCollection<SpreadsheetRowViewModel>();
        SheetTabs = new ObservableCollection<SpreadsheetSheetTabViewModel>();
        FilterOptions = new ObservableCollection<ColumnFilterOptionViewModel>();
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = FilterRow;

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => _isDirty && !_isSaving);
        AddSheetCommand = new RelayCommand(AddSheet);
        RenameSheetCommand = new RelayCommand(RenameActiveSheet);
        DeleteSheetCommand = new RelayCommand(DeleteActiveSheet, () => SheetTabs.Count > 1);
        AddRowCommand = new RelayCommand(AddRow);
        AddColumnCommand = new RelayCommand(AddColumn);
        SelectSheetCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(SelectSheet);

        FocusFindCommand = new RelayCommand(() => FocusFindRequested?.Invoke(this, EventArgs.Empty));
        FindNextCommand = new RelayCommand(FindNext, () => !string.IsNullOrWhiteSpace(FindText));
        FindPreviousCommand = new RelayCommand(FindPrevious, () => !string.IsNullOrWhiteSpace(FindText));

        ClearAllFiltersCommand = new RelayCommand(ClearAllFilters, () => HasActiveFilters);
        ApplyColumnFilterCommand = new RelayCommand(ApplyColumnFilterFromPopup);
        SelectAllFilterOptionsCommand = new RelayCommand(() => SetAllFilterOptions(true));
        ClearFilterOptionsCommand = new RelayCommand(() => SetAllFilterOptions(false));

        CutCellCommand = new RelayCommand(CutCell);
        CopyCellCommand = new RelayCommand(CopyCell);
        PasteCellCommand = new RelayCommand(PasteCell);
        ClearCellCommand = new RelayCommand(ClearCell);
        InsertRowAboveCommand = new RelayCommand(() => InsertRow(above: true));
        InsertRowBelowCommand = new RelayCommand(() => InsertRow(above: false));
        DeleteRowCommand = new RelayCommand(DeleteCurrentRow, () => Rows.Count > 1);
        InsertColumnLeftCommand = new RelayCommand(() => InsertColumn(left: true));
        InsertColumnRightCommand = new RelayCommand(() => InsertColumn(left: false));
        DeleteColumnCommand = new RelayCommand(DeleteCurrentColumn, () => ColumnCount > 1);

        MoveRowUpCommand = new RelayCommand(() => MoveRow(-1), () => ContextRow > 0);
        MoveRowDownCommand = new RelayCommand(() => MoveRow(1), () => ContextRow < Rows.Count - 1);
        MoveColumnLeftCommand = new RelayCommand(() => MoveColumn(-1), () => ContextCol > 0);
        MoveColumnRightCommand = new RelayCommand(() => MoveColumn(1), () => ContextCol < ColumnCount - 1);
        ClearRowCommand = new RelayCommand(ClearCurrentRow);
        ClearColumnCommand = new RelayCommand(ClearCurrentColumn);
        DuplicateRowCommand = new RelayCommand(DuplicateCurrentRow);
        FillDownCommand = new RelayCommand(FillDown, () => ContextRow < Rows.Count - 1);
        FillRightCommand = new RelayCommand(FillRight, () => ContextCol < ColumnCount - 1);
        SortAscendingCommand = new RelayCommand(() => SortCurrentColumn(ascending: true));
        SortDescendingCommand = new RelayCommand(() => SortCurrentColumn(ascending: false));

        UndoCommand = new RelayCommand(Undo, () => _undoStack.Count > 0);
        RedoCommand = new RelayCommand(Redo, () => _redoStack.Count > 0);
        ReplaceCommand = new RelayCommand(OpenReplace);
        ImportCsvCommand = new RelayCommand(ImportCsv);
        SelectRibbonTabCommand = new RelayCommand<string>(SelectRibbonTab);

        ExportCsvCommand = new RelayCommand(ExportCsv);
        ExportCsvAllCommand = new RelayCommand(ExportCsvAll);
        ExportXlsxCommand = new RelayCommand(ExportXlsx);
        ExportPdfCommand = new RelayCommand(ExportPdf);
        ExportPdfAllCommand = new RelayCommand(ExportPdfAll);

        RenameSheetTabCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(RenameSheetTab);
        InsertSheetTabCommand = new RelayCommand(AddSheet);
        DuplicateSheetTabCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(DuplicateSheet);
        DeleteSheetTabCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(DeleteSheetTab, t => SheetTabs.Count > 1);
        MoveSheetLeftCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(t => MoveSheet(t, -1));
        MoveSheetRightCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(t => MoveSheet(t, 1));

        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _autosaveTimer.Tick += async (_, _) =>
        {
            _autosaveTimer.Stop();
            if (_isDirty)
                await SaveAsync();
        };

        LoadFromConfig();
    }

    public Link Link => _link;
    public ObservableCollection<SpreadsheetRowViewModel> Rows { get; }
    public ICollectionView RowsView { get; }
    public ObservableCollection<SpreadsheetSheetTabViewModel> SheetTabs { get; }
    public ObservableCollection<ColumnFilterOptionViewModel> FilterOptions { get; }

    public ICommand SaveCommand { get; }
    public ICommand AddSheetCommand { get; }
    public ICommand RenameSheetCommand { get; }
    public ICommand DeleteSheetCommand { get; }
    public ICommand AddRowCommand { get; }
    public ICommand AddColumnCommand { get; }
    public ICommand SelectSheetCommand { get; }

    public ICommand FocusFindCommand { get; }
    public ICommand FindNextCommand { get; }
    public ICommand FindPreviousCommand { get; }

    public ICommand ClearAllFiltersCommand { get; }
    public ICommand ApplyColumnFilterCommand { get; }
    public ICommand SelectAllFilterOptionsCommand { get; }
    public ICommand ClearFilterOptionsCommand { get; }

    public ICommand CutCellCommand { get; }
    public ICommand CopyCellCommand { get; }
    public ICommand PasteCellCommand { get; }
    public ICommand ClearCellCommand { get; }
    public ICommand InsertRowAboveCommand { get; }
    public ICommand InsertRowBelowCommand { get; }
    public ICommand DeleteRowCommand { get; }
    public ICommand InsertColumnLeftCommand { get; }
    public ICommand InsertColumnRightCommand { get; }
    public ICommand DeleteColumnCommand { get; }

    public ICommand MoveRowUpCommand { get; }
    public ICommand MoveRowDownCommand { get; }
    public ICommand MoveColumnLeftCommand { get; }
    public ICommand MoveColumnRightCommand { get; }
    public ICommand ClearRowCommand { get; }
    public ICommand ClearColumnCommand { get; }
    public ICommand DuplicateRowCommand { get; }
    public ICommand FillDownCommand { get; }
    public ICommand FillRightCommand { get; }
    public ICommand SortAscendingCommand { get; }
    public ICommand SortDescendingCommand { get; }

    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand ReplaceCommand { get; }
    public ICommand ImportCsvCommand { get; }
    public ICommand SelectRibbonTabCommand { get; }

    public ICommand ExportCsvCommand { get; }
    public ICommand ExportCsvAllCommand { get; }
    public ICommand ExportXlsxCommand { get; }
    public ICommand ExportPdfCommand { get; }
    public ICommand ExportPdfAllCommand { get; }

    public ICommand RenameSheetTabCommand { get; }
    public ICommand InsertSheetTabCommand { get; }
    public ICommand DuplicateSheetTabCommand { get; }
    public ICommand DeleteSheetTabCommand { get; }
    public ICommand MoveSheetLeftCommand { get; }
    public ICommand MoveSheetRightCommand { get; }

    public bool IsHomeRibbon => ActiveRibbonTab == "Home";
    public bool IsInsertRibbon => ActiveRibbonTab == "Insert";
    public bool IsDataRibbon => ActiveRibbonTab == "Data";

    public string ActiveRibbonTab
    {
        get => _activeRibbonTab;
        private set
        {
            if (SetProperty(ref _activeRibbonTab, value))
            {
                OnPropertyChanged(nameof(IsHomeRibbon));
                OnPropertyChanged(nameof(IsInsertRibbon));
                OnPropertyChanged(nameof(IsDataRibbon));
            }
        }
    }

    public string SelectionStatsText
    {
        get => _selectionStatsText;
        private set => SetProperty(ref _selectionStatsText, value);
    }

    /// <summary>Raised when column count changes so the window can rebuild DataGrid columns.</summary>
    public event EventHandler? ColumnsChanged;

    /// <summary>Raised when the window should select/scroll to a cell.</summary>
    public event EventHandler<SpreadsheetOpenContext>? NavigateToCellRequested;

    /// <summary>Raised when Ctrl+F / Focus Find should focus the always-visible Find box.</summary>
    public event EventHandler? FocusFindRequested;

    /// <summary>Raised when the window should run a file export (kind, allSheets).</summary>
    public event EventHandler<SpreadsheetExportRequest>? ExportRequested;

    /// <summary>Current cell for context-menu ops (set by window).</summary>
    public int ContextRow { get; set; }
    public int ContextCol { get; set; }

    public int ColumnCount
    {
        get => _columnCount;
        private set
        {
            if (SetProperty(ref _columnCount, value))
                ColumnsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public SpreadsheetSheetTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value) && value != null)
                ActivateSheet(value.Id);
        }
    }

    public string WindowTitle
    {
        get => _windowTitle;
        private set => SetProperty(ref _windowTitle, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (SetProperty(ref _isDirty, value))
            {
                UpdateTitle();
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string FindText
    {
        get => _findText;
        set
        {
            if (SetProperty(ref _findText, value))
            {
                _findIndex = -1;
                _findMatches.Clear();
                FindStatus = string.Empty;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string FindStatus
    {
        get => _findStatus;
        private set => SetProperty(ref _findStatus, value);
    }

    public bool HasActiveFilters => _columnFilters.Count > 0;

    public bool IsFilterPopupOpen => _filterPopupColumn >= 0;

    public int FilterPopupColumn => _filterPopupColumn;

    public string FilterPopupTitle =>
        _filterPopupColumn >= 0 ? $"Filter {ColumnLetter(_filterPopupColumn)}" : "Filter";

    public static string ColumnLetter(int index) => SpreadsheetConfig.ColumnLetter(index);

    public bool IsColumnFiltered(int colIndex) => _columnFilters.ContainsKey(colIndex);

    public void NavigateToCell(SpreadsheetOpenContext context)
    {
        if (context == null) return;

        if (!string.IsNullOrWhiteSpace(context.SheetId) &&
            context.SheetId != _config.ActiveSheetId &&
            SheetTabs.Any(t => t.Id == context.SheetId))
        {
            ActivateSheet(context.SheetId);
        }

        ContextRow = Math.Clamp(context.Row, 0, Math.Max(0, Rows.Count - 1));
        ContextCol = Math.Clamp(context.Col, 0, Math.Max(0, ColumnCount - 1));
        NavigateToCellRequested?.Invoke(this, new SpreadsheetOpenContext
        {
            SheetId = _config.ActiveSheetId,
            Row = ContextRow,
            Col = ContextCol
        });
    }

    public void OpenColumnFilter(int colIndex)
    {
        if (colIndex < 0 || colIndex >= ColumnCount) return;
        _filterPopupColumn = colIndex;
        RebuildFilterOptions(colIndex);
        OnPropertyChanged(nameof(IsFilterPopupOpen));
        OnPropertyChanged(nameof(FilterPopupColumn));
        OnPropertyChanged(nameof(FilterPopupTitle));
    }

    public void CloseColumnFilter()
    {
        if (_filterPopupColumn < 0) return;
        _filterPopupColumn = -1;
        OnPropertyChanged(nameof(IsFilterPopupOpen));
        OnPropertyChanged(nameof(FilterPopupColumn));
    }

    private void RebuildFilterOptions(int colIndex)
    {
        FilterOptions.Clear();
        var distinct = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasBlank = false;
        foreach (var row in Rows)
        {
            var val = colIndex < row.Cells.Count ? row.Cells[colIndex].Value : string.Empty;
            if (string.IsNullOrEmpty(val))
                hasBlank = true;
            else
                distinct.Add(val);
        }

        var active = _columnFilters.TryGetValue(colIndex, out var selected) ? selected : null;
        var allSelected = active == null;

        void OnOptChanged() { /* selection only applied on Apply */ }

        if (hasBlank)
        {
            FilterOptions.Add(new ColumnFilterOptionViewModel(
                "(Blanks)", null,
                allSelected || (active != null && active.Contains(null)),
                OnOptChanged));
        }

        foreach (var value in distinct)
        {
            FilterOptions.Add(new ColumnFilterOptionViewModel(
                value, value,
                allSelected || (active != null && active.Contains(value)),
                OnOptChanged));
        }
    }

    private void SetAllFilterOptions(bool selected)
    {
        foreach (var opt in FilterOptions)
            opt.IsSelected = selected;
    }

    private void ApplyColumnFilterFromPopup()
    {
        if (_filterPopupColumn < 0) return;
        var col = _filterPopupColumn;
        var selected = FilterOptions.Where(o => o.IsSelected).Select(o => o.ValueKey).ToHashSet();
        if (selected.Count == 0 || selected.Count == FilterOptions.Count)
            _columnFilters.Remove(col);
        else
            _columnFilters[col] = selected;

        RefreshFilters();
        CloseColumnFilter();
    }

    private void ClearAllFilters()
    {
        _columnFilters.Clear();
        RefreshFilters();
    }

    private void RefreshFilters()
    {
        RowsView.Refresh();
        OnPropertyChanged(nameof(HasActiveFilters));
        CommandManager.InvalidateRequerySuggested();
        ColumnsChanged?.Invoke(this, EventArgs.Empty); // refresh filter icons on headers
    }

    private bool FilterRow(object obj)
    {
        if (obj is not SpreadsheetRowViewModel row) return false;
        if (_columnFilters.Count == 0) return true;

        foreach (var (col, allowed) in _columnFilters)
        {
            var val = col < row.Cells.Count ? row.Cells[col].Value : string.Empty;
            if (string.IsNullOrEmpty(val))
            {
                if (!allowed.Contains(null))
                    return false;
            }
            else if (!allowed.Contains(val))
            {
                return false;
            }
        }

        return true;
    }

    private void EnsureFindMatches()
    {
        PersistActiveSheetToConfig();
        _findMatches = _config.FindAllMatches(FindText).ToList();
        if (_findIndex >= _findMatches.Count)
            _findIndex = -1;
    }

    private void FindNext()
    {
        EnsureFindMatches();
        if (_findMatches.Count == 0)
        {
            FindStatus = "No matches";
            return;
        }

        _findIndex = (_findIndex + 1) % _findMatches.Count;
        GoToFindMatch(_findMatches[_findIndex]);
    }

    private void FindPrevious()
    {
        EnsureFindMatches();
        if (_findMatches.Count == 0)
        {
            FindStatus = "No matches";
            return;
        }

        _findIndex = _findIndex <= 0 ? _findMatches.Count - 1 : _findIndex - 1;
        GoToFindMatch(_findMatches[_findIndex]);
    }

    private void GoToFindMatch(SpreadsheetCellMatch match)
    {
        FindStatus = $"{_findIndex + 1} of {_findMatches.Count}";
        NavigateToCell(match.ToOpenContext());
    }

    private void LoadFromConfig()
    {
        SheetTabs.Clear();
        foreach (var sheet in _config.Sheets)
        {
            SheetTabs.Add(new SpreadsheetSheetTabViewModel(
                sheet.Id,
                sheet.Name,
                sheet.Id == _config.ActiveSheetId));
        }

        if (SheetTabs.Count == 0)
        {
            var sheet = SpreadsheetConfig.CreateDefaultSheet("Sheet1");
            _config.Sheets.Add(sheet);
            _config.ActiveSheetId = sheet.Id;
            SheetTabs.Add(new SpreadsheetSheetTabViewModel(sheet.Id, sheet.Name, true));
        }

        var activeId = _config.ActiveSheetId ?? SheetTabs[0].Id;
        _selectedTab = SheetTabs.FirstOrDefault(t => t.Id == activeId) ?? SheetTabs[0];
        OnPropertyChanged(nameof(SelectedTab));
        LoadSheetMatrix(activeId);
        IsDirty = false;
        StatusText = "Ready";
    }

    private void LoadSheetMatrix(string sheetId)
    {
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == sheetId) ?? _config.Sheets[0];
        _config.ActiveSheetId = sheet.Id;
        _rowCount = Math.Max(sheet.RowCount, SpreadsheetSheet.DefaultRowCount);
        ColumnCount = Math.Max(sheet.ColumnCount, 1);

        foreach (var tab in SheetTabs)
            tab.IsActive = tab.Id == sheet.Id;

        _columnFilters.Clear();
        _suppressDirty = true;
        try
        {
            Rows.Clear();
            for (int r = 0; r < _rowCount; r++)
            {
                var row = new SpreadsheetRowViewModel(r, ColumnCount, OnCellValueChanged);
                Rows.Add(row);
            }

            foreach (var cell in sheet.Cells)
            {
                if (cell.R < 0 || cell.C < 0 || cell.R >= Rows.Count || cell.C >= ColumnCount)
                    continue;
                Rows[cell.R].Cells[cell.C].Value = cell.Value ?? string.Empty;
            }
        }
        finally
        {
            _suppressDirty = false;
        }

        RefreshFilters();
    }

    private void OnCellValueChanged(SpreadsheetCellViewModel _)
    {
        if (!_suppressDirty)
            MarkDirty();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        StatusText = "Unsaved changes…";
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
    }

    private void UpdateTitle()
    {
        WindowTitle = IsDirty ? $"{_link.Name}: Spreadsheet *" : $"{_link.Name}: Spreadsheet";
    }

    /// <summary>
    /// Persist the full in-memory matrix (including filtered-out rows) into config.
    /// </summary>
    private void PersistActiveSheetToConfig()
    {
        var sheetId = _config.ActiveSheetId ?? SheetTabs.FirstOrDefault()?.Id;
        if (sheetId == null) return;

        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == sheetId);
        if (sheet == null) return;

        sheet.RowCount = Rows.Count;
        sheet.ColumnCount = ColumnCount;
        sheet.Cells = new List<SpreadsheetCell>();

        for (int r = 0; r < Rows.Count; r++)
        {
            for (int c = 0; c < Rows[r].Cells.Count; c++)
            {
                var value = Rows[r].Cells[c].Value;
                if (string.IsNullOrEmpty(value)) continue;
                sheet.Cells.Add(new SpreadsheetCell { R = r, C = c, Value = value });
            }
        }

        var tab = SheetTabs.FirstOrDefault(t => t.Id == sheetId);
        if (tab != null)
            sheet.Name = tab.Name;
    }

    public async Task SaveAsync()
    {
        if (_isSaving) return;
        _isSaving = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            PersistActiveSheetToConfig();
            _link.SpreadsheetConfigJson = _config.ToJson();
            _link.SpreadsheetSearchText = _config.GetSearchText();
            await _linkService.UpdateLinkAsync(_link);
            IsDirty = false;
            StatusText = $"Saved {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusText = $"Save failed: {ex.Message}";
        }
        finally
        {
            _isSaving = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public async Task FlushAsync()
    {
        _autosaveTimer.Stop();
        if (_isDirty)
            await SaveAsync();
    }

    private void SelectSheet(SpreadsheetSheetTabViewModel? tab)
    {
        if (tab == null || tab.Id == _config.ActiveSheetId) return;
        ActivateSheet(tab.Id);
    }

    private void ActivateSheet(string sheetId)
    {
        if (sheetId == _config.ActiveSheetId && Rows.Count > 0) return;

        PersistActiveSheetToConfig();
        ClearUndoStacks();
        LoadSheetMatrix(sheetId);
        _selectedTab = SheetTabs.FirstOrDefault(t => t.Id == sheetId);
        OnPropertyChanged(nameof(SelectedTab));
        MarkDirty();
    }

    private void SelectRibbonTab(string? tab)
    {
        if (string.IsNullOrWhiteSpace(tab)) return;
        if (tab is not ("Home" or "Insert" or "Data")) return;
        ActiveRibbonTab = tab;
    }

    private void AddSheet()
    {
        PersistActiveSheetToConfig();
        var name = $"Sheet{SheetTabs.Count + 1}";
        var sheet = SpreadsheetConfig.CreateDefaultSheet(name);
        _config.Sheets.Add(sheet);
        var tab = new SpreadsheetSheetTabViewModel(sheet.Id, sheet.Name, false);
        SheetTabs.Add(tab);
        CommandManager.InvalidateRequerySuggested();
        ActivateSheet(sheet.Id);
    }

    private void RenameActiveSheet() => RenameSheetTab(SheetTabs.FirstOrDefault(t => t.Id == _config.ActiveSheetId));

    private void RenameSheetTab(SpreadsheetSheetTabViewModel? tab)
    {
        if (tab == null) return;

        string? input;
        if (PromptForText != null)
            input = PromptForText("Rename Sheet", "Sheet name:", tab.Name);
        else
            input = Microsoft.VisualBasic.Interaction.InputBox("Sheet name:", "Rename Sheet", tab.Name);

        if (string.IsNullOrWhiteSpace(input) || input == tab.Name) return;

        tab.Name = input.Trim();
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == tab.Id);
        if (sheet != null)
            sheet.Name = tab.Name;
        MarkDirty();
    }

    private void DeleteActiveSheet() =>
        DeleteSheetTab(SheetTabs.FirstOrDefault(t => t.Id == _config.ActiveSheetId));

    private void DeleteSheetTab(SpreadsheetSheetTabViewModel? tab)
    {
        if (tab == null || SheetTabs.Count <= 1) return;

        PersistActiveSheetToConfig();
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == tab.Id);
        var hasContent = sheet != null && sheet.Cells.Any(c => !string.IsNullOrEmpty(c.Value));
        if (hasContent)
        {
            bool confirmed;
            if (ConfirmAction != null)
                confirmed = ConfirmAction("Delete Sheet", $"Sheet \"{tab.Name}\" is not empty. Delete it?");
            else
            {
                var result = MessageBox.Show(
                    $"Sheet \"{tab.Name}\" is not empty. Delete it?",
                    "Delete Sheet",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                confirmed = result == MessageBoxResult.Yes;
            }
            if (!confirmed) return;
        }

        var idx = _config.Sheets.FindIndex(s => s.Id == tab.Id);
        if (idx < 0) return;

        _config.Sheets.RemoveAt(idx);
        SheetTabs.Remove(tab);
        CommandManager.InvalidateRequerySuggested();

        var next = SheetTabs.ElementAtOrDefault(Math.Min(idx, SheetTabs.Count - 1)) ?? SheetTabs[0];
        LoadSheetMatrix(next.Id);
        _selectedTab = next;
        OnPropertyChanged(nameof(SelectedTab));
        MarkDirty();
    }

    private void DuplicateSheet(SpreadsheetSheetTabViewModel? tab)
    {
        if (tab == null) return;
        PersistActiveSheetToConfig();
        var source = _config.Sheets.FirstOrDefault(s => s.Id == tab.Id);
        if (source == null) return;

        var copy = SpreadsheetConfig.CreateDefaultSheet($"{source.Name} Copy");
        copy.ColumnCount = source.ColumnCount;
        copy.RowCount = source.RowCount;
        copy.Cells = source.Cells
            .Select(c => new SpreadsheetCell { R = c.R, C = c.C, Value = c.Value })
            .ToList();

        var srcIdx = _config.Sheets.FindIndex(s => s.Id == tab.Id);
        _config.Sheets.Insert(srcIdx + 1, copy);
        var newTab = new SpreadsheetSheetTabViewModel(copy.Id, copy.Name, false);
        SheetTabs.Insert(srcIdx + 1, newTab);
        CommandManager.InvalidateRequerySuggested();
        ActivateSheet(copy.Id);
    }

    private void MoveSheet(SpreadsheetSheetTabViewModel? tab, int delta)
    {
        if (tab == null) return;
        var idx = SheetTabs.IndexOf(tab);
        var newIdx = idx + delta;
        if (idx < 0 || newIdx < 0 || newIdx >= SheetTabs.Count) return;

        PersistActiveSheetToConfig();
        SheetTabs.Move(idx, newIdx);
        var sheet = _config.Sheets[idx];
        _config.Sheets.RemoveAt(idx);
        _config.Sheets.Insert(newIdx, sheet);
        MarkDirty();
    }

    private void AddRow()
    {
        PushUndoSnapshot();
        var row = new SpreadsheetRowViewModel(Rows.Count, ColumnCount, OnCellValueChanged);
        Rows.Add(row);
        _rowCount = Rows.Count;
        MarkDirty();
    }

    private void AddColumn()
    {
        InsertColumnAt(ColumnCount);
    }

    private void CutCell()
    {
        PushUndoSnapshot();
        CopyCell();
        ClearCellWithoutUndo();
    }

    private void CopyCell()
    {
        if (!TryGetContextCell(out var cell)) return;
        try { Clipboard.SetText(cell.Value ?? string.Empty); }
        catch { }
    }

    private void PasteCell()
    {
        string text;
        try
        {
            if (!Clipboard.ContainsText()) return;
            text = Clipboard.GetText() ?? string.Empty;
        }
        catch { return; }

        if (text.Contains('\t') || text.Contains('\n') || text.Contains('\r'))
        {
            var parsed = SpreadsheetExportHelper.ParseTsv(text);
            if (parsed.Count == 0) return;
            PushUndoSnapshot();
            PasteMatrixAt(parsed, ContextRow, ContextCol);
            return;
        }

        if (!TryGetContextCell(out var cell)) return;
        PushUndoSnapshot();
        cell.Value = text;
    }

    private void ClearCell()
    {
        if (!TryGetContextCell(out _)) return;
        PushUndoSnapshot();
        ClearCellWithoutUndo();
    }

    private void ClearCellWithoutUndo()
    {
        if (!TryGetContextCell(out var cell)) return;
        cell.Value = string.Empty;
    }

    private bool TryGetContextCell(out SpreadsheetCellViewModel cell)
    {
        cell = null!;
        if (ContextRow < 0 || ContextRow >= Rows.Count) return false;
        if (ContextCol < 0 || ContextCol >= Rows[ContextRow].Cells.Count) return false;
        cell = Rows[ContextRow].Cells[ContextCol];
        return true;
    }

    private void InsertRow(bool above)
    {
        PushUndoSnapshot();
        var at = Math.Clamp(ContextRow, 0, Rows.Count);
        if (!above) at = Math.Min(at + 1, Rows.Count);
        var row = new SpreadsheetRowViewModel(at, ColumnCount, OnCellValueChanged);
        Rows.Insert(at, row);
        ReindexAllRows();
        _rowCount = Rows.Count;
        MarkDirty();
    }

    private void DeleteCurrentRow()
    {
        if (Rows.Count <= 1) return;
        PushUndoSnapshot();
        var at = Math.Clamp(ContextRow, 0, Rows.Count - 1);
        Rows.RemoveAt(at);
        ReindexAllRows();
        _rowCount = Rows.Count;
        MarkDirty();
    }

    private void InsertColumn(bool left)
    {
        var at = Math.Clamp(ContextCol, 0, ColumnCount);
        if (!left) at = Math.Min(at + 1, ColumnCount);
        InsertColumnAt(at);
    }

    private void InsertColumnAt(int at)
    {
        PushUndoSnapshot();
        PersistActiveSheetToConfig();
        var newCount = ColumnCount + 1;
        at = Math.Clamp(at, 0, ColumnCount);

        var values = new string[Rows.Count, newCount];
        for (int r = 0; r < Rows.Count; r++)
        {
            for (int c = 0; c < Rows[r].Cells.Count; c++)
            {
                var dest = c >= at ? c + 1 : c;
                values[r, dest] = Rows[r].Cells[c].Value;
            }
        }

        ColumnCount = newCount;
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == _config.ActiveSheetId);
        if (sheet != null)
            sheet.ColumnCount = ColumnCount;

        RebuildMatrixFromValues(values);
        ShiftColumnFiltersAfterInsert(at);
        MarkDirty();
    }

    private void DeleteCurrentColumn()
    {
        if (ColumnCount <= 1) return;
        PushUndoSnapshot();
        var at = Math.Clamp(ContextCol, 0, ColumnCount - 1);
        PersistActiveSheetToConfig();

        var newCount = ColumnCount - 1;
        var values = new string[Rows.Count, newCount];
        for (int r = 0; r < Rows.Count; r++)
        {
            for (int c = 0; c < Rows[r].Cells.Count; c++)
            {
                if (c == at) continue;
                var dest = c > at ? c - 1 : c;
                values[r, dest] = Rows[r].Cells[c].Value;
            }
        }

        ColumnCount = newCount;
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == _config.ActiveSheetId);
        if (sheet != null)
            sheet.ColumnCount = ColumnCount;

        RebuildMatrixFromValues(values);
        ShiftColumnFiltersAfterDelete(at);
        MarkDirty();
    }

    private void RebuildMatrixFromValues(string[,] values)
    {
        _suppressDirty = true;
        try
        {
            Rows.Clear();
            for (int r = 0; r < values.GetLength(0); r++)
            {
                var row = new SpreadsheetRowViewModel(r, ColumnCount, OnCellValueChanged);
                for (int c = 0; c < ColumnCount; c++)
                    row.Cells[c].Value = values[r, c] ?? string.Empty;
                Rows.Add(row);
            }
        }
        finally
        {
            _suppressDirty = false;
        }

        RefreshFilters();
    }

    private void ReindexAllRows()
    {
        for (int r = 0; r < Rows.Count; r++)
            Rows[r].Reindex(r);
        RowsView.Refresh();
    }

    private void MoveRow(int delta)
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TryMoveRow(matrix, ContextRow, delta))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        ContextRow = Math.Clamp(ContextRow + delta, 0, Rows.Count - 1);
        MarkDirty();
        CommandManager.InvalidateRequerySuggested();
    }

    private void MoveColumn(int delta)
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TryMoveColumn(matrix, ContextCol, delta))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);

        var shifted = SpreadsheetMatrixOps.ShiftFiltersAfterColumnMove(_columnFilters, ContextCol, delta);
        _columnFilters.Clear();
        foreach (var kv in shifted)
            _columnFilters[kv.Key] = kv.Value;

        ContextCol = Math.Clamp(ContextCol + delta, 0, ColumnCount - 1);
        RefreshFilters();
        MarkDirty();
        CommandManager.InvalidateRequerySuggested();
    }

    private void ClearCurrentRow()
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TryClearRow(matrix, ContextRow))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        MarkDirty();
    }

    private void ClearCurrentColumn()
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TryClearColumn(matrix, ContextCol))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        MarkDirty();
    }

    private void DuplicateCurrentRow()
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        var newIdx = SpreadsheetMatrixOps.TryDuplicateRow(matrix, ContextRow);
        if (newIdx < 0)
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        _rowCount = Rows.Count;
        ContextRow = newIdx;
        MarkDirty();
    }

    private void FillDown()
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TryFillDown(matrix, ContextCol, ContextRow, Rows.Count - 1))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        MarkDirty();
    }

    private void FillRight()
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TryFillRight(matrix, ContextRow, ContextCol, ColumnCount - 1))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        MarkDirty();
    }

    private void SortCurrentColumn(bool ascending)
    {
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        if (!SpreadsheetMatrixOps.TrySortByColumn(matrix, ContextCol, ascending))
        {
            PopUndoWithoutApply();
            return;
        }
        ApplyMatrix(matrix);
        MarkDirty();
    }

    private void OpenReplace()
    {
        if (ShowReplaceDialog != null)
            ShowReplaceDialog(FindText);
        else
            ReplaceAllInSheet(FindText, string.Empty);
    }

    /// <summary>Replace all occurrences of find with replace on the active sheet. Returns cells changed.</summary>
    public int ReplaceAllInSheet(string find, string replace)
    {
        if (string.IsNullOrEmpty(find)) return 0;
        PushUndoSnapshot();
        var matrix = CaptureMatrix();
        var changed = SpreadsheetMatrixOps.TryReplaceAll(matrix, find, replace);
        if (changed == 0)
        {
            PopUndoWithoutApply();
            return 0;
        }
        ApplyMatrix(matrix);
        MarkDirty();
        StatusText = $"Replaced in {changed} cell(s)";
        return changed;
    }

    private void ImportCsv()
    {
        var path = PickImportCsvPath?.Invoke();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex)
        {
            StatusText = $"Import failed: {ex.Message}";
            return;
        }

        var parsed = SpreadsheetExportHelper.ParseCsv(text);
        if (parsed.Count == 0)
        {
            StatusText = "Import: empty file";
            return;
        }

        PushUndoSnapshot();
        PasteMatrixAt(parsed, ContextRow, ContextCol);
        StatusText = $"Imported {Path.GetFileName(path)}";
    }

    private void PasteMatrixAt(List<List<string>> parsed, int startRow, int startCol)
    {
        startRow = Math.Max(0, startRow);
        startCol = Math.Max(0, startCol);
        var needRows = startRow + parsed.Count;
        var needCols = startCol + parsed.Max(r => r.Count);

        var targetCols = Math.Max(ColumnCount, needCols);
        var targetRows = Math.Max(Rows.Count, needRows);
        var values = new string[targetRows, targetCols];

        for (int r = 0; r < Rows.Count; r++)
        {
            for (int c = 0; c < Rows[r].Cells.Count; c++)
                values[r, c] = Rows[r].Cells[c].Value ?? string.Empty;
        }

        for (int r = 0; r < parsed.Count; r++)
        {
            for (int c = 0; c < parsed[r].Count; c++)
                values[startRow + r, startCol + c] = parsed[r][c] ?? string.Empty;
        }

        ColumnCount = targetCols;
        _rowCount = targetRows;
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == _config.ActiveSheetId);
        if (sheet != null)
            sheet.ColumnCount = ColumnCount;

        RebuildMatrixFromValues(values);
        MarkDirty();
    }

    /// <summary>Call when the user begins editing a cell so typing can be undone as one step.</summary>
    public void BeginCellEditSnapshot()
    {
        if (_cellEditSnapshotPushed) return;
        PushUndoSnapshot();
        _cellEditSnapshotPushed = true;
    }

    public void EndCellEditSnapshot()
    {
        _cellEditSnapshotPushed = false;
    }

    public void UpdateSelectionStats(IEnumerable<string?> values)
    {
        var stats = SpreadsheetMatrixOps.ComputeNumericStats(values);
        if (stats.Count == 0)
        {
            SelectionStatsText = string.Empty;
            return;
        }

        SelectionStatsText =
            $"Count: {stats.Count}   Sum: {stats.Sum:0.##}   Avg: {stats.Average:0.##}";
    }

    private void Undo()
    {
        if (_undoStack.Count == 0) return;
        _redoStack.Push(CaptureSnapshot());
        var snap = _undoStack.Pop();
        ApplySnapshot(snap);
        MarkDirty();
        CommandManager.InvalidateRequerySuggested();
        StatusText = "Undone";
    }

    private void Redo()
    {
        if (_redoStack.Count == 0) return;
        _undoStack.Push(CaptureSnapshot());
        var snap = _redoStack.Pop();
        ApplySnapshot(snap);
        MarkDirty();
        CommandManager.InvalidateRequerySuggested();
        StatusText = "Redone";
    }

    private void PushUndoSnapshot()
    {
        _undoStack.Push(CaptureSnapshot());
        if (_undoStack.Count > MaxUndoLevels)
        {
            var keep = _undoStack.Take(MaxUndoLevels).Reverse().ToList();
            _undoStack.Clear();
            foreach (var item in keep)
                _undoStack.Push(item);
        }
        _redoStack.Clear();
        CommandManager.InvalidateRequerySuggested();
    }

    private void PopUndoWithoutApply()
    {
        if (_undoStack.Count > 0)
            _undoStack.Pop();
        CommandManager.InvalidateRequerySuggested();
    }

    private void ClearUndoStacks()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _cellEditSnapshotPushed = false;
        CommandManager.InvalidateRequerySuggested();
    }

    private SheetSnapshot CaptureSnapshot()
    {
        var rows = new List<List<string>>(Rows.Count);
        foreach (var row in Rows)
            rows.Add(row.Cells.Select(c => c.Value ?? string.Empty).ToList());
        return new SheetSnapshot(ColumnCount, rows);
    }

    private void ApplySnapshot(SheetSnapshot snap)
    {
        ColumnCount = Math.Max(1, snap.ColumnCount);
        var values = new string[snap.Rows.Count, ColumnCount];
        for (int r = 0; r < snap.Rows.Count; r++)
        {
            for (int c = 0; c < ColumnCount; c++)
                values[r, c] = c < snap.Rows[r].Count ? snap.Rows[r][c] ?? string.Empty : string.Empty;
        }
        _rowCount = snap.Rows.Count;
        RebuildMatrixFromValues(values);
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == _config.ActiveSheetId);
        if (sheet != null)
            sheet.ColumnCount = ColumnCount;
    }

    private sealed class SheetSnapshot
    {
        public SheetSnapshot(int columnCount, List<List<string>> rows)
        {
            ColumnCount = columnCount;
            Rows = rows;
        }

        public int ColumnCount { get; }
        public List<List<string>> Rows { get; }
    }

    private List<IList<string>> CaptureMatrix()
    {
        var matrix = new List<IList<string>>(Rows.Count);
        foreach (var row in Rows)
            matrix.Add(row.Cells.Select(c => c.Value ?? string.Empty).ToList());
        return matrix;
    }

    private void ApplyMatrix(IList<IList<string>> matrix)
    {
        var values = new string[matrix.Count, ColumnCount];
        for (int r = 0; r < matrix.Count; r++)
        {
            for (int c = 0; c < ColumnCount; c++)
                values[r, c] = c < matrix[r].Count ? matrix[r][c] ?? string.Empty : string.Empty;
        }
        RebuildMatrixFromValues(values);
    }

    private void ExportCsv() =>
        ExportRequested?.Invoke(this, new SpreadsheetExportRequest(SpreadsheetExportKind.Csv, allSheets: false));

    private void ExportCsvAll() =>
        ExportRequested?.Invoke(this, new SpreadsheetExportRequest(SpreadsheetExportKind.Csv, allSheets: true));

    private void ExportXlsx() =>
        ExportRequested?.Invoke(this, new SpreadsheetExportRequest(SpreadsheetExportKind.Xlsx, allSheets: true));

    private void ExportPdf() =>
        ExportRequested?.Invoke(this, new SpreadsheetExportRequest(SpreadsheetExportKind.Pdf, allSheets: false));

    private void ExportPdfAll() =>
        ExportRequested?.Invoke(this, new SpreadsheetExportRequest(SpreadsheetExportKind.Pdf, allSheets: true));

    /// <summary>Snapshot config for exporters (persists active sheet first).</summary>
    public SpreadsheetConfig GetConfigForExport()
    {
        PersistActiveSheetToConfig();
        return _config;
    }

    public void NotifyExportComplete(string path)
    {
        StatusText = $"Exported {Path.GetFileName(path)}";
    }

    public void NotifyExportFailed(string message)
    {
        StatusText = $"Export failed: {message}";
    }

    private void ShiftColumnFiltersAfterInsert(int at)
    {
        var next = new Dictionary<int, HashSet<string?>>();
        foreach (var (col, set) in _columnFilters)
            next[col >= at ? col + 1 : col] = set;
        _columnFilters.Clear();
        foreach (var kv in next)
            _columnFilters[kv.Key] = kv.Value;
        RefreshFilters();
    }

    private void ShiftColumnFiltersAfterDelete(int at)
    {
        var next = new Dictionary<int, HashSet<string?>>();
        foreach (var (col, set) in _columnFilters)
        {
            if (col == at) continue;
            next[col > at ? col - 1 : col] = set;
        }
        _columnFilters.Clear();
        foreach (var kv in next)
            _columnFilters[kv.Key] = kv.Value;
        RefreshFilters();
    }
}

public enum SpreadsheetExportKind
{
    Csv,
    Xlsx,
    Pdf
}

public sealed class SpreadsheetExportRequest
{
    public SpreadsheetExportRequest(SpreadsheetExportKind kind, bool allSheets)
    {
        Kind = kind;
        AllSheets = allSheets;
    }

    public SpreadsheetExportKind Kind { get; }
    public bool AllSheets { get; }
}
