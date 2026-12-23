using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>Which desktop the sample items are written for: they open real apps and folders on it.</summary>
public enum SamplePlatform { Windows, Mac }

/// <inheritdoc cref="ISampleDataSeedService"/>
public class SampleDataSeedService : ISampleDataSeedService
{
    private readonly ILinkService _linkService;
    private readonly ITagService _tagService;
    private readonly SamplePlatform _platform;

    public SampleDataSeedService(ILinkService linkService, ITagService tagService)
        : this(linkService, tagService, SamplePlatform.Windows) { }

    public SampleDataSeedService(ILinkService linkService, ITagService tagService, SamplePlatform platform)
    {
        _linkService = linkService;
        _tagService = tagService;
        _platform = platform;
    }

    /// <summary>The example web, folder and app items for a platform (name, type, target, description).</summary>
    public static (string Name, LinkType Type, string Url, string Description)[] PlatformItems(SamplePlatform platform, string documents) =>
        platform == SamplePlatform.Mac
            ?
            [
                ("🔎 Example Web Link", LinkType.WebUrl, "https://www.apple.com/macos/", "A Web URL link — double-click to open it in your browser."),
                ("📁 My Documents", LinkType.FolderPath, documents, "A Folder link — opens this folder in Finder."),
                ("🧮 Calculator", LinkType.Application, "/System/Applications/Calculator.app", "An Application link — opens the Mac Calculator.")
            ]
            :
            [
                ("🔎 Example Web Link", LinkType.WebUrl, "https://www.bing.com", "A Web URL link — double-click to open it in your browser."),
                ("📁 My Documents", LinkType.FolderPath, documents, "A Folder link — opens this folder in File Explorer."),
                ("🧮 Calculator", LinkType.Application, "calc.exe", "An Application link — launches Windows Calculator.")
            ];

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

        // ~/Documents on a Mac: older .NET versions map MyDocuments to the home folder on Unix.
        var documents = _platform == SamplePlatform.Mac
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents")
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var items = PlatformItems(_platform, documents);
        var created = new List<Link>();
        for (var i = 0; i < items.Length; i++)
            created.Add(await _linkService.CreateLinkAsync(new Link
            {
                Name = items[i].Name,
                Type = items[i].Type,
                Url = items[i].Url,
                Description = items[i].Description,
                ParentId = root.Id,
                SortOrder = i + 1,
                CreatedAt = now,
                UpdatedAt = now
            }));
        var folderLink = created[1];
        var appLink = created[2];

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
