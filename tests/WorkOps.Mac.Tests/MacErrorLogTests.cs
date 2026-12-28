using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Tests;

[CollectionDefinition("MacErrorLog", DisableParallelization = true)]
public sealed class MacErrorLogCollection;

/// <summary>The error log is process-wide, so these tests point it at a temp file and run alone.</summary>
[Collection("MacErrorLog")]
public sealed class MacErrorLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "WorkOps-Errors-" + Guid.NewGuid().ToString("N"));
    private string LogFile => Path.Combine(_dir, "nested", "errors.log");

    public MacErrorLogTests() => MacErrorLog.Install(LogFile);
    public void Dispose()
    {
        MacErrorLog.Install(MacErrorLog.DefaultFilePath());
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static Exception Thrown()
    {
        try { throw new InvalidOperationException("outer", new IOException("inner cause")); }
        catch (Exception ex) { return ex; }
    }

    [Fact]
    public void DefaultFilePath_IsInLibraryLogs() =>
        Assert.EndsWith(Path.Combine("Library", "Logs", "WorkOps", "errors.log"), MacErrorLog.DefaultFilePath());

    [Fact]
    public void Format_HasTimeWhatTypeMessageInnerAndStack()
    {
        var text = MacErrorLog.Format("Open Main Window failed", Thrown(),
            new DateTimeOffset(2026, 12, 28, 9, 5, 7, 42, TimeSpan.FromHours(-6)));
        Assert.StartsWith("=== 2026-12-28 09:05:07.042 -06:00 · WorkOps ", text);
        Assert.Contains("· Open Main Window failed", text);
        Assert.Contains("System.InvalidOperationException: outer", text);
        Assert.Contains("System.IO.IOException: inner cause", text);
        Assert.Contains(nameof(Thrown), text); // the stack trace
    }

    [Fact]
    public void Format_WithoutException_SaysSo() =>
        Assert.Contains("(no exception object)", MacErrorLog.Format("x", null, DateTimeOffset.UnixEpoch));

    [Fact]
    public void Write_CreatesTheFolderAndAppends()
    {
        MacErrorLog.Write("first", Thrown());
        MacErrorLog.Write("second", Thrown());
        var text = File.ReadAllText(LogFile);
        Assert.Equal(2, text.Split("=== ").Length - 1);
        Assert.Contains("· first", text);
        Assert.Contains("· second", text);
    }

    [Fact]
    public void Write_RotatesALargeFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
        File.WriteAllText(LogFile, new string('x', (int)MacErrorLog.MaxFileBytes + 1));
        MacErrorLog.Write("after rotation", Thrown());
        Assert.True(File.Exists(LogFile + ".old"));
        Assert.StartsWith("=== ", File.ReadAllText(LogFile));
    }

    [Fact]
    public void Write_UnwritablePath_DoesNotThrow()
    {
        Directory.CreateDirectory(LogFile); // a folder where the file should be
        Assert.Null(Record.Exception(() => MacErrorLog.Write("x", Thrown())));
    }

    [Fact]
    public void Guard_LogsAndSwallowsTheException()
    {
        MacErrorLog.Guard("Dock click", () => throw new InvalidOperationException("boom"));
        var text = File.ReadAllText(LogFile);
        Assert.Contains("· Dock click failed", text);
        Assert.Contains("boom", text);
    }

    [Fact]
    public void Guard_RunsTheActionWhenItSucceeds()
    {
        var ran = false;
        MacErrorLog.Guard("ok", () => ran = true);
        Assert.True(ran);
        Assert.False(File.Exists(LogFile));
    }

    [Fact]
    public void UnobservedTaskException_IsLogged()
    {
        static void Fault() => _ = Task.Run(() => throw new InvalidOperationException("lost task"));
        Fault();
        for (var i = 0; i < 50 && !(File.Exists(LogFile) && File.ReadAllText(LogFile).Contains("lost task")); i++)
        {
            Thread.Sleep(20);
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
        Assert.Contains("Unobserved task exception", File.ReadAllText(LogFile));
    }
}
