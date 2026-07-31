namespace WinWork.Core.Errors;

/// <summary>
/// Stable WW-#### error catalog for install / startup / database failures.
/// </summary>
public sealed class WinWorkError
{
    private static readonly Dictionary<string, WinWorkError> ByCode =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, WinWorkError> ByName =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly List<WinWorkError> AllList = new();

    public string Code { get; }
    public string Name { get; }
    public string DefaultMessage { get; }
    public string? LogHint { get; }
    public string? HelpTopicId { get; }

    private WinWorkError(string code, string name, string defaultMessage, string? logHint = null, string? helpTopicId = null)
    {
        Code = code;
        Name = name;
        DefaultMessage = defaultMessage;
        LogHint = logHint;
        HelpTopicId = helpTopicId;
    }

    public static IReadOnlyList<WinWorkError> All => AllList;

    // INSTALL_*
    public static WinWorkError IncompleteInstall { get; } = Register(
        "WW-1001", "INSTALL_INCOMPLETE",
        "Some WorkOps components are missing from the install folder.",
        "Re-extract the release zip or re-run run_and_publish.ps1 so wwwroot and WebView2 bootstrapper are present.",
        "troubleshooting");

    public static WinWorkError WebView2InstallerMissing { get; } = Register(
        "WW-1002", "WEBVIEW2_MISSING_INSTALLER",
        "WebView2 Runtime is required but the installer was not found in the install folder.",
        "Install Microsoft Edge WebView2 Runtime, or restore MicrosoftEdgeWebview2Setup.exe next to WinWork.UI.exe.",
        "troubleshooting");

    public static WinWorkError WebView2InstallFailed { get; } = Register(
        "WW-1003", "WEBVIEW2_INSTALL_FAILED",
        "Failed to install WebView2 Runtime automatically.",
        "Install WebView2 manually from https://go.microsoft.com/fwlink/p/?LinkId=2124703",
        "troubleshooting");

    // DB_*
    public static WinWorkError DatabaseIntegrity { get; } = Register(
        "WW-2001", "DB_INTEGRITY",
        "WorkOps detected a problem with your database file. Migration has been blocked to prevent data loss.",
        "Try restoring from a backup in Documents\\WinWork\\Backups.",
        "troubleshooting");

    public static WinWorkError DatabaseSchema { get; } = Register(
        "WW-2002", "DB_SCHEMA",
        "WorkOps could not complete all database schema updates.",
        "Try restoring from a backup, then contact support with Settings → Help → System Info & Logs.",
        "troubleshooting");

    public static WinWorkError DatabaseBackupFailed { get; } = Register(
        "WW-2003", "DB_BACKUP",
        "WorkOps could not create a backup before upgrading your database.",
        "Continuing without a backup may risk data loss if the upgrade fails.",
        "troubleshooting");

    public static WinWorkError DatabaseInit { get; } = Register(
        "WW-2004", "DB_INIT",
        "Failed to initialize the WorkOps database.",
        "Check that the database path is writable and not locked by another process.",
        "troubleshooting");

    // STARTUP_*
    public static WinWorkError StartupHostFailed { get; } = Register(
        "WW-3001", "STARTUP_HOST",
        "Failed to initialize application services.",
        "See the startup log for host/DI configuration details.",
        "troubleshooting");

    public static WinWorkError StartupServiceConfig { get; } = Register(
        "WW-3002", "STARTUP_SERVICE_CONFIG",
        "Failed to configure application services.",
        "See the startup log for service configuration details.",
        "troubleshooting");

    public static WinWorkError StartupFallbackFailed { get; } = Register(
        "WW-3003", "STARTUP_FALLBACK",
        "Failed to fall back to Local-Only mode after a remote/startup failure.",
        "Check storage mode settings and the startup log.",
        "troubleshooting");

    public static WinWorkError StartupGeneric { get; } = Register(
        "WW-3004", "STARTUP_GENERIC",
        "Application startup failed.",
        "See the startup log for details.",
        "troubleshooting");

    public static WinWorkError? TryGetByCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        return ByCode.TryGetValue(code.Trim(), out var error) ? error : null;
    }

    public static WinWorkError? TryGetByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return ByName.TryGetValue(name.Trim(), out var error) ? error : null;
    }

    public static bool TryGet(string? codeOrName, out WinWorkError? error)
    {
        error = TryGetByCode(codeOrName) ?? TryGetByName(codeOrName);
        return error != null;
    }

    public string FormatHeader() => $"{Code} — {Name}";

    public string FormatForLog(string? extra = null)
    {
        var line = $"[{Code}] {Name}: {DefaultMessage}";
        if (!string.IsNullOrWhiteSpace(extra))
            line += $" | {extra}";
        return line;
    }

    private static WinWorkError Register(
        string code, string name, string defaultMessage, string? logHint, string? helpTopicId)
    {
        var error = new WinWorkError(code, name, defaultMessage, logHint, helpTopicId);
        if (!ByCode.TryAdd(code, error))
            throw new InvalidOperationException($"Duplicate WinWork error code: {code}");
        if (!ByName.TryAdd(name, error))
            throw new InvalidOperationException($"Duplicate WinWork error name: {name}");
        AllList.Add(error);
        return error;
    }
}
