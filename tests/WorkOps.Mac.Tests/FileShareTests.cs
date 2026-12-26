using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using WinWork.Core.FileSharing;
using WinWork.Models;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

/// <summary>File sharing between two whole workspaces: real databases, real pairing, real HTTPS.</summary>
[Collection("Mac LAN listener")]
public sealed class FileShareTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "WorkOps-Files-" + Guid.NewGuid().ToString("N"));
    public FileShareTests() => Directory.CreateDirectory(_directory);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_directory, true); } catch (IOException) { } }

    private sealed class Pair(MacWorkspace office, MacWorkspace mac) : IDisposable
    {
        public MacWorkspace Office { get; } = office; public MacWorkspace Mac { get; } = mac;
        public void Dispose() { Mac.Dispose(); Office.Dispose(); }
    }

    private string Folder(string name) => Path.Combine(_directory, name);
    private string Write(string path, string text)
    {
        path = Path.Combine(_directory, path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        return path;
    }

    private async Task<Pair> PairedAsync()
    {
        var process = new FakeProcess();
        var pair = new Pair(new(Folder("office.db"), new FakeProcess()), new(Folder("mac.db"), process));
        foreach (var (workspace, name) in new[] { (pair.Office, "office"), (pair.Mac, "mac") })
        {
            await workspace.InitializeAsync(); await workspace.PeerSync.RestoreAsync(); await workspace.Files.StartAsync();
            await workspace.Files.SetReceiveFolderAsync(Folder(name + "-received"));
        }
        await MacPairing.ShareAsync(pair.Office);
        await MacPairing.PairAsync(pair.Office, pair.Mac, process);
        return pair;
    }

    private static async Task Until(Func<bool> done, string what)
    {
        for (var end = DateTime.UtcNow.AddSeconds(30); DateTime.UtcNow < end; await Task.Delay(50)) if (done()) return;
        Assert.Fail("Timed out waiting: " + what);
    }

    [Fact]
    public async Task Files_OffByDefault_AndBothSidesHaveToTurnItOn()
    {
        using var pair = await PairedAsync();
        Assert.False(pair.Mac.Files.Enabled); Assert.Empty(pair.Mac.Files.Peers());
        Assert.Contains("off on this computer", pair.Mac.Files.StatusText);
        Assert.Throws<InvalidOperationException>(() => { _ = pair.Mac.Files.SendAsync(["x"], new("a", "b", "", true)); });
        await pair.Mac.Files.SetEnabledAsync(true);
        await Until(() => pair.Mac.Files.StatusText.Contains("off on Host"), "the Mac to say it is off there");
        await pair.Office.Files.SetEnabledAsync(true);
        await Until(() => pair.Mac.Files.Peers().Any(p => p.Online) && pair.Office.Files.Peers().Any(p => p.Online), "both to connect");
    }

    [Fact]
    public async Task PairedWorkspaces_SendShelfAndFolder_WorkBothWays()
    {
        using var pair = await PairedAsync();
        await pair.Office.Files.SetEnabledAsync(true); await pair.Mac.Files.SetEnabledAsync(true);
        await Until(() => pair.Mac.Files.Peers().Any(p => p.Online) && pair.Office.Files.Peers().Any(p => p.Online), "both to connect");

        await pair.Office.Files.SendAsync([Write("to-mac.txt", "from the office")], pair.Office.Files.Peers()[0]);
        await pair.Mac.Files.SendAsync([Write("to-office.txt", "from the mac")], pair.Mac.Files.Peers()[0]);
        await Until(() => File.Exists(Folder("mac-received/to-mac.txt")) && File.Exists(Folder("office-received/to-office.txt")), "both files");

        await pair.Office.Files.Engine.ShelveAsync([Write("shelved.txt", "on the shelf")]);
        await Until(() => pair.Mac.Files.OthersShelves().Count == 1, "the shelf to show");
        await pair.Mac.Files.TakeAsync(pair.Mac.Files.OthersShelves()[0]);
        await Until(() => File.Exists(Folder("mac-received/shelved.txt")), "the shelved file");

        Write("office-shared/a.txt", "shared");
        await pair.Office.Files.SetFolderAsync(true, Folder("office-shared")); await pair.Mac.Files.SetFolderAsync(true, Folder("mac-shared"));
        await Until(() => File.Exists(Folder("mac-shared/a.txt")), "the shared file");
        Write("mac-shared/b.txt", "back");
        await Until(() => File.Exists(Folder("office-shared/b.txt")), "the file the other way");

        // Removing the device cuts it off at once.
        await pair.Office.PeerSync.Manager.RemoveDeviceAsync((await pair.Office.PeerSync.Manager.GetDevicesAsync())[0].Id);
        await Until(() => pair.Mac.Files.StatusText.Contains("unpair, then pair again"), "the Mac to say it was removed");
    }

    [Fact]
    public async Task Settings_SurviveARestart()
    {
        using (var first = new MacWorkspace(Folder("one.db"), new FakeProcess()))
        {
            await first.InitializeAsync(); await first.Files.StartAsync();
            await first.Files.SetEnabledAsync(true); await first.Files.SetReceiveFolderAsync(Folder("in")); await first.Files.SetFolderAsync(true, Folder("shared"));
            await Assert.ThrowsAsync<ArgumentException>(() => first.Files.SetReceiveFolderAsync("relative"));
        }
        using var second = new MacWorkspace(Folder("one.db"), new FakeProcess());
        await second.InitializeAsync(); await second.Files.StartAsync();
        Assert.True(second.Files.Enabled); Assert.True(second.Files.FolderEnabled);
        Assert.Equal((Folder("in"), Folder("shared")), (second.Files.Engine.ReceiveFolder, second.Files.FolderPath));
    }

    [AvaloniaFact]
    public async Task Window_ShowsTransfersShelfAndFolder_AndItsButtonsWork()
    {
        using var pair = await PairedAsync();
        await pair.Office.Files.SetEnabledAsync(true); await pair.Mac.Files.SetEnabledAsync(true);
        await Until(() => pair.Mac.Files.Peers().Any(p => p.Online), "the Mac to connect");
        string? revealed = null;
        var window = new FileShareWindow(pair.Mac.Files, path => { revealed = path; return Task.CompletedTask; });
        window.ApplyAppearance(await pair.Mac.ReadPreferencesAsync());
        window.Show();
        try
        {
            await pair.Office.Files.SendAsync([Write("Holiday plan.pdf", new string('x', 40_000))], pair.Office.Files.Peers()[0]);
            await window.SendAsync([Write("Budget.xlsx", new string('y', 90_000))]);
            await pair.Mac.Files.Engine.ShelveAsync([Write("Contract.docx", "c")]); await pair.Office.Files.Engine.ShelveAsync([Write("Photos/1.jpg", "p")[..^"/1.jpg".Length]]);
            await pair.Office.Files.SetFolderAsync(true, Folder("office-shared")); await pair.Mac.Files.SetFolderAsync(true, Folder("mac-shared"));
            await Until(() => pair.Mac.Files.Engine.Jobs().Count(j => j.State == FileJobState.Done) == 2 && pair.Mac.Files.OthersShelves().Count == 1 && pair.Mac.Files.FolderText.StartsWith("Up to date"), "everything to settle");
            window.Draw(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var words = window.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text ?? "").ToArray();
            foreach (var expected in new[] { "Connected to Host", "Holiday plan.pdf", "Budget.xlsx", "Contract.docx", "Photos", "Up to date: 0 files." }) Assert.Contains(expected, words);
            Button Find(string label) => window.GetLogicalDescendants().OfType<Button>().First(b => b.Content as string == label && b.IsVisible);
            // The button in the received file's own row.
            window.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == "Holiday plan.pdf").GetLogicalAncestors().OfType<DockPanel>().First()
                .GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Show in Finder").RaiseEvent(new(Button.ClickEvent));
            Assert.Equal(Folder("mac-received/Holiday plan.pdf"), revealed);
            Find("Take off").RaiseEvent(new(Button.ClickEvent));
            Assert.Empty(pair.Mac.Files.Engine.Shelf());
            window.Height = 1250; window.Draw(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            if (Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") is { Length: > 0 } output) { Directory.CreateDirectory(output); frame.Save(Path.Combine(output, "share-files-headless.png")); }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ItemMenu_FileItem_OffersSendingOnlyWhileFileSharingIsOn()
    {
        using var workspace = new MacWorkspace(Folder("menu.db"), new FakeProcess());
        await workspace.InitializeAsync(); await workspace.Files.StartAsync();
        var main = new MainWindow(workspace);
        var item = new Link { Name = "a", Type = LinkType.FilePath, Url = Write("a.txt", "a") };
        string[] Headers() => main.BuildItemMenu(item).Items.OfType<MenuItem>().Select(m => (string)m.Header!).ToArray();
        Assert.DoesNotContain("Send to device", Headers());
        await workspace.Files.SetEnabledAsync(true);
        Assert.Contains("Send to device", Headers());
        main.Close();
    }
}
