using WinWork.Core.Utils;
using WinWork.Models;

namespace WinWork.Core.Tests.Utils;

public class LinkTreeBuilderTests
{
    private static Link MakeLink(int id, string name, int? parentId = null, int sortOrder = 0) =>
        new() { Id = id, Name = name, Type = LinkType.WebUrl, Url = "https://example.com", ParentId = parentId, SortOrder = sortOrder };

    [Fact]
    public void BuildTree_SingleRoot_NoChildren()
    {
        var flat = new[] { MakeLink(1, "Root") };
        var tree = LinkTreeBuilder.BuildTree(flat);
        Assert.Single(tree);
        Assert.Equal("Root", tree[0].Link.Name);
        Assert.Empty(tree[0].Children);
    }

    [Fact]
    public void BuildTree_NestedHierarchy_PreservesParentChild()
    {
        var flat = new[]
        {
            MakeLink(1, "Root"),
            MakeLink(2, "Child", parentId: 1),
            MakeLink(3, "Grandchild", parentId: 2),
        };

        var tree = LinkTreeBuilder.BuildTree(flat);
        Assert.Single(tree);
        Assert.Single(tree[0].Children);
        Assert.Equal("Child", tree[0].Children[0].Link.Name);
        Assert.Single(tree[0].Children[0].Children);
        Assert.Equal("Grandchild", tree[0].Children[0].Children[0].Link.Name);
    }

    [Fact]
    public void BuildTree_MultipleRoots_SortedBySortOrder()
    {
        var flat = new[]
        {
            MakeLink(2, "B", sortOrder: 2),
            MakeLink(1, "A", sortOrder: 1),
        };

        var tree = LinkTreeBuilder.BuildTree(flat);
        Assert.Equal(2, tree.Count);
        Assert.Equal("A", tree[0].Link.Name);
        Assert.Equal("B", tree[1].Link.Name);
    }

    [Fact]
    public void GroupByParentId_LookupReturnsDirectChildren()
    {
        var flat = new[]
        {
            MakeLink(1, "Root"),
            MakeLink(2, "A", parentId: 1),
            MakeLink(3, "B", parentId: 1),
        };

        var byParent = LinkTreeBuilder.GroupByParentId(flat);
        Assert.Equal(2, byParent[1].Count());
    }
}
