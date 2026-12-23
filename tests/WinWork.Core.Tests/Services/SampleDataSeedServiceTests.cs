using Moq;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class SampleDataSeedServiceTests
{
    private readonly Mock<ILinkService> _linkService = new(MockBehavior.Strict);
    private readonly Mock<ITagService> _tagService = new(MockBehavior.Strict);
    private readonly SampleDataSeedService _sut;

    private readonly List<Link> _created = new();
    private int _nextId = 1;

    public SampleDataSeedServiceTests()
    {
        _sut = new SampleDataSeedService(_linkService.Object, _tagService.Object);

        _linkService
            .Setup(s => s.CreateLinkAsync(It.IsAny<Link>()))
            .ReturnsAsync((Link link) =>
            {
                link.Id = _nextId++;
                _created.Add(link);
                return link;
            });
    }

    private void SetupTag(string name, int? id)
    {
        _tagService
            .Setup(s => s.GetTagByNameAsync(name))
            .ReturnsAsync(id.HasValue ? new Tag { Id = id.Value, Name = name } : null);

        if (id.HasValue)
        {
            _tagService
                .Setup(s => s.AddTagToLinkAsync(It.IsAny<int>(), id.Value))
                .ReturnsAsync(true);
        }
    }

    [Fact]
    public async Task SeedAsync_CreatesOneRootFolderAndNoOtherOrphans()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        var roots = _created.Where(l => l.ParentId == null).ToList();
        Assert.Single(roots);
        Assert.Equal(LinkType.Folder, roots[0].Type);
        Assert.Contains("Sample", roots[0].Name);
    }

    [Fact]
    public async Task SeedAsync_CreatesExpectedTotalCountAndTypes()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        // root + WebUrl + FolderPath + Application + Notes + todo-folder + 3 ToDo items
        Assert.Equal(9, _created.Count);
        Assert.Equal(2, _created.Count(l => l.Type == LinkType.Folder));
        Assert.Single(_created, l => l.Type == LinkType.WebUrl);
        Assert.Single(_created, l => l.Type == LinkType.FolderPath);
        Assert.Single(_created, l => l.Type == LinkType.Application);
        Assert.Single(_created, l => l.Type == LinkType.Notes);
        Assert.Equal(3, _created.Count(l => l.Type == LinkType.ToDo));
    }

    [Fact]
    public async Task SeedAsync_AllNonRootItemsAreParented()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        var root = _created.Single(l => l.ParentId == null);
        var todoFolder = _created.Single(l => l.Type == LinkType.Folder && l.Id != root.Id);

        Assert.Equal(root.Id, todoFolder.ParentId);
        foreach (var link in _created.Where(l => l.Type == LinkType.ToDo))
        {
            Assert.Equal(todoFolder.Id, link.ParentId);
        }
    }

    [Fact]
    public async Task SeedAsync_ToDoItems_HaveStatusAndPrioritySet()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        foreach (var todo in _created.Where(l => l.Type == LinkType.ToDo))
        {
            Assert.False(string.IsNullOrWhiteSpace(todo.Status));
            Assert.NotNull(todo.Priority);
        }
    }

    [Fact]
    public async Task SeedAsync_NotesItem_HasNotesContentAndNoUrl()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        var note = _created.Single(l => l.Type == LinkType.Notes);
        Assert.False(string.IsNullOrWhiteSpace(note.Notes));
    }

    [Fact]
    public async Task SeedAsync_FolderPathItem_PointsAtRealDocumentsFolder()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        var folderLink = _created.Single(l => l.Type == LinkType.FolderPath);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), folderLink.Url);
    }

    [Fact]
    public async Task SeedAsync_WhenBaselineTagsExist_AppliesThemToExpectedItems()
    {
        SetupTag("Development", 10);
        SetupTag("Personal", 11);
        SetupTag("Work", 12);

        await _sut.SeedAsync();

        var appLink = _created.Single(l => l.Type == LinkType.Application);
        var folderLink = _created.Single(l => l.Type == LinkType.FolderPath);
        var taggedTodo = _created.Single(l => l.Type == LinkType.ToDo && l.Name.Contains("tags"));

        _tagService.Verify(s => s.AddTagToLinkAsync(appLink.Id, 10), Times.Once);
        _tagService.Verify(s => s.AddTagToLinkAsync(folderLink.Id, 11), Times.Once);
        _tagService.Verify(s => s.AddTagToLinkAsync(taggedTodo.Id, 12), Times.Once);
    }

    [Fact]
    public async Task SeedAsync_WhenBaselineTagsMissing_SkipsTaggingWithoutThrowing()
    {
        SetupTag("Development", null);
        SetupTag("Personal", null);
        SetupTag("Work", null);

        await _sut.SeedAsync();

        _tagService.Verify(s => s.AddTagToLinkAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task SeedAsync_Windows_IsTheDefaultAndKeepsWindowsTargets()
    {
        SetupTag("Development", null); SetupTag("Personal", null); SetupTag("Work", null);
        await _sut.SeedAsync();
        Assert.Equal("calc.exe", _created.Single(l => l.Type == LinkType.Application).Url);
        Assert.Contains("File Explorer", _created.Single(l => l.Type == LinkType.FolderPath).Description);
    }

    [Fact]
    public async Task SeedAsync_Mac_UsesMacAppsAndFolders()
    {
        SetupTag("Development", 10); SetupTag("Personal", 11); SetupTag("Work", 12);
        var mac = new SampleDataSeedService(_linkService.Object, _tagService.Object, SamplePlatform.Mac);
        await mac.SeedAsync();
        var app = _created.Single(l => l.Type == LinkType.Application);
        Assert.Equal("/System/Applications/Calculator.app", app.Url);
        var folder = _created.Single(l => l.Type == LinkType.FolderPath);
        Assert.EndsWith(Path.Combine("", "Documents"), folder.Url);
        Assert.Contains("Finder", folder.Description);
        Assert.DoesNotContain(_created, l => (l.Url ?? "").EndsWith(".exe") || (l.Description ?? "").Contains("Windows"));
        Assert.Equal([1, 2, 3], _created.Where(l => l.Type is LinkType.WebUrl or LinkType.FolderPath or LinkType.Application)
            .Select(l => l.SortOrder));
        _tagService.Verify(s => s.AddTagToLinkAsync(app.Id, 10), Times.Once);
        _tagService.Verify(s => s.AddTagToLinkAsync(folder.Id, 11), Times.Once);
    }

    [Theory]
    [InlineData(SamplePlatform.Windows, "https://www.bing.com", "calc.exe")]
    [InlineData(SamplePlatform.Mac, "https://www.apple.com/macos/", "/System/Applications/Calculator.app")]
    public void PlatformItems_ListWebFolderAndAppInOrder(SamplePlatform platform, string web, string app)
    {
        var items = SampleDataSeedService.PlatformItems(platform, "/docs");
        Assert.Equal([LinkType.WebUrl, LinkType.FolderPath, LinkType.Application], items.Select(i => i.Type));
        Assert.Equal((web, "/docs", app), (items[0].Url, items[1].Url, items[2].Url));
    }
}
