using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

/// <summary>
/// Add / edit form for every item type the Mac app supports, with the per-type sections of the Windows
/// item form. Only the section for the chosen type is shown; fields of other types are never cleared.
/// </summary>
public sealed class LinkEditorWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly Link? _link;
    private readonly int? _parent;
    private readonly IReadOnlyList<Link> _servers;
    public ComboBox TypeBox { get; }
    public TextBox NameBox { get; }
    public TextBox UrlBox { get; }
    public TextBox DescriptionBox { get; }
    public TextBox TagsBox { get; }
    public TextBox NotesBox { get; }
    private readonly CheckBox _favorite, _hotclick, _launch;
    private readonly Dictionary<string, Control> _sections = new();
    // Folder path
    private readonly CheckBox _finder = new() { Content = "Open in Finder" }, _folderTerminal = new() { Content = "Open a terminal there" };
    // Terminal
    public ComboBox ShellBox { get; } = Combo(ItemForms.Shells);
    public TextBox CommandBox { get; } = Multi("ls -la", 80);
    // Server
    public ComboBox ServerOsBox { get; } = Combo(["Linux (SSH)", "Windows (RDP)"]);
    public TextBox HostBox { get; } = Ui.Input("server.example.com");
    public TextBox PortBox { get; } = Ui.Input("22");
    public TextBox UserBox { get; } = Ui.Input("user name");
    public ComboBox AuthBox { get; } = Combo(["SSH key", "Password"]);
    public TextBox KeyBox { get; } = Ui.Input("~/.ssh/id_ed25519");
    public TextBox PasswordBox { get; } = new() { PasswordChar = '•', Watermark = "Leave blank to keep the saved password" };
    private readonly CheckBox _forgetPassword = new() { Content = "Remove the saved password" };
    // Web service
    public ComboBox MethodBox { get; } = Combo(["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"]);
    public TextBox ServiceUrlBox { get; } = Ui.Input("https://api.example.com/v1/items");
    public TextBox HeadersBox { get; } = Multi("Accept: application/json", 70);
    public ComboBox ServiceAuthBox { get; } = Combo(["None", "Bearer token", "Basic (user:password)", "API key header"]);
    public TextBox AuthValueBox { get; } = Ui.Input("token or user:password");
    public TextBox ApiKeyHeaderBox { get; } = Ui.Input("X-API-Key");
    public ComboBox BodyTypeBox { get; } = Combo(["None", "JSON", "Form fields (name=value lines)", "Raw text", "XML"]); // HttpBodyType order
    public TextBox BodyBox { get; } = Multi("{ \"name\": \"value\" }", 90);
    public TextBox TimeoutBox { get; } = Ui.Input("30");
    private readonly CheckBox _redirects = new() { Content = "Follow redirects", IsChecked = true };
    private readonly TextBlock _lastResponse = Ui.Text("", 12, Ui.Muted);
    // Slideshow
    public TextBox SlidesBox { get; } = Multi("https://example.com/dashboard", 110);
    public TextBox RefreshBox { get; } = Ui.Input("30");
    // Sticky note
    public TextBox StickyColorBox { get; } = Ui.Input("#FFF59D");
    public TextBox StickyFontColorBox { get; } = Ui.Input("#1F2937");
    public TextBox StickyFontSizeBox { get; } = Ui.Input("14");
    private readonly CheckBox _stickyPinned = new() { Content = "Keep this sticky note on top" };
    // To do
    public ComboBox StatusBox { get; } = Combo(WinWork.Core.Utils.ToDoStatus.ValidStatuses);
    public TextBox DueBox { get; } = Ui.Input("YYYY-MM-DD HH:mm (local)");
    public TextBox PriorityBox { get; } = Ui.Input("1 is highest");
    private readonly CheckBox _remind = new() { Content = "Remind me repeatedly" };
    public TextBox IntervalBox { get; } = Ui.Input("30");
    public ComboBox NotifyBox { get; } = Combo(["Notification", "Notification (banner)", "In-app overlay", "Speak"]);
    // Terminal workspace
    public TerminalProfilesEditor Profiles { get; }

    public LinkEditorWindow(MacWorkspace workspace, Link? link = null, int? parent = null, LinkType? initialType = null,
        IReadOnlyList<Link>? library = null)
    {
        _workspace = workspace; _link = link; _parent = parent;
        _servers = (library ?? []).Where(l => l.Type == LinkType.Server && l.Id != link?.Id).ToArray();
        var type = link?.Type ?? initialType ?? LinkType.WebUrl;
        Title = link != null ? "Edit item" : type == LinkType.Folder ? "New folder" : "New item";
        Width = 620; Height = 820;
        var edit = link != null ? ItemEdit.From(link) : new ItemEdit { Type = type };
        var kinds = ItemForms.Kinds.Concat(ItemForms.Kinds.Any(k => k.Type == type) ? [] : [ItemForms.KindFor(type)]).ToArray();
        TypeBox = new ComboBox { ItemsSource = kinds, SelectedItem = kinds.First(k => k.Type == type), HorizontalAlignment = HorizontalAlignment.Stretch };
        NameBox = Ui.Input("A useful name", edit.Name);
        UrlBox = Ui.Input("https://… or /Users/…", edit.Url);
        DescriptionBox = Ui.Input("Optional description", edit.Description);
        TagsBox = Ui.Input("work, reading, personal", edit.Tags);
        var rich = MacWorkspace.IsRichNote(link?.Notes);
        NotesBox = Multi("Plain text or Markdown", 140, edit.Notes);
        NotesBox.IsReadOnly = rich;
        _favorite = new CheckBox { Content = "Favorite", IsChecked = edit.IsFavorite };
        _hotclick = new CheckBox { Content = "Show in the menu bar (Hotclicks)", IsChecked = edit.IsHotclick };
        _launch = new CheckBox { Content = "Open when WorkOps starts", IsChecked = edit.OpenAtLaunch };
        Profiles = new TerminalProfilesEditor(TerminalsConfig.FromJson(edit.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault(), _servers);
        Load(edit);

        var hint = Ui.Text(ItemForms.KindFor(type).Hint, 12, Ui.Muted);
        var urlRow = new DockPanel();
        var browse = Ui.Button("Choose…", () => _ = Run(BrowseAsync));
        DockPanel.SetDock(browse, Dock.Right); browse.Margin = new(8, 0, 0, 0);
        urlRow.Children.Add(browse); urlRow.Children.Add(UrlBox);
        var urlLabel = Ui.Text("URL or absolute path", 13, Ui.Muted);
        _sections["url"] = Ui.Stack(urlLabel, urlRow);
        _sections["folder"] = Ui.Stack(Ui.Text("When opened", 13, Ui.Muted), _finder, _folderTerminal);
        _sections["terminal"] = Ui.Stack(Ui.Field("Shell", ShellBox), Ui.Field("Command to run (optional)", CommandBox),
            Ui.Text("Opens in the terminal app chosen in Settings (Terminal by default). Start with cd to work in a folder.", 12, Ui.Muted));
        var keyRow = new DockPanel();
        var keyBrowse = Ui.Button("Choose…", () => _ = Run(async () => { if (await PickFileAsync() is { } p) KeyBox.Text = p; }));
        DockPanel.SetDock(keyBrowse, Dock.Right); keyBrowse.Margin = new(8, 0, 0, 0);
        keyRow.Children.Add(keyBrowse); keyRow.Children.Add(KeyBox);
        var sshOnly = Ui.Stack(Ui.Field("Sign in with", AuthBox), Ui.Field("Key file (OpenSSH)", keyRow));
        var passwordPart = Ui.Stack(Ui.Field("Password (kept in your Mac Keychain)", PasswordBox), _forgetPassword);
        _sections["server"] = Ui.Stack(Ui.Field("Operating system", ServerOsBox), Ui.Field("Host", HostBox), Ui.Field("Port", PortBox),
            Ui.Field("User name", UserBox), sshOnly, passwordPart,
            Ui.Text("SSH opens in the terminal app and signs in with the saved password. RDP opens in Microsoft's Windows App, with the password on the clipboard. To bring passwords saved on Windows, use Copy server passwords in Settings → LAN sync.", 12, Ui.Muted));
        void ServerFields()
        {
            var linux = ServerOsBox.SelectedIndex == 0;
            sshOnly.IsVisible = linux;
            if (!linux && PortBox.Text == "22") PortBox.Text = "3389";
            if (linux && PortBox.Text == "3389") PortBox.Text = "22";
        }
        ServerOsBox.SelectionChanged += (_, _) => ServerFields();
        ServerFields();
        var send = Ui.Button("Send request now", () => _ = Run(SendAsync));
        _sections["service"] = Ui.Stack(Ui.Field("Method", MethodBox), Ui.Field("URL", ServiceUrlBox),
            Ui.Field("Headers (one Name: value per line)", HeadersBox), Ui.Field("Authentication", ServiceAuthBox),
            Ui.Field("Token / user:password / key", AuthValueBox), Ui.Field("API key header name", ApiKeyHeaderBox),
            Ui.Field("Body", BodyTypeBox), BodyBox, Ui.Field("Timeout (seconds)", TimeoutBox), _redirects,
            link != null ? send : Ui.Text("Save the item, then open it to send the request.", 12, Ui.Muted), _lastResponse);
        _sections["slides"] = Ui.Stack(Ui.Field("Pages (one http(s) address per line)", SlidesBox),
            Ui.Field("Refresh every (seconds, used by Windows)", RefreshBox),
            Ui.Text("On Mac each page opens in your default browser. The Windows layout is kept.", 12, Ui.Muted));
        _sections["sticky"] = Ui.Stack(Ui.Field("Note colour", StickyColorBox), Ui.Field("Text colour", StickyFontColorBox),
            Ui.Field("Text size", StickyFontSizeBox), _stickyPinned);
        _sections["todo"] = Ui.Stack(Ui.Field("Status", StatusBox), Ui.Field("Due", DueBox), Ui.Field("Priority", PriorityBox),
            _remind, Ui.Field("Remind every (minutes)", IntervalBox), Ui.Field("Reminder style", NotifyBox));
        _sections["terminals"] = Ui.Stack(Ui.Text("Sessions", 13, Ui.Muted), Profiles,
            Ui.Text("Each session opens as its own terminal window or tab. Windows shells map to zsh, bash or pwsh.", 12, Ui.Muted));
        var notesField = Ui.Field("Note", NotesBox);
        var noteExplanation = Ui.Text(rich ? "Windows rich-text note: text preview only. Original formatting is preserved."
            : "Notes stay searchable in both the Mac and Windows apps.", 12, Ui.Muted);
        var notesPart = Ui.Stack(notesField, noteExplanation);

        var form = Ui.Stack(Ui.Field("Name", NameBox), Ui.Field("Type", TypeBox), hint,
            _sections["url"], _sections["folder"], _sections["terminal"], _sections["server"], _sections["service"],
            _sections["slides"], _sections["sticky"], _sections["todo"], _sections["terminals"],
            Ui.Field("Description", DescriptionBox), Ui.Field("Tags, separated by commas", TagsBox), notesPart,
            Ui.Text("Shortcuts", 13, Ui.Muted), _favorite, _hotclick, _launch);
        if (link != null)
        {
            form.Children.Insert(0, Ui.Text("Updated " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.UpdatedAt), 10, Ui.Muted));
            form.Children.Insert(0, Ui.Text("Created " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.CreatedAt), 10, Ui.Muted));
        }
        void ShowSections()
        {
            var t = SelectedType;
            hint.Text = ItemForms.KindFor(t).Hint;
            foreach (var section in _sections.Values) section.IsVisible = false;
            _sections["url"].IsVisible = MacLinkOpener.UsesUrl(t);
            urlLabel.Text = t is LinkType.WebUrl or LinkType.WebView ? "Web address" : "Absolute path";
            browse.IsVisible = t is LinkType.FilePath or LinkType.FolderPath or LinkType.Application;
            _sections["folder"].IsVisible = t == LinkType.FolderPath;
            _sections["terminal"].IsVisible = t == LinkType.Terminal;
            _sections["server"].IsVisible = t == LinkType.Server;
            _sections["service"].IsVisible = t == LinkType.WebService;
            _sections["slides"].IsVisible = t == LinkType.Slideshow;
            _sections["sticky"].IsVisible = t == LinkType.StickyNote;
            _sections["todo"].IsVisible = t == LinkType.ToDo;
            _sections["terminals"].IsVisible = t == LinkType.Terminals;
            notesPart.IsVisible = t is not (LinkType.Whiteboard or LinkType.Spreadsheet or LinkType.Folder);
        }
        TypeBox.SelectionChanged += (_, _) => ShowSections();
        ShowSections();
        var save = Ui.Button(link != null ? "Save" : "Add", () => _ = Run(SaveAsync), true);
        Content = Frame(Title, "Keep the things you use close at hand.", new ScrollViewer { Content = form },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { save, Ui.Button("Cancel", Close) } });
    }

    public LinkType SelectedType => (TypeBox.SelectedItem as ItemKind)?.Type ?? LinkType.WebUrl;

    private static ComboBox Combo(IReadOnlyList<string> items) =>
        new() { ItemsSource = items, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
    private static TextBox Multi(string hint, double height, string? value = null)
    {
        var box = Ui.Input(hint, value);
        box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.MinHeight = height;
        return box;
    }

    private void Load(ItemEdit edit)
    {
        (_finder.IsChecked, _folderTerminal.IsChecked) = ItemForms.FolderTargetFlags(edit.FolderOpenTargets);
        ShellBox.SelectedItem = ItemForms.ShellLabel(edit.TerminalType);
        CommandBox.Text = edit.Command ?? "";
        var server = ServerConfig.FromJson(edit.ServerConfigJson) ?? ServerConfig.CreateDefault();
        ServerOsBox.SelectedIndex = server.OS == ServerOS.Windows ? 1 : 0;
        HostBox.Text = server.Host; PortBox.Text = server.Port.ToString(); UserBox.Text = server.Username;
        AuthBox.SelectedIndex = server.AuthType == SshAuthType.Password ? 1 : 0; KeyBox.Text = server.KeyPath ?? "";
        _forgetPassword.IsVisible = server.CredentialKey != null;
        var service = WebServiceConfig.FromJson(edit.WebServiceConfigJson) ?? new WebServiceConfig();
        MethodBox.SelectedItem = service.Method.ToUpperInvariant(); ServiceUrlBox.Text = service.Url ?? "";
        HeadersBox.Text = ItemForms.FormatHeaders(service.Headers);
        ServiceAuthBox.SelectedIndex = (int)service.AuthType; AuthValueBox.Text = service.AuthValue ?? "";
        ApiKeyHeaderBox.Text = service.ApiKeyHeader ?? "";
        BodyTypeBox.SelectedIndex = (int)service.BodyType;
        BodyBox.Text = service.BodyType == HttpBodyType.FormData ? ItemForms.FormatFormFields(service.FormFields) : service.Body ?? "";
        TimeoutBox.Text = service.TimeoutSeconds.ToString(); _redirects.IsChecked = service.FollowRedirects;
        ShowResponse(service);
        var (urls, refresh) = ItemForms.SlideshowFields(edit.SlideshowConfigJson);
        SlidesBox.Text = urls; RefreshBox.Text = refresh.ToString();
        StickyColorBox.Text = edit.StickyNoteColor ?? ""; StickyFontColorBox.Text = edit.StickyNoteFontColor ?? "";
        StickyFontSizeBox.Text = edit.StickyNoteFontSize?.ToString() ?? ""; _stickyPinned.IsChecked = edit.StickyNotePinned;
        StatusBox.SelectedItem = WinWork.Core.Utils.ToDoStatus.Normalize(edit.Status);
        if (StatusBox.SelectedItem == null) StatusBox.SelectedIndex = 0;
        DueBox.Text = ItemForms.FormatLocalDue(edit.StartAtUtc); PriorityBox.Text = edit.Priority?.ToString() ?? "";
        _remind.IsChecked = edit.EnableReminder; IntervalBox.Text = edit.MinutesInterval.ToString();
        NotifyBox.SelectedIndex = Math.Clamp(edit.NotificationType, 0, 3);
    }

    private void ShowResponse(WebServiceConfig service)
    {
        _lastResponse.Text = service.LastExecutedAt is { } at
            ? $"Last response {service.LastResponseStatus} at {DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime():g}:\n" +
              Truncate(service.LastResponseBody ?? "", 1200)
            : "";
    }
    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";

    /// <summary>Builds the saved edit from the form; throws with a readable message when a field is wrong.</summary>
    public ItemEdit BuildEdit()
    {
        var edit = _link != null ? ItemEdit.From(_link) : new ItemEdit { ParentId = _parent };
        var type = SelectedType;
        edit.Type = type; edit.Name = NameBox.Text ?? ""; edit.Url = UrlBox.Text ?? ""; edit.Description = DescriptionBox.Text ?? "";
        edit.Tags = TagsBox.Text ?? ""; edit.Notes = NotesBox.Text ?? "";
        edit.IsFavorite = _favorite.IsChecked == true; edit.IsHotclick = _hotclick.IsChecked == true; edit.OpenAtLaunch = _launch.IsChecked == true;
        switch (type)
        {
            case LinkType.FolderPath:
                edit.FolderOpenTargets = ItemForms.FolderTargets(_finder.IsChecked == true, _folderTerminal.IsChecked == true, edit.FolderOpenTargets);
                break;
            case LinkType.Terminal:
                edit.TerminalType = ItemForms.ShellToStore(ShellBox.SelectedItem as string, _link?.TerminalType);
                edit.Command = CommandBox.Text;
                break;
            case LinkType.Server:
                var server = ServerConfig.FromJson(edit.ServerConfigJson) ?? ServerConfig.CreateDefault();
                server.OS = ServerOsBox.SelectedIndex == 1 ? ServerOS.Windows : ServerOS.Linux;
                server.Host = (HostBox.Text ?? "").Trim(); server.Username = (UserBox.Text ?? "").Trim();
                server.Port = ItemForms.ParsePositive(PortBox.Text, "Port", 65535);
                server.AuthType = AuthBox.SelectedIndex == 1 ? SshAuthType.Password : SshAuthType.OpenSSHKey;
                server.KeyPath = string.IsNullOrWhiteSpace(KeyBox.Text) ? null : KeyBox.Text.Trim();
                edit.ServerConfigJson = server.ToJson();
                edit.ServerPassword = _forgetPassword.IsChecked == true ? "" : string.IsNullOrEmpty(PasswordBox.Text) ? null : PasswordBox.Text;
                break;
            case LinkType.WebService:
                var service = WebServiceConfig.FromJson(edit.WebServiceConfigJson) ?? new WebServiceConfig();
                service.Method = MethodBox.SelectedItem as string ?? "GET"; service.Url = (ServiceUrlBox.Text ?? "").Trim();
                service.Headers = ItemForms.ParseHeaders(HeadersBox.Text);
                service.AuthType = (HttpAuthType)Math.Max(0, ServiceAuthBox.SelectedIndex);
                service.AuthValue = string.IsNullOrEmpty(AuthValueBox.Text) ? null : AuthValueBox.Text;
                service.ApiKeyHeader = string.IsNullOrWhiteSpace(ApiKeyHeaderBox.Text) ? null : ApiKeyHeaderBox.Text.Trim();
                service.BodyType = (HttpBodyType)Math.Max(0, BodyTypeBox.SelectedIndex);
                if (service.BodyType == HttpBodyType.FormData) service.FormFields = ItemForms.ParseFormFields(BodyBox.Text);
                else service.Body = BodyBox.Text;
                service.TimeoutSeconds = ItemForms.ParsePositive(TimeoutBox.Text, "Timeout", 600);
                service.FollowRedirects = _redirects.IsChecked == true;
                edit.WebServiceConfigJson = service.ToJson();
                break;
            case LinkType.Slideshow:
                edit.SlideshowConfigJson = ItemForms.SlideshowJson(edit.SlideshowConfigJson, SlidesBox.Text ?? "",
                    ItemForms.ParsePositive(RefreshBox.Text, "Refresh"));
                break;
            case LinkType.StickyNote:
                edit.StickyNoteColor = Color(StickyColorBox.Text, "note colour");
                edit.StickyNoteFontColor = Color(StickyFontColorBox.Text, "text colour");
                edit.StickyNoteFontSize = string.IsNullOrWhiteSpace(StickyFontSizeBox.Text) ? null
                    : ItemForms.ParsePositive(StickyFontSizeBox.Text, "Text size", 96);
                edit.StickyNotePinned = _stickyPinned.IsChecked == true;
                break;
            case LinkType.ToDo:
                edit.Status = StatusBox.SelectedItem as string; edit.StartAtUtc = ItemForms.ParseLocalDue(DueBox.Text);
                edit.Priority = string.IsNullOrWhiteSpace(PriorityBox.Text) ? null : ItemForms.ParsePositive(PriorityBox.Text, "Priority");
                edit.EnableReminder = _remind.IsChecked == true; edit.MinutesInterval = ItemForms.ParsePositive(IntervalBox.Text, "Reminder interval");
                edit.NotificationType = Math.Max(0, NotifyBox.SelectedIndex);
                break;
            case LinkType.Terminals:
                edit.TerminalsConfigJson = Profiles.Build().ToJson();
                break;
        }
        return edit;
    }

    private static string? Color(string? text, string what)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!MacAppearance.TryNormalizeColor(text, out _)) throw new ArgumentException($"Use #RRGGBB for the {what}.");
        return text.Trim();
    }

    public Link? Saved { get; private set; }
    public async Task SaveAsync()
    {
        Saved = await _workspace.SaveItemAsync(BuildEdit());
        Close(true);
    }

    private async Task SendAsync()
    {
        if (_link == null) return;
        Saved = await _workspace.SaveItemAsync(BuildEdit());
        var result = await _workspace.RunWebServiceAsync(Saved.Id);
        ShowResponse(result);
        Status.Text = "Request sent: " + result.LastResponseStatus;
    }

    private async Task BrowseAsync()
    {
        var folder = SelectedType is LinkType.FolderPath;
        string? path;
        if (folder)
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder" });
            path = picked.FirstOrDefault()?.TryGetLocalPath();
        }
        else path = await PickFileAsync();
        if (path == null) return;
        UrlBox.Text = path;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileNameWithoutExtension(path.TrimEnd('/'));
    }

    private async Task<string?> PickFileAsync()
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose a file", AllowMultiple = false });
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }
}

/// <summary>Editable list of a Terminal Workspace's sessions (local shell, SSH or a saved Server item).</summary>
public sealed class TerminalProfilesEditor : StackPanel
{
    private readonly TerminalsConfig _config;
    private readonly IReadOnlyList<Link> _servers;
    private readonly StackPanel _rows = new() { Spacing = 10 };
    private readonly List<ProfileRow> _items = [];

    public TerminalProfilesEditor(TerminalsConfig config, IReadOnlyList<Link> servers)
    {
        _config = config; _servers = servers; Spacing = 10;
        foreach (var profile in config.Profiles.OrderBy(p => p.Order)) AddRow(profile);
        Children.Add(_rows);
        Children.Add(Ui.Button("Add session", () => AddRow(new TerminalProfile { Name = "Session " + (_items.Count + 1), Mode = TerminalProfileMode.Local,
            Local = new LocalProfileConfig { Shell = LocalShell.Cmd } })));
    }

    public int Count => _items.Count;

    public void AddRow(TerminalProfile profile)
    {
        var row = new ProfileRow(profile, _servers);
        row.Remove += () => { _items.Remove(row); _rows.Children.Remove(row.View); };
        _items.Add(row); _rows.Children.Add(row.View);
    }

    public TerminalsConfig Build()
    {
        _config.Profiles = _items.Select((row, index) => row.Build(index)).ToList();
        return _config;
    }

    private sealed class ProfileRow
    {
        private readonly TerminalProfile _profile;
        private readonly IReadOnlyList<Link> _servers;
        private readonly TextBox _name, _folder, _command, _host, _port, _user, _key;
        private readonly ComboBox _mode, _shell, _server;
        private static readonly string[] ProfileShells = ["Login shell", "bash", "pwsh"];
        public Control View { get; }
        public event Action? Remove;

        public ProfileRow(TerminalProfile profile, IReadOnlyList<Link> servers)
        {
            _profile = profile; _servers = servers;
            _name = Ui.Input("Session name", profile.Name);
            _mode = new ComboBox { ItemsSource = new[] { "Local shell", "SSH", "Saved server" }, SelectedIndex = (int)profile.Mode, HorizontalAlignment = HorizontalAlignment.Stretch };
            _shell = new ComboBox { ItemsSource = ProfileShells, HorizontalAlignment = HorizontalAlignment.Stretch,
                SelectedItem = profile.Local?.Shell switch { LocalShell.Wsl => "bash", LocalShell.PowerShell or LocalShell.Pwsh => "pwsh", _ => "Login shell" } };
            _folder = Ui.Input("Start folder (absolute path)", profile.Local?.StartupDirectory);
            _command = Ui.Input("Startup command (optional)", profile.Local?.StartupCommand ?? profile.StartupCommand);
            _host = Ui.Input("Host", profile.Ssh?.Host); _port = Ui.Input("22", profile.Ssh?.Port.ToString() ?? "22");
            _user = Ui.Input("User", profile.Ssh?.Username); _key = Ui.Input("Key file (optional)", profile.Ssh?.KeyPath);
            _server = new ComboBox { ItemsSource = servers.Select(s => s.Name).ToArray(), HorizontalAlignment = HorizontalAlignment.Stretch,
                SelectedIndex = servers.ToList().FindIndex(s => s.Id == profile.ServerLinkId) };
            var local = Ui.Stack(Ui.Field("Shell", _shell), _folder);
            var ssh = Ui.Stack(_host, _port, _user, _key);
            var saved = Ui.Field("Server item", _server);
            void Mode() { local.IsVisible = _mode.SelectedIndex == 0; ssh.IsVisible = _mode.SelectedIndex == 1; saved.IsVisible = _mode.SelectedIndex == 2; }
            _mode.SelectionChanged += (_, _) => Mode(); Mode();
            var remove = Ui.Button("Remove", () => Remove?.Invoke());
            View = new Border
            {
                BorderBrush = Brush.Parse("#2A2E36"), BorderThickness = new(1), CornerRadius = new(8), Padding = new(12),
                Child = Ui.Stack(_name, _mode, local, ssh, saved, _command, remove)
            };
        }

        public TerminalProfile Build(int order)
        {
            if (string.IsNullOrWhiteSpace(_name.Text)) throw new ArgumentException("Give every session a name.");
            _profile.Name = _name.Text.Trim(); _profile.Order = order;
            _profile.Mode = (TerminalProfileMode)Math.Max(0, _mode.SelectedIndex);
            var command = string.IsNullOrWhiteSpace(_command.Text) ? null : _command.Text;
            switch (_profile.Mode)
            {
                case TerminalProfileMode.Local:
                    _profile.Local ??= new LocalProfileConfig();
                    // The shared LocalShell values are Windows shells; Windows maps them back to its own shells.
                    _profile.Local.Shell = (_shell.SelectedItem as string) switch
                    {
                        "pwsh" => _profile.Local.Shell == LocalShell.PowerShell ? LocalShell.PowerShell : LocalShell.Pwsh,
                        "bash" => LocalShell.Wsl,
                        _ => LocalShell.Cmd
                    };
                    _profile.Local.StartupDirectory = string.IsNullOrWhiteSpace(_folder.Text) ? null : _folder.Text.Trim();
                    _profile.Local.StartupCommand = command;
                    break;
                case TerminalProfileMode.SSH:
                    if (string.IsNullOrWhiteSpace(_host.Text)) throw new ArgumentException($"Enter the host for “{_profile.Name}”.");
                    _profile.Ssh ??= new SshProfileConfig();
                    _profile.Ssh.Host = _host.Text.Trim(); _profile.Ssh.Username = (_user.Text ?? "").Trim();
                    _profile.Ssh.Port = ItemForms.ParsePositive(_port.Text, "Port", 65535);
                    _profile.Ssh.KeyPath = string.IsNullOrWhiteSpace(_key.Text) ? null : _key.Text.Trim();
                    _profile.Ssh.AuthType = _profile.Ssh.KeyPath == null && _profile.Ssh.AuthType == SshAuthType.Password ? SshAuthType.Password : SshAuthType.OpenSSHKey;
                    _profile.StartupCommand = command;
                    break;
                case TerminalProfileMode.ServerRef:
                    if (_server.SelectedIndex < 0) throw new ArgumentException($"Choose the server for “{_profile.Name}”.");
                    _profile.ServerLinkId = _servers[_server.SelectedIndex].Id;
                    _profile.StartupCommand = command;
                    break;
            }
            return _profile;
        }
    }
}
