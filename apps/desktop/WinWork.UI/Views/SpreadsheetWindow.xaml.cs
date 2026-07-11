using System;
using System.Windows;
using System.Windows.Controls;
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
            }
            catch { }
        };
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
            var binding = new Binding($"Cells[{colIndex}].Value")
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            };

            var column = new DataGridTextColumn
            {
                Header = letter,
                Binding = binding,
                Width = new DataGridLength(90),
                MinWidth = 50,
                EditingElementStyle = (Style)FindResource("CellTextBoxStyle")
            };
            SheetGrid.Columns.Add(column);
        }
    }

    private void SheetGrid_LoadingRow(object? sender, DataGridRowEventArgs e)
    {
        if (e.Row.Item is SpreadsheetRowViewModel row)
            e.Row.Header = row.RowNumber;
    }

    private void SheetGrid_CurrentCellChanged(object? sender, EventArgs e)
    {
        // Single-click edit: begin edit when the current cell changes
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

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            ToggleMaximize();
        else
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
