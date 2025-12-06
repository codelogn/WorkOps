using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WinWork.UI.Utils
{
    public static class TimeMask
    {
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(TimeMask),
            new PropertyMetadata(false, OnIsEnabledChanged));

        public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);
        public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ComboBox combo && (bool)e.NewValue)
            {
                combo.Loaded -= Combo_Loaded;
                combo.Loaded += Combo_Loaded;
            }
            else if (d is TextBox tb && (bool)e.NewValue)
            {
                AttachTextBoxHandlers(tb);
            }
        }

        private static void Combo_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is ComboBox combo)
            {
                var tb = GetEditableTextBox(combo);
                if (tb != null)
                {
                    AttachTextBoxHandlers(tb);
                }
            }
        }

        private static TextBox? GetEditableTextBox(ComboBox combo)
        {
            if (!combo.IsEditable) return null;
            combo.ApplyTemplate();
            return combo.Template.FindName("PART_EditableTextBox", combo) as TextBox;
        }

        private static void AttachTextBoxHandlers(TextBox tb)
        {
            tb.PreviewTextInput -= Tb_PreviewTextInput;
            tb.PreviewTextInput += Tb_PreviewTextInput;
            DataObject.RemovePastingHandler(tb, Tb_OnPaste);
            DataObject.AddPastingHandler(tb, Tb_OnPaste);
            tb.PreviewKeyDown -= Tb_PreviewKeyDown;
            tb.PreviewKeyDown += Tb_PreviewKeyDown;
        }

        private static void Tb_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is TextBox tb)
            {
                // Allow navigation, backspace, delete
                if (e.Key is Key.Back or Key.Delete or Key.Left or Key.Right or Key.Tab)
                    return;
                // Prevent space
                if (e.Key == Key.Space)
                    e.Handled = true;
            }
        }

        private static void Tb_OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(DataFormats.Text))
            {
                var text = e.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
                if (!IsValidTime(text))
                {
                    e.CancelCommand();
                }
            }
            else
            {
                e.CancelCommand();
            }
        }

        private static void Tb_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (sender is not TextBox tb) return;

            var proposed = GetProposedText(tb, e.Text);
            if (!IsPartialTime(proposed))
            {
                e.Handled = true;
                return;
            }

            // Auto-insert colon and pad
            var normalized = NormalizeTime(proposed);
            if (normalized != proposed)
            {
                var caret = tb.CaretIndex;
                tb.Text = normalized;
                tb.CaretIndex = Math.Min(caret + 1, tb.Text.Length);
                e.Handled = true;
            }
        }

        private static string GetProposedText(TextBox tb, string input)
        {
            var text = tb.Text ?? string.Empty;
            var start = tb.SelectionStart;
            var length = tb.SelectionLength;
            if (length > 0)
            {
                text = text.Remove(start, length).Insert(start, input);
            }
            else
            {
                text = text.Insert(tb.CaretIndex, input);
            }
            return text;
        }

        private static bool IsPartialTime(string s)
        {
            // Allow up to 5 chars, digits with optional colon after 2
            if (s.Length > 5) return false;
            int colonCount = 0;
            for (int i = 0; i < s.Length; i++)
            {
                var ch = s[i];
                if (ch == ':')
                {
                    colonCount++;
                    if (colonCount > 1) return false;
                    if (i != 2) return false; // colon must be at position 2
                }
                else if (!char.IsDigit(ch))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsValidTime(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            if (!IsPartialTime(s)) return false;
            if (s.Length != 5 || s[2] != ':') return false;
            if (!int.TryParse(s.Substring(0, 2), out var hh)) return false;
            if (!int.TryParse(s.Substring(3, 2), out var mm)) return false;
            return hh >= 0 && hh <= 23 && mm >= 0 && mm <= 59;
        }

        private static string NormalizeTime(string s)
        {
            // Insert colon at pos 2 when user typed 3-4 digits
            var digits = s.Replace(":", string.Empty);
            if (digits.Length == 3)
            {
                // e.g., 930 -> 09:30
                var hh = digits.Substring(0, 1).PadLeft(2, '0');
                var mm = digits.Substring(1, 2).PadLeft(2, '0');
                return $"{hh}:{mm}";
            }
            if (digits.Length == 4)
            {
                var hh = digits.Substring(0, 2);
                var mm = digits.Substring(2, 2);
                return $"{hh}:{mm}";
            }
            // Ensure colon placement if length >= 3 and colon missing
            if (s.Length >= 3 && !s.Contains(":"))
            {
                var hh = s.Substring(0, Math.Min(2, s.Length));
                var mm = s.Length > 2 ? s.Substring(2) : string.Empty;
                return string.IsNullOrEmpty(mm) ? hh : $"{hh}:{mm}";
            }
            return s;
        }
    }
}