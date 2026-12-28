using Avalonia;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // First, so even a failure during startup lands in ~/Library/Logs/WorkOps/errors.log.
        MacErrorLog.Install();
        try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
        catch (Exception ex) { MacErrorLog.Write("WorkOps stopped with an error", ex); throw; }
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect().WithInterFont().LogToTrace();
}
