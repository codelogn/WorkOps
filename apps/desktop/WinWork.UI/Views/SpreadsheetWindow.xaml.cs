using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinWork.Core.Interfaces;
using WinWork.Models;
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

        viewModel.ColumnsChanged += (_, _) => RebuildColumns();
        viewModel.NavigateToCellRequested += (_, ctx) => SelectAndScrollToCell(ctx);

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

    private void RebuildColumns()
    {
        SheetGrid.Columns.Clear();
        var colCount = ViewModel.ColumnCount;
        for (int c = 0; c < colCount; c++)
        {
            var colIndex = c;
            var letter = SpreadsheetViewModel.ColumnLetter(c);
            var filtered = ViewModel.IsColumnFiltered(c);
            var binding = new Binding($"Cells[{colIndex}].Value")
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            };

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

            var column = new DataGridTextColumn
            {
                Header = headerPanel,
                Binding = binding,
                Width = new DataGridLength(90),
                MinWidth = 50,
                EditingElementStyle = (Style)FindResource("CellTextBoxStyle")
            };
            SheetGrid.Columns.Add(column);
        }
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

    private void SheetGrid_BeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        // Allow edit
    }

    private void SheetGrid_PreparingCellForEdit(object? sender, DataGridPreparingCellForEditEventArgs e)
    {
        if (e.EditingElement is TextBox textBox)
        {
            textBox.Focus();
            textBox.SelectAll();
        }
        else
        {
            var textBoxChild = FindVisualChild<TextBox>(e.EditingElement);
            textBoxChild?.Focus();
            textBoxChild?.SelectAll();
        }
    }

    private void SheetTab_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ViewModel.RenameSheetCommand.Execute(null);
        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == System.Windows.Input.ModifierKeys.Control)
        {
            ViewModel.ShowFindCommand.Execute(null);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                FindTextBox.Focus();
                FindTextBox.SelectAll();
            }), DispatcherPriority.Input);
            e.Handled = true;
        }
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
            ViewModel.HideFindCommand.Execute(null);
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
