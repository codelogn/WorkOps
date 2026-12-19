using System.IO;

namespace WinWork.UI.Utils;

/// <summary>
/// Points every WebView2 instance in the process at a writable user-data folder under LocalAppData.
///
/// Left unconfigured, WebView2 defaults its user-data folder to next to the running executable —
/// fine for a portable install, but the install directory is read-only once packaged (MSIX), so
/// every WebView2-backed feature (whiteboard, App Designer, slideshow, link WebViews, HTML picker)
/// would fail to initialize.
///
/// This is deliberately done with the WEBVIEW2_USER_DATA_FOLDER environment variable rather than by
/// passing an explicit CoreWebView2Environment to each EnsureCoreWebView2Async call. Several of the
/// app's WebView2 controls set <c>Source</c> in XAML, which makes the control initialize itself with
/// the *default* environment as soon as it loads; a later explicit environment then throws
/// "WebView2 was already initialized with a different CoreWebView2Environment". The environment
/// variable applies to the implicitly-created environment too, so there is only ever one
/// environment in the process and no way for the two to disagree.
/// </summary>
public static class SharedWebView2Environment
{
    private const string UserDataFolderVariable = "WEBVIEW2_USER_DATA_FOLDER";

    /// <summary>Where WebView2's user-data folder lives, regardless of whether it's been created yet.</summary>
    public static string GetUserDataFolder() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinWork", "WebView2");

    /// <summary>
    /// Must be called once, before any WebView2 control loads (i.e. early in App.OnStartup) —
    /// WebView2 reads the variable when it creates its environment, which happens on first use.
    /// Safe to call more than once.
    /// </summary>
    public static void Configure()
    {
        try
        {
            // Respect an explicit override if the user/host already set one.
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(UserDataFolderVariable)))
                return;

            var userDataFolder = GetUserDataFolder();
            Directory.CreateDirectory(userDataFolder);

            Environment.SetEnvironmentVariable(UserDataFolderVariable, userDataFolder);
            FileLogger.Log($"WebView2 user data folder set to: {userDataFolder}");
        }
        catch (Exception ex)
        {
            // Non-fatal: WebView2 falls back to its default location. That still works for a
            // portable install; only a packaged one would then have trouble.
            FileLogger.Log($"Failed to configure the WebView2 user data folder: {ex.Message}");
        }
    }
}
