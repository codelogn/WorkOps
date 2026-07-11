using WinWork.Core.Errors;

namespace WinWork.Core.Tests.Errors;

public class WinWorkErrorTests
{
    [Fact]
    public void All_ContainsExpectedFamilies()
    {
        Assert.NotEmpty(WinWorkError.All);
        Assert.Contains(WinWorkError.All, e => e.Code.StartsWith("WW-1"));
        Assert.Contains(WinWorkError.All, e => e.Code.StartsWith("WW-2"));
        Assert.Contains(WinWorkError.All, e => e.Code.StartsWith("WW-3"));
    }

    [Theory]
    [InlineData("WW-1001", "INSTALL_INCOMPLETE")]
    [InlineData("WW-1002", "WEBVIEW2_MISSING_INSTALLER")]
    [InlineData("WW-1003", "WEBVIEW2_INSTALL_FAILED")]
    [InlineData("WW-2001", "DB_INTEGRITY")]
    [InlineData("WW-2002", "DB_SCHEMA")]
    [InlineData("WW-2003", "DB_BACKUP")]
    [InlineData("WW-2004", "DB_INIT")]
    [InlineData("WW-3001", "STARTUP_HOST")]
    [InlineData("WW-3002", "STARTUP_SERVICE_CONFIG")]
    [InlineData("WW-3003", "STARTUP_FALLBACK")]
    [InlineData("WW-3004", "STARTUP_GENERIC")]
    public void TryGetByCode_ReturnsCatalogEntry(string code, string name)
    {
        var error = WinWorkError.TryGetByCode(code);
        Assert.NotNull(error);
        Assert.Equal(code, error!.Code);
        Assert.Equal(name, error.Name);
        Assert.False(string.IsNullOrWhiteSpace(error.DefaultMessage));
    }

    [Fact]
    public void TryGetByCode_IsCaseInsensitive()
    {
        var error = WinWorkError.TryGetByCode("ww-2001");
        Assert.Same(WinWorkError.DatabaseIntegrity, error);
    }

    [Fact]
    public void TryGetByName_FindsKnownName()
    {
        var error = WinWorkError.TryGetByName("DB_SCHEMA");
        Assert.Same(WinWorkError.DatabaseSchema, error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("WW-9999")]
    [InlineData("NOT_A_REAL_ERROR")]
    public void TryGet_Unknown_ReturnsNull(string? key)
    {
        Assert.Null(WinWorkError.TryGetByCode(key));
        Assert.Null(WinWorkError.TryGetByName(key));
        Assert.False(WinWorkError.TryGet(key, out var error));
        Assert.Null(error);
    }

    [Fact]
    public void FormatHeader_IncludesCodeAndName()
    {
        var header = WinWorkError.IncompleteInstall.FormatHeader();
        Assert.Contains("WW-1001", header);
        Assert.Contains("INSTALL_INCOMPLETE", header);
    }

    [Fact]
    public void FormatForLog_IncludesCodeAndOptionalExtra()
    {
        var line = WinWorkError.DatabaseIntegrity.FormatForLog("integrity=fail");
        Assert.Contains("[WW-2001]", line);
        Assert.Contains("DB_INTEGRITY", line);
        Assert.Contains("integrity=fail", line);
    }

    [Fact]
    public void Codes_AreUnique()
    {
        var codes = WinWorkError.All.Select(e => e.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void StartupErrors_MapToTroubleshootingHelp()
    {
        Assert.Equal("troubleshooting", WinWorkError.DatabaseSchema.HelpTopicId);
        Assert.Equal("troubleshooting", WinWorkError.StartupGeneric.HelpTopicId);
    }
}
