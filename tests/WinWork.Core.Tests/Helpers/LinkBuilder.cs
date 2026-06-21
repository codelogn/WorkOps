using WinWork.Models;

namespace WinWork.Core.Tests.Helpers;

public class LinkBuilder
{
    private readonly Link _link = new()
    {
        Id = 1,
        Name = "Test Link",
        Type = LinkType.WebUrl,
        Url = "https://example.com"
    };

    public LinkBuilder WithId(int id) { _link.Id = id; return this; }
    public LinkBuilder WithName(string name) { _link.Name = name; return this; }
    public LinkBuilder WithType(LinkType type) { _link.Type = type; return this; }
    public LinkBuilder WithUrl(string? url) { _link.Url = url; return this; }
    public LinkBuilder WithCommand(string? command) { _link.Command = command; return this; }
    public LinkBuilder WithNotes(string? notes) { _link.Notes = notes; return this; }
    public LinkBuilder WithDescription(string? description) { _link.Description = description; return this; }
    public LinkBuilder WithParentId(int? parentId) { _link.ParentId = parentId; return this; }
    public LinkBuilder WithSortOrder(int order) { _link.SortOrder = order; return this; }
    public LinkBuilder WithAccessCount(int count) { _link.AccessCount = count; return this; }
    public LinkBuilder WithStatus(string? status) { _link.Status = status; return this; }
    public LinkBuilder IsFavorite(bool value = true) { _link.IsFavorite = value; return this; }
    public LinkBuilder WithServerConfigJson(string? json) { _link.ServerConfigJson = json; return this; }

    public Link Build() => _link;
}
