using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <inheritdoc cref="ISampleDataSeedService"/>
public class SampleDataSeedService : ISampleDataSeedService
{
    private readonly ILinkService _linkService;
    private readonly ITagService _tagService;

    public SampleDataSeedService(ILinkService linkService, ITagService tagService)
    {
        _linkService = linkService;
        _tagService = tagService;
    }

    public async Task SeedAsync()
    {
        var now = DateTime.UtcNow;

        var root = await _linkService.CreateLinkAsync(new Link
        {
            Name = "🎓 Sample Data",
            Type = LinkType.Folder,
            Description = "Added when you first opened WorkOps — delete this folder any time once you're familiar with the app.",
            SortOrder = 50,
            CreatedAt = now,
            UpdatedAt = now
        });

        await _linkService.CreateLinkAsync(new Link
        {
            Name = "🔎 Example Web Link",
            Type = LinkType.WebUrl,
            Url = "https://www.bing.com",
            Description = "A Web URL link — double-click to open it in your browser.",
            ParentId = root.Id,
            SortOrder = 1,
            CreatedAt = now,
            UpdatedAt = now
        });

        var folderLink = await _linkService.CreateLinkAsync(new Link
        {
            Name = "📁 My Documents",
            Type = LinkType.FolderPath,
            Url = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Description = "A Folder link — opens this folder in File Explorer.",
            ParentId = root.Id,
            SortOrder = 2,
            CreatedAt = now,
            UpdatedAt = now
        });

        var appLink = await _linkService.CreateLinkAsync(new Link
        {
            Name = "🧮 Calculator",
            Type = LinkType.Application,
            Url = "calc.exe",
            Description = "An Application link — launches Windows Calculator.",
            ParentId = root.Id,
            SortOrder = 3,
            CreatedAt = now,
            UpdatedAt = now
        });

        await _linkService.CreateLinkAsync(new Link
        {
            Name = "📝 Welcome Note",
            Type = LinkType.Notes,
            Notes = "Welcome to WorkOps! Notes-type links store free-form text directly — no URL needed. Great for quick reference info you want at hand.",
            Description = "A Notes link — stores text directly, no URL needed.",
            ParentId = root.Id,
            SortOrder = 4,
            CreatedAt = now,
            UpdatedAt = now
        });

        var todoFolder = await _linkService.CreateLinkAsync(new Link
        {
            Name = "📋 Sample ToDos",
            Type = LinkType.Folder,
            Description = "Example ToDo items showing status and priority.",
            ParentId = root.Id,
            SortOrder = 5,
            CreatedAt = now,
            UpdatedAt = now
        });

        await _linkService.CreateLinkAsync(new Link
        {
            Name = "Explore your ToDo list",
            Type = LinkType.ToDo,
            Status = "Completed",
            Priority = 3,
            ParentId = todoFolder.Id,
            SortOrder = 1,
            CreatedAt = now,
            UpdatedAt = now
        });

        await _linkService.CreateLinkAsync(new Link
        {
            Name = "Try adding a new link",
            Type = LinkType.ToDo,
            Status = "Not Started",
            Priority = 1,
            ParentId = todoFolder.Id,
            SortOrder = 2,
            CreatedAt = now,
            UpdatedAt = now
        });

        var todoTags = await _linkService.CreateLinkAsync(new Link
        {
            Name = "Organize items with tags",
            Type = LinkType.ToDo,
            Status = "In Progress",
            Priority = 2,
            ParentId = todoFolder.Id,
            SortOrder = 3,
            CreatedAt = now,
            UpdatedAt = now
        });

        // Apply the existing baseline tags (created alongside the default folders on first launch)
        // to a few sample items, so tagging is visible without inventing yet more sample tags.
        await TryTagAsync(appLink.Id, "Development");
        await TryTagAsync(folderLink.Id, "Personal");
        await TryTagAsync(todoTags.Id, "Work");
    }

    private async Task TryTagAsync(int linkId, string tagName)
    {
        var tag = await _tagService.GetTagByNameAsync(tagName);
        if (tag != null)
            await _tagService.AddTagToLinkAsync(linkId, tag.Id);
    }
}
