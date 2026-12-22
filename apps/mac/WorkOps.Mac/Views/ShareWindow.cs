using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using WinWork.Models;

namespace WorkOps.Mac.Views;

/// <summary>
/// "Save to WorkOps": the one confirmation a shared page or file needs. Shows what will be saved, lets the
/// name and folder be changed, and saves on Return or the Save button.
/// </summary>
public sealed class ShareWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly ShareRequest _request;
    private IReadOnlyList<Link> _folders = [];
    public TextBox NameBox { get; } = new() { Name = "ShareName" };
    public ComboBox FolderBox { get; } = new() { HorizontalAlignment = HorizontalAlignment.Stretch, Name = "ShareFolder" };
    public Link? Saved { get; private set; }
    public const string LastFolderSetting = "Mac.Share.LastFolderId";

    public ShareWindow(MacWorkspace workspace, ShareRequest request)
    {
        _workspace = workspace; _request = request;
        Title = "Save to WorkOps"; Width = 520; SizeToContent = SizeToContent.Height; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        NameBox.Text = request.Name;
        var kind = request.Type switch
        {
            LinkType.WebUrl => "Web page", LinkType.FolderPath => "Folder", LinkType.Application => "App", _ => "File"
        };
        var save = Ui.Button("Save", () => _ = Run(SaveAsync), primary: true);
        var cancel = Ui.Button("Cancel", Close);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; _ = Run(SaveAsync); }
            else if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        };
        Content = Frame("Save to WorkOps", kind + " · " + request.Target,
            Ui.Stack(Ui.Field("Name", NameBox), Ui.Field("Folder", FolderBox)), buttons);
        Opened += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    public async Task LoadAsync()
    {
        _folders = (await _workspace.ReadLibraryAsync()).Where(l => l.Type == LinkType.Folder)
            .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        FolderBox.ItemsSource = new[] { "Top level" }.Concat(_folders.Select(f => f.Name)).ToArray();
        var last = int.TryParse(await _workspace.ReadSettingAsync(LastFolderSetting), out var id) ? id : 0;
        var index = _folders.ToList().FindIndex(f => f.Id == last);
        FolderBox.SelectedIndex = index < 0 ? 0 : index + 1;
    }

    public async Task SaveAsync()
    {
        var name = NameBox.Text?.Trim() ?? "";
        if (name.Length == 0) throw new ArgumentException("Give the item a name.");
        var folder = FolderBox.SelectedIndex > 0 ? _folders[FolderBox.SelectedIndex - 1] : null;
        Saved = await _workspace.SaveLinkAsync(new LinkDraft(0, folder?.Id, name, _request.Type, _request.Target, "", ""));
        await _workspace.SetSettingAsync(LastFolderSetting, folder?.Id.ToString() ?? "");
        Close();
    }
}
