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
                System.Diagnostics.Debug.WriteLine($"BulkTodoWindow: Load error: {ex.Message}");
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
            System.Diagnostics.Debug.WriteLine($"BulkTodoWindow: FocusNameCell error: {ex.Message}");
        }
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
        // Enter on the last row (with content) commits it and spawns a fresh row for rapid entry
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None)
            return;

        if (TodoGrid.CurrentItem is not BulkTodoRowViewModel current)
            return;

        var rows = ViewModel.AllRows;
        bool isLast = rows.Count > 0 && ReferenceEquals(rows[rows.Count - 1], current);
        if (!isLast || string.IsNullOrWhiteSpace(current.Name))
            return; // let default Enter behavior (move down) happen otherwise

        TodoGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        TodoGrid.CommitEdit(DataGridEditingUnit.Row, true);
        ViewModel.AddRow(); // RowAdded → FocusNameCell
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

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        => ToggleMaximize();

    private void CloseButton_Click(object sender, RoutedEventArgs e)
        => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
}
