namespace WorkOps.Mac.Platform;

public static class MacPaths
{
    // ApplicationData is ~/Library/Application Support on macOS.
    public static string DataDirectory => UnderApplicationSupport(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
    public static string UnderApplicationSupport(string applicationSupport)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationSupport);
        if (!Path.IsPathFullyQualified(applicationSupport))
            throw new ArgumentException("Application Support must be an absolute path.", nameof(applicationSupport));
        return Path.Combine(applicationSupport, "WorkOps");
    }
    public static string DatabasePath => Path.Combine(DataDirectory, "workops.db");
    public static string[] BrowserRoots(string applicationSupport) =>
        [Path.Combine(applicationSupport, "Google", "Chrome"),
         Path.Combine(applicationSupport, "Microsoft Edge")];
}
