using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using WinWork.Core.Utils;

namespace WinWork.Core.Services;

/// <summary>Reports how a terminal's child process ended.</summary>
public sealed class TerminalExitedEventArgs : EventArgs
{
    public TerminalExitedEventArgs(uint exitCode)
    {
        ExitCode = exitCode;
    }

    public uint ExitCode { get; }

    /// <summary>True when the exit is worth surfacing to the user.</summary>
    public bool IsAbnormal => TerminalExitCode.IsAbnormal(ExitCode);

    /// <summary>A one-line explanation suitable for showing in the terminal tab.</summary>
    public string Description => TerminalExitCode.Describe(ExitCode);
}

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
    private const uint WAIT_OBJECT_0 = 0x00000000;
    private const int HRESULT_S_OK = 0;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int CreatePseudoConsole(COORD size, IntPtr hInput, IntPtr hOutput, uint dwFlags, out IntPtr phPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int ResizePseudoConsole(IntPtr hPC, COORD size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void ClosePseudoConsole(IntPtr hPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out IntPtr hReadPipe, out IntPtr hWritePipe, ref SECURITY_ATTRIBUTES lpPipeAttributes, uint nSize);

    // lpCommandLine must be a writable buffer: CreateProcessW temporarily writes a null into it
    // while it splits off argv[0]. Passing a managed string lets the OS mutate the managed heap,
    // so a StringBuilder (which marshals to its own native buffer) is used instead.
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, System.Text.StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, bool bInheritHandles,
        uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory,
        ref STARTUPINFOEX lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

    // PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE takes the HPCON *itself* as lpValue, not a pointer to
    // it. Passing the address instead hands the child a bogus pseudoconsole, which fails console
    // setup during loader init and surfaces as STATUS_DLL_INIT_FAILED (0xC0000142) — the
    // "application was unable to start correctly" dialog, with a black, dead terminal pane.
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, IntPtr Attribute,
        IntPtr lpValue, IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetEnvironmentStringsW();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool FreeEnvironmentStringsW(IntPtr lpszEnvironmentBlock);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out int lpNumberOfBytesRead);

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        // Every field here is IntPtr-sized (8 bytes on x64) even though a couple of the real
        // Win32 fields are 32-bit — that reproduces the correct total size and offsets, since
        // the real struct is naturally padded to 8-byte alignment on x64 anyway.
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle, int processInformationClass,
        ref PROCESS_BASIC_INFORMATION processInformation, int processInformationLength, out int returnLength);

    // ── Fields ─────────────────────────────────────────────────────────────

    private IntPtr _hPC = IntPtr.Zero;
    private IntPtr _hProcess = IntPtr.Zero;
    private IntPtr _pipeInRead = IntPtr.Zero, _pipeInWrite = IntPtr.Zero;
    private IntPtr _pipeOutRead = IntPtr.Zero, _pipeOutWrite = IntPtr.Zero;
    private IntPtr _attrList = IntPtr.Zero;
    private bool _disposed;

    private RegisteredWaitHandle? _exitWait;
    private ManualResetEvent? _exitWaitEvent;
    private volatile bool _hasExited;
    private uint _exitCode;

    public Stream? InputStream { get; private set; }
    public Stream? OutputStream { get; private set; }
    public int ProcessId { get; private set; }

    /// <summary>
    /// True while the child process is alive. This tracks the real process, not merely whether
    /// a handle was ever obtained — a terminal whose shell died must not keep reporting itself
    /// as running, or the read loop waits forever on a pipe nobody will write to.
    /// </summary>
    public bool IsRunning => _hProcess != IntPtr.Zero && !_disposed && !_hasExited;

    /// <summary>True once the child process has ended.</summary>
    public bool HasExited => _hasExited;

    /// <summary>The child's exit code; only meaningful once <see cref="HasExited"/> is true.</summary>
    public uint ExitCode => _exitCode;

    /// <summary>
    /// Raised on a thread-pool thread when the child process ends, at any point in its life.
    /// A startup failure such as 0xC0000142 keeps the process alive behind Windows' own error
    /// dialog, so this can fire long after <see cref="Start"/> returned successfully.
    /// </summary>
    public event EventHandler<TerminalExitedEventArgs>? Exited;

    // ── Public API ─────────────────────────────────────────────────────────

    public void Start(
        string commandLine,
        string? workingDirectory = null,
        int cols = 120,
        int rows = 30,
        bool sanitizeDotnetEnvironment = false,
        Action<string>? diagnosticLog = null)
    {
        LogDiagnostic(diagnosticLog,
            $"ConPTY start requested. commandLine={commandLine}, workingDirectory={workingDirectory ?? "(null)"}, cols={cols}, rows={rows}, sanitizeDotnetEnvironment={sanitizeDotnetEnvironment}");

        try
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

            if (!UpdateProcThreadAttribute(_attrList, 0,
                (IntPtr)PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE,
                _hPC,
                (IntPtr)IntPtr.Size,
                IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException($"UpdateProcThreadAttribute failed: {Marshal.GetLastWin32Error()}");

            var si = new STARTUPINFOEX
            {
                StartupInfo = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFOEX>() },
                lpAttributeList = _attrList
            };

            int removedDotnetVars = 0;
            IntPtr envBlock = sanitizeDotnetEnvironment ? BuildSanitizedEnvironmentBlock(out removedDotnetVars) : IntPtr.Zero;
            uint creationFlags = EXTENDED_STARTUPINFO_PRESENT;
            if (envBlock != IntPtr.Zero) creationFlags |= CREATE_UNICODE_ENVIRONMENT;
            LogDiagnostic(diagnosticLog,
                $"CreateProcessW about to run. creationFlags=0x{creationFlags:X8}, customEnvironment={(envBlock != IntPtr.Zero ? "yes" : "no")}, removedDotnetVars={removedDotnetVars}");
            try
            {
                var commandLineBuffer = new System.Text.StringBuilder(commandLine);
                if (!CreateProcessW(null, commandLineBuffer, IntPtr.Zero, IntPtr.Zero, false,
                    creationFlags, envBlock, workingDirectory,
                    ref si, out var pi))
                    throw new InvalidOperationException($"CreateProcessW failed: {Marshal.GetLastWin32Error()}");

                _hProcess = pi.hProcess;
                ProcessId = pi.dwProcessId;
                CloseHandle(pi.hThread);
                LogDiagnostic(diagnosticLog, $"CreateProcessW succeeded. pid={ProcessId}");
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

            ThrowIfProcessExitedImmediately(diagnosticLog);
            WatchForExit(diagnosticLog);
        }
        catch (Exception ex)
        {
            LogDiagnostic(diagnosticLog, $"ConPTY start failed: {ex}");
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Returns a Unicode environment block (double-null terminated) that is the OS's own
    /// environment with DOTNET_* variables removed, or <see cref="IntPtr.Zero"/> when there
    /// is nothing to strip (in which case the caller inherits the parent environment).
    ///
    /// Reading the OS's native block via GetEnvironmentStringsW preserves its exact ordering
    /// and format (including the special "=C:" drive variables), so we never risk producing
    /// a malformed block that breaks the child loader (0xC0000142). The caller frees a
    /// non-zero result with Marshal.FreeHGlobal.
    /// </summary>
    private static IntPtr BuildSanitizedEnvironmentBlock(out int removedCount)
    {
        removedCount = 0;
        IntPtr native = GetEnvironmentStringsW();
        if (native == IntPtr.Zero) return IntPtr.Zero;

        try
        {
            // Walk the double-null-terminated block into individual "NAME=VALUE" entries.
            var entries = new List<string>();
            IntPtr cursor = native;
            while (true)
            {
                string? entry = Marshal.PtrToStringUni(cursor);
                if (string.IsNullOrEmpty(entry)) break;
                entries.Add(entry);
                cursor = IntPtr.Add(cursor, (entry.Length + 1) * sizeof(char));
            }

            var (kept, removedAny) = WinWork.Core.Utils.EnvironmentBlockSanitizer.StripDotnetVars(entries);
            removedCount = entries.Count - kept.Count;

            // Nothing to strip → inherit the parent environment (most robust).
            if (!removedAny) return IntPtr.Zero;

            // Rebuild verbatim (kept entries stay in their original OS order), copying chars
            // explicitly so embedded nulls are preserved exactly.
            var sb = new System.Text.StringBuilder();
            foreach (var e in kept)
                sb.Append(e).Append('\0');
            sb.Append('\0'); // final terminator

            string block = sb.ToString();
            IntPtr mem = Marshal.AllocHGlobal(block.Length * sizeof(char));
            Marshal.Copy(block.ToCharArray(), 0, mem, block.Length);
            return mem;
        }
        finally
        {
            FreeEnvironmentStringsW(native);
        }
    }

    /// <summary>
    /// Registers a thread-pool wait so the child's death is noticed whenever it happens.
    ///
    /// The 250 ms startup check alone is not enough: a 0xC0000142 failure leaves the process
    /// alive while Windows shows its "unable to start correctly" dialog, and it only exits once
    /// the user dismisses that. Without this watcher the tab sits there looking connected with
    /// a black pane forever.
    /// </summary>
    private void WatchForExit(Action<string>? diagnosticLog)
    {
        if (_hProcess == IntPtr.Zero) return;

        try
        {
            // Wrap the process handle without taking ownership — Dispose still closes it.
            var waitEvent = new ManualResetEvent(false)
            {
                SafeWaitHandle = new SafeWaitHandle(_hProcess, ownsHandle: false)
            };
            _exitWaitEvent = waitEvent;

            _exitWait = ThreadPool.RegisterWaitForSingleObject(
                waitEvent,
                (_, _) => OnProcessExited(diagnosticLog),
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: true);
        }
        catch (Exception ex)
        {
            // Losing the watcher costs us the error message, not the session.
            LogDiagnostic(diagnosticLog, $"Failed to register process exit watcher: {ex.Message}");
        }
    }

    private void OnProcessExited(Action<string>? diagnosticLog)
    {
        if (_hasExited) return;

        if (_hProcess != IntPtr.Zero && GetExitCodeProcess(_hProcess, out uint code))
            _exitCode = code;

        _hasExited = true;
        LogDiagnostic(diagnosticLog, $"Terminal child exited. pid={ProcessId}, exitCode=0x{_exitCode:X8}");

        if (_disposed) return;   // we killed it ourselves during teardown

        try
        {
            Exited?.Invoke(this, new TerminalExitedEventArgs(_exitCode));
        }
        catch
        {
            // A failing subscriber must not take down the thread-pool thread.
        }
    }

    private void ThrowIfProcessExitedImmediately(Action<string>? diagnosticLog)
    {
        if (_hProcess == IntPtr.Zero)
            return;

        if (WaitForSingleObject(_hProcess, 250) != WAIT_OBJECT_0)
            return;

        _hasExited = true;

        if (!GetExitCodeProcess(_hProcess, out uint exitCode))
        {
            LogDiagnostic(diagnosticLog, $"Terminal child exited immediately, but exit code lookup failed: {Marshal.GetLastWin32Error()}");
            throw new InvalidOperationException("Terminal process exited immediately.");
        }

        _exitCode = exitCode;
        LogDiagnostic(diagnosticLog, $"Terminal child exited immediately. exitCode=0x{exitCode:X8} ({exitCode})");
        throw new InvalidOperationException(TerminalExitCode.Describe(exitCode));
    }

    private static void LogDiagnostic(Action<string>? diagnosticLog, string message)
    {
        try
        {
            diagnosticLog?.Invoke(message);
        }
        catch
        {
            // Best-effort logging only.
        }
    }

    public void Resize(int cols, int rows)
    {
        if (_hPC != IntPtr.Zero)
            ResizePseudoConsole(_hPC, new COORD { X = (short)cols, Y = (short)rows });
    }

    /// <summary>
    /// Best-effort read of the shell's own Win32 current directory, straight out of its PEB —
    /// this is what powers "open a new tab in the same directory". ConPTY itself never exposes a
    /// child's working directory, and there is no supported API for it, so this reads the
    /// well-known (if undocumented) memory layout directly.
    ///
    /// This reliably tracks `cd` in cmd.exe and WSL's bash, both of which call
    /// <c>SetCurrentDirectory</c>. It does <b>not</b> reliably track PowerShell or pwsh, which
    /// maintain their own location stack independently of the Win32 CWD — that is a well-known
    /// PowerShell behaviour, not a bug here. Returns null on any failure, including on a 32-bit
    /// host process (the offsets below are x64-only) or once the child has exited.
    /// </summary>
    public string? TryGetWorkingDirectory()
    {
        if (_hProcess == IntPtr.Zero || _disposed || _hasExited) return null;
        if (!Environment.Is64BitProcess) return null;

        try
        {
            var info = new PROCESS_BASIC_INFORMATION();
            int status = NtQueryInformationProcess(_hProcess, 0, ref info, Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _);
            if (status != 0 || info.PebBaseAddress == IntPtr.Zero) return null;

            // PEB64.ProcessParameters is at offset 0x20; RTL_USER_PROCESS_PARAMETERS.CurrentDirectory
            // (a CURDIR, whose first member is the UNICODE_STRING DosPath) is at offset 0x38. Both
            // are long-standing, stable offsets for the 64-bit structure layout, widely relied on
            // by process-inspection tools for exactly this purpose.
            IntPtr paramsAddress = ReadPointer(info.PebBaseAddress + 0x20);
            if (paramsAddress == IntPtr.Zero) return null;

            IntPtr currentDirectoryAddress = paramsAddress + 0x38;
            ushort length = ReadUInt16(currentDirectoryAddress);
            IntPtr bufferPtr = ReadPointer(currentDirectoryAddress + 8);
            if (bufferPtr == IntPtr.Zero || length == 0 || length > 32760) return null;

            var chars = new byte[length];
            if (!ReadProcessMemory(_hProcess, bufferPtr, chars, length, out int read) || read != length)
                return null;

            var path = Encoding.Unicode.GetString(chars).TrimEnd('\\', '\0');
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        catch
        {
            return null;
        }
    }

    private IntPtr ReadPointer(IntPtr address)
    {
        var buffer = new byte[8];
        if (!ReadProcessMemory(_hProcess, address, buffer, buffer.Length, out int read) || read != buffer.Length)
            return IntPtr.Zero;
        return (IntPtr)BitConverter.ToInt64(buffer, 0);
    }

    private ushort ReadUInt16(IntPtr address)
    {
        var buffer = new byte[2];
        if (!ReadProcessMemory(_hProcess, address, buffer, buffer.Length, out int read) || read != buffer.Length)
            return 0;
        return BitConverter.ToUInt16(buffer, 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        // Stop the exit watcher before closing the handle it waits on.
        try { _exitWait?.Unregister(null); } catch { }
        _exitWait = null;
        try { _exitWaitEvent?.Dispose(); } catch { }
        _exitWaitEvent = null;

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
