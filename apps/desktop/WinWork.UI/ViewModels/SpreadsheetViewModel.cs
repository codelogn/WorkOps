using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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

    public int RowIndex { get; }
    public int ColIndex { get; }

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

    public int RowIndex { get; }
    public int RowNumber { get; }
    public ObservableCollection<SpreadsheetCellViewModel> Cells { get; }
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

    public SpreadsheetViewModel(ILinkService linkService, Link link, SpreadsheetConfig config)
    {
        _linkService = linkService;
        _link = link;
        _config = config ?? SpreadsheetConfig.CreateDefault();
        _windowTitle = $"{link.Name}: Spreadsheet";

        Rows = new ObservableCollection<SpreadsheetRowViewModel>();
        SheetTabs = new ObservableCollection<SpreadsheetSheetTabViewModel>();

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => _isDirty && !_isSaving);
        AddSheetCommand = new RelayCommand(AddSheet);
        RenameSheetCommand = new RelayCommand(RenameActiveSheet);
        DeleteSheetCommand = new RelayCommand(DeleteActiveSheet, () => SheetTabs.Count > 1);
        AddRowCommand = new RelayCommand(AddRow);
        AddColumnCommand = new RelayCommand(AddColumn);
        SelectSheetCommand = new RelayCommand<SpreadsheetSheetTabViewModel>(SelectSheet);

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
    public ObservableCollection<SpreadsheetSheetTabViewModel> SheetTabs { get; }

    public ICommand SaveCommand { get; }
    public ICommand AddSheetCommand { get; }
    public ICommand RenameSheetCommand { get; }
    public ICommand DeleteSheetCommand { get; }
    public ICommand AddRowCommand { get; }
    public ICommand AddColumnCommand { get; }
    public ICommand SelectSheetCommand { get; }

    /// <summary>Raised when column count changes so the window can rebuild DataGrid columns.</summary>
    public event EventHandler? ColumnsChanged;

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

    public static string ColumnLetter(int index)
    {
        if (index < 0) return "?";
        var n = index;
        var result = string.Empty;
        do
        {
            result = (char)('A' + (n % 26)) + result;
            n = n / 26 - 1;
        } while (n >= 0);
        return result;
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

    private void PersistActiveSheetToConfig()
    {
        var sheetId = _config.ActiveSheetId ?? SheetTabs.FirstOrDefault()?.Id;
        if (sheetId == null) return;

        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == sheetId);
        if (sheet == null) return;

        sheet.RowCount = Rows.Count;
        sheet.ColumnCount = ColumnCount;
        sheet.Cells = new System.Collections.Generic.List<SpreadsheetCell>();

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
        LoadSheetMatrix(sheetId);
        _selectedTab = SheetTabs.FirstOrDefault(t => t.Id == sheetId);
        OnPropertyChanged(nameof(SelectedTab));
        MarkDirty();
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

    private void RenameActiveSheet()
    {
        var tab = SheetTabs.FirstOrDefault(t => t.Id == _config.ActiveSheetId);
        if (tab == null) return;

        var input = Microsoft.VisualBasic.Interaction.InputBox(
            "Sheet name:", "Rename Sheet", tab.Name);
        if (string.IsNullOrWhiteSpace(input) || input == tab.Name) return;

        tab.Name = input.Trim();
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == tab.Id);
        if (sheet != null)
            sheet.Name = tab.Name;
        MarkDirty();
    }

    private void DeleteActiveSheet()
    {
        if (SheetTabs.Count <= 1) return;
        var activeId = _config.ActiveSheetId;
        if (activeId == null) return;

        var idx = _config.Sheets.FindIndex(s => s.Id == activeId);
        if (idx < 0) return;

        _config.Sheets.RemoveAt(idx);
        var tab = SheetTabs.FirstOrDefault(t => t.Id == activeId);
        if (tab != null)
            SheetTabs.Remove(tab);

        CommandManager.InvalidateRequerySuggested();

        var next = SheetTabs.ElementAtOrDefault(Math.Min(idx, SheetTabs.Count - 1)) ?? SheetTabs[0];
        LoadSheetMatrix(next.Id);
        _selectedTab = next;
        OnPropertyChanged(nameof(SelectedTab));
        MarkDirty();
    }

    private void AddRow()
    {
        var row = new SpreadsheetRowViewModel(Rows.Count, ColumnCount, OnCellValueChanged);
        Rows.Add(row);
        _rowCount = Rows.Count;
        MarkDirty();
    }

    private void AddColumn()
    {
        PersistActiveSheetToConfig();
        ColumnCount++;
        var sheet = _config.Sheets.FirstOrDefault(s => s.Id == _config.ActiveSheetId);
        if (sheet != null)
            sheet.ColumnCount = ColumnCount;

        // Rebuild rows preserving values
        var values = new string[Rows.Count, ColumnCount];
        for (int r = 0; r < Rows.Count; r++)
        {
            for (int c = 0; c < Rows[r].Cells.Count; c++)
                values[r, c] = Rows[r].Cells[c].Value;
        }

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

        MarkDirty();
    }
}
