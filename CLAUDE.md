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
.\scripts\run_and_publish-pro.ps1    # Pro edition: adds Remote API, LAN (Windows-Mac) sync, Sync & Conflicts
.\scripts\run_and_publish-free.ps1   # Free edition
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

## End-of-task checklist — display every time

After completing **any** task, print a checklist block in this exact format before your final
summary. Never skip it, even for tiny changes.

```
## Session checklist
| # | Check | Result |
|---|-------|--------|
| 1 | Tests | ✅ 647 passed, 0 failed  OR  ❌ N failed — <one-line reason> |
| 2 | Published | ✅ scripts/run_and_publish.ps1 ran  OR  ⏭ skipped — <reason> |
| 3 | Docs | ✅ docs/ updated  OR  ⏭ no user-visible change |
| 4 | Suggestions | see below |

### Productivity suggestion
- <one sentence from the user's perspective, or "none spotted">
```

**Rules for each row:**

1. **Tests** — Run `dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj` whenever
   business logic in `WinWork.Core`, `WinWork.Data`, or a utility class was touched. Report the
   exact passed/failed count from the runner output. If nothing testable changed (pure XAML
   layout, P/Invoke wrappers, UI-only code-behind) write ⏭ and state why.

2. **Published** — Run `.\scripts\run_and_publish.ps1` when the task adds or changes runtime
   behaviour the user would want to test in the installed app (new feature, significant bug fix).
   Skip for: test-only changes, documentation, settings-file edits, or when the user has not
   asked for a publish. Always give a one-phrase reason when skipping.

3. **Docs** — Check whether any user-visible feature, setting, or API changed. If yes, update
   the relevant file(s) in `docs/` and mark ✅. If the change is internal-only (refactor,
   test, infrastructure) mark ⏭ and say so.

4. **Suggestions** — After every task, suggest one concrete productivity feature a user of
   WinWork could benefit from, based on what was just built or changed. Think like a power user:
   what shortcut, automation, workflow, or integration would save time or reduce friction in
   daily use? "None spotted" is acceptable only when genuinely nothing applies. Keep it to one
   sentence framed from the user's perspective (e.g. "You could…" / "Consider adding…").
