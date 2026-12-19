# WinWork Troubleshooting Guide

## WW-#### error codes

Install, startup, and database failures show a stable **WW-####** code in the error dialog, plus **Open debug logs** (opens `%AppData%\WinWork\logs\startup\`) and **Learn more** (in-app Help topic when mapped).

| Code | Name | Meaning |
|------|------|---------|
| WW-1001 | INSTALL_INCOMPLETE | Bundled assets missing (e.g. `wwwroot`, WebView2 bootstrapper) |
| WW-1002 | WEBVIEW2_MISSING_INSTALLER | WebView2 installer not found next to the app |
| WW-1003 | WEBVIEW2_INSTALL_FAILED | Automatic WebView2 install failed |
| WW-2001 | DB_INTEGRITY | Database integrity check failed; upgrade blocked |
| WW-2002 | DB_SCHEMA | Schema upgrade step(s) failed |
| WW-2003 | DB_BACKUP | Pre-upgrade backup could not be created |
| WW-2004 | DB_INIT | Database initialization failed |
| WW-3001 | STARTUP_HOST | Host / DI services failed to start |
| WW-3002 | STARTUP_SERVICE_CONFIG | Service configuration failed |
| WW-3003 | STARTUP_FALLBACK | Local-Only fallback after remote failure also failed |
| WW-3004 | STARTUP_GENERIC | Unhandled startup failure |

**What to try:** re-extract the release zip or re-run `run_and_publish.ps1`; install [WebView2 Runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703); restore from `Documents\WinWork\Backups`; copy the dialog text (includes the WW code) when asking for help. Startup log: `%AppData%\WinWork\logs\startup\latest.log`.

---

## Common Issues and Solutions

### Build & Compilation Issues

#### StaticResource Exception in XAML Windows

**Symptoms:**
- Error: `"Provide value on System.Windows.StaticResourceExtension threw an exception"`
- Line number points to a `{StaticResource SomeResource}` reference in XAML
- Window fails to open or initialize

**Causes:**
- Resource referenced in XAML doesn't exist
- Resource added to `Window.Resources` but AFTER `InitializeComponent()` call
- Converter class not registered before XAML parsing

**Solutions:**

1. **Add missing resources to Window.Resources in XAML:**
   ```xaml
   <Window.Resources>
       <local:MyConverter x:Key="MyConverter"/>
       <Style x:Key="MyStyle" TargetType="Button">
           <!-- Style definition -->
       </Style>
   </Window.Resources>
   ```

2. **Register converters in code-behind BEFORE InitializeComponent:**
   ```csharp
   public MyWindow()
   {
       // Add resources FIRST - before XAML parsing
       Resources.Add("MyConverter", new MyConverter());
       
       // THEN initialize XAML (this parses {StaticResource} references)
       InitializeComponent();
       
       // Other initialization code follows
   }
   ```

3. **Verify all StaticResource references exist:**
   - Search XAML file for all `{StaticResource` occurrences
   - Ensure each has a matching resource definition

---

### Dependency Injection Issues

#### Window Constructor Parameters Not Resolved

**Symptoms:**
- Error: `"No suitable constructor found for WinWork.UI.Views.MyWindow"`
- DI container can't instantiate window directly
- Services can't be injected into window constructors

**Cause:**
- WPF windows with constructor parameters cannot be auto-resolved by DI container
- Must manually construct window with dependencies

**Solution:**
```csharp
// Create a DI scope for proper disposal
var scope = services.CreateScope();

// Get required ViewModel/services from DI
var viewModel = scope.ServiceProvider.GetService<MyViewModel>();

// Manually construct window with dependencies
var window = new MyWindow(viewModel);

// Dispose scope when window closes to prevent memory leaks
window.Closed += (_, __) => scope.Dispose();

// Show window
window.Show();
```

#### Scoped Service Lifetime Issues

**Symptoms:**
- Error: `"Cannot consume scoped service from singleton"`
- Service resolution fails across different scopes

**Cause:**
- Trying to inject scoped service (like DbContext, NotificationService) into singleton service
- Scoped services need to be resolved from a scope

**Solution:**
- Create explicit scopes when needed:
  ```csharp
  using var scope = services.CreateScope();
  var scopedService = scope.ServiceProvider.GetService<IScopedService>();
  await scopedService.DoWorkAsync();
  ```

---

### Database Issues

#### WW-2004 `no such table: AppSettings` on a fresh install

**Symptoms:**
- On a clean machine (or a fresh MSIX install), the app crashes at startup with
  **WW-2004 — DB_INIT** and `SQLite Error 1: 'no such table: AppSettings'`.

**Cause:**
- Startup components (file logging, feature-gate edition, upgrade preflight) read
  settings before the database schema has been created. On first launch the database
  file doesn't have any tables yet, so the first settings query fails.

**Resolution (fixed):**
- The settings layer now treats a not-yet-created `AppSettings` table as an empty store:
  reads fall back to defaults and writes are deferred until schema initialization runs.
- Startup schema detection is based on whether the `AppSettings` table actually exists
  (not just whether the database file exists), so a fresh install is always routed
  through full schema creation.
- If you still hit this on an older build, delete `%AppData%\WinWork\workops.db`
  (an empty, table-less file) and relaunch to let initialization recreate the schema.

#### Entity Framework Tracking Errors

**Symptoms:**
- Error: `"The instance of entity type 'Link' cannot be tracked because another instance with the key value is already being tracked"`
- Occurs when saving edits to existing entities

**Cause:**
- Attempting to attach/update entity that's already in EF tracking cache
- Multiple contexts tracking same entity with same ID

**Solution:**
```csharp
public async Task<Link> UpdateAsync(Link link)
{
    var entry = _context.Entry(link);
    
    // Only call Update() if entity is NOT already tracked
    if (entry.State == EntityState.Detached)
    {
        _context.Links.Update(link);
    }
    // If already tracked, properties are already updated via binding
    
    await _context.SaveChangesAsync();
    return link;
}
```

#### Database Locked Error

**Symptoms:**
- Error: `"Database is locked"`
- SQLite database file in use by another process

**Solutions:**
1. Close all other instances of the application
2. Check for orphaned processes: `Get-Process WinWork* | Stop-Process`
3. Ensure proper connection disposal (using statements)
4. Check file permissions on `%AppData%\WinWork\workops.db`

---

### UI/Display Issues

#### ComboBox Dropdown Text Invisible

**Symptoms:**
- ComboBox dropdown shows items but text is invisible or unreadable
- Items are selectable but can't see what you're selecting

**Solution:**
Add custom ComboBox template with explicit text color:
```xaml
<ComboBox.Resources>
    <Style TargetType="ComboBoxItem">
        <Setter Property="Foreground" Value="White"/>
        <Setter Property="Background" Value="#E6000000"/>
        <Style.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
                <Setter Property="Background" Value="#4DFFFFFF"/>
            </Trigger>
        </Style.Triggers>
    </Style>
</ComboBox.Resources>
```

#### Window Icon Not Showing

**Symptoms:**
- Custom application icon doesn't appear in taskbar or window title
- Shows default blank icon instead

**Solutions:**
1. **Clear Windows icon cache:**
   ```powershell
   ie4uinit.exe -show
   # Or delete and rebuild:
   taskkill /IM explorer.exe /F
   del %localappdata%\IconCache.db /a
   explorer.exe
   ```

2. **Rename executable:**
   - Changing filename forces Windows to refresh icon cache
   - Rename `WinWork.UI.exe` to `WinWork.UI.2.exe` temporarily

3. **Verify icon is embedded:**
   - Check .csproj has `<ApplicationIcon>` property
   - Ensure icon file exists and is multi-size ICO (16, 32, 48, 256)

4. **Set icon programmatically:**
   ```csharp
   var iconUri = new Uri("pack://application:,,,/icon.ico");
   this.Icon = BitmapFrame.Create(iconUri);
   ```

---

### System Tray Issues

#### Tray Icon Not Appearing

**Symptoms:**
- Application runs but no system tray icon visible
- Cannot access tray menu

**Solutions:**
1. Check Windows tray overflow: Click `^` arrow in system tray
2. Verify `ISystemTrayService` is registered in DI
3. Check tray service initialization in `App.xaml.cs`
4. Ensure icon file path is correct

#### Start with Windows Not Working

**Symptoms:**
- "Start with Windows" enabled in settings but app doesn't start at login
- Registry entry exists but doesn't launch app

**Solutions:**
1. **Verify registry entry:**
   - Open Registry Editor (regedit)
   - Navigate to: `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`
   - Check for `WinWork` entry
   - Value should point to executable with `--startup` flag

2. **Test launch command manually:**
   - Press Win+R
   - Paste the command from registry
   - Should launch app silently in tray

3. **Check antivirus/security policies:**
   - Some antivirus software blocks startup entries
   - Add application to whitelist

4. **Use correct executable path:**
   - Must point to published executable, not development build
   - Example: `"C:\bin\WinWork\WinWork.UI.exe" --startup`

---

### Performance Issues

#### Slow Application Startup

**Causes:**
- Large database with many links
- Multiple migrations pending
- System tray initialization delay

**Solutions:**
1. Archive old/unused links
2. Optimize database: `VACUUM` command on SQLite
3. Disable startup logging if enabled
4. Check for antivirus scanning delays

#### UI Freezing During Operations

**Cause:**
- Long-running operations on UI thread

**Solution:**
Ensure async operations use `await` properly:
```csharp
// BAD - blocks UI thread
var links = _linkService.GetAllLinksAsync().Result;

// GOOD - awaits asynchronously
var links = await _linkService.GetAllLinksAsync();
```

---

### Development Issues

#### XAML Designer Not Loading

**Solutions:**
1. Close and reopen XAML file
2. Rebuild solution: `dotnet build`
3. Restart Visual Studio
4. Delete `bin/` and `obj/` folders, rebuild

#### Hot Reload Not Working

**Solutions:**
1. Ensure using .NET 9 SDK
2. Check Hot Reload is enabled in IDE settings
3. Some XAML changes require full rebuild (Resources, Templates)

#### Publish Script Fails

**Symptoms:**
- `run_and_publish.ps1` fails with access denied or file in use

**Solutions:**
1. Close all running instances of WinWork
2. Check task manager for orphaned processes
3. Run PowerShell as Administrator if needed
4. Ensure output directory isn't locked: `C:\bin\WinWork\`

---

## Diagnostic Tools

For a consolidated view of version, database, migrations, and log file paths, open **Settings → Help & Troubleshooting → System Info & Logs**.

### Check Running Processes
```powershell
Get-Process WinWork* -ErrorAction SilentlyContinue | 
    Select-Object Id,ProcessName,StartTime,CPU | 
    Format-Table -AutoSize
```

### View Application Logs
```powershell
# Debug log (today)
Get-Content "$env:LOCALAPPDATA\WinWork\logs\debug\debug_$(Get-Date -Format yyyyMMdd).log" -Tail 50 -ErrorAction SilentlyContinue

# Startup / upgrade log
Get-Content "$env:APPDATA\WinWork\logs\startup\latest.log" -Tail 50 -ErrorAction SilentlyContinue

# Database init log
Get-Content "$env:APPDATA\WinWork\winwork_db_init.log" -Tail 50 -ErrorAction SilentlyContinue
```

### Verify Database Schema
```bash
dotnet ef migrations list --project apps/desktop/WinWork.Data
```

### Test DI Registration
```csharp
// In App.xaml.cs or test code
var services = ((App)Application.Current).Services;
var notificationService = services.GetService<INotificationService>();
Debug.WriteLine($"Service resolved: {notificationService != null}");
```

---

## Getting Help

If you encounter issues not covered in this guide:

1. **Check logs:** Review `logs/debug/` for error details
2. **Search existing issues:** Check GitHub Issues for similar problems
3. **Create detailed bug report:**
   - Steps to reproduce
   - Error messages (full stack trace)
   - Environment details (OS version, .NET version)
   - Screenshots if UI-related
4. **Include diagnostic info:**
   - Application version/commit hash
   - Database schema version
   - Relevant log excerpts

---

## Prevention Best Practices

1. **Always use async/await** for database operations
2. **Create DI scopes** for scoped services
3. **Add StaticResources BEFORE InitializeComponent()**
4. **Dispose resources properly** (IDisposable pattern)
5. **Test in clean environment** before publishing
6. **Keep dependencies updated** but test thoroughly
7. **Use FileLogger** for debugging production issues
8. **Validate user input** before database operations
9. **Handle exceptions gracefully** with try-catch blocks
10. **Document breaking changes** in relevant documentation
