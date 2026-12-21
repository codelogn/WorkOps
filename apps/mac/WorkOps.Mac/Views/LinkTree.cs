using System.Collections.ObjectModel;
using System.ComponentModel;
using WinWork.Core.Utils;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

/// <summary>One row of the library tree (folder or item), mirroring the Windows LinkTreeItemViewModel.</summary>
public sealed class LinkTreeNode : INotifyPropertyChanged
{
    private readonly Action<LinkTreeNode, bool>? _expansionChanged;
    private bool _isExpanded;

    public LinkTreeNode(Link link, LinkTreeNode? parent, Action<LinkTreeNode, bool>? expansionChanged = null)
    {
        Link = link;
        Parent = parent;
        _expansionChanged = expansionChanged;
        _isExpanded = link.IsExpanded;
    }

    public Link Link { get; }
    public LinkTreeNode? Parent { get; }
    public ObservableCollection<LinkTreeNode> Children { get; } = [];
    public string Name => Link.Name;
    public bool IsFolder => Link.Type == LinkType.Folder;
    /// <summary>False for Windows-only item types: shown (like on Windows) but not opened or edited on Mac.</summary>
    public bool IsSupported => MacLinkOpener.SupportedTypes.Contains(Link.Type);

    /// <summary>Bound two-way to the TreeViewItem. User changes are reported so they can be persisted.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            Link.IsExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            _expansionChanged?.Invoke(this, value);
        }
    }

    /// <summary>Expands for display only (search results, revealing a selection); nothing is persisted.</summary>
    public void ShowExpanded()
    {
        if (_isExpanded) return;
        _isExpanded = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
    }

    public IEnumerable<LinkTreeNode> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var node in child.SelfAndDescendants())
                yield return node;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Pure tree logic for the Mac library: building, search filtering and drag-and-drop targets.</summary>
public static class LinkTreeModel
{
    /// <summary>
    /// Builds the hierarchy with the shared <see cref="LinkTreeBuilder"/> (same order as Windows: SortOrder, then name).
    /// With a query, keeps matching items and the folders leading to them (expanded for display only);
    /// a matching folder keeps its whole subtree.
    /// </summary>
    public static IReadOnlyList<LinkTreeNode> Build(IEnumerable<Link> library, string? query = null,
        Action<LinkTreeNode, bool>? expansionChanged = null)
    {
        var text = query?.Trim() ?? "";
        var result = new List<LinkTreeNode>();
        foreach (var root in LinkTreeBuilder.BuildTree(library))
            if (Convert(root, null, text, text.Length == 0, expansionChanged) is { } node) result.Add(node);
        return result;
    }

    private static LinkTreeNode? Convert(LinkTreeBuilder.LinkTreeNode source, LinkTreeNode? parent, string query,
        bool includeAll, Action<LinkTreeNode, bool>? expansionChanged)
    {
        var node = new LinkTreeNode(source.Link, parent, expansionChanged);
        var keepAll = includeAll || Matches(source.Link, query);
        foreach (var child in source.Children)
            if (Convert(child, node, query, keepAll, expansionChanged) is { } converted) node.Children.Add(converted);
        if (keepAll) return node;
        if (node.Children.Count == 0) return null;
        node.ShowExpanded();
        return node;
    }

    /// <summary>Search over name, URL/path, note text and tags (case-insensitive), as in the Mac list.</summary>
    public static bool Matches(Link link, string query) =>
        query.Length == 0 || (link.Name + " " + link.Url + " " + link.NotesSearchText + " " +
            string.Join(" ", link.LinkTags?.Select(t => t.Tag?.Name) ?? [])).Contains(query, StringComparison.OrdinalIgnoreCase);

    public static LinkTreeNode? Find(IEnumerable<LinkTreeNode> roots, int id) =>
        roots.SelectMany(r => r.SelfAndDescendants()).FirstOrDefault(n => n.Link.Id == id);

    /// <summary>
    /// Where a dragged item lands, with the Windows tree's rules: onto a folder → appended inside it;
    /// onto an item → sibling after it; onto empty space → appended at the top level.
    /// Returns null for self-drops and folders dropped into their own descendants.
    /// A null SortOrder means "append" (max + 1, resolved by the workspace).
    /// </summary>
    public static DropPlacement? ResolveDrop(IReadOnlyCollection<Link> library, Link dragged, Link? target)
    {
        if (target == null) return new DropPlacement(null, null);
        if (target.Id == dragged.Id) return null;
        var byId = library.ToDictionary(l => l.Id);
        for (int? current = target.ParentId; current != null; current = byId.TryGetValue(current.Value, out var p) ? p.ParentId : null)
            if (current == dragged.Id) return null;
        return target.Type == LinkType.Folder
            ? new DropPlacement(target.Id, null)
            : new DropPlacement(target.ParentId, target.SortOrder + 1);
    }
}

public sealed record DropPlacement(int? ParentId, int? SortOrder);

/// <summary>Per-type outline icon, tint and label (the Mac counterpart of the Windows tree's type glyphs).</summary>
public static class LinkTypeVisuals
{
    private const string Globe = "M2 12 a10 10 0 1 0 20 0 a10 10 0 1 0 -20 0 M2 12 h20 M12 2 a15 15 0 0 1 4 10 a15 15 0 0 1 -4 10 a15 15 0 0 1 -4 -10 a15 15 0 0 1 4 -10 Z";
    private const string File = "M14 2 H6 a2 2 0 0 0 -2 2 v16 a2 2 0 0 0 2 2 h12 a2 2 0 0 0 2 -2 V8 Z M14 2 v6 h6";
    private const string Apps = "M3 3 h7 v7 H3 Z M14 3 h7 v7 h-7 Z M14 14 h7 v7 h-7 Z M3 14 h7 v7 H3 Z";
    private const string FolderOpen = "M6 14 l1.5 -2.9 A2 2 0 0 1 9.24 10 H20 a2 2 0 0 1 1.94 2.5 l-1.54 6 a2 2 0 0 1 -1.95 1.5 H4 a2 2 0 0 1 -2 -2 V5 a2 2 0 0 1 2 -2 h3.9 a2 2 0 0 1 1.69 0.9 l0.81 1.2 a2 2 0 0 0 1.67 0.9 H18 a2 2 0 0 1 2 2 v2";
    private const string Pin = "M12 17 v5 M9 10.76 a2 2 0 0 1 -1.11 1.79 l-1.78 0.9 A2 2 0 0 0 5 15.24 V17 h14 v-1.76 a2 2 0 0 0 -1.11 -1.79 l-1.78 -0.9 A2 2 0 0 1 15 10.76 V7 a1 1 0 0 1 1 -1 a2 2 0 0 0 0 -4 H8 a2 2 0 0 0 0 4 a1 1 0 0 1 1 1 Z";
    private const string Terminal = "M4 17 l6 -6 l-6 -6 M12 19 h8";
    private const string Server = "M2 4 h20 v6 H2 Z M2 14 h20 v6 H2 Z M6 7 h0.01 M6 17 h0.01";
    private const string Table = "M3 3 h18 v18 H3 Z M3 9 h18 M3 15 h18 M9 3 v18";
    private const string Image = "M3 3 h18 v18 H3 Z M21 15 l-5 -5 L5 21 M7 8.5 a1.5 1.5 0 1 0 3 0 a1.5 1.5 0 1 0 -3 0";
    private const string Zap = "M13 2 L3 14 h9 l-1 8 l10 -12 h-9 Z";
    private const string Monitor = "M2 3 h20 v14 H2 Z M8 21 h8 M12 17 v4";

    public static (string Icon, string Tint) For(LinkType type) => type switch
    {
        LinkType.Folder => (Icons.Folder, "#F5B942"),
        LinkType.FolderPath => (FolderOpen, "#5AC8FA"),
        LinkType.WebUrl or LinkType.WebView => (Globe, "#5AA9FF"),
        LinkType.WebService => (Globe, "#64D2FF"),
        LinkType.FilePath => (File, "#7ED321"),
        LinkType.Application or LinkType.WindowsStoreApp => (Apps, "#B18CFF"),
        LinkType.Notes => (Icons.Note, "#FF9F6B"),
        LinkType.StickyNote => (Pin, "#FFD54F"),
        LinkType.ToDo => (Icons.Todo, "#30D158"),
        LinkType.Terminal or LinkType.Terminals => (Terminal, "#A0AEC0"),
        LinkType.Server => (Server, "#90A4AE"),
        LinkType.Spreadsheet => (Table, "#4CD964"),
        LinkType.Whiteboard => (Icons.Edit, "#FF7AB6"),
        LinkType.Slideshow => (Image, "#FF6B9A"),
        LinkType.EventAutomation => (Zap, "#FFB340"),
        LinkType.SystemLocation => (Monitor, "#8E9AAF"),
        _ => (Icons.Link, "#8E9AAF")
    };

    public static string Describe(Link link) =>
        !MacLinkOpener.SupportedTypes.Contains(link.Type) ? $"Windows only · {link.Type}"
        : link.Type is LinkType.Notes or LinkType.StickyNote ? "Note · " + (link.NotesSearchText ?? "").Split('\n')[0]
        : link.Type == LinkType.Folder ? "Folder"
        : link.Type == LinkType.Server ? ServerSummary(link)
        : link.Type == LinkType.Terminal ? "Terminal · " + (string.IsNullOrWhiteSpace(link.Command) ? "shell" : link.Command!.Split('\n')[0])
        : link.Type == LinkType.Terminals ? $"Terminal workspace · {(TerminalsConfig.FromJson(link.TerminalsConfigJson)?.Profiles.Count ?? 0)} sessions"
        : link.Type == LinkType.ToDo ? "To do · " + ToDoStatus.Normalize(link.Status)
        : link.Type == LinkType.WebService ? "Web service · " + (WebServiceConfig.FromJson(link.WebServiceConfigJson) is { } w ? $"{w.Method} {w.Url}" : "not set up")
        : link.Type == LinkType.Slideshow ? $"Slideshow · {MacLinkOpener.SlideshowUrls(link).Count} pages"
        : link.Type == LinkType.Whiteboard ? "Whiteboard"
        : link.Type == LinkType.Spreadsheet ? "Spreadsheet"
        : link.Url ?? "";

    private static string ServerSummary(Link link)
    {
        var server = ServerConfig.FromJson(link.ServerConfigJson);
        if (server == null) return "Server · not set up";
        var who = string.IsNullOrWhiteSpace(server.Username) ? server.Host : server.Username + "@" + server.Host;
        return (server.OS == ServerOS.Windows ? "RDP · " : "SSH · ") + who;
    }
}
