using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinWork.Models;

namespace WorkOps.Mac.Views;

/// <summary>Converts a sparse shared sheet to a dense row matrix (for the shared matrix ops) and back.</summary>
public static class SheetMatrix
{
    public static List<IList<string>> ToMatrix(SpreadsheetSheet sheet)
    {
        var rows = Math.Max(sheet.RowCount, sheet.Cells.Count == 0 ? 0 : sheet.Cells.Max(c => c.R) + 1);
        var cols = Math.Max(sheet.ColumnCount, sheet.Cells.Count == 0 ? 0 : sheet.Cells.Max(c => c.C) + 1);
        var matrix = Enumerable.Range(0, rows).Select(_ => (IList<string>)Enumerable.Repeat("", cols).ToList()).ToList();
        foreach (var cell in sheet.Cells.Where(c => c.R >= 0 && c.C >= 0)) matrix[cell.R][cell.C] = cell.Value ?? "";
        return matrix;
    }

    public static void FromMatrix(SpreadsheetSheet sheet, IList<IList<string>> matrix)
    {
        sheet.RowCount = Math.Max(1, matrix.Count);
        sheet.ColumnCount = Math.Max(1, matrix.Count == 0 ? 1 : matrix.Max(r => r.Count));
        sheet.Cells = [];
        for (var r = 0; r < matrix.Count; r++)
            for (var c = 0; c < matrix[r].Count; c++)
                if (!string.IsNullOrEmpty(matrix[r][c])) sheet.Cells.Add(new SpreadsheetCell { R = r, C = c, Value = matrix[r][c] });
    }
}

/// <summary>
/// Spreadsheet item editor: sheet tabs, a cell grid with arrow/Enter/Tab navigation and the Windows row and
/// column commands (shared <see cref="SpreadsheetMatrixOps"/>), find &amp; replace, CSV import/export. Saves
/// automatically to the same SpreadsheetConfig JSON the Windows grid uses.
/// </summary>
public sealed class SpreadsheetWindow : GlassWindow
{
    public const int MaxRows = 1000, MaxColumns = 100;
    private readonly MacWorkspace _workspace;
    private readonly Link _link;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly Grid _grid = new();
    private readonly TextBlock _where = Ui.Text("", 12, Ui.Muted);
    private readonly TextBox _find = Ui.Input("Find");
    private readonly TextBox _replace = Ui.Input("Replace with");
    private TextBox[,] _cells = new TextBox[0, 0];
    private List<IList<string>> _matrix = [];
    private (int Row, int Col) _active;
    private bool _loading;
    public SpreadsheetConfig Config { get; private set; } = SpreadsheetConfig.CreateDefault();
    public SpreadsheetSheet Sheet => Config.Sheets.FirstOrDefault(s => s.Id == Config.ActiveSheetId) ?? Config.Sheets[0];
    public IReadOnlyList<IList<string>> Matrix => _matrix;

    public SpreadsheetWindow(MacWorkspace workspace, Link link)
    {
        _workspace = workspace; _link = link;
        Title = "WorkOps · " + link.Name; Width = 1100; Height = 720; MinWidth = 640;
        _save.Tick += (_, _) => { _save.Stop(); _ = Run(SaveAsync); };
        Closing += (_, _) => { if (_save.IsEnabled) { _save.Stop(); _ = SaveAsync(); } };
        var toolbar = TodoWindow.Actions(
            Ui.Button("+ Sheet", () => _ = Run(AddSheetAsync)), Ui.Button("Rename sheet", () => _ = Run(RenameSheetAsync)),
            Ui.Button("Delete sheet", () => _ = Run(DeleteSheetAsync)),
            Ui.Button("+ 10 rows", () => Change(m => { for (var i = 0; i < 10 && m.Count < MaxRows; i++) m.Add(Enumerable.Repeat("", Cols(m)).ToList()); })),
            Ui.Button("+ Column", () => Change(m => { if (Cols(m) < MaxColumns) foreach (var row in m) row.Add(""); })),
            Ui.Button("Row ↑", () => Change(m => { if (SpreadsheetMatrixOps.TryMoveRow(m, _active.Row, -1)) _active.Row--; })),
            Ui.Button("Row ↓", () => Change(m => { if (SpreadsheetMatrixOps.TryMoveRow(m, _active.Row, 1)) _active.Row++; })),
            Ui.Button("Col ←", () => Change(m => { if (SpreadsheetMatrixOps.TryMoveColumn(m, _active.Col, -1)) _active.Col--; })),
            Ui.Button("Col →", () => Change(m => { if (SpreadsheetMatrixOps.TryMoveColumn(m, _active.Col, 1)) _active.Col++; })),
            Ui.Button("Duplicate row", () => Change(m => SpreadsheetMatrixOps.TryDuplicateRow(m, _active.Row))),
            Ui.Button("Clear row", () => Change(m => SpreadsheetMatrixOps.TryClearRow(m, _active.Row))),
            Ui.Button("Clear column", () => Change(m => SpreadsheetMatrixOps.TryClearColumn(m, _active.Col))),
            Ui.Button("Sort A→Z", () => Change(m => SpreadsheetMatrixOps.TrySortByColumn(m, _active.Col, true))),
            Ui.Button("Sort Z→A", () => Change(m => SpreadsheetMatrixOps.TrySortByColumn(m, _active.Col, false))),
            Ui.Button("Fill down", () => Change(m => SpreadsheetMatrixOps.TryFillDown(m, _active.Col, _active.Row, LastFilledRow(m, _active.Col)))),
            Ui.Button("Import CSV…", () => _ = Run(ImportCsvAsync)), Ui.Button("Export CSV…", () => _ = Run(ExportCsvAsync)));
        var findBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
        {
            _find, _replace, Ui.Button("Find next", () => FindNext()),
            Ui.Button("Replace all", () => _ = Run(() => { var n = ReplaceAll(_find.Text ?? "", _replace.Text ?? ""); Status.Text = $"Replaced in {n} cell(s)."; return Task.CompletedTask; })),
            _where
        } };
        _find.Width = 180; _replace.Width = 180;
        var scroll = new ScrollViewer { Content = _grid, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var content = new Grid { RowDefinitions = new("Auto,Auto,Auto,*"), RowSpacing = 10 };
        content.Children.Add(toolbar);
        Grid.SetRow(findBar, 1); content.Children.Add(findBar);
        Grid.SetRow(_tabs, 2); content.Children.Add(_tabs);
        Grid.SetRow(scroll, 3); content.Children.Add(scroll);
        Content = Frame(link.Name, "Saved automatically. Arrow keys, Return and Tab move between cells.", content);
    }

    private static int Cols(IList<IList<string>> m) => m.Count == 0 ? 0 : m.Max(r => r.Count);
    private static int LastFilledRow(IList<IList<string>> m, int col)
    {
        for (var r = m.Count - 1; r >= 0; r--) if (col < m[r].Count && !string.IsNullOrEmpty(m[r][col])) return r;
        return m.Count - 1;
    }

    public async Task LoadAsync()
    {
        Config = await _workspace.ReadSpreadsheetAsync(_link.Id);
        if (Config.Sheets.Count == 0) Config = SpreadsheetConfig.CreateDefault();
        if (Config.Sheets.All(s => s.Id != Config.ActiveSheetId)) Config.ActiveSheetId = Config.Sheets[0].Id;
        ShowSheet();
    }

    private void ShowSheet()
    {
        _matrix = SheetMatrix.ToMatrix(Sheet);
        BuildTabs(); BuildGrid();
    }

    private void BuildTabs()
    {
        _tabs.Children.Clear();
        foreach (var sheet in Config.Sheets)
        {
            var button = Ui.Button(sheet.Name, () => { CommitSheet(); Config.ActiveSheetId = sheet.Id; ShowSheet(); ScheduleSave(); });
            if (sheet.Id == Config.ActiveSheetId) button.Classes.Add("accent");
            _tabs.Children.Add(button);
        }
    }

    private void BuildGrid()
    {
        _loading = true;
        _grid.Children.Clear(); _grid.RowDefinitions.Clear(); _grid.ColumnDefinitions.Clear();
        var rows = _matrix.Count; var cols = Cols(_matrix);
        _grid.ColumnDefinitions.Add(new ColumnDefinition(44, GridUnitType.Pixel));
        for (var c = 0; c < cols; c++) _grid.ColumnDefinitions.Add(new ColumnDefinition(120, GridUnitType.Pixel));
        for (var r = 0; r <= rows; r++) _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < cols; c++) Place(Header(SpreadsheetConfig.ColumnLetter(c)), 0, c + 1);
        _cells = new TextBox[rows, cols];
        for (var r = 0; r < rows; r++)
        {
            Place(Header((r + 1).ToString()), r + 1, 0);
            for (var c = 0; c < cols; c++)
            {
                var box = new TextBox { Text = c < _matrix[r].Count ? _matrix[r][c] : "", MinHeight = 26, Padding = new Thickness(6, 3),
                    BorderThickness = new Thickness(0, 0, 1, 1), CornerRadius = new CornerRadius(0), FontSize = 13 };
                box.Classes.Add("cell");
                var (row, col) = (r, c);
                box.GotFocus += (_, _) => { _active = (row, col); _where.Text = SpreadsheetConfig.ColumnLetter(col) + (row + 1); };
                box.TextChanged += (_, _) => { if (_loading) return; EnsureCell(row, col); _matrix[row][col] = box.Text ?? ""; ScheduleSave(); };
                box.AddHandler(KeyDownEvent, (_, e) => OnCellKey(box, row, col, e), Avalonia.Interactivity.RoutingStrategies.Tunnel);
                _cells[r, c] = box;
                Place(box, r + 1, c + 1);
            }
        }
        _loading = false;
    }

    private void EnsureCell(int row, int col) { while (_matrix[row].Count <= col) _matrix[row].Add(""); }
    private static TextBlock Header(string text) => new() { Text = text, FontSize = 11, Foreground = Ui.Muted, Margin = new Thickness(6, 4),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private void Place(Control control, int row, int col) { Grid.SetRow(control, row); Grid.SetColumn(control, col); _grid.Children.Add(control); }

    private void OnCellKey(TextBox box, int row, int col, KeyEventArgs e)
    {
        (int, int)? target = e.Key switch
        {
            Key.Enter when e.KeyModifiers == KeyModifiers.None => (row + 1, col),
            Key.Enter when e.KeyModifiers == KeyModifiers.Shift => (row - 1, col),
            Key.Tab when e.KeyModifiers == KeyModifiers.None => (row, col + 1),
            Key.Tab when e.KeyModifiers == KeyModifiers.Shift => (row, col - 1),
            Key.Up when Edge(box, WinWork.Core.Utils.SpreadsheetNavDirection.Up) => (row - 1, col),
            Key.Down when Edge(box, WinWork.Core.Utils.SpreadsheetNavDirection.Down) => (row + 1, col),
            Key.Left when Edge(box, WinWork.Core.Utils.SpreadsheetNavDirection.Left) => (row, col - 1),
            Key.Right when Edge(box, WinWork.Core.Utils.SpreadsheetNavDirection.Right) => (row, col + 1),
            _ => null
        };
        if (target is not var (r, c)) return;
        e.Handled = true;
        Focus(r, c);
    }

    private static bool Edge(TextBox box, WinWork.Core.Utils.SpreadsheetNavDirection key)
    {
        var text = box.Text ?? "";
        var caret = box.CaretIndex;
        var line = text[..Math.Min(caret, text.Length)].Count(ch => ch == '\n');
        return WinWork.Core.Utils.SpreadsheetArrowNav.Decide(key, caret, Math.Abs(box.SelectionEnd - box.SelectionStart), text.Length,
            line, text.Count(ch => ch == '\n') + 1) != null;
    }

    public void Focus(int row, int col)
    {
        if (row < 0 || col < 0 || row >= _cells.GetLength(0) || col >= _cells.GetLength(1)) return;
        _active = (row, col);
        _cells[row, col].Focus();
    }

    private void Change(Action<List<IList<string>>> operation)
    {
        operation(_matrix);
        BuildGrid(); ScheduleSave();
        Dispatcher.UIThread.Post(() => Focus(_active.Row, _active.Col));
    }

    public int ReplaceAll(string find, string replace)
    {
        var count = SpreadsheetMatrixOps.TryReplaceAll(_matrix, find, replace);
        if (count > 0) { BuildGrid(); ScheduleSave(); }
        return count;
    }

    private void FindNext()
    {
        var term = _find.Text?.Trim();
        if (string.IsNullOrEmpty(term)) return;
        var cols = Cols(_matrix);
        var start = _active.Row * cols + _active.Col + 1;
        for (var i = 0; i < _matrix.Count * cols; i++)
        {
            var index = (start + i) % (_matrix.Count * cols);
            var (r, c) = (index / cols, index % cols);
            if (c < _matrix[r].Count && _matrix[r][c].Contains(term, StringComparison.OrdinalIgnoreCase)) { Focus(r, c); return; }
        }
        Status.Text = "No match on this sheet.";
    }

    private void CommitSheet() => SheetMatrix.FromMatrix(Sheet, _matrix);
    private void ScheduleSave() { _save.Stop(); _save.Start(); }

    public async Task SaveAsync()
    {
        CommitSheet();
        Config.CompactEmptyCells();
        await _workspace.SaveSpreadsheetAsync(_link.Id, Config);
        Status.Text = "Saved " + DateTime.Now.ToString("t");
    }

    private async Task AddSheetAsync()
    {
        CommitSheet();
        var sheet = SpreadsheetConfig.CreateDefaultSheet("Sheet" + (Config.Sheets.Count + 1));
        Config.Sheets.Add(sheet); Config.ActiveSheetId = sheet.Id;
        ShowSheet(); await SaveAsync();
    }

    private async Task RenameSheetAsync()
    {
        var dialog = new InputWindow("Rename sheet", "Enter a new sheet name.", Sheet.Name, "Rename");
        if (await dialog.ShowDialog<string?>(this) is { } name && !string.IsNullOrWhiteSpace(name))
        { Sheet.Name = name.Trim(); BuildTabs(); await SaveAsync(); }
    }

    private async Task DeleteSheetAsync()
    {
        if (Config.Sheets.Count == 1) throw new InvalidOperationException("A spreadsheet keeps at least one sheet.");
        if (!await new ConfirmWindow($"Delete the sheet “{Sheet.Name}”?", "Its cells are deleted. This cannot be undone.").ShowDialog<bool>(this)) return;
        Config.Sheets.Remove(Sheet); Config.ActiveSheetId = Config.Sheets[0].Id;
        ShowSheet(); await SaveAsync();
    }

    private async Task ExportCsvAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            { Title = "Export sheet as CSV", SuggestedFileName = _link.Name + " - " + Sheet.Name + ".csv", DefaultExtension = "csv" });
        if (file?.TryGetLocalPath() is not { } path) return;
        CommitSheet();
        await File.WriteAllTextAsync(path, SpreadsheetExportHelper.ToCsv(Sheet));
        Status.Text = "Exported " + Path.GetFileName(path) + ".";
    }

    private async Task ImportCsvAsync()
    {
        var file = (await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import CSV into this sheet" })).FirstOrDefault();
        if (file?.TryGetLocalPath() is not { } path) return;
        var text = await File.ReadAllTextAsync(path);
        ImportText(text, path.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) || (!text.Contains(',') && text.Contains('\t')));
    }

    /// <summary>Replaces the sheet's cells with CSV/TSV text (capped at 1000 rows × 100 columns).</summary>
    public void ImportText(string text, bool tabs)
    {
        var rows = tabs ? SpreadsheetExportHelper.ParseTsv(text) : SpreadsheetExportHelper.ParseCsv(text);
        if (rows.Count > MaxRows || rows.Any(r => r.Count > MaxColumns))
            throw new ArgumentException($"The file is larger than {MaxRows} rows or {MaxColumns} columns.");
        var cols = Math.Max(SpreadsheetSheet.DefaultColumnCount, rows.Count == 0 ? 0 : rows.Max(r => r.Count));
        _matrix = rows.Select(r => (IList<string>)r.Concat(Enumerable.Repeat("", cols - r.Count)).ToList()).ToList();
        while (_matrix.Count < SpreadsheetSheet.DefaultRowCount) _matrix.Add(Enumerable.Repeat("", cols).ToList());
        BuildGrid(); ScheduleSave();
        Status.Text = $"Imported {rows.Count} rows.";
    }
}
