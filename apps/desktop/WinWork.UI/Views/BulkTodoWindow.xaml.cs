using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

public partial class BulkTodoWindow : Window
{
    public BulkTodoViewModel ViewModel => (BulkTodoViewModel)DataContext;

    public BulkTodoWindow(BulkTodoViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        WindowTracking.Track(this, "BulkTodo");

        // Auto-focus newly added rows for Excel-like rapid entry
        viewModel.RowAdded += OnRowAdded;

        // Flush the row currently being edited when the window closes
        Closing += (s, e) =>
        {
            TodoGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            TodoGrid.CommitEdit(DataGridEditingUnit.Row, true);
        };

        Loaded += async (s, e) =>
        {
            try
            {
                ApplyConsistentStyling();
                await viewModel.LoadAsync();
            }
            catch (Exception ex)
            {
            }
        };
    }

    private void ApplyConsistentStyling()
    {
        try
        {
            // Resolve the settings service from the DI container first (reliable regardless of
            // which window is currently Application.Current.MainWindow), then fall back to the
            // main window's view model. Without this, the configured background color was never
            // applied and the desktop wallpaper bled through.
            var settingsService =
                (Application.Current as App)?.Services?
                    .GetService(typeof(WinWork.Core.Services.ISettingsService)) as WinWork.Core.Services.ISettingsService
                ?? (Application.Current.MainWindow as MainWindow)?.ViewModel?.SettingsService;

            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }

    // ── Excel-like row entry ────────────────────────────────────────────────

    private void OnRowAdded(object? sender, BulkTodoRowViewModel row)
    {
        // Defer until the new container is realized, then drop straight into the Name cell
        Dispatcher.BeginInvoke(new Action(() => FocusNameCell(row)), DispatcherPriority.Background);
    }

    private void FocusNameCell(BulkTodoRowViewModel row)
    {
        try
        {
            TodoGrid.SelectedItem = row;
            TodoGrid.ScrollIntoView(row);

            var nameColumn = TodoGrid.Columns.Count > 0 ? TodoGrid.Columns[0] : null;
            if (nameColumn == null) return;

            TodoGrid.CurrentCell = new DataGridCellInfo(row, nameColumn);
            TodoGrid.BeginEdit();

            // Focus the TextBox inside the editing template so the user can type immediately
            var cell = GetCell(row, nameColumn);
            if (cell != null)
            {
                var textBox = FindVisualChild<TextBox>(cell);
                if (textBox != null)
                {
                    textBox.Focus();
                    textBox.SelectAll();
                    return;
                }
            }

            // Fallback: at least give the grid focus
            TodoGrid.Focus();
        }
        catch (Exception ex)
        {
        }
    }

    /// <summary>
    /// Single-click to begin editing (Excel-style) — skip header/filter chrome and delete buttons.
    /// </summary>
    private void TodoGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        // Don't steal clicks from filter boxes, combos, or the delete button
        if (FindAncestor<TextBox>(source) != null && FindAncestor<DataGridCell>(source) == null)
            return;
        if (FindAncestor<ComboBox>(source) != null && FindAncestor<DataGridCell>(source) == null)
            return;
        if (FindAncestor<Button>(source) != null)
            return;
        if (FindAncestor<DataGridColumnHeader>(source) != null)
            return;

        var cell = FindAncestor<DataGridCell>(source);
        if (cell == null || cell.IsEditing || cell.IsReadOnly)
            return;

        // Delete column has no editing template
        if (cell.Column is DataGridTemplateColumn templateCol &&
            templateCol.CellEditingTemplate == null)
            return;

        if (!cell.IsFocused)
            cell.Focus();

        TodoGrid.CurrentCell = new DataGridCellInfo(cell);
        TodoGrid.BeginEdit();
    }

    // ── Bulk-selection checkboxes ───────────────────────────────────────────
    // WPF's DataGrid does not reliably push a TemplateColumn CheckBox's TwoWay
    // binding back to the row when the container is virtualized/recycled, so the
    // row/header selection state is set explicitly here instead of relying solely
    // on the binding's write-back.

    private void RowSelectCheckBox_CheckedChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb && cb.DataContext is BulkTodoRowViewModel row)
            row.IsSelected = cb.IsChecked == true;
    }

    private void SelectAllCheckBox_CheckedChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb)
            ViewModel.IsAllSelected = cb.IsChecked == true;
    }

    private void TodoGrid_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit) return;
        if (e.Row.Item is not BulkTodoRowViewModel row) return;

        // Defer so the committed value is pushed onto the row VM before we persist
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            await ViewModel.SaveRowAsync(row);
        }), DispatcherPriority.Background);
    }

    private void TodoGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Enter on a filled row commits and moves to the next blank (or creates one)
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None)
            return;

        if (TodoGrid.CurrentItem is not BulkTodoRowViewModel current)
            return;

        if (string.IsNullOrWhiteSpace(current.Name))
            return; // let default Enter behavior happen on blank rows

        TodoGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        TodoGrid.CommitEdit(DataGridEditingUnit.Row, true);
        ViewModel.EnsureBlankRows();
        ViewModel.AddRow(); // focuses first blank / newly added blank
        e.Handled = true;
    }

    // ── Visual tree helpers ───────────────────────────────────────────────

    private DataGridCell? GetCell(object item, DataGridColumn column)
    {
        var row = TodoGrid.ItemContainerGenerator.ContainerFromItem(item) as DataGridRow;
        if (row == null) return null;

        var presenter = FindVisualChild<DataGridCellsPresenter>(row);
        if (presenter == null) return null;

        return presenter.ItemContainerGenerator
            .ContainerFromIndex(column.DisplayIndex) as DataGridCell;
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

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    // ── Title bar / window chrome ─────────────────────────────────────────

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            ToggleMaximize();
        else
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void HelpButton_Click(object sender, RoutedEventArgs e)
        => WinWork.UI.Help.HelpLauncher.Show("todo-list");

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        => ToggleMaximize();

    private void CloseButton_Click(object sender, RoutedEventArgs e)
        => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
}
