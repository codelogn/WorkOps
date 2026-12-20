# Portable shared libraries

Models and Data target plain .NET 9. Core targets `net9.0` and the existing
`net9.0-windows10.0.19041.0`; the WPF app and its test project still select Windows.
The portable target removes only Windows adapters through explicit Compile items.
Shared interfaces, schema, repositories, notes, weather and recent-item merging
are reused directly. No EF migrations or schema changes are introduced.

`AddWinWorkCore` registers common implementations. Non-Windows hosts must register
`IRecentItemsSource`, `IGlobalHotkeysService`, `ISecretStorage` and `IToastService`
before resolving features that need them. `ISystemTrayService` keeps its original Windows signature; the portable
target accepts icon streams and a portable notification severity instead of
WinForms/System.Drawing types. Hosts map those to their native tray menu. The logical `HotkeyKey` enum is portable-only; Windows
hotkey callers keep the identical WinForms Keys signature.

Windows sound and PerformanceCounter branches are compiled unchanged for Windows;
the portable versions explicitly reject those unsupported automation operations.
Windows startup-at-login settings do not modify OS state on other platforms.
Terminal, shell, registry, WinForms and System.Speech adapters are not advertised
in portable hosts. ToDoStatus is pure string logic and stays shared.

## Verify

```sh
dotnet build apps/desktop/WinWork.Core/WinWork.Core.csproj -f net9.0
dotnet test tests/WinWork.Portable.Tests/WinWork.Portable.Tests.csproj
```

The separate macos-latest `portable` CI job runs these without changing Windows
release steps. The Windows job remains responsible for the complete Windows suite.
