using System.Runtime.InteropServices;
using WinWork.Core.Interfaces;

namespace WorkOps.Mac.Platform;

/// <summary>Carbon hotkeys do not use an event tap or require Accessibility permission.</summary>
public sealed class CarbonHotkeysService : IGlobalHotkeysService, IDisposable
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    [StructLayout(LayoutKind.Sequential)]
    private struct EventType { public uint Class; public uint Kind; }
    [StructLayout(LayoutKind.Sequential)]
    private struct HotkeyId { public uint Signature; public uint Id; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EventHandlerCallback(IntPtr next, IntPtr ev, IntPtr data);
    [DllImport(Carbon)] private static extern IntPtr GetApplicationEventTarget();
    [DllImport(Carbon)] private static extern int InstallEventHandler(IntPtr target,
        EventHandlerCallback callback, uint count, EventType[] types, IntPtr data, out IntPtr handler);
    [DllImport(Carbon)] private static extern int RemoveEventHandler(IntPtr handler);
    [DllImport(Carbon)] private static extern int RegisterEventHotKey(uint key, uint modifiers,
        HotkeyId id, IntPtr target, uint options, out IntPtr reference);
    [DllImport(Carbon)] private static extern int UnregisterEventHotKey(IntPtr reference);
    [DllImport(Carbon)] private static extern int GetEventParameter(IntPtr ev, uint name,
        uint type, IntPtr actualType, uint size, IntPtr actualSize, out HotkeyId id);

    private readonly Dictionary<string, (uint Id, IntPtr Ref, HotkeyKey Key, ModifierKeys Modifiers)> _keys = new();
    private readonly EventHandlerCallback _callback;
    private IntPtr _handler;
    private uint _nextId;
    private bool _disposed;
    public event EventHandler<string>? HotKeyPressed;

    public CarbonHotkeysService()
    {
        _callback = HandleEvent;
        if (!OperatingSystem.IsMacOS()) return;
        var status = InstallEventHandler(GetApplicationEventTarget(), _callback, 1,
            [new EventType { Class = 0x6B657962, Kind = 6 }], IntPtr.Zero, out _handler);
        if (status != 0) throw new InvalidOperationException($"Carbon event handler failed ({status}).");
    }

    public bool RegisterHotKey(string name, HotkeyKey key, ModifierKeys modifiers)
    {
        if (_disposed || _handler == IntPtr.Zero || !MacShortcut.KeyCodes.TryGetValue(key, out var code)) return false;
        if (_keys.TryGetValue(name, out var old) && old.Key == key && old.Modifiers == modifiers) return true;
        var id = ++_nextId;
        // Register before replacing: a conflicting shortcut never loses the old binding.
        if (RegisterEventHotKey(code, MacShortcut.CarbonModifiers(modifiers),
                new HotkeyId { Signature = 0x574F5053, Id = id }, GetApplicationEventTarget(), 0, out var reference) != 0)
            return false;
        UnregisterHotKey(name);
        _keys[name] = (id, reference, key, modifiers);
        return true;
    }

    private int HandleEvent(IntPtr next, IntPtr ev, IntPtr data)
    {
        try
        {
            if (GetEventParameter(ev, 0x2D2D2D2D, 0x686B6964, IntPtr.Zero,
                    (uint)Marshal.SizeOf<HotkeyId>(), IntPtr.Zero, out var id) != 0 ||
                id.Signature != 0x574F5053) return -9874; // eventNotHandledErr
            var entry = _keys.FirstOrDefault(k => k.Value.Id == id.Id);
            if (entry.Key == null) return -9874;
            HotKeyPressed?.Invoke(this, entry.Key);
            return 0;
        }
        catch { return -9874; } // Never unwind managed exceptions through Carbon.
    }
    public bool UnregisterHotKey(string name)
    {
        if (!_keys.Remove(name, out var item)) return false;
        return UnregisterEventHotKey(item.Ref) == 0;
    }
    public void UnregisterAllHotKeys()
    {
        foreach (var name in _keys.Keys.ToArray()) UnregisterHotKey(name);
    }
    public bool IsHotKeyRegistered(string name) => _keys.ContainsKey(name);
    public IEnumerable<string> GetRegisteredHotKeyNames() => _keys.Keys.ToArray();
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAllHotKeys();
        if (_handler != IntPtr.Zero) RemoveEventHandler(_handler);
        _handler = IntPtr.Zero;
        GC.KeepAlive(_callback);
    }
}
