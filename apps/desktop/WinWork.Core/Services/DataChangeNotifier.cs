using System;
using System.Diagnostics;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Default <see cref="IDataChangeNotifier"/> implementation. Raises events on the calling
/// thread; each subscriber is responsible for marshalling onto its own UI dispatcher.
/// Subscriber exceptions are swallowed so one bad handler can't break the others or the save.
/// </summary>
public sealed class DataChangeNotifier : IDataChangeNotifier
{
    public event EventHandler<LinkChangedEventArgs>? LinkChanged;
    public event EventHandler<AppChangedEventArgs>? AppChanged;

    public void NotifyLinkChanged(int linkId, DataChangeKind kind, Link? link = null)
    {
        Raise(LinkChanged, new LinkChangedEventArgs { LinkId = linkId, Kind = kind, Link = link });
    }

    public void NotifyAppChanged(int appId, DataChangeKind kind)
    {
        Raise(AppChanged, new AppChangedEventArgs { AppId = appId, Kind = kind });
    }

    private void Raise<T>(EventHandler<T>? handler, T args) where T : EventArgs
    {
        if (handler == null)
            return;

        foreach (var d in handler.GetInvocationList())
        {
            try
            {
                ((EventHandler<T>)d)(this, args);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"DataChangeNotifier subscriber threw: {ex}");
            }
        }
    }
}
