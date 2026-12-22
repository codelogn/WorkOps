# WinWork Development Guide

## Prerequisites

- **.NET 9 SDK** ([download](https://dotnet.microsoft.com/download/dotnet/9.0))
- **Visual Studio 2022** (17.8+) or **VS Code** with C# extension
- **Git**
- **Entity Framework Core CLI**:
  ```bash
  dotnet tool install --global dotnet-ef
  ```

---

## Project Structure

```
WinWork/
├── WinWork.sln
├── src/
│   ├── WinWork.UI/          # WPF application (views, viewmodels, controls, styles)
│   ├── WinWork.Core/        # Business logic, service interfaces, components
│   ├── WinWork.Data/        # EF Core DbContext, repositories, migrations
│   └── WinWork.Models/      # Data models & entities
├── docs/                    # Documentation
├── tools/                   # DB scripts, migration tools, test utilities
└── publish/                 # Build output & logs
```

**Dependency flow:** `UI → Core → Data → Models` (no circular references)

---

## Development Commands

### Build & Run

```bash
# Build entire solution
dotnet build

# Run the app
dotnet run --project apps/desktop/WinWork.UI

# Build in Release mode
dotnet build --configuration Release
```

### Whiteboard React app

The Excalidraw UI is a separate Vite/React package. Rebuild after changing `wwwroot/whiteboard-app/src/`:

```powershell
cd apps/desktop/WinWork.UI/wwwroot/whiteboard-app
npm install
npm run build
```

Output: `dist/` (built automatically during `dotnet build`; **not committed to git** — see `.gitignore`). See [WHITEBOARD.md](../user/WHITEBOARD.md).

### Spreadsheet (native WPF + web grid)

Spreadsheet links (`LinkType.Spreadsheet = 19`) use a native WPF window on desktop (`SpreadsheetWindow` / `SpreadsheetViewModel`) and a React grid editor on the web (`SpreadsheetPage` at `/spreadsheets/:linkId`). Both read/write the same `Link.SpreadsheetConfigJson` (`SpreadsheetConfig` in `WinWork.Models`). Plain cell text is denormalized into `Link.SpreadsheetSearchText` on save for global search (same pattern as `WhiteboardSearchText`). Schema columns are added via `EnsureSchemaUpdatesAsync` — do not create EF migrations. See [User Manual → Spreadsheet](../user/USER_MANUAL.md#spreadsheet), [WEB_APP.md](WEB_APP.md), and [database.md](database.md).

### Database Management

```bash
cd apps/desktop/WinWork.Data

# Create new migration
dotnet ef migrations add <MigrationName>

# Apply migration
dotnet ef database update

# Remove last migration
dotnet ef migrations remove

# Generate SQL script
dotnet ef migrations script

# Drop database (development only)
dotnet ef database drop
```

### Publishing

```bash
# Self-contained single file (recommended)
dotnet publish apps/desktop/WinWork.UI --configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=true

# Or use the automation scripts
.\scripts\run_and_publish-free.ps1   # Free edition
.\scripts\run_and_publish-pro.ps1    # Pro edition (Remote API, LAN sync, Sync & Conflicts)
```

The publish script builds, publishes, and brands the executable with the custom icon. Output goes to `C:\bin\WinWork\` by default.

### Package Management

```bash
# Add a package
dotnet add apps/desktop/WinWork.UI package <PackageName>

# Check for outdated packages
dotnet list package --outdated
```

---

## Architecture Overview

- **MVVM pattern** — ViewModels in `WinWork.UI/ViewModels/`, Views in `WinWork.UI/Views/`
- **Dependency Injection** — all services registered in `ServiceCollectionExtensions.cs` (both Core and UI)
- **Entity Framework Core** with SQLite — context in `WinWork.Data/WinWorkDbContext.cs`
- **48 workflow components** in `WinWork.Core/Components/`
- **19 service interfaces** in `WinWork.Core/Interfaces/`

See [ARCHITECTURE.md](ARCHITECTURE.md) for full details.

---

## WPF Patterns & Tips

### StaticResource Registration

Resources must exist **before** `InitializeComponent()` is called. For code-behind converters:

```csharp
public MyWindow()
{
    // Add resources FIRST
    Resources.Add("MyConverter", new MyConverter());
    
    // Then initialize XAML
    InitializeComponent();
}
```

### Custom IValueConverter

```csharp
public class ZeroToCollapsedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int intValue)
            return intValue > 0 ? Visibility.Visible : Visibility.Collapsed;
        return Visibility.Collapsed;
    }
    
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
```

### DI in WPF Windows

Windows with constructor-injected dependencies require manual scope management:

```csharp
var scope = services.CreateScope();
var viewModel = scope.ServiceProvider.GetService<MyViewModel>();
var window = new MyWindow(viewModel);
window.Closed += (_, __) => scope.Dispose();
window.Show();
```

### Reusable XAML Styles

Define in `<Window.Resources>` with `TargetType` and `x:Key`:

```xml
<Style x:Key="ActionButtonStyle" TargetType="Button">
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Foreground" Value="White"/>
    <Setter Property="Padding" Value="15,8"/>
    <Style.Triggers>
        <Trigger Property="IsMouseOver" Value="True">
            <Setter Property="Opacity" Value="0.8"/>
        </Trigger>
    </Style.Triggers>
</Style>
```

---

## Database

- **Engine**: SQLite via EF Core 9
- **File**: `linker.db` in the application folder (for published builds)
- **18 tables** — see [database.md](database.md) for full schema
- **Auto-initialization**: on first run the app creates the database and seeds default data (only when empty)
- **Migrations**: managed via EF Core in `WinWork.Data`

### Schema Changes

1. Modify models in `WinWork.Models`
2. Update `WinWorkDbContext` if needed
3. Create migration: `dotnet ef migrations add <Name>`
4. Apply: `dotnet ef database update`

### Reset Database

```bash
# Option 1: EF drop + recreate
cd apps/desktop/WinWork.Data
dotnet ef database drop
dotnet ef database update

# Option 2: Delete the file
Remove-Item linker.db
```

---

## Logging

- Debug output goes to `logs/debug/` folder
- Logs older than 3 days are cleaned up automatically
- Detailed EF Core logging is enabled in debug builds

---

## Development Notes

### System Tray
- Unified tray support: Hotnavs (hierarchical) + Hotclicks (flat favorites)
- Folder items in the Hotnavs submenu can be clicked to open directly
- Tray remains functional when the main window is hidden

### Startup Behavior
- `--startup` flag: app consults the "Start with Windows" setting to decide whether to run tray-only or show the main window
- Prevents surprises when launching from scripts or during development

### Database Initialization
- Seeding logic only runs when the database is empty
- Does not clear user data on startup

---

## Performance (link queries & settings)

The desktop app avoids loading the full link graph on hot paths:

| Area | Approach |
|------|----------|
| **Main link tree** | One flat query (`GetAllFlatAsync`) + in-memory `LinkTreeBuilder` (no per-folder N+1) |
| **Reminders (30s)** | `GetReminderCandidatesAsync` — ToDo rows with `StartAt` only |
| **Cron (60s)** | `GetCronEnabledAsync` — filtered SQL, not full table |
| **Startup links / pinned stickies** | Targeted queries with indexes on `IsWinStartEnabled`, `StickyNotePinned` |
| **Global search fuzzy phase** | Uses flat link list (no `Children` include cartesian explosion) |
| **Tray menu rebuild** | Single flat load per cache build; in-memory child lookup |
| **Settings reads** | In-memory cache in `SettingsService` after first load; invalidated on `SetSettingAsync` / reset |

Indexes are applied at startup via `EnsureSchemaUpdatesAsync` (see `docs/dev/database.md`).

Unit tests: `LinkTreeBuilderTests`, extended `LinkRepositoryTests`.

---

## Adding New Features

1. **Models** → `WinWork.Models/`
2. **Data Access** → `WinWork.Data/Repositories/`
3. **Service Interface** → `WinWork.Core/Interfaces/`
4. **Service Implementation** → `WinWork.Core/Services/`
5. **ViewModel** → `WinWork.UI/ViewModels/`
6. **View** → `WinWork.UI/Views/`
7. **Register in DI** → `ServiceCollectionExtensions.cs`

---

## Code Style

| Convention | Example |
|-----------|---------|
| PascalCase | Classes, methods, properties, public fields |
| camelCase | Private fields, parameters, locals |
| Interface prefix | `ILinkService`, `IAppService` |

---

## Troubleshooting

| Issue | Solution |
|-------|---------|
| `dotnet-ef` not found | `dotnet tool install --global dotnet-ef` |
| Migration fails | Close running app instances; `dotnet ef database update --force` |
| Package restore fails | `dotnet clean; dotnet restore --force` |
| UI doesn't start | Verify `net9.0-windows` target; check WPF workload installed |

---

## Useful Resources

- [.NET 9 Documentation](https://docs.microsoft.com/dotnet/)
- [WPF Documentation](https://docs.microsoft.com/dotnet/desktop/wpf/)
- [Entity Framework Core](https://docs.microsoft.com/ef/)
- [SQLite Documentation](https://www.sqlite.org/docs.html)
