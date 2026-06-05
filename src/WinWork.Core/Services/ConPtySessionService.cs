using System.Runtime.InteropServices;

namespace WinWork.Core.Services;

/// <summary>
/// Hosts a single terminal session via Windows ConPTY (CreatePseudoConsole).
/// Requires Windows 10 version 1809 (build 17763) or later.
/// </summary>
public sealed class ConPtySessionService : IDisposable
{
    // ── P/Invoke declarations ──────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    private struct COORD { public short X; public short Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOEX
    {
        public STARTUPINFO StartupInfo;
        public IntPtr lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        public bool bInheritHandle;
    }

    private const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const uint PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = 0x00020016;
    private const int HRESULT_S_OK = 0;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int CreatePseudoConsole(COORD size, IntPtr hInput, IntPtr hOutput, uint dwFlags, out IntPtr phPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int ResizePseudoConsole(IntPtr hPC, COORD size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void ClosePseudoConsole(IntPtr hPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out IntPtr hReadPipe, out IntPtr hWritePipe, ref SECURITY_ATTRIBUTES lpPipeAttributes, uint nSize);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, string lpCommandLine,
        IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, bool bInheritHandles,
        uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory,
        ref STARTUPINFOEX lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, IntPtr Attribute,
        ref IntPtr lpValue, IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    // ── Fields ─────────────────────────────────────────────────────────────

    private IntPtr _hPC = IntPtr.Zero;
    private IntPtr _hProcess = IntPtr.Zero;
    private IntPtr _pipeInRead = IntPtr.Zero, _pipeInWrite = IntPtr.Zero;
    private IntPtr _pipeOutRead = IntPtr.Zero, _pipeOutWrite = IntPtr.Zero;
    private IntPtr _attrList = IntPtr.Zero;
    private bool _disposed;

    public Stream? InputStream { get; private set; }
    public Stream? OutputStream { get; private set; }
    public int ProcessId { get; private set; }
    public bool IsRunning => _hProcess != IntPtr.Zero && !_disposed;

    // ── Public API ─────────────────────────────────────────────────────────

    public void Start(string commandLine, string? workingDirectory = null, int cols = 120, int rows = 30)
    {
        var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), bInheritHandle = true };

        if (!CreatePipe(out _pipeInRead, out _pipeInWrite, ref sa, 0))
            throw new InvalidOperationException($"CreatePipe (in) failed: {Marshal.GetLastWin32Error()}");
        if (!CreatePipe(out _pipeOutRead, out _pipeOutWrite, ref sa, 0))
            throw new InvalidOperationException($"CreatePipe (out) failed: {Marshal.GetLastWin32Error()}");

        var size = new COORD { X = (short)cols, Y = (short)rows };
        int hr = CreatePseudoConsole(size, _pipeInRead, _pipeOutWrite, 0, out _hPC);
        if (hr != HRESULT_S_OK)
            throw new InvalidOperationException($"CreatePseudoConsole failed: HRESULT 0x{hr:X8}");

        // Build STARTUPINFOEX with PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE
        IntPtr attrListSize = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref attrListSize);
        _attrList = Marshal.AllocHGlobal(attrListSize);
        if (!InitializeProcThreadAttributeList(_attrList, 1, 0, ref attrListSize))
            throw new InvalidOperationException($"InitializeProcThreadAttributeList failed: {Marshal.GetLastWin32Error()}");

        IntPtr hpcValue = _hPC;
        if (!UpdateProcThreadAttribute(_attrList, 0,
            (IntPtr)PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE,
            ref hpcValue,
            (IntPtr)IntPtr.Size,
            IntPtr.Zero, IntPtr.Zero))
            throw new InvalidOperationException($"UpdateProcThreadAttribute failed: {Marshal.GetLastWin32Error()}");

        var si = new STARTUPINFOEX
        {
            StartupInfo = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFOEX>() },
            lpAttributeList = _attrList
        };

        // Build a sanitized environment block. WinWork is published as a single-file
        // self-contained .NET app, which sets DOTNET_* vars (DOTNET_ROOT, bundle extract
        // dir, etc.). A child .NET process such as pwsh.exe would inherit these and fail
        // DLL init (0xC0000142). Strip them so the child uses its own runtime.
        IntPtr envBlock = BuildSanitizedEnvironmentBlock();
        try
        {
            if (!CreateProcessW(null, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT, envBlock, workingDirectory,
                ref si, out var pi))
                throw new InvalidOperationException($"CreateProcessW failed: {Marshal.GetLastWin32Error()}");

            _hProcess = pi.hProcess;
            ProcessId = pi.dwProcessId;
            CloseHandle(pi.hThread);
        }
        finally
        {
            if (envBlock != IntPtr.Zero) Marshal.FreeHGlobal(envBlock);
        }

        // Close the ends of the pipes that the child process inherited
        CloseHandle(_pipeInRead);  _pipeInRead = IntPtr.Zero;
        CloseHandle(_pipeOutWrite); _pipeOutWrite = IntPtr.Zero;

        InputStream = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(_pipeInWrite, false), FileAccess.Write, 4096, isAsync: false);
        OutputStream = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(_pipeOutRead, false), FileAccess.Read, 4096, isAsync: false);
    }

    /// <summary>
    /// Builds a Unicode environment block (double-null terminated) from the current
    /// process environment, excluding DOTNET_* variables that would break a child
    /// .NET process when the host is a single-file self-contained app.
    /// The block MUST be sorted by name (case-insensitive) — Windows relies on this,
    /// and an unsorted block causes child DLL-init failures (0xC0000142).
    /// </summary>
    private static IntPtr BuildSanitizedEnvironmentBlock()
    {
        var vars = new List<KeyValuePair<string, string>>();
        foreach (System.Collections.DictionaryEntry kv in Environment.GetEnvironmentVariables())
        {
            var key = kv.Key?.ToString();
            if (string.IsNullOrEmpty(key)) continue;
            // Strip the single-file host's runtime vars so a child .NET app (e.g. pwsh)
            // initializes against its own runtime instead of WinWork's bundle.
            if (key.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase)) continue;
            vars.Add(new KeyValuePair<string, string>(key, kv.Value?.ToString() ?? string.Empty));
        }

        vars.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));

        var sb = new System.Text.StringBuilder();
        foreach (var kv in vars)
            sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        sb.Append('\0'); // final terminator

        return Marshal.StringToHGlobalUni(sb.ToString());
    }

    public void Resize(int cols, int rows)
    {
        if (_hPC != IntPtr.Zero)
            ResizePseudoConsole(_hPC, new COORD { X = (short)cols, Y = (short)rows });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { InputStream?.Dispose(); } catch { }
        try { OutputStream?.Dispose(); } catch { }

        if (_hProcess != IntPtr.Zero) { TerminateProcess(_hProcess, 0); CloseHandle(_hProcess); _hProcess = IntPtr.Zero; }
        if (_hPC != IntPtr.Zero) { ClosePseudoConsole(_hPC); _hPC = IntPtr.Zero; }
        if (_attrList != IntPtr.Zero) { DeleteProcThreadAttributeList(_attrList); Marshal.FreeHGlobal(_attrList); _attrList = IntPtr.Zero; }
        if (_pipeInRead != IntPtr.Zero) { CloseHandle(_pipeInRead); _pipeInRead = IntPtr.Zero; }
        if (_pipeInWrite != IntPtr.Zero) { CloseHandle(_pipeInWrite); _pipeInWrite = IntPtr.Zero; }
        if (_pipeOutRead != IntPtr.Zero) { CloseHandle(_pipeOutRead); _pipeOutRead = IntPtr.Zero; }
        if (_pipeOutWrite != IntPtr.Zero) { CloseHandle(_pipeOutWrite); _pipeOutWrite = IntPtr.Zero; }
    }
}
