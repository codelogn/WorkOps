using System;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.Services;

/// <summary>
/// Shared helper to create a new Spreadsheet link and open it immediately.
/// Used by the Dock Bar, MainWindow toolbar, and anywhere else a one-click
/// "New Spreadsheet" action is needed.
/// </summary>
public static class SpreadsheetLauncher
{
    public static async Task CreateAndOpenAsync()
    {
        var services = (Application.Current as App)?.Services;
        if (services == null) return;

        var linkService = services.GetRequiredService<ILinkService>();

        var link = new Link
        {
            Name = $"Spreadsheet {DateTime.Now:MMM d, HH:mm}",
            Type = LinkType.Spreadsheet,
            SpreadsheetConfigJson = SpreadsheetConfig.CreateDefault().ToJson()
        };

        var created = await linkService.CreateLinkAsync(link);
        await linkService.OpenLinkAsync(created.Id);
    }
}
