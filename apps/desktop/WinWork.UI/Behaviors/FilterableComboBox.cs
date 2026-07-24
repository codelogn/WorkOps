using System.Windows;
using System.Windows.Controls;
using WinWork.Core.Utils;

namespace WinWork.UI.Behaviors;

/// <summary>
/// Attached behavior that turns an ordinary ComboBox into a type-to-filter /
/// autocomplete picker: the user types into the editable text box and the drop
/// down narrows to items whose display text contains the query (case-insensitive,
/// see <see cref="ComboFilter"/>).
///
/// Filtering is applied through the ComboBox's own <c>Items.Filter</c> and cleared
/// again when the drop down closes, so the underlying (shared) ItemsSource is never
/// left in a filtered state. SelectedItem binding is untouched — if the editor is
/// closed without a valid pick, the text snaps back to the current SelectedItem so
/// free text is never committed.
/// </summary>
public static class FilterableComboBox
{
    public static readonly DependencyProperty EnableProperty =
        DependencyProperty.RegisterAttached(
            "Enable", typeof(bool), typeof(FilterableComboBox),
            new PropertyMetadata(false, OnEnableChanged));

    public static void SetEnable(ComboBox element, bool value) => element.SetValue(EnableProperty, value);
    public static bool GetEnable(ComboBox element) => (bool)element.GetValue(EnableProperty);

    // Keeps the per-instance controller alive for the lifetime of the ComboBox.
    private static readonly DependencyProperty ControllerProperty =
        DependencyProperty.RegisterAttached("Controller", typeof(Controller), typeof(FilterableComboBox));

    private static void OnEnableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ComboBox combo) return;

        if (e.NewValue is true)
        {
            if (combo.GetValue(ControllerProperty) is Controller) return;
            combo.SetValue(ControllerProperty, new Controller(combo));
        }
        else if (combo.GetValue(ControllerProperty) is Controller existing)
        {
            existing.Detach();
            combo.ClearValue(ControllerProperty);
        }
    }

    /// <summary>Per-ComboBox wiring and filter state.</summary>
    private sealed class Controller
    {
        private readonly ComboBox _combo;
        private TextBox? _editBox;
        private bool _suppressFilter;

        public Controller(ComboBox combo)
        {
            _combo = combo;
            _combo.IsEditable = true;
            _combo.IsTextSearchEnabled = false;
            _combo.StaysOpenOnEdit = true;

            if (_combo.IsLoaded)
                HookEditBox();
            else
                _combo.Loaded += OnLoaded;

            _combo.DropDownOpened += OnDropDownOpened;
            _combo.DropDownClosed += OnDropDownClosed;
            _combo.Unloaded += OnUnloaded;
        }

        private void OnLoaded(object? sender, RoutedEventArgs e) => HookEditBox();

        private void HookEditBox()
        {
            // The editable TextBox part only exists once the template is applied.
            _combo.ApplyTemplate();
            if (_editBox == null &&
                _combo.Template?.FindName("PART_EditableTextBox", _combo) is TextBox tb)
            {
                _editBox = tb;
                _editBox.TextChanged += OnTextChanged;
            }
        }

        private void OnTextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_suppressFilter || _editBox == null) return;

            var query = _editBox.Text;
            _combo.Items.Filter = o => ComboFilter.Matches(GetItemText(o), query);

            if (!_combo.IsDropDownOpen)
                _combo.IsDropDownOpen = true;
        }

        // Start each open with the full list; typing narrows it.
        private void OnDropDownOpened(object? sender, EventArgs e) => ClearFilter();

        private void OnDropDownClosed(object? sender, EventArgs e)
        {
            ClearFilter();
            SnapTextToSelection();
        }

        // Selecting from the filtered list drives Text changes we must not treat as a
        // new query; snap the display back to the committed selection.
        private void SnapTextToSelection()
        {
            if (_editBox == null) return;
            _suppressFilter = true;
            _editBox.Text = _combo.SelectedItem != null ? GetItemText(_combo.SelectedItem) : string.Empty;
            _suppressFilter = false;
        }

        private void ClearFilter()
        {
            if (_combo.Items.Filter != null)
                _combo.Items.Filter = null;
        }

        private string GetItemText(object? item)
        {
            if (item == null) return string.Empty;

            var path = _combo.DisplayMemberPath;
            if (!string.IsNullOrEmpty(path))
            {
                var prop = item.GetType().GetProperty(path);
                if (prop != null)
                    return prop.GetValue(item)?.ToString() ?? string.Empty;
            }
            return item.ToString() ?? string.Empty;
        }

        private void OnUnloaded(object? sender, RoutedEventArgs e) => Detach();

        public void Detach()
        {
            _combo.Loaded -= OnLoaded;
            _combo.DropDownOpened -= OnDropDownOpened;
            _combo.DropDownClosed -= OnDropDownClosed;
            _combo.Unloaded -= OnUnloaded;
            if (_editBox != null)
                _editBox.TextChanged -= OnTextChanged;
            ClearFilter();
        }
    }
}
