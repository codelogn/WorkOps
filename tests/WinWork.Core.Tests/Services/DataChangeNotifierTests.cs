using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class DataChangeNotifierTests
{
    private readonly DataChangeNotifier _sut = new();

    [Fact]
    public void NotifyLinkChanged_RaisesEventWithIdKindAndLink()
    {
        LinkChangedEventArgs? received = null;
        _sut.LinkChanged += (_, e) => received = e;

        var link = new Link { Id = 7, Name = "Test" };
        _sut.NotifyLinkChanged(7, DataChangeKind.Updated, link);

        Assert.NotNull(received);
        Assert.Equal(7, received!.LinkId);
        Assert.Equal(DataChangeKind.Updated, received.Kind);
        Assert.Same(link, received.Link);
    }

    [Fact]
    public void NotifyAppChanged_RaisesEventWithIdAndKind()
    {
        AppChangedEventArgs? received = null;
        _sut.AppChanged += (_, e) => received = e;

        _sut.NotifyAppChanged(3, DataChangeKind.Deleted);

        Assert.NotNull(received);
        Assert.Equal(3, received!.AppId);
        Assert.Equal(DataChangeKind.Deleted, received.Kind);
    }

    [Fact]
    public void NotifyLinkChanged_NoSubscribers_DoesNotThrow()
    {
        var ex = Record.Exception(() => _sut.NotifyLinkChanged(1, DataChangeKind.Created));
        Assert.Null(ex);
    }

    [Fact]
    public void NotifyLinkChanged_OneSubscriberThrows_OthersStillNotified()
    {
        var secondCalled = false;
        _sut.LinkChanged += (_, _) => throw new InvalidOperationException("boom");
        _sut.LinkChanged += (_, _) => secondCalled = true;

        var ex = Record.Exception(() => _sut.NotifyLinkChanged(1, DataChangeKind.Created));

        Assert.Null(ex);            // a throwing subscriber must not bubble out (would break the save)
        Assert.True(secondCalled);  // and must not stop the remaining subscribers
    }
}
