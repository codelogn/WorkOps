namespace WinWork.Core.Utils;

/// <summary>
/// Turns a shell process exit code into something a user can act on.
///
/// A terminal that dies on startup used to leave nothing but a black pane, because the only
/// signal was a raw NTSTATUS the app never surfaced. These messages are what the tab shows
/// instead.
/// </summary>
public static class TerminalExitCode
{
    /// <summary>STATUS_DLL_INIT_FAILED — the loader could not initialise a required DLL.</summary>
    public const uint DllInitFailed = 0xC0000142;

    /// <summary>STATUS_DLL_NOT_FOUND — a DLL the executable depends on is missing.</summary>
    public const uint DllNotFound = 0xC0000135;

    /// <summary>STATUS_CONTROL_C_EXIT — the process was interrupted.</summary>
    public const uint ControlCExit = 0xC000013A;

    /// <summary>STATUS_ACCESS_VIOLATION.</summary>
    public const uint AccessViolation = 0xC0000005;

    /// <summary>
    /// Whether the exit looks like a failure worth reporting. A clean exit (0) and a
    /// user-initiated Ctrl+C are both normal ways for a shell to end.
    /// </summary>
    public static bool IsAbnormal(uint exitCode) => exitCode != 0 && exitCode != ControlCExit;

    /// <summary>
    /// Whether the exit indicates the process never got as far as running — the case that
    /// produces Windows' own "unable to start correctly" dialog.
    /// </summary>
    public static bool IsStartupFailure(uint exitCode) =>
        exitCode == DllInitFailed || exitCode == DllNotFound;

    /// <summary>A one-line explanation suitable for showing in the terminal tab.</summary>
    public static string Describe(uint exitCode) => exitCode switch
    {
        0 => "The shell exited normally.",
        ControlCExit => "The shell was interrupted (Ctrl+C).",
        DllInitFailed =>
            $"The shell could not start (0x{exitCode:X8}): a required component failed to initialise. " +
            "This usually means the process was launched with an environment or executable path it could not load.",
        DllNotFound =>
            $"The shell could not start (0x{exitCode:X8}): a required DLL was not found.",
        AccessViolation =>
            $"The shell crashed (0x{exitCode:X8}): access violation.",
        _ when exitCode > 0xC0000000 =>
            $"The shell exited abnormally with status 0x{exitCode:X8}.",
        _ => $"The shell exited with code {exitCode}.",
    };
}
