using Moq;
using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

/// <summary>
/// Verifies LinkService publishes change notifications so other open windows can refresh live.
/// </summary>
public class LinkServiceNotifierTests
{
    private readonly Mock<ILinkRepository> _repo = new(MockBehavior.Strict);
    private readonly Mock<ILinkOpenerService> _opener = new(MockBehavior.Strict);
    private readonly Mock<IDataChangeNotifier> _notifier = new();
    private readonly LinkService _sut;

    public LinkServiceNotifierTests() =>
        _sut = new LinkService(_repo.Object, _opener.Object, _notifier.Object);

    [Fact]
    public async Task CreateLinkAsync_FiresCreatedNotification()
    {
        var link = new LinkBuilder().WithType(LinkType.Folder).WithName("New").WithUrl(null).Build();
        var created = new LinkBuilder().WithId(42).WithType(LinkType.Folder).WithName("New").WithUrl(null).Build();
        _repo.Setup(r => r.CreateAsync(link)).ReturnsAsync(created);

        await _sut.CreateLinkAsync(link);

        _notifier.Verify(n => n.NotifyLinkChanged(42, DataChangeKind.Created, created), Times.Once);
    }

    [Fact]
    public async Task UpdateLinkAsync_FiresUpdatedNotification()
    {
        var link = new LinkBuilder().WithId(1).WithType(LinkType.Folder).WithName("Edited").WithUrl(null).Build();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        _repo.Setup(r => r.UpdateAsync(link)).ReturnsAsync(link);

        await _sut.UpdateLinkAsync(link);

        _notifier.Verify(n => n.NotifyLinkChanged(1, DataChangeKind.Updated, link), Times.Once);
    }

    [Fact]
    public async Task DeleteLinkRecursiveAsync_FiresDeletedNotification()
    {
        var link = new LinkBuilder().WithId(5).WithName("Leaf").WithType(LinkType.WebUrl).Build();
        link.Children = new List<Link>();
        _repo.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(link);
        _repo.Setup(r => r.DeleteAsync(5)).ReturnsAsync(true);

        await _sut.DeleteLinkRecursiveAsync(5);

        _notifier.Verify(n => n.NotifyLinkChanged(5, DataChangeKind.Deleted, null), Times.Once);
    }

    [Fact]
    public async Task DeleteLinkRecursiveAsync_FolderWithChildren_FiresOneNotificationPerDeletedLink()
    {
        var child = new LinkBuilder().WithId(2).WithName("Child").WithType(LinkType.WebUrl).Build();
        child.Children = new List<Link>();
        var parent = new LinkBuilder().WithId(1).WithName("Parent").WithType(LinkType.Folder).Build();
        parent.Children = new List<Link> { child };

        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(parent);
        _repo.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(child);
        _repo.Setup(r => r.DeleteAsync(It.IsAny<int>())).ReturnsAsync(true);

        await _sut.DeleteLinkRecursiveAsync(1);

        _notifier.Verify(n => n.NotifyLinkChanged(2, DataChangeKind.Deleted, null), Times.Once);
        _notifier.Verify(n => n.NotifyLinkChanged(1, DataChangeKind.Deleted, null), Times.Once);
    }

    [Fact]
    public async Task ToggleFavoriteAsync_FiresUpdatedNotification()
    {
        _repo.Setup(r => r.ToggleFavoriteAsync(9)).Returns(Task.CompletedTask);

        await _sut.ToggleFavoriteAsync(9);

        _notifier.Verify(n => n.NotifyLinkChanged(9, DataChangeKind.Updated, null), Times.Once);
    }
}
