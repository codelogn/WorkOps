using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.FileSharing;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

/// <summary>Makes a group of the computer chat, or changes its name and who is in it. The same parts as the Mac window.</summary>
public sealed class ChatGroupWindow : Window
{
    private readonly TextBox _name = new() { FontSize = 14, Padding = new Thickness(8, 7, 8, 7), Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = ThemedFrame.Brush("#665B9BD5"), MaxLength = 80 };
    private readonly StackPanel _computers = new();
    private readonly TextBlock _message = Words("", 13, "#FF8278");

    public static void New(Window owner, ChatModel model) => new ChatGroupWindow(owner, ChatText.NewGroup, "Create", null, model.GroupChoices(null), model.CreateGroup, null).ShowDialog();
    public static void Change(Window owner, ChatModel model, ChatGroup group) =>
        new ChatGroupWindow(owner, ChatText.EditGroup, "Save", group.Name, model.GroupChoices(group), (name, members) => model.ChangeGroup(group, name, members), () => model.LeaveGroup(group)).ShowDialog();

    private ChatGroupWindow(Window owner, string title, string action, string? name, IReadOnlyList<ChatGroupChoice> choices, Action<string, IReadOnlyCollection<string>> save, Action? leave)
    {
        Owner = owner; Title = title; Width = 440; SizeToContent = SizeToContent.Height; MaxHeight = 640; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontSize = 14;
        _name.Text = name ?? ""; _name.SetResourceReference(BackgroundProperty, "FormFieldBackgroundBrush"); AutomationProperties.SetName(_name, "Name of the group");
        foreach (var choice in choices)
        {
            var words = new StackPanel(); words.Children.Add(Words(choice.Name, 14)); if (choice.Note.Length > 0) words.Children.Add(Words(choice.Note, 12, "#CCFFFFFF"));
            var box = new CheckBox { Content = words, IsChecked = choice.In, IsEnabled = choice.CanPick, Tag = choice.Id, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 10), VerticalContentAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(box, choice.Note.Length > 0 ? $"{choice.Name}, {choice.Note}" : choice.Name); _computers.Children.Add(box);
        }
        void Do(Action act) { try { act(); Close(); } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.IO.IOException) { Say(ex.Message); } }

        var ok = Press(action, "SuccessButtonStyle", () => Do(() => save(_name.Text, _computers.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag).ToArray()))); ok.IsDefault = true;
        var cancel = Press("Cancel", "ModernButtonStyle", Close); cancel.IsCancel = true;
        var buttons = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var button in new[] { ok, cancel }) { button.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(button, Dock.Right); buttons.Children.Add(button); }
        if (leave != null)
            buttons.Children.Add(Press(ChatText.LeaveGroup, "ModernButtonStyle", () => { if (ThemedConfirmDialog.Confirm(this, ChatText.LeaveTitle, ChatText.LeaveHint, "Leave", "Cancel")) Do(leave); }));
        var page = new DockPanel { Margin = new Thickness(20, 16, 20, 16) };
        void Top(UIElement part) { DockPanel.SetDock(part, Dock.Top); page.Children.Add(part); }
        Top(Words("Name", 13, "#CCFFFFFF")); Top(_name);
        var hint = Words(ChatText.GroupHint, 13, "#CCFFFFFF"); hint.Margin = new Thickness(0, 14, 0, 12); Top(hint);
        DockPanel.SetDock(buttons, Dock.Bottom); page.Children.Add(buttons); DockPanel.SetDock(_message, Dock.Bottom); page.Children.Add(_message);
        page.Children.Add(new ScrollViewer { Content = _computers, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Say(leave == null && choices.Count(c => c.CanPick) < 2 ? ChatText.TooFew : "");
        ThemedFrame.Apply(this, title, page, key: null);
        Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
    }

    private void Say(string text) { _message.Text = text; _message.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
    private static TextBlock Words(string text, double size, string color = "#FFFFFFFF") => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = ThemedFrame.Brush(color), Margin = new Thickness(0, 0, 0, 4) };
    private static Button Press(string label, string style, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(14, 8, 14, 8) };
        if (Application.Current?.TryFindResource(style) is Style found) button.Style = found;
        button.Click += (_, _) => action();
        return button;
    }
}
