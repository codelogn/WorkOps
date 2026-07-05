using WinWork.Models;

namespace WinWork.Core.Utils;

/// <summary>
/// Builds an in-memory link hierarchy from a flat query result (one DB round-trip).
/// </summary>
public static class LinkTreeBuilder
{
    public sealed class LinkTreeNode
    {
        public Link Link { get; }
        public IReadOnlyList<LinkTreeNode> Children { get; }

        public LinkTreeNode(Link link, IReadOnlyList<LinkTreeNode> children)
        {
            Link = link;
            Children = children;
        }
    }

    /// <summary>Groups links by <see cref="Link.ParentId"/> (null key = roots).</summary>
    public static ILookup<int?, Link> GroupByParentId(IEnumerable<Link> flatLinks) =>
        flatLinks.ToLookup(l => l.ParentId);

    /// <summary>Returns root nodes and their descendants as an in-memory tree.</summary>
    public static IReadOnlyList<LinkTreeNode> BuildTree(IEnumerable<Link> flatLinks)
    {
        var byParent = GroupByParentId(flatLinks);
        return BuildNodes(null, byParent);
    }

    private static IReadOnlyList<LinkTreeNode> BuildNodes(int? parentId, ILookup<int?, Link> byParent)
    {
        var links = byParent[parentId]
            .OrderBy(l => l.SortOrder)
            .ThenBy(l => l.Name)
            .ToList();

        if (links.Count == 0)
            return Array.Empty<LinkTreeNode>();

        return links
            .Select(l => new LinkTreeNode(l, BuildNodes(l.Id, byParent)))
            .ToList();
    }
}
