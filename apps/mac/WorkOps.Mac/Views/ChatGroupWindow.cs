using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using WinWork.Core.FileSharing;

namespace WorkOps.Mac.Views;

/// <summary>Makes a group of the computer chat, or changes its name and who is in it. The same parts as the Windows window.</summary>
public sealed class ChatGroupWindow : GlassWindow
{
    public TextBox NameBox { get; } = Ui.Input("Name of the group");
    public IReadOnlyList<CheckBox> Computers { get; }
    private readonly Action<string, IReadOnlyCollection<string>> _save;

    public static Task NewAsync(Window owner, ChatModel model) => new ChatGroupWindow(ChatText.NewGroup, "Create", null, model.GroupChoices(null), model.CreateGroup, null).ShowDialog(owner);
    public static Task ChangeAsync(Window owner, ChatModel model, ChatGroup group) =>
        new ChatGroupWindow(ChatText.EditGroup, "Save", group.Name, model.GroupChoices(group), (name, members) => model.ChangeGroup(group, name, members), () => model.LeaveGroup(group)).ShowDialog(owner);

    public ChatGroupWindow(string title, string action, string? name, IReadOnlyList<ChatGroupChoice> choices, Action<string, IReadOnlyCollection<string>> save, Action? leave)
    {
        _save = save; Title = title; Width = 480; Height = Math.Min(640, 330 + 52 * choices.Count); CanResize = false; ShowInTaskbar = false;
        NameBox.Text = name ?? ""; NameBox.MaxLength = 80; AutomationProperties.SetName(NameBox, "Name of the group");
        NameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Computers = choices.Select(choice =>
        {
            var words = new StackPanel { Children = { Ui.Text(choice.Name) } }; if (choice.Note.Length > 0) words.Children.Add(Ui.Text(choice.Note, 12, Ui.Muted));
            var box = new CheckBox { Content = words, IsChecked = choice.In, IsEnabled = choice.CanPick, Tag = choice.Id };
            AutomationProperties.SetName(box, choice.Note.Length > 0 ? $"{choice.Name}, {choice.Note}" : choice.Name);
            return box;
        }).ToArray();
        var list = new StackPanel { Spacing = 6 }; list.Children.AddRange(Computers);
        var page = new DockPanel(); DockPanel.SetDock(NameBox, Dock.Top); NameBox.Margin = new Thickness(0, 0, 0, 14); page.Children.Add(NameBox); page.Children.Add(new ScrollViewer { Content = list });
        var buttons = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 12 };
        void Put(Button button, int column) { Grid.SetColumn(button, column); buttons.Children.Add(button); }
        if (leave != null)
            Put(Ui.Button(ChatText.LeaveGroup, () => _ = Run(async () => { if (await new ConfirmWindow(ChatText.LeaveTitle, ChatText.LeaveHint, "Leave", windowTitle: ChatText.LeaveGroup) { Height = 300 }.ShowDialog<bool>(this)) { leave(); Close(); } })), 0);
        Put(Ui.Button("Cancel", () => Close()), 2); Put(Ui.Button(action, Save, true), 3);
        Content = Frame(title, ChatText.GroupHint, page, buttons);
        if (leave == null && choices.Count(c => c.CanPick) < 2) { Status.Text = ChatText.TooFew; Status.Classes.Add("error"); }
        Opened += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    /// <summary>Closes when it worked, and says why when it didn't.</summary>
    public void Save() => _ = Run(() => { _save(NameBox.Text ?? "", Computers.Where(b => b.IsChecked == true).Select(b => (string)b.Tag!).ToArray()); Close(); return Task.CompletedTask; });
}
