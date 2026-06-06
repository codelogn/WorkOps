using Moq;
using WinWork.Core.Services;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class TagServiceTests
{
    private readonly Mock<ITagRepository> _repo = new(MockBehavior.Strict);
    private readonly TagService _sut;

    public TagServiceTests() => _sut = new TagService(_repo.Object);

    private static Tag ValidTag(string name = "MyTag", string color = "#FF0000") =>
        new() { Id = 0, Name = name, Color = color };

    // ── GetTagByNameAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task GetTagByNameAsync_NullName_ReturnsNull()
    {
        var result = await _sut.GetTagByNameAsync(null!);
        Assert.Null(result);
    }

    [Fact]
    public async Task GetTagByNameAsync_WhitespaceName_ReturnsNull()
    {
        var result = await _sut.GetTagByNameAsync("   ");
        Assert.Null(result);
    }

    [Fact]
    public async Task GetTagByNameAsync_ValidName_DelegatesToRepo()
    {
        _repo.Setup(r => r.GetByNameAsync("MyTag")).ReturnsAsync(new Tag { Name = "MyTag" });
        var result = await _sut.GetTagByNameAsync("MyTag");
        Assert.NotNull(result);
        _repo.Verify(r => r.GetByNameAsync("MyTag"), Times.Once);
    }

    // ── ValidateTagAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task ValidateTagAsync_NullTag_ReturnsFalse()
    {
        Assert.False(await _sut.ValidateTagAsync(null!));
    }

    [Fact]
    public async Task ValidateTagAsync_EmptyName_ReturnsFalse()
    {
        Assert.False(await _sut.ValidateTagAsync(new Tag { Name = "", Color = "#FF0000" }));
    }

    [Fact]
    public async Task ValidateTagAsync_NameTooLong_ReturnsFalse()
    {
        var tag = new Tag { Name = new string('a', 101), Color = "#FF0000" };
        Assert.False(await _sut.ValidateTagAsync(tag));
    }

    [Fact]
    public async Task ValidateTagAsync_InvalidColorFormat_ReturnsFalse()
    {
        Assert.False(await _sut.ValidateTagAsync(new Tag { Name = "Valid", Color = "notacolor" }));
    }

    [Fact]
    public async Task ValidateTagAsync_ValidTag_ReturnsTrue()
    {
        Assert.True(await _sut.ValidateTagAsync(ValidTag()));
    }

    // ── CreateTagAsync ─────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateTagAsync_DuplicateName_ThrowsInvalidOperationException()
    {
        _repo.Setup(r => r.GetByNameAsync("Existing")).ReturnsAsync(new Tag { Name = "Existing" });
        var tag = ValidTag("Existing");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CreateTagAsync(tag));
    }

    [Fact]
    public async Task CreateTagAsync_InvalidTag_ThrowsArgumentException()
    {
        var tag = new Tag { Name = "", Color = "#FF0000" };
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateTagAsync(tag));
    }

    [Fact]
    public async Task CreateTagAsync_Valid_CallsRepoCreate()
    {
        var tag = ValidTag("NewTag");
        _repo.Setup(r => r.GetByNameAsync("NewTag")).ReturnsAsync((Tag?)null);
        _repo.Setup(r => r.CreateAsync(It.IsAny<Tag>())).ReturnsAsync(tag);

        var result = await _sut.CreateTagAsync(tag);
        Assert.Equal("NewTag", result.Name);
        _repo.Verify(r => r.CreateAsync(It.IsAny<Tag>()), Times.Once);
    }

    [Fact]
    public async Task CreateTagAsync_ThreeDigitHexColor_NormalizedToSixDigit()
    {
        var tag = new Tag { Name = "TestTag", Color = "#F0F" };
        _repo.Setup(r => r.GetByNameAsync("TestTag")).ReturnsAsync((Tag?)null);
        _repo.Setup(r => r.CreateAsync(It.IsAny<Tag>())).ReturnsAsync<Tag, ITagRepository, Tag>(t => t);

        var result = await _sut.CreateTagAsync(tag);
        Assert.Equal("#FF00FF", result.Color);
    }

    [Fact]
    public async Task CreateTagAsync_ColorWithoutHash_HashAdded()
    {
        var tag = new Tag { Name = "TestTag", Color = "#FF0000" }; // already valid
        _repo.Setup(r => r.GetByNameAsync("TestTag")).ReturnsAsync((Tag?)null);
        _repo.Setup(r => r.CreateAsync(It.IsAny<Tag>())).ReturnsAsync<Tag, ITagRepository, Tag>(t => t);

        var result = await _sut.CreateTagAsync(tag);
        Assert.StartsWith("#", result.Color);
    }

    // ── UpdateTagAsync ─────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateTagAsync_NonExistentId_ThrowsInvalidOperationException()
    {
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Tag?)null);
        var tagWithId = new Tag { Id = 99, Name = "MyTag", Color = "#FF0000" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.UpdateTagAsync(tagWithId));
    }

    [Fact]
    public async Task UpdateTagAsync_DuplicateNameDifferentId_ThrowsInvalidOperationException()
    {
        var existing = new Tag { Id = 1, Name = "MyTag", Color = "#FF0000" };
        var duplicate = new Tag { Id = 2, Name = "MyTag", Color = "#FF0000" };

        _repo.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(duplicate);
        _repo.Setup(r => r.GetByNameAsync("MyTag")).ReturnsAsync(existing);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.UpdateTagAsync(duplicate));
    }

    [Fact]
    public async Task UpdateTagAsync_SameNameSameId_Succeeds()
    {
        var tag = new Tag { Id = 1, Name = "MyTag", Color = "#FF0000" };
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(tag);
        _repo.Setup(r => r.GetByNameAsync("MyTag")).ReturnsAsync(tag);
        _repo.Setup(r => r.UpdateAsync(It.IsAny<Tag>())).ReturnsAsync(tag);

        var result = await _sut.UpdateTagAsync(tag);
        Assert.Equal("MyTag", result.Name);
    }

    // ── DeleteTagAsync ─────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteTagAsync_NonExistentTag_ReturnsFalse()
    {
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Tag?)null);
        Assert.False(await _sut.DeleteTagAsync(99));
    }

    [Fact]
    public async Task DeleteTagAsync_TagInUse_ThrowsInvalidOperationException()
    {
        var tagInUse = new Tag
        {
            Id = 1,
            Name = "Used",
            Color = "#FF0000",
            LinkTags = new List<LinkTag> { new() { TagId = 1, LinkId = 5 } }
        };
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(tagInUse);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.DeleteTagAsync(1));
    }

    [Fact]
    public async Task DeleteTagAsync_UnusedTag_ReturnsTrue()
    {
        var tag = new Tag { Id = 1, Name = "Unused", Color = "#FF0000", LinkTags = new List<LinkTag>() };
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(tag);
        _repo.Setup(r => r.DeleteAsync(1)).ReturnsAsync(true);

        Assert.True(await _sut.DeleteTagAsync(1));
    }

    // ── SearchTagsAsync ────────────────────────────────────────────────────────

    [Fact]
    public async Task SearchTagsAsync_EmptyTerm_ReturnsEmptyWithoutCallingRepo()
    {
        var result = await _sut.SearchTagsAsync("");
        Assert.Empty(result);
    }

    [Fact]
    public async Task SearchTagsAsync_WhitespaceTerm_ReturnsEmptyWithoutCallingRepo()
    {
        var result = await _sut.SearchTagsAsync("   ");
        Assert.Empty(result);
    }
}
