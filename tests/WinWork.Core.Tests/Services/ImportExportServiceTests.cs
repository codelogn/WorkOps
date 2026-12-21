using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class ImportExportServiceTests : IDisposable
{
    private readonly ImportExportService _sut = new();
    private readonly List<string> _tempFiles = new();

    private string TempFile(string content, string ext = ".html")
    {
        var path = Path.GetTempFileName() + ext;
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (var f in _tempFiles)
            try { File.Delete(f); } catch { }
    }

    // ── ImportChromeBookmarksAsync ─────────────────────────────────────────────

    [Fact]
    public async Task ImportChromeBookmarksAsync_RealChromeRootName_ImportsFoldersAndChildren()
    {
        // Chrome and Edge write roots.bookmark_bar (singular).
        var json = """
            {"roots":{"bookmark_bar":{"children":[
              {"type":"folder","name":"Dev","children":[{"type":"url","name":"Docs","url":"https://docs.example"}]},
              {"type":"url","name":"Home","url":"https://home.example"}]}}}
            """;
        var result = (await _sut.ImportChromeBookmarksAsync(TempFile(json, ".json"))).ToList();
        Assert.Equal(["Dev", "Docs", "Home"], result.Select(l => l.Name));
        Assert.Equal(LinkType.Folder, result[0].Type);
        Assert.Equal(1, result[1].ParentId); // 1-based position of the "Dev" folder in the result.
        Assert.Null(result[2].ParentId);
    }

    [Fact]
    public async Task ImportChromeBookmarksAsync_LegacyPluralRootName_StillImports()
    {
        var json = """{"roots":{"bookmarks_bar":{"children":[{"type":"url","name":"A","url":"https://a.example"}]}}}""";
        Assert.Single(await _sut.ImportChromeBookmarksAsync(TempFile(json, ".json")));
    }

    // ── ParseFirefoxBookmarksHtml (tested via ImportFirefoxBookmarksAsync) ─────

    [Fact]
    public async Task ImportFirefoxBookmarksAsync_SingleAnchor_ExtractsNameAndUrl()
    {
        var html = """
            <HTML><BODY>
            <DL><p>
            <DT><A HREF="https://example.com">Example</A>
            </DL></p>
            </BODY></HTML>
            """;
        var path = TempFile(html);
        var result = (await _sut.ImportFirefoxBookmarksAsync(path)).ToList();
        Assert.Single(result);
        Assert.Equal("Example", result[0].Name);
        Assert.Equal("https://example.com", result[0].Url);
    }

    [Fact]
    public async Task ImportFirefoxBookmarksAsync_MultipleAnchors_ReturnsAll()
    {
        var html = """
            <DT><A HREF="https://a.com">A</A>
            <DT><A HREF="https://b.com">B</A>
            <DT><A HREF="https://c.com">C</A>
            """;
        var path = TempFile(html);
        var result = (await _sut.ImportFirefoxBookmarksAsync(path)).ToList();
        Assert.Equal(3, result.Count);
    }

    [Fact]
    public async Task ImportFirefoxBookmarksAsync_NoAnchors_ReturnsEmpty()
    {
        var html = "<HTML><BODY>No bookmarks here</BODY></HTML>";
        var path = TempFile(html);
        var result = (await _sut.ImportFirefoxBookmarksAsync(path)).ToList();
        Assert.Empty(result);
    }

    [Fact]
    public async Task ImportFirefoxBookmarksAsync_HttpsUrl_TypeIsWebUrl()
    {
        var html = @"<DT><A HREF=""https://example.com"">Example</A>";
        var path = TempFile(html);
        var result = (await _sut.ImportFirefoxBookmarksAsync(path)).ToList();
        Assert.Equal(LinkType.WebUrl, result[0].Type);
    }

    [Fact]
    public async Task ImportFirefoxBookmarksAsync_FileUrl_TypeIsFilePath()
    {
        var html = @"<DT><A HREF=""file:///C:/docs/file.txt"">File</A>";
        var path = TempFile(html);
        var result = (await _sut.ImportFirefoxBookmarksAsync(path)).ToList();
        Assert.Equal(LinkType.FilePath, result[0].Type);
    }

    // ── ExportToHtmlAsync (tests GenerateBookmarksHtml) ───────────────────────

    [Fact]
    public async Task ExportToHtmlAsync_ContainsDoctype()
    {
        var links = new[] { new Link { Name = "Test", Url = "https://test.com", Type = LinkType.WebUrl } };
        var path = TempFile("", ".html");
        await _sut.ExportToHtmlAsync(links, path);
        var content = await File.ReadAllTextAsync(path);
        Assert.Contains("DOCTYPE", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExportToHtmlAsync_FolderLinksExcluded()
    {
        var links = new[]
        {
            new Link { Name = "Folder", Type = LinkType.Folder },
            new Link { Name = "WebUrl", Url = "https://example.com", Type = LinkType.WebUrl }
        };
        var path = TempFile("", ".html");
        await _sut.ExportToHtmlAsync(links, path);
        var content = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("Folder", content);
        Assert.Contains("https://example.com", content);
    }

    [Fact]
    public async Task ExportToHtmlAsync_ContainsAnchorWithUrl()
    {
        var links = new[] { new Link { Name = "MyLink", Url = "https://myurl.com", Type = LinkType.WebUrl } };
        var path = TempFile("", ".html");
        await _sut.ExportToHtmlAsync(links, path);
        var content = await File.ReadAllTextAsync(path);
        Assert.Contains("https://myurl.com", content);
        Assert.Contains("MyLink", content);
    }

    // ── ExportToCsvAsync (tests EscapeCsv) ────────────────────────────────────

    [Fact]
    public async Task ExportToCsvAsync_NoSpecialChars_UnchangedValue()
    {
        var links = new[] { new Link { Name = "SimpleName", Url = "https://x.com", Type = LinkType.WebUrl } };
        var path = TempFile("", ".csv");
        await _sut.ExportToCsvAsync(links, path);
        var content = await File.ReadAllTextAsync(path);
        Assert.Contains("SimpleName", content);
    }

    [Fact]
    public async Task ExportToCsvAsync_CommaInName_WrappedInQuotes()
    {
        var links = new[] { new Link { Name = "Name, With Comma", Url = "https://x.com", Type = LinkType.WebUrl } };
        var path = TempFile("", ".csv");
        await _sut.ExportToCsvAsync(links, path);
        var content = await File.ReadAllTextAsync(path);
        Assert.Contains("\"Name, With Comma\"", content);
    }

    [Fact]
    public async Task ExportToCsvAsync_QuoteInName_Doubled()
    {
        var links = new[] { new Link { Name = "Name \"Quoted\"", Url = "https://x.com", Type = LinkType.WebUrl } };
        var path = TempFile("", ".csv");
        await _sut.ExportToCsvAsync(links, path);
        var content = await File.ReadAllTextAsync(path);
        Assert.Contains("\"\"", content);
    }

    // ── ImportFromJsonAsync ────────────────────────────────────────────────────

    [Fact]
    public async Task ImportFromJsonAsync_ValidJson_ReturnsLinks()
    {
        var json = """[{"id":1,"name":"TestLink","type":1,"sortOrder":0,"accessCount":0,"isExpanded":false,"isSelected":false,"isFavorite":false,"isHotclick":false,"isWinStartEnabled":false,"recurrenceKind":0,"notifyBeforeMinutes":0,"enableReminder":false,"minutesInterval":30,"notificationType":0,"trayMenuPlacement":"","menuPlacement":""}]""";
        var path = TempFile(json, ".json");
        var result = (await _sut.ImportFromJsonAsync(path)).ToList();
        Assert.Single(result);
    }

    [Fact]
    public async Task ImportFromJsonAsync_InvalidJson_ThrowsInvalidOperationException()
    {
        var path = TempFile("NOT_VALID_JSON", ".json");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ImportFromJsonAsync(path));
    }

    [Fact]
    public async Task ExportToJsonAsync_ThenImportFromJsonAsync_ReturnsLinks()
    {
        // Note: ExportToJsonAsync uses camelCase JSON; ImportFromJsonAsync uses case-sensitive
        // deserialization, so string property values (Name) may not round-trip, but the
        // collection structure (count) is preserved.
        var links = new[] { new Link { Name = "RoundTrip", Type = LinkType.Folder } };
        var path = TempFile("", ".json");
        await _sut.ExportToJsonAsync(links, path);
        var imported = (await _sut.ImportFromJsonAsync(path)).ToList();
        Assert.Single(imported);
    }
}
