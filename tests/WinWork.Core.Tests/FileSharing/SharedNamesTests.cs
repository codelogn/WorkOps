using WinWork.Core.FileSharing;

namespace WinWork.Core.Tests.FileSharing;

public sealed class SharedNamesTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetFullPath(Path.GetTempPath()), "workops-names-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("a:b?.txt", "a_b_.txt")]
    [InlineData("back\\slash", "back_slash")]
    [InlineData("ends with dot. ", "ends with dot")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("com1.tar.gz", "_com1.tar.gz")]
    [InlineData("console.txt", "console.txt")]
    [InlineData("..", "file")]
    [InlineData("", "file")]
    [InlineData("   ", "file")]
    [InlineData("desktop.ini", "_desktop.ini")]
    [InlineData(".workops", "_.workops")]
    [InlineData(".env", ".env")]
    [InlineData("invoice\u202Efdp.exe", "invoicefdp.exe")]
    [InlineData("line\nbreak", "line_break")]
    public void Clean_AnyName_IsLegalOnBothSystems(string name, string expected) => Assert.Equal(expected, SharedNames.Clean(name));

    [Fact]
    public void Clean_DecomposedAccent_BecomesOneCharacter() => Assert.Equal("caf\u00E9.txt", SharedNames.Clean("cafe\u0301.txt"));

    [Fact]
    public void Clean_VeryLongName_KeepsExtensionAndFits()
    {
        var name = SharedNames.Clean(new string('é', 400) + ".jpeg");
        Assert.EndsWith(".jpeg", name);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(name) <= 240);
    }

    [Theory]
    [InlineData("../../etc/passwd", "etc/passwd")]
    [InlineData("/absolute/file", "absolute/file")]
    [InlineData("Trip//a.jpg", "Trip/a.jpg")]
    [InlineData("C:\\Windows\\system.ini", "C__Windows_system.ini")]
    public void CleanPath_EscapeAttempts_StayInside(string path, string expected) => Assert.Equal(expected, SharedNames.CleanPath(path));

    [Theory]
    [InlineData("Trip/a.jpg", true)]
    [InlineData("a", true)]
    [InlineData("../a", false)]
    [InlineData("a/../b", false)]
    [InlineData("/a", false)]
    [InlineData("a/", false)]
    [InlineData("a:b", false)]
    [InlineData("aux/x", false)]
    [InlineData("", false)]
    public void IsPortable_Path_OnlyWhenUnchangedOnBothSystems(string path, bool expected) => Assert.Equal(expected, SharedNames.IsPortable(path));

    [Theory]
    [InlineData(".DS_Store", true)]
    [InlineData("Thumbs.db", true)]
    [InlineData("~$budget.xlsx", true)]
    [InlineData("._photo.jpg", true)]
    [InlineData("movie.crdownload", true)]
    [InlineData(".workops", true)]
    [InlineData(".gitignore", false)]
    [InlineData("notes.txt", false)]
    public void IsJunk_SystemFiles_AreSkipped(string name, bool expected) => Assert.Equal(expected, SharedNames.IsJunk(name));

    [Fact]
    public void Inside_UnsafePath_Throws()
    {
        Assert.Throws<IOException>(() => SharedNames.Inside(_folder, "../x"));
        Assert.Throws<ArgumentException>(() => SharedNames.Inside("relative", "x"));
        Assert.Equal(Path.Combine(_folder, "a", "b.txt"), SharedNames.Inside(_folder, "a/b.txt"));
    }

    [Fact]
    public void Inside_ThroughALink_Throws()
    {
        if (OperatingSystem.IsWindows()) return; // Making links there needs extra rights.
        Directory.CreateSymbolicLink(Path.Combine(_folder, "out"), Path.GetTempPath());
        Assert.Throws<IOException>(() => SharedNames.Inside(_folder, "out/x.txt"));
    }

    [Fact]
    public void Free_TakenName_CountsUp()
    {
        Assert.Equal("a.txt", Path.GetFileName(SharedNames.Free(_folder, "a.txt")));
        File.WriteAllText(Path.Combine(_folder, "a.txt"), "");
        Assert.Equal("a (2).txt", Path.GetFileName(SharedNames.Free(_folder, "a.txt")));
        Directory.CreateDirectory(Path.Combine(_folder, "a (2).txt"));
        Assert.Equal("a (3).txt", Path.GetFileName(SharedNames.Free(_folder, "a.txt")));
        File.WriteAllText(Path.Combine(_folder, ".env"), "");
        Assert.Equal(".env (2)", Path.GetFileName(SharedNames.Free(_folder, ".env")));
    }
}
