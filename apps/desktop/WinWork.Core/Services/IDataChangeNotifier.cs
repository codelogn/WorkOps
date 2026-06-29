using System;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// The kind of change that occurred to a persisted entity.
/// </summary>
public enum DataChangeKind
{
    Created,
    Updated,
    Deleted
}

/// <summary>
/// Event payload describing a change to a <see cref="Link"/>.
/// </summary>
public sealed class LinkChangedEventArgs : EventArgs
{
    public int LinkId { get; init; }
    public DataChangeKind Kind { get; init; }

    /// <summary>The changed link (null for deletes).</summary>
    public Link? Link { get; init; }
}

/// <summary>
/// Event payload describing a change to an <see cref="App"/>.
/// </summary>
public sealed class AppChangedEventArgs : EventArgs
{
    public int AppId { get; init; }
    public DataChangeKind Kind { get; init; }
}

/// <summary>
/// Process-wide hub that broadcasts entity changes so every open window can refresh
/// its title/color/config live. Registered as a singleton; injected into the (scoped)
/// services that perform persistence so all save paths publish automatically.
/// </summary>
public interface IDataChangeNotifier
{
    event EventHandler<LinkChangedEventArgs>? LinkChanged;
    event EventHandler<AppChangedEventArgs>? AppChanged;

    void NotifyLinkChanged(int linkId, DataChangeKind kind, Link? link = null);
    void NotifyAppChanged(int appId, DataChangeKind kind);
}
