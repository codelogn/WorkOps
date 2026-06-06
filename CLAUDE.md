# WinWork — Claude Code orientation

## Repository layout

```
apps/desktop/   WPF desktop app (.NET 9)
  WinWork.UI/       UI layer (Views, ViewModels, App.xaml.cs)
  WinWork.Core/     Business logic, services, components
  WinWork.Data/     EF Core + SQLite repositories
  WinWork.Models/   Shared entity models
apps/web/       Flask + React web frontend
docs/           User and developer documentation
scripts/        PowerShell build / publish / coverage scripts
tests/          xUnit test suite (WinWork.Core.Tests)
tools/          Standalone helper tools
```

## Common commands

```powershell
# Build
dotnet build WinWork.sln -c Debug

# Run all tests
dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj

# Code coverage
.\scripts\run-coverage.ps1

# Publish desktop app to C:\bin\WinWork
.\scripts\run_and_publish.ps1
```

## Testing — always write tests for new logic

When adding or changing business logic in `WinWork.Core` or `WinWork.Data`:

1. Add or extend xUnit tests in `tests/WinWork.Core.Tests/`.
2. Follow conventions in `tests/WinWork.Core.Tests/README.md` (naming, patterns, helpers).
3. Run `dotnet test` before marking work done — all tests must pass.
4. Pure helpers (parsers, normalizers, calculators) need full branch coverage.

**Exemptions** (no tests needed): WPF code-behind, P/Invoke, UI-only ViewModels with no
business logic — see "what we don't test" in the test README.

## Key patterns

- **No EF migrations** — schema is updated via `EnsureSchemaUpdatesAsync()` in
  `apps/desktop/WinWork.Data/DatabaseConfiguration.cs`. Always add `ALTER TABLE` calls there
  when adding model columns.
- **Dual edit forms** — any new Link field goes in both `LinkDialog.xaml` AND the inline edit
  panel in `MainWindow.xaml`. See `.github/COPILOT_INSTRUCTIONS.md` for full pattern.
- **Settings** — use `ISettingsService.GetSettingAsync` / `SetSettingAsync` (key/value, SQLite).
  Add new keys to `_defaults` in `SettingsService.cs`.
- **MVVM** — ViewModels extend `ViewModelBase` (uses `SetProperty` / `OnPropertyChanged`).
  Commands are `AsyncRelayCommand` / `RelayCommand<T>`.
- **DI** — all services registered in `App.xaml.cs` via `IServiceCollection`.

## Do not

- Create EF Core migrations.
- Hard-code paths — use `Environment.GetFolderPath` or app base directory helpers.
- Add `Topmost="True"` to widget XAML — widget display mode is driven by `WidgetDisplayMode.Apply`.
