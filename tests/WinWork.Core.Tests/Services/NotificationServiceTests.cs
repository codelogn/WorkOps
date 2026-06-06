using Moq;
using WinWork.Core.Services;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class NotificationServiceTests
{
    private readonly Mock<INotificationRepository> _repo = new(MockBehavior.Strict);
    private readonly NotificationService _sut;

    public NotificationServiceTests() => _sut = new NotificationService(_repo.Object);

    // ── LogAsync ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task LogAsync_SetsAllFieldsCorrectly()
    {
        Notification? captured = null;
        _repo.Setup(r => r.AddAsync(It.IsAny<Notification>()))
             .Callback<Notification>(n => captured = n)
             .ReturnsAsync<Notification, INotificationRepository, Notification>(n => n);

        await _sut.LogAsync("Title", "Message", 1, linkId: 42, status: "Info");

        Assert.NotNull(captured);
        Assert.Equal("Title", captured!.Title);
        Assert.Equal("Message", captured.Message);
        Assert.Equal(1, captured.NotificationType);
        Assert.Equal(42, captured.LinkId);
        Assert.Equal("Info", captured.Status);
    }

    [Fact]
    public async Task LogAsync_NullTitle_SanitizedToEmpty()
    {
        Notification? captured = null;
        _repo.Setup(r => r.AddAsync(It.IsAny<Notification>()))
             .Callback<Notification>(n => captured = n)
             .ReturnsAsync<Notification, INotificationRepository, Notification>(n => n);

        await _sut.LogAsync(null!, "msg", 1);

        Assert.Equal(string.Empty, captured!.Title);
    }

    [Fact]
    public async Task LogAsync_NullMessage_SanitizedToEmpty()
    {
        Notification? captured = null;
        _repo.Setup(r => r.AddAsync(It.IsAny<Notification>()))
             .Callback<Notification>(n => captured = n)
             .ReturnsAsync<Notification, INotificationRepository, Notification>(n => n);

        await _sut.LogAsync("title", null!, 1);

        Assert.Equal(string.Empty, captured!.Message);
    }

    // ── Delegation tests ──────────────────────────────────────────────────────

    [Fact]
    public async Task GetRecentAsync_DelegatesToRepo()
    {
        _repo.Setup(r => r.GetRecentAsync(10)).ReturnsAsync(Array.Empty<Notification>());
        await _sut.GetRecentAsync(10);
        _repo.Verify(r => r.GetRecentAsync(10), Times.Once);
    }

    [Fact]
    public async Task GetUnreadCountAsync_DelegatesToRepo()
    {
        _repo.Setup(r => r.GetUnreadCountAsync()).ReturnsAsync(5);
        var result = await _sut.GetUnreadCountAsync();
        Assert.Equal(5, result);
        _repo.Verify(r => r.GetUnreadCountAsync(), Times.Once);
    }

    [Fact]
    public async Task MarkReadAsync_DelegatesToRepo()
    {
        _repo.Setup(r => r.MarkReadAsync(7)).Returns(Task.CompletedTask);
        await _sut.MarkReadAsync(7);
        _repo.Verify(r => r.MarkReadAsync(7), Times.Once);
    }

    [Fact]
    public async Task MarkAllReadAsync_DelegatesToRepo()
    {
        _repo.Setup(r => r.MarkAllReadAsync()).Returns(Task.CompletedTask);
        await _sut.MarkAllReadAsync();
        _repo.Verify(r => r.MarkAllReadAsync(), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_DelegatesToRepo()
    {
        _repo.Setup(r => r.DeleteAsync(3)).Returns(Task.CompletedTask);
        await _sut.DeleteAsync(3);
        _repo.Verify(r => r.DeleteAsync(3), Times.Once);
    }

    [Fact]
    public async Task ClearAsync_DelegatesToRepo()
    {
        _repo.Setup(r => r.ClearAsync()).Returns(Task.CompletedTask);
        await _sut.ClearAsync();
        _repo.Verify(r => r.ClearAsync(), Times.Once);
    }
}
