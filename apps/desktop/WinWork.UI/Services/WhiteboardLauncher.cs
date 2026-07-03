using System;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.Services;

/// <summary>
/// Shared helper to create a new Whiteboard link and open it immediately.
/// Used by the Dock Bar, MainWindow toolbar, and anywhere else a one-click
/// "New Whiteboard" action is needed.
/// </summary>
public static class WhiteboardLauncher
{
    public static async Task CreateAndOpenAsync()
    {
        // Resolve from the ROOT provider (not a new scope): the whiteboard-open event
        // handlers in App.xaml.cs are subscribed on the root-scope LinkOpenerService,
        // so opening through a different scope would fire an event nobody listens to.
        var services = (Application.Current as App)?.Services;
        if (services == null) return;

        var linkService = services.GetRequiredService<ILinkService>();

        var link = new Link
        {
            Name = $"Whiteboard {DateTime.Now:MMM d, HH:mm}",
            Type = LinkType.Whiteboard,
            WhiteboardConfigJson = null // starts blank; template picker shows on first open
        };

        var created = await linkService.CreateLinkAsync(link);
        await linkService.OpenLinkAsync(created.Id);
    }
}
