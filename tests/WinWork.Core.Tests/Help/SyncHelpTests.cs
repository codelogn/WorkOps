using System.Text.Json;
using System.Text.RegularExpressions;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.Help;

/// <summary>
/// The sync help exists in the Windows app, in the Mac app (the same topic files) and in docs/user.
/// These tests fail when a button is renamed or a step changes in only one of them.
/// </summary>
public class SyncHelpTests
{
    private const string TopicsFolder = "apps/desktop/WinWork.UI/Help/topics/";
    private const string WindowsLanPage = "apps/desktop/WinWork.UI/Views/SettingsWindow.LanSync.cs";
    private const string MacLanPage = "apps/mac/WorkOps.Mac/Views/PeerSyncPanel.cs";

    private static string Read(string path)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "WinWork.sln")))
                return File.ReadAllText(Path.Combine(dir.FullName, path)).ReplaceLineEndings("\n");
        throw new DirectoryNotFoundException("The repository root was not found above " + AppContext.BaseDirectory);
    }

    [Theory]
    [InlineData(LanSyncText.Share)]
    [InlineData(LanSyncText.Find)]
    [InlineData(LanSyncText.Test)]
    [InlineData(LanSyncText.CodesMatch)]
    [InlineData(LanSyncText.SyncNow)]
    public void LanTopic_UsesTheSharedLabels(string label) =>
        Assert.Contains("**" + label + "**", Read(TopicsFolder + "sync-lan.md"));

    [Theory]
    [InlineData("More options and troubleshooting", WindowsLanPage, MacLanPage)]
    [InlineData("Let paired devices copy saved server passwords", WindowsLanPage, MacLanPage)]
    [InlineData("Troubleshooting mode", WindowsLanPage, MacLanPage)]
    [InlineData("Copy log", WindowsLanPage, MacLanPage)]
    [InlineData("Unpair", WindowsLanPage, MacLanPage)]
    [InlineData("Remove", WindowsLanPage, MacLanPage)]
    [InlineData("Allow WorkOps through Windows Firewall", WindowsLanPage)]
    [InlineData("Copy server passwords", MacLanPage)]
    [InlineData("Allow", "apps/desktop/WinWork.UI/Views/LanPairingWindow.cs", "apps/mac/WorkOps.Mac/Views/LanPairingWindow.cs")]
    public void LanTopic_UsesTheLabelsOfTheScreens(string label, params string[] screens)
    {
        Assert.Contains("**" + label + "**", Read(TopicsFolder + "sync-lan.md"));
        Assert.All(screens, screen => Assert.Contains("\"" + label, Read(screen)));
    }

    [Theory]
    [InlineData("API Server URL")]
    [InlineData("Test Connection")]
    [InlineData("Authentication successful")]
    [InlineData("Save Connection")]
    [InlineData("Active storage mode")]
    [InlineData("Local Only (Offline)")]
    [InlineData("Local + Sync (Hybrid)")]
    [InlineData("Remote Only (API Server)")]
    [InlineData("Enable automatic sync")]
    [InlineData("Sync interval (seconds)")]
    [InlineData("Upload All Local Data")]
    [InlineData("Download All Remote Data")]
    [InlineData("Sync Now")]
    public void RemoteTopic_UsesTheWindowsLabels(string label)
    {
        Assert.Contains("**" + label, Read(TopicsFolder + "sync-remote.md"));
        Assert.Contains(label, Read("apps/desktop/WinWork.UI/Views/SettingsWindow.xaml.cs"));
    }

    [Theory]
    [InlineData("sync-lan.md", "LAN_SYNC.md")]
    [InlineData("sync-remote.md", "SYNC_USER_GUIDE.md")]
    public void Manual_HasEveryStepOfTheTopic(string topic, string guide)
    {
        var manual = Read("docs/user/" + guide);
        var steps = Read(TopicsFolder + topic).Split('\n').Where(l => Regex.IsMatch(l, @"^\d+\. ")).ToArray();
        Assert.NotEmpty(steps);
        Assert.All(steps, step => Assert.Contains(step + "\n", manual));
    }

    [Theory]
    [InlineData("sync-lan")]
    [InlineData("sync-remote")]
    public void Topic_IsListedAndSaysWhetherAKeyIsNeeded(string id)
    {
        using var index = JsonDocument.Parse(Read(TopicsFolder + "index.json"));
        var entry = index.RootElement.GetProperty("topics").EnumerateArray().Single(t => t.GetProperty("id").GetString() == id);
        Assert.Equal(id + ".md", entry.GetProperty("file").GetString());
        Assert.Contains("**Do I need a key?** No.", Read(TopicsFolder + id + ".md"));
    }
}
