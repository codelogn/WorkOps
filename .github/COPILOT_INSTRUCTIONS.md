# Copilot / Automation Instructions for WinWork repository

This file provides concise guidance for GitHub Copilot or automated assistants that operate on this repository.

- Always update docs folder with latests features and changes.

Core rules
- Keep changes minimal and safe: prefer small, incremental edits. Avoid wide-reaching refactors without approval.
- Always run `dotnet build` after changes to C# / XAML files and ensure the build succeeds before committing.
- Avoid modifying generated files or files outside the scope of the task unless explicitly requested.

Database & Migrations

**Design Philosophy:**
- WinWork uses **automatic schema migration on startup** via `EnsureSchemaUpdatesAsync()` in `DatabaseConfiguration.cs`
- This approach ensures existing user databases are updated automatically without requiring EF migrations
- **DO NOT create EF Core migrations** - they are not used in this project

**Critical Implementation Pattern:**

When adding/modifying entity model properties (Link, Tag, Notification, etc.):

1. **Add the property to the model** (e.g., `apps/desktop/WinWork.Models/Link.cs`)
   ```csharp
   public string? NewColumn { get; set; }
   ```

2. **Configure in DbContext** (`apps/desktop/WinWork.Data/WinWorkDbContext.cs`)
   ```csharp
   entity.Property(e => e.NewColumn).HasMaxLength(500);
   ```

3. **ALWAYS add schema update to `EnsureSchemaUpdatesAsync()`** in `apps/desktop/WinWork.Data/DatabaseConfiguration.cs`:
   ```csharp
   // Add NewColumn for [feature description]
   try
   {
       Console.WriteLine("Attempting to add NewColumn column...");
       await context.Database.ExecuteSqlRawAsync(
           "ALTER TABLE TableName ADD COLUMN NewColumn TEXT NULL");
       Console.WriteLine("NewColumn column added successfully.");
   }
   catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
   {
       Console.WriteLine("NewColumn column already exists.");
   }
   catch (Exception ex)
   {
       Console.WriteLine($"Schema update warning (NewColumn): {ex.Message}");
   }
   ```

**Why This Pattern:**
- Works in development AND published self-contained executables
- Handles existing databases gracefully (duplicate column errors are caught)
- No separate migration files needed
- Schema updates apply automatically on first app startup after update
- Users don't lose data or encounter "column not found" errors

**For New Tables:**
- Add CREATE TABLE IF NOT EXISTS statement to `EnsureSchemaUpdatesAsync()`
- Include all indexes in the creation statement
- Follow the pattern used for the Notifications table

**Testing Schema Updates:**
1. Run app with existing database - verify column is added
2. Run app again - verify "already exists" message appears
3. Test with fresh database - verify full schema creation works
4. Test actual feature using the new column

**Common Pitfall:**
- ❌ Adding model property without updating `EnsureSchemaUpdatesAsync()` → runtime "table has no column" errors
- ✅ Always add to both the model AND the schema update method

XAML & WPF specifics
- For runtime text color changes, prefer central helpers (e.g., `GetForegroundBrush()`) and set control Foreground/Background using those helpers.
- When modifying templates, bind text color on a `TextBlock` using the attached property `TextBlock.Foreground` where ContentPresenter is used — binding `Foreground` on ContentPresenter can cause XAML compile errors.
- To update live controls after theme changes, walk the visual tree and update control properties; also prefer recreating dynamic content (reload) when practical.

**CRITICAL: Dual Edit Forms Pattern**

WinWork has **two separate edit forms** that must be kept in sync:

1. **LinkDialog.xaml** - Modal popup window (double-click to edit)
   - Location: `apps/desktop/WinWork.UI/Views/LinkDialog.xaml`
   - ViewModel: `LinkDialogViewModel.cs`

2. **MainWindow.xaml** - Inline edit panel (left-click to select)
   - Location: `apps/desktop/WinWork.UI/MainWindow.xaml` (Grid.Column="2", right panel)
   - ViewModel: `MainWindowViewModel.cs`

**When adding/modifying Link fields, you MUST update BOTH forms:**

1. **Add to Model** (`apps/desktop/WinWork.Models/Link.cs`)
   ```csharp
   public string? NewField { get; set; }
   ```

2. **Update LinkDialog.xaml** (modal form)
   - Add UI controls for the new field
   - Bind to ViewModel properties

3. **Update LinkDialogViewModel.cs**
   - Add private field: `private string _newField = string.Empty;`
   - Add public property with `SetProperty`
   - Load from Link in initialization
   - Save to Link before persisting

4. **Update MainWindow.xaml** (inline edit panel)
   - Find the scrollable edit section (Grid.Row="1" in right panel)
   - Add UI controls matching LinkDialog.xaml style
   - Bind to ViewModel properties with "Edit" prefix

5. **Update MainWindowViewModel.cs**
   - Add private field: `private string _editNewField = string.Empty;`
   - Add public property: `EditNewField` with `SetProperty`
   - Load in `LoadSelectedItemForEdit()` method
   - Save in `SaveEditAsync()` method
   - Clear in `ClearEditForm()` method

**Example: CronSchedule fields implementation**
- LinkDialog.xaml: CheckBox for EnableCronSchedule, TextBox for CronSchedule
- MainWindow.xaml: Identical CheckBox and TextBox controls
- Both bind to their respective ViewModels
- Both persist to the same Link entity properties

**Common Mistakes:**
- ❌ Only adding fields to LinkDialog → inline edit won't show new fields
- ❌ Only adding fields to MainWindow → modal dialog incomplete
- ❌ Forgetting ViewModel properties → binding errors at runtime
- ✅ Update both XAML files AND both ViewModels for every new field

Theme behavior
- Provide both creation-time defaults (when building controls) and runtime-update logic so switching themes updates existing controls.
- Persist theme selection via the app's SettingsService and apply the saved theme on window load; if SettingsService is asynchronous, apply default theme first and reapply once settings are loaded.

Testing
- **Always write unit tests** when adding or changing business logic in `WinWork.Core` or `WinWork.Data`. Place tests in `tests/WinWork.Core.Tests/` following the conventions in `tests/WinWork.Core.Tests/README.md`.
- Run `dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj` before finishing any task that touches core logic, and ensure all tests pass.
- Pure helpers (e.g., parsers, normalizers, calculators) must have full branch coverage in tests.
- **Exemptions** (no tests required): WPF code-behind, P/Invoke interop, UI-only ViewModels with no business logic, anything listed in "what we don't test" in the test README.
- When fixing a bug in business logic, add a regression test that would have caught it.

Commits and tests
- When implementing bug fixes, include a short test plan in the PR description explaining how to verify the fix manually.
- If changes are larger than a single file, run the project's tests (if present) and include `dotnet build` results in the PR description.
- When a function or a feature is deprecated or removed, ensure that any references to it in documentation and code are also updated or removed. If a code or file is no longer needed, delete it to keep the codebase clean. But get confirmation for the changes are in working state and ensure no other parts of the code depend on it.

Contact
- If unsure about a design decision, open an issue or ask in a PR discussion before making large changes.
