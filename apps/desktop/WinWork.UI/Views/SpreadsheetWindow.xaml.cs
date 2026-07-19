using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WinWork.Core.Interfaces;
using WinWork.Core.Utils;
using WinWork.Models;
using WinWork.UI.Services;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

public partial class SpreadsheetWindow : Window
{
    private SpreadsheetOpenContext? _pendingNavigation;

    public SpreadsheetViewModel ViewModel => (SpreadsheetViewModel)DataContext;

    public SpreadsheetWindow(ILinkService linkService, Link link, SpreadsheetConfig config)
        : this(new SpreadsheetViewModel(linkService, link, config))
    {
    }

    public SpreadsheetWindow(SpreadsheetViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        WindowTracking.Track(this, "Spreadsheet");

        viewModel.PromptForText = (title, prompt, defaultValue) =>
            ThemedInputDialog.Prompt(this, title, prompt, defaultValue);
        viewModel.ConfirmAction = (title, message) =>
            ThemedConfirmDialog.Confirm(this, title, message);
        viewModel.ShowReplaceDialog = findText =>
            ThemedReplaceDialog.Show(this, findText, (find, replace) => viewModel.ReplaceAllInSheet(find, replace));
        viewModel.PickImportCsvPath = () =>
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import CSV",
                Filter = "CSV files (*.csv)|*.csv|Text files (*.txt)|*.txt|All files (*.*)|*.*"
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        };

        viewModel.ColumnsChanged += (_, _) => RebuildColumns();
        viewModel.NavigateToCellRequested += (_, ctx) => SelectAndScrollToCell(ctx);
        viewModel.FocusFindRequested += (_, _) => FocusFindBox();
        viewModel.ExportRequested += (_, req) => HandleExport(req);
        viewModel.PropertyChanged += ViewModel_PropertyChanged;

        Closing += async (s, e) =>
        {
            try
            {
                SheetGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                SheetGrid.CommitEdit(DataGridEditingUnit.Row, true);
                await viewModel.FlushAsync();
            }
            catch { }
        };

        Loaded += (s, e) =>
        {
            try
            {
                ApplyConsistentStyling();
                RebuildColumns();
                UpdateRibbonVisibility();
                if (_pendingNavigation != null)
                {
                    var nav = _pendingNavigation;
                    _pendingNavigation = null;
                    Dispatcher.BeginInvoke(new Action(() => SelectAndScrollToCell(nav)), DispatcherPriority.Loaded);
                }
            }
            catch { }
        };
    }

    /// <summary>Switch sheet (if needed) and scroll/select the matching cell after load.</summary>
    public void NavigateToCell(SpreadsheetOpenContext context)
    {
        if (context == null) return;
        if (!IsLoaded)
        {
            _pendingNavigation = context;
            return;
        }

        ViewModel.NavigateToCell(context);
    }

    private void ApplyConsistentStyling()
    {
        try
        {
            var settingsService =
                (Application.Current as App)?.Services?
                    .GetService(typeof(WinWork.Core.Services.ISettingsService)) as WinWork.Core.Services.ISettingsService
                ?? (Application.Current.MainWindow as MainWindow)?.ViewModel?.SettingsService;

            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SpreadsheetViewModel.ActiveRibbonTab) ||
            e.PropertyName == nameof(SpreadsheetViewModel.IsHomeRibbon) ||
            e.PropertyName == nameof(SpreadsheetViewModel.IsInsertRibbon) ||
            e.PropertyName == nameof(SpreadsheetViewModel.IsDataRibbon))
        {
            UpdateRibbonVisibility();
        }
    }

    private void RibbonTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tab })
            ViewModel.SelectRibbonTabCommand.Execute(tab);
        UpdateRibbonVisibility();
    }

    private void UpdateRibbonVisibility()
    {
        var tab = ViewModel.ActiveRibbonTab;
        HomeRibbon.Visibility = tab == "Home" ? Visibility.Visible : Visibility.Collapsed;
        InsertRibbon.Visibility = tab == "Insert" ? Visibility.Visible : Visibility.Collapsed;
        DataRibbon.Visibility = tab == "Data" ? Visibility.Visible : Visibility.Collapsed;

        HomeRibbonTabBtn.Style = (Style)FindResource(tab == "Home" ? "RibbonTabActiveBtnStyle" : "RibbonTabBtnStyle");
        InsertRibbonTabBtn.Style = (Style)FindResource(tab == "Insert" ? "RibbonTabActiveBtnStyle" : "RibbonTabBtnStyle");
        DataRibbonTabBtn.Style = (Style)FindResource(tab == "Data" ? "RibbonTabActiveBtnStyle" : "RibbonTabBtnStyle");
    }

    private void FocusFindBox()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            ViewModel.SelectRibbonTabCommand.Execute("Home");
            UpdateRibbonVisibility();
            FindTextBox.Focus();
            FindTextBox.SelectAll();
        }), DispatcherPriority.Input);
    }

    private void RebuildColumns()
    {
        SheetGrid.Columns.Clear();
        var colCount = ViewModel.ColumnCount;
        var headerMenu = (ContextMenu)FindResource("ColumnHeaderContextMenu");
        var cellTextBoxStyle = (Style)FindResource("CellTextBoxStyle");
        var cellTextBlockStyle = (Style)FindResource("CellTextBlockStyle");

        for (int c = 0; c < colCount; c++)
        {
            var colIndex = c;
            var letter = SpreadsheetViewModel.ColumnLetter(c);
            var filtered = ViewModel.IsColumnFiltered(c);

            var headerPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            headerPanel.Children.Add(new TextBlock
            {
                Text = letter,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            });
            var filterBtn = new Button
            {
                Content = filtered ? "▼" : "▽",
                ToolTip = "Filter column",
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(0),
                FontSize = 10,
                Cursor = Cursors.Hand,
                Background = filtered ? new SolidColorBrush(Color.FromArgb(0x88, 0x5B, 0x9B, 0xD5)) : Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Tag = colIndex
            };
            filterBtn.Click += FilterHeaderButton_Click;
            headerPanel.Children.Add(filterBtn);

            var binding = new Binding($"Cells[{colIndex}].Value")
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            };

            var displayFactory = new FrameworkElementFactory(typeof(TextBlock));
            displayFactory.SetBinding(TextBlock.TextProperty, binding);
            displayFactory.SetValue(TextBlock.StyleProperty, cellTextBlockStyle);
            displayFactory.SetValue(TextBlock.ForegroundProperty, Brushes.White);

            var editFactory = new FrameworkElementFactory(typeof(TextBox));
            editFactory.SetBinding(TextBox.TextProperty, binding);
            editFactory.SetValue(TextBox.StyleProperty, cellTextBoxStyle);

            var column = new DataGridTemplateColumn
            {
                Header = headerPanel,
                Width = new DataGridLength(110),
                MinWidth = 50,
                CellTemplate = new DataTemplate { VisualTree = displayFactory },
                CellEditingTemplate = new DataTemplate { VisualTree = editFactory }
            };

            // Attach header context menu via a wrapper that sets ContextCol on open
            var headerBorder = new Border
            {
                Child = headerPanel,
                Background = Brushes.Transparent,
                ContextMenu = headerMenu,
                Tag = colIndex
            };
            headerBorder.ContextMenuOpening += ColumnHeader_ContextMenuOpening;
            column.Header = headerBorder;

            SheetGrid.Columns.Add(column);
        }
    }

    private void ColumnHeader_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int colIndex })
            ViewModel.ContextCol = colIndex;
    }

    private static readonly Dictionary<Key, SpreadsheetNavDirection> ArrowKeyMap = new()
    {
        [Key.Left] = SpreadsheetNavDirection.Left,
        [Key.Right] = SpreadsheetNavDirection.Right,
        [Key.Up] = SpreadsheetNavDirection.Up,
        [Key.Down] = SpreadsheetNavDirection.Down,
    };

    private void CellEditor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (ArrowKeyMap.TryGetValue(e.Key, out var direction) && sender is TextBox editor)
        {
            if (editor.LineCount <= 0) editor.UpdateLayout();
            var caretLine = editor.GetLineIndexFromCharacterIndex(editor.CaretIndex);
            var lineCount = Math.Max(1, editor.LineCount);

            var move = SpreadsheetArrowNav.Decide(
                direction,
                editor.CaretIndex,
                editor.SelectionLength,
                editor.Text.Length,
                caretLine,
                lineCount);

            if (move.HasValue)
            {
                try
                {
                    SheetGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                }
                catch { }

                var (rowDelta, colDelta) = move.Value switch
                {
                    SpreadsheetNavDirection.Left => (0, -1),
                    SpreadsheetNavDirection.Right => (0, 1),
                    SpreadsheetNavDirection.Up => (-1, 0),
                    SpreadsheetNavDirection.Down => (1, 0),
                    _ => (0, 0)
                };
                MoveCurrentCell(rowDelta, colDelta);
                e.Handled = true;
            }
            return;
        }

        if (e.Key != Key.Enter) return;

        if ((Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) == System.Windows.Input.ModifierKeys.Shift)
        {
            // Insert newline; do not commit
            if (sender is TextBox tb)
            {
                var caret = tb.CaretIndex;
                tb.Text = tb.Text.Insert(caret, Environment.NewLine);
                tb.CaretIndex = caret + Environment.NewLine.Length;
            }
            e.Handled = true;
            return;
        }

        // Enter commits and lets DataGrid move down
        try
        {
            SheetGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        }
        catch { }
    }

    private void MoveCurrentCell(int rowDelta, int colDelta)
    {
        if (!SheetGrid.CurrentCell.IsValid) return;

        var items = SheetGrid.Items;
        var currentIndex = items.IndexOf(SheetGrid.CurrentCell.Item);
        if (currentIndex < 0) return;

        var currentColIndex = SheetGrid.CurrentCell.Column?.DisplayIndex ?? 0;
        var newIndex = Math.Clamp(currentIndex + rowDelta, 0, items.Count - 1);
        var newColIndex = Math.Clamp(currentColIndex + colDelta, 0, SheetGrid.Columns.Count - 1);
        if (newIndex == currentIndex && newColIndex == currentColIndex) return;

        var newItem = items[newIndex];
        var newColumn = SheetGrid.Columns[newColIndex];

        SheetGrid.ScrollIntoView(newItem);
        SheetGrid.CurrentCell = new DataGridCellInfo(newItem, newColumn);
        SheetGrid.SelectedCells.Clear();
        SheetGrid.SelectedCells.Add(SheetGrid.CurrentCell);
        SheetGrid.Focus();
    }

    private void FilterHeaderButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int colIndex })
        {
            ViewModel.OpenColumnFilter(colIndex);
            e.Handled = true;
        }
    }

    private void FilterPopup_Closed(object? sender, EventArgs e)
    {
        if (ViewModel.IsFilterPopupOpen)
            ViewModel.CloseColumnFilter();
    }

    private void HandleExport(SpreadsheetExportRequest request)
    {
        try
        {
            var config = ViewModel.GetConfigForExport();
            var baseName = SanitizeFileName(ViewModel.Link.Name ?? "Spreadsheet");

            switch (request.Kind)
            {
                case SpreadsheetExportKind.Csv:
                {
                    var dlg = new SaveFileDialog
                    {
                        Title = request.AllSheets ? "Export all sheets as CSV" : "Export sheet as CSV",
                        Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                        FileName = request.AllSheets ? $"{baseName}-all.csv" : $"{baseName}.csv"
                    };
                    if (dlg.ShowDialog(this) != true) return;

                    var csv = request.AllSheets
                        ? SpreadsheetExportHelper.ToCsvAllSheets(config)
                        : SpreadsheetExportHelper.ToCsv(
                            config.Sheets.FirstOrDefault(s => s.Id == config.ActiveSheetId)
                            ?? config.Sheets[0]);
                    File.WriteAllText(dlg.FileName, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                    ViewModel.NotifyExportComplete(dlg.FileName);
                    break;
                }
                case SpreadsheetExportKind.Xlsx:
                {
                    var dlg = new SaveFileDialog
                    {
                        Title = "Export workbook as Excel",
                        Filter = "Excel workbook (*.xlsx)|*.xlsx|All files (*.*)|*.*",
                        FileName = $"{baseName}.xlsx"
                    };
                    if (dlg.ShowDialog(this) != true) return;
                    SpreadsheetFileExport.ExportXlsx(config, dlg.FileName);
                    ViewModel.NotifyExportComplete(dlg.FileName);
                    break;
                }
                case SpreadsheetExportKind.Pdf:
                {
                    var dlg = new SaveFileDialog
                    {
                        Title = request.AllSheets ? "Export all sheets as PDF" : "Export sheet as PDF",
                        Filter = "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*",
                        FileName = request.AllSheets ? $"{baseName}-all.pdf" : $"{baseName}.pdf"
                    };
                    if (dlg.ShowDialog(this) != true) return;
                    SpreadsheetFileExport.ExportPdf(config, dlg.FileName, request.AllSheets);
                    ViewModel.NotifyExportComplete(dlg.FileName);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            ViewModel.NotifyExportFailed(ex.Message);
            ThemedConfirmDialog.Confirm(this, "Export failed", ex.Message, "OK", "Dismiss");
        }
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "Spreadsheet" : name.Trim();
    }

    private void SelectAndScrollToCell(SpreadsheetOpenContext context)
    {
        try
        {
            if (context.Row < 0 || context.Row >= ViewModel.Rows.Count) return;
            if (context.Col < 0 || context.Col >= SheetGrid.Columns.Count) return;

            var rowVm = ViewModel.Rows[context.Row];
            SheetGrid.ScrollIntoView(rowVm);
            SheetGrid.CurrentCell = new DataGridCellInfo(rowVm, SheetGrid.Columns[context.Col]);
            SheetGrid.SelectedCells.Clear();
            SheetGrid.SelectedCells.Add(SheetGrid.CurrentCell);
            ViewModel.ContextRow = context.Row;
            ViewModel.ContextCol = context.Col;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (SheetGrid.CurrentCell.IsValid)
                        SheetGrid.BeginEdit();
                }
                catch { }
            }), DispatcherPriority.Background);
        }
        catch { }
    }

    private void SheetGrid_LoadingRow(object? sender, DataGridRowEventArgs e)
    {
        if (e.Row.Item is SpreadsheetRowViewModel row)
            e.Row.Header = row.RowNumber;
    }

    private void SheetGrid_CurrentCellChanged(object? sender, EventArgs e)
    {
        UpdateContextFromCurrentCell();
        RefreshSelectionStats();
        if (SheetGrid.CurrentCell.IsValid)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (!SheetGrid.IsReadOnly && SheetGrid.CurrentCell.IsValid)
                        SheetGrid.BeginEdit();
                }
                catch { }
            }), DispatcherPriority.Background);
        }
    }

    private void SheetGrid_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e) =>
        RefreshSelectionStats();

    private void RefreshSelectionStats()
    {
        try
        {
            var values = new List<string?>();
            if (SheetGrid.SelectedCells.Count > 1)
            {
                foreach (var cellInfo in SheetGrid.SelectedCells)
                {
                    if (cellInfo.Item is SpreadsheetRowViewModel row)
                    {
                        var col = cellInfo.Column?.DisplayIndex ?? -1;
                        if (col >= 0 && col < row.Cells.Count)
                            values.Add(row.Cells[col].Value);
                    }
                }
            }
            else
            {
                // Single cell / none: stats for the active column
                var col = ViewModel.ContextCol;
                if (col >= 0)
                {
                    foreach (var row in ViewModel.Rows)
                    {
                        if (col < row.Cells.Count)
                            values.Add(row.Cells[col].Value);
                    }
                }
            }

            ViewModel.UpdateSelectionStats(values);
        }
        catch { }
    }

    private void SheetGrid_BeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        ViewModel.BeginCellEditSnapshot();
    }

    private void SheetGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        ViewModel.EndCellEditSnapshot();
    }

    private void SheetGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var cell = FindVisualParent<DataGridCell>(e.OriginalSource as DependencyObject);
        if (cell?.DataContext is SpreadsheetRowViewModel row)
        {
            var colIndex = cell.Column?.DisplayIndex ?? -1;
            if (colIndex >= 0)
            {
                ViewModel.ContextRow = row.RowIndex;
                ViewModel.ContextCol = colIndex;
                SheetGrid.CurrentCell = new DataGridCellInfo(row, cell.Column);
                SheetGrid.SelectedCells.Clear();
                SheetGrid.SelectedCells.Add(SheetGrid.CurrentCell);
            }
        }
    }

    private void UpdateContextFromCurrentCell()
    {
        if (!SheetGrid.CurrentCell.IsValid) return;
        if (SheetGrid.CurrentCell.Item is SpreadsheetRowViewModel row)
        {
            ViewModel.ContextRow = row.RowIndex;
            ViewModel.ContextCol = SheetGrid.CurrentCell.Column?.DisplayIndex ?? ViewModel.ContextCol;
        }
    }

    private void SheetGrid_PreparingCellForEdit(object? sender, DataGridPreparingCellForEditEventArgs e)
    {
        if (e.EditingElement is TextBox textBox)
        {
            textBox.Focus();
            textBox.SelectAll();
            textBox.PreviewKeyDown -= CellEditor_PreviewKeyDown;
            textBox.PreviewKeyDown += CellEditor_PreviewKeyDown;
        }
        else
        {
            var textBoxChild = FindVisualChild<TextBox>(e.EditingElement);
            if (textBoxChild != null)
            {
                textBoxChild.Focus();
                textBoxChild.SelectAll();
                textBoxChild.PreviewKeyDown -= CellEditor_PreviewKeyDown;
                textBoxChild.PreviewKeyDown += CellEditor_PreviewKeyDown;
            }
        }
    }

    private void SheetTab_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ViewModel.RenameSheetCommand.Execute(null);
        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var ctrl = (mods & System.Windows.Input.ModifierKeys.Control) == System.Windows.Input.ModifierKeys.Control;
        var shift = (mods & System.Windows.Input.ModifierKeys.Shift) == System.Windows.Input.ModifierKeys.Shift;

        // Don't intercept when typing in Find box (except Escape handled there)
        if (Keyboard.FocusedElement is TextBox tb && tb == FindTextBox)
        {
            if (ctrl && e.Key == Key.F)
            {
                e.Handled = true;
            }
            return;
        }

        if (ctrl && e.Key == Key.F)
        {
            ViewModel.FocusFindCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.H)
        {
            ViewModel.ReplaceCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.Z)
        {
            ViewModel.UndoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.Y)
        {
            ViewModel.RedoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.D)
        {
            ViewModel.FillDownCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.R)
        {
            ViewModel.FillRightCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.Home)
        {
            NavigateHome();
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.S)
        {
            if (ViewModel.SaveCommand.CanExecute(null))
                ViewModel.SaveCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Shift+Space = select row; Ctrl+Space = select column
        if (shift && !ctrl && e.Key == Key.Space)
        {
            SelectCurrentRow();
            e.Handled = true;
            return;
        }

        if (ctrl && !shift && e.Key == Key.Space)
        {
            SelectCurrentColumn();
            e.Handled = true;
        }
    }

    private void NavigateHome()
    {
        if (ViewModel.Rows.Count == 0 || SheetGrid.Columns.Count == 0) return;
        var row = ViewModel.Rows[0];
        SheetGrid.SelectedCells.Clear();
        SheetGrid.CurrentCell = new DataGridCellInfo(row, SheetGrid.Columns[0]);
        SheetGrid.SelectedCells.Add(SheetGrid.CurrentCell);
        SheetGrid.ScrollIntoView(row, SheetGrid.Columns[0]);
        ViewModel.ContextRow = 0;
        ViewModel.ContextCol = 0;
        RefreshSelectionStats();
    }

    private void SelectCurrentRow()
    {
        UpdateContextFromCurrentCell();
        if (ViewModel.ContextRow < 0 || ViewModel.ContextRow >= ViewModel.Rows.Count) return;
        var row = ViewModel.Rows[ViewModel.ContextRow];
        SheetGrid.SelectedCells.Clear();
        foreach (var col in SheetGrid.Columns)
            SheetGrid.SelectedCells.Add(new DataGridCellInfo(row, col));
        RefreshSelectionStats();
    }

    private void SelectCurrentColumn()
    {
        UpdateContextFromCurrentCell();
        var colIndex = ViewModel.ContextCol;
        if (colIndex < 0 || colIndex >= SheetGrid.Columns.Count) return;
        var column = SheetGrid.Columns[colIndex];
        SheetGrid.SelectedCells.Clear();
        foreach (var row in ViewModel.Rows)
            SheetGrid.SelectedCells.Add(new DataGridCellInfo(row, column));
        RefreshSelectionStats();
    }

    private void FindTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if ((Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) == System.Windows.Input.ModifierKeys.Shift)
                ViewModel.FindPreviousCommand.Execute(null);
            else
                ViewModel.FindNextCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            FindTextBox.Text = string.Empty;
            ViewModel.FindText = string.Empty;
            SheetGrid.Focus();
            e.Handled = true;
        }
    }

    private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent == null) return null;
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed) return typed;
            var result = FindVisualChild<T>(child);
            if (result != null) return result;
        }
        return null;
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T typed) return typed;
            child = VisualTreeHelper.GetParent(child);
        }
        return null;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            ToggleMaximize();
        else
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void HelpButton_Click(object sender, RoutedEventArgs e) =>
        WinWork.UI.Help.HelpLauncher.Show("spreadsheet");

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
