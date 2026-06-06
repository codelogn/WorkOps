using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

/// <summary>
/// ReadFileComponent / WriteFileComponent — sandboxed file I/O constrained to a BasePath.
/// Each test uses a unique temp directory as BasePath, cleaned up in Dispose. Config keys
/// (BasePath, RelativePath, Append) are PascalCase; serialized via anonymous objects so the
/// Windows backslashes in paths are JSON-escaped correctly.
/// </summary>
public class FileComponentTests : IDisposable
{
    private readonly string _tempDir;

    public FileComponentTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "winwork-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); }
        catch { /* best-effort cleanup */ }
    }

    private static string Config(object cfg) => JsonSerializer.Serialize(cfg);

    // ── Round-trip ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Write_ThenRead_RoundTripsContent()
    {
        var writeOut = await new WriteFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "note.txt", ["content"] = "hello world" },
            Config(new { BasePath = _tempDir }), default);
        Assert.True((bool)writeOut["written"]);

        var readOut = await new ReadFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "note.txt" },
            Config(new { BasePath = _tempDir }), default);
        Assert.True((bool)readOut["exists"]);
        Assert.Equal("hello world", readOut["content"]);
    }

    [Fact]
    public async Task Write_CreatesNestedDirectories()
    {
        var writeOut = await new WriteFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "sub/deep/file.txt", ["content"] = "x" },
            Config(new { BasePath = _tempDir }), default);
        Assert.True((bool)writeOut["written"]);
        Assert.True(File.Exists(Path.Combine(_tempDir, "sub", "deep", "file.txt")));
    }

    [Fact]
    public async Task Write_Append_AppendsToExistingFile()
    {
        var baseCfg = Config(new { BasePath = _tempDir });
        await new WriteFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "log.txt", ["content"] = "a" }, baseCfg, default);
        await new WriteFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "log.txt", ["content"] = "b" },
            Config(new { BasePath = _tempDir, Append = true }), default);

        var readOut = await new ReadFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "log.txt" }, baseCfg, default);
        Assert.Equal("ab", readOut["content"]);
    }

    // ── ReadFile edge cases ───────────────────────────────────────────────────

    [Fact]
    public async Task Read_NonExistentFile_ReturnsExistsFalse()
    {
        var readOut = await new ReadFileComponent().ExecuteAsync(
            new() { ["relativePath"] = "missing.txt" },
            Config(new { BasePath = _tempDir }), default);
        Assert.False((bool)readOut["exists"]);
        Assert.Equal(string.Empty, readOut["content"]);
    }

    // ── Sandbox enforcement ───────────────────────────────────────────────────

    [Fact]
    public async Task Write_PathTraversal_IsRejected()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WriteFileComponent().ExecuteAsync(
                new() { ["relativePath"] = "../escape.txt", ["content"] = "x" },
                Config(new { BasePath = _tempDir }), default));
    }

    [Fact]
    public async Task Read_PathTraversal_IsRejected()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ReadFileComponent().ExecuteAsync(
                new() { ["relativePath"] = "../../escape.txt" },
                Config(new { BasePath = _tempDir }), default));
    }

    [Fact]
    public async Task Write_MissingBasePath_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WriteFileComponent().ExecuteAsync(
                new() { ["relativePath"] = "x.txt", ["content"] = "y" },
                "{}", default));
    }

    [Fact]
    public async Task Read_MissingBasePath_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ReadFileComponent().ExecuteAsync(
                new() { ["relativePath"] = "x.txt" }, "{}", default));
    }
}
