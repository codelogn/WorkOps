# Copilot / Automation Instructions for WinWork repository

This file provides concise guidance for GitHub Copilot or automated assistants that operate on this repository.

- Always update docs folder with latests features and changes.

Core rules
- Keep changes minimal and safe: prefer small, incremental edits. Avoid wide-reaching refactors without approval.
- Always run `dotnet build` after changes to C# / XAML files and ensure the build succeeds before committing.
- Avoid modifying generated files or files outside the scope of the task unless explicitly requested.

Database & Migrations
- **CRITICAL**: When adding/modifying/removing properties in entity models (Link, Tag, etc.), ALWAYS create an EF Core migration immediately.
- Command: `dotnet ef migrations add <MigrationName> --project src\WinWork.Data\WinWork.Data.csproj --startup-project src\WinWork.UI\WinWork.UI.csproj`
- The app automatically runs `Database.MigrateAsync()` on startup (see `DatabaseConfiguration.InitializeDatabaseAsync`), which applies pending migrations.
- **This works in both development AND published self-contained executables** - migrations are compiled into the assembly.
- Without migrations, new columns won't be created in existing databases, causing runtime errors like "SQLite Error: table has no column named X".
- `EnsureCreatedAsync()` fallback only works for brand-new databases, NOT for adding columns to existing ones.
- After creating a migration, verify files were added to `src\WinWork.Data\Migrations\` before committing.
- Test migrations by: 1) Run app with existing DB, 2) Verify migration applied successfully, 3) Test with fresh DB.

XAML & WPF specifics
- For runtime text color changes, prefer central helpers (e.g., `GetForegroundBrush()`) and set control Foreground/Background using those helpers.
- When modifying templates, bind text color on a `TextBlock` using the attached property `TextBlock.Foreground` where ContentPresenter is used — binding `Foreground` on ContentPresenter can cause XAML compile errors.
- To update live controls after theme changes, walk the visual tree and update control properties; also prefer recreating dynamic content (reload) when practical.

Theme behavior
- Provide both creation-time defaults (when building controls) and runtime-update logic so switching themes updates existing controls.
- Persist theme selection via the app's SettingsService and apply the saved theme on window load; if SettingsService is asynchronous, apply default theme first and reapply once settings are loaded.

Commits and tests
- When implementing bug fixes, include a short test plan in the PR description explaining how to verify the fix manually.
- If changes are larger than a single file, run the project's tests (if present) and include `dotnet build` results in the PR description.
- When a function or a feature is deprecated or removed, ensure that any references to it in documentation and code are also updated or removed. If a code or file is no longer needed, delete it to keep the codebase clean. But get confirmation for the changes are in working state and ensure no other parts of the code depend on it.

Contact
- If unsure about a design decision, open an issue or ask in a PR discussion before making large changes.
