using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.IO;

namespace WinWork.UI.Utils
{
    public static class TimeMask
    {
        private static void WriteExceptionToFile(string location, Exception ex)
        {
            try
            {
                var exceptionFile = @"C:\Users\RIslam\temp\temp-sub\WinWork\exceptions.txt";
                var exceptionInfo = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] TimeMask Exception at {location}\n" +
                                   $"Message: {ex.Message}\n" +
                                   $"Type: {ex.GetType().FullName}\n" +
                                   $"Stack Trace:\n{ex.StackTrace}\n";
                if (ex.InnerException != null)
                {
                    exceptionInfo += $"Inner Exception:\n" +
                                   $"Message: {ex.InnerException.Message}\n" +
                                   $"Type: {ex.InnerException.GetType().FullName}\n" +
                                   $"Stack Trace:\n{ex.InnerException.StackTrace}\n";
                }
                exceptionInfo += new string('-', 80) + "\n\n";
                File.AppendAllText(exceptionFile, exceptionInfo);
            }
            catch { }
        }

        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(TimeMask),
            new PropertyMetadata(false, OnIsEnabledChanged));

        public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);
        public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            try
            {
                if (d is ComboBox combo && (bool)e.NewValue)
                {
                    combo.Loaded -= Combo_Loaded;
                    combo.Loaded += Combo_Loaded;
                    
                    // Also handle template changes and selection changes that might recreate the text box
                    combo.SelectionChanged -= Combo_SelectionChanged;
                    combo.SelectionChanged += Combo_SelectionChanged;
                    
                    // If already loaded, try to attach immediately
                    if (combo.IsLoaded)
                    {
                        var tb = GetEditableTextBox(combo);
                        if (tb != null)
                        {
                            AttachTextBoxHandlers(tb);
                        }
                    }
                }
                else if (d is TextBox tb && (bool)e.NewValue)
                {
                    AttachTextBoxHandlers(tb);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TimeMask OnIsEnabledChanged error: {ex.Message}");
            }
        }

        private static void Combo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox combo)
            {
                try
                {
                    // Check if combo is still valid and editable
                    if (!combo.IsEditable || !combo.IsLoaded)
                        return;
                    
                    // Delay attachment to allow template to settle
                    combo.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            // Double-check the combo is still valid
                            if (!combo.IsEditable || !combo.IsLoaded)
                                return;
                                
                            var tb = GetEditableTextBox(combo);
                            if (tb != null)
                            {
                                AttachTextBoxHandlers(tb);
                            }
                        }
                        catch (Exception ex)
                        {
                            WriteExceptionToFile("SelectionChanged-Delayed", ex);
                            System.Diagnostics.Debug.WriteLine($"TimeMask SelectionChanged delayed error: {ex.Message}");
                        }
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                }
                catch (Exception ex)
                {
                    WriteExceptionToFile("Combo_Loaded", ex);
                    System.Diagnostics.Debug.WriteLine($"TimeMask error: {ex.Message}");
                }
            }
        }

        private static void Combo_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is ComboBox combo)
            {
                try
                {
                    var tb = GetEditableTextBox(combo);
                    if (tb != null)
                    {
                        AttachTextBoxHandlers(tb);
                    }
                }
                catch (Exception ex)
                {
                    // Log the error but don't crash the application
                    System.Diagnostics.Debug.WriteLine($"TimeMask error: {ex.Message}");
                }
            }
        }

        private static TextBox? GetEditableTextBox(ComboBox combo)
        {
            try
            {
                if (!combo.IsEditable) return null;
                
                // Force template application
                combo.ApplyTemplate();
                combo.UpdateLayout();
                
                // Try multiple possible names for the editable text box
                TextBox? textBox = null;
                
                if (combo.Template != null)
                {
                    textBox = combo.Template.FindName("PART_EditableTextBox", combo) as TextBox;
                    if (textBox == null)
                    {
                        textBox = combo.Template.FindName("ComboTextBox", combo) as TextBox;
                    }
                    if (textBox == null)
                    {
                        textBox = combo.Template.FindName("PART_Text", combo) as TextBox;
                    }
                    if (textBox == null)
                    {
                        textBox = combo.Template.FindName("EditableTextBox", combo) as TextBox;
                    }
                }
                
                // Fallback: try to find any TextBox in the ComboBox's visual tree
                if (textBox == null && combo.IsLoaded)
                {
                    textBox = FindVisualChild<TextBox>(combo);
                }
                
                return textBox;
            }
            catch (Exception ex)
            {
                WriteExceptionToFile("GetEditableTextBox", ex);
                System.Diagnostics.Debug.WriteLine($"TimeMask GetEditableTextBox error: {ex.Message}");
                return null;
            }
        }
        
        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            try
            {
                if (parent == null) return null;
                
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                    if (child is T result)
                        return result;
                    
                    T? childOfChild = FindVisualChild<T>(child);
                    if (childOfChild != null)
                        return childOfChild;
                }
                
                return null;
            }
            catch (Exception ex)
            {
                WriteExceptionToFile("FindVisualChild", ex);
                System.Diagnostics.Debug.WriteLine($"TimeMask FindVisualChild error: {ex.Message}");
                return null;
            }
        }

        private static void AttachTextBoxHandlers(TextBox tb)
        {
            try
            {
                if (tb == null) return;
                
                // Remove existing handlers to prevent duplicates
                tb.PreviewTextInput -= Tb_PreviewTextInput;
                DataObject.RemovePastingHandler(tb, Tb_OnPaste);
                tb.PreviewKeyDown -= Tb_PreviewKeyDown;
                
                // Add handlers
                tb.PreviewTextInput += Tb_PreviewTextInput;
                DataObject.AddPastingHandler(tb, Tb_OnPaste);
                tb.PreviewKeyDown += Tb_PreviewKeyDown;
            }
            catch (Exception ex)
            {
                WriteExceptionToFile("AttachTextBoxHandlers", ex);
                System.Diagnostics.Debug.WriteLine($"TimeMask AttachTextBoxHandlers error: {ex.Message}");
            }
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
            try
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
            catch (Exception ex)
            {
                WriteExceptionToFile("PreviewTextInput", ex);
                System.Diagnostics.Debug.WriteLine($"TimeMask PreviewTextInput error: {ex.Message}");
                // Don't handle the event if there's an error, let it proceed normally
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