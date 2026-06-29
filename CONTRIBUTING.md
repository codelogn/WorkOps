# Contributing to WinWork

Thanks for your interest in contributing! This guide covers how to get set up,
the project layout, and what we expect in a pull request.

## Prerequisites

- **.NET 9 SDK** (the desktop app targets `net9.0-windows`)
- **Node.js 20+** (for the React workflow designer bundled into the desktop UI)
- Windows 10/11 (the desktop app is WPF and Windows-only)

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

## Build & run

```powershell
# Restore + build the whole solution
dotnet build WinWork.sln -c Debug

# Run the desktop app
dotnet run --project apps/desktop/WinWork.UI/WinWork.UI.csproj
```

The React workflow designer is rebuilt by the publish script; if you change it
directly, build it under `apps/desktop/WinWork.UI/wwwroot/workflow-designer`
with `npm ci && npm run build`.

## Tests

Please add or update tests for any change to business logic in `WinWork.Core`
or `WinWork.Data`.

```powershell
dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj
```

- Follow the conventions in [`tests/WinWork.Core.Tests/README.md`](tests/WinWork.Core.Tests/README.md).
- Pure helpers (parsers, normalizers, calculators) should have full branch coverage.
- UI-only code-behind, P/Invoke wrappers, and pure-XAML changes don't require tests.
- All tests must pass before a PR is merged (CI runs them on every push/PR).

## Pull request guidelines

1. Fork the repo and create a feature branch (`feature/short-description`).
2. Keep changes focused; one logical change per PR.
3. Match the surrounding code style (naming, formatting, comment density).
4. Make sure `dotnet build` and `dotnet test` pass locally.
5. Update relevant docs in `docs/` for any user-visible change.
6. Write a clear PR description explaining the what and why.

## Reporting bugs & requesting features

Use GitHub Issues. Please include reproduction steps, expected vs. actual
behavior, and your OS / .NET version for bugs.

## License

By contributing, you agree that your contributions will be licensed under the
[MIT License](LICENSE).
