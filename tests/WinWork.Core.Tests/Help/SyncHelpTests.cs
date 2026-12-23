using System.Text.Json;
using System.Text.RegularExpressions;

namespace WinWork.Core.Tests.Help;

/// <summary>
/// The sync help exists three times for the reader: in the Windows app, in the Mac app (the same topic files) and in
/// docs/user/SYNC_USER_GUIDE.md. These tests fail when a button is renamed or a step changes in only one of them.
/// </summary>
public class SyncHelpTests
{
    private const string TopicsFolder = "apps/desktop/WinWork.UI/Help/topics/";

    private static string Read(string path)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "WinWork.sln")))
                return File.ReadAllText(Path.Combine(dir.FullName, path)).ReplaceLineEndings("\n");
        throw new DirectoryNotFoundException("The repository root was not found above " + AppContext.BaseDirectory);
    }

    [Theory]
    [InlineData("Share on local network")]
    [InlineData("Allow WorkOps through Windows Firewall (Private networks)")]
    [InlineData("Generate / regenerate API key")]
    [InlineData("Copy new API key")]
    [InlineData("Find WorkOps on my network")]
    [InlineData("Check address")]
    [InlineData("Selected host's API key")]
    [InlineData("Test & pair selected host")]
    [InlineData("Enable automatic sync")]
    [InlineData("Let paired devices copy saved server passwords")]
    [InlineData("Local Only (Offline)")]
    public void LanTopic_UsesTheWindowsLabels(string label)
    {
        Assert.Contains("**" + label + "**", Read(TopicsFolder + "sync-lan.md"));
        Assert.Contains(label, Read("apps/desktop/WinWork.UI/Views/SettingsWindow.xaml.cs"));
    }

    [Theory]
    [InlineData("Share on local network")]
    [InlineData("Copy key")]
    [InlineData("Regenerate API key")]
    [InlineData("Find devices")]
    [InlineData("Check address")]
    [InlineData("Pair with key")]
    [InlineData("Unpair")]
    [InlineData("Review conflicts")]
    public void LanTopic_UsesTheMacLabels(string label)
    {
        Assert.Contains("**" + label + "**", Read(TopicsFolder + "sync-lan.md"));
        Assert.Contains("\"" + label + "\"", Read("apps/mac/WorkOps.Mac/Views/PeerSyncPanel.cs"));
    }

    [Theory]
    [InlineData("API Server URL")]
    [InlineData("Test Connection")]
    [InlineData("Save Connection")]
    [InlineData("Active storage mode")]
    [InlineData("Local + Sync (Hybrid)")]
    [InlineData("Remote Only (API Server)")]
    [InlineData("Enable automatic sync")]
    [InlineData("Upload All Local Data")]
    [InlineData("Download All Remote Data")]
    [InlineData("Sync Now")]
    public void RemoteTopic_UsesTheWindowsLabels(string label)
    {
        Assert.Contains(label, Read(TopicsFolder + "sync-remote.md"));
        Assert.Contains(label, Read("apps/desktop/WinWork.UI/Views/SettingsWindow.xaml.cs"));
    }

    [Theory]
    [InlineData("sync-lan.md")]
    [InlineData("sync-remote.md")]
    public void Manual_HasEveryStepOfTheTopic(string topic)
    {
        var manual = Read("docs/user/SYNC_USER_GUIDE.md");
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
        Assert.Contains("**Do I need a key?**", Read(TopicsFolder + id + ".md"));
    }
}
