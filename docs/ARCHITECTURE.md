# WinWork Architecture Documentation

## Overview

WinWork is built using the MVVM (Model-View-ViewModel) architectural pattern with .NET 9, WPF, Entity Framework Core, and SQLite. The application follows clean architecture principles with clear separation of concerns across multiple projects.

---

## Project Structure

```
WinWork.sln
│
├── src/
│   ├── WinWork.UI/              # Presentation Layer (WPF)
│   │   ├── Views/               # XAML windows and user controls
│   │   ├── ViewModels/          # View logic and data binding
│   │   ├── Controls/            # Custom WPF controls
│   │   ├── Converters/          # XAML value converters
│   │   ├── Styles/              # XAML styles and templates
│   │   ├── Services/            # UI-specific services
│   │   └── Utils/               # UI helper utilities
│   │
│   ├── WinWork.Core/            # Business Logic Layer
│   │   ├── Services/            # Business logic services
│   │   ├── Interfaces/          # Service contracts
│   │   └── Utils/               # Core utilities
│   │
│   ├── WinWork.Data/            # Data Access Layer
│   │   ├── Context/             # EF DbContext
│   │   ├── Repositories/        # Repository pattern implementations
│   │   └── Migrations/          # EF Core migrations
│   │
│   └── WinWork.Models/          # Domain Models
│       ├── Link.cs              # Core entity models
│       ├── Tag.cs
│       ├── Notification.cs
│       └── AppSettings.cs
│
├── tests/                        # Unit and integration tests
├── docs/                         # Documentation
└── tools/                        # Database utilities and scripts
```

---

## Architecture Layers

### 1. Presentation Layer (WinWork.UI)

**Responsibility:** User interface and user interaction

**Key Components:**

- **Views (XAML):** Window and control definitions
  - `MainWindow.xaml` - Primary application window
  - `LinkDialog.xaml` - Add/Edit link dialog
  - `NotificationsWindow.xaml` - Notification history viewer
  - `TagManagementDialog.xaml` - Tag CRUD operations
  - `SettingsWindow.xaml` - Application settings

- **ViewModels:** UI logic and data binding
  - Inherit from `ViewModelBase` (INotifyPropertyChanged)
  - Implement `ICommand` for button actions
  - Use async/await for non-blocking operations
  - Example: `MainWindowViewModel`, `LinkDialogViewModel`

- **Custom Controls:** Reusable UI components
  - `TaskbarSearchBar` - Global search overlay
  - Custom converters for XAML binding

- **Value Converters:** XAML data transformation
  - `BoolToVisibilityConverter` - Boolean to Visibility conversion
  - `ZeroToCollapsedConverter` - Integer count to Visibility
  - `NullToVisibilityConverter` - Null check to Visibility
  - `NotNullToVisibilityConverter` - Inverse null check

**Technologies:**
- WPF (Windows Presentation Foundation)
- XAML with data binding
- Microsoft.Extensions.DependencyInjection
- System.Windows.Interactivity (behaviors)

---

### 2. Business Logic Layer (WinWork.Core)

**Responsibility:** Application logic and business rules

**Key Services:**

#### ILinkService / LinkService
- CRUD operations for links
- Hierarchical relationship management
- Search and filtering logic
- Validation rules

#### ITagService / TagService
- Tag creation and management
- Color assignment and persistence
- Tag-to-link assignment

#### INotificationService / NotificationService
- Activity logging
- Notification retrieval and management
- Unread count tracking
- Mark read/clear operations

#### IImportExportService / ImportExportService
- Browser bookmark import (Chrome, Firefox, Edge)
- Data export (JSON, HTML, CSV)
- Format conversion and validation

#### ILinkOpenerService / LinkOpenerService
- Universal link opening logic
- Type detection (URL, file, folder, app)
- Application path parsing with arguments
- Shell integration for system locations

#### ISettingsService / SettingsService
- Application configuration management
- User preferences persistence
- Theme and UI settings

#### ISystemTrayService / UnifiedTrayService
- System tray icon management
- Hotnavs (hierarchical) menu
- Hotclicks (favorites) menu
- Startup integration

#### IGlobalHotkeysService / GlobalHotkeysService
- Keyboard shortcut registration
- Win32 hotkey API integration
- Hotkey conflict detection

**Design Patterns:**
- Service layer pattern
- Dependency injection
- Async/await for I/O operations
- Repository pattern for data access

---

### 3. Data Access Layer (WinWork.Data)

**Responsibility:** Database operations and persistence

**Key Components:**

#### AppDbContext (Entity Framework Core)
- DbContext for SQLite database
- Entity configurations and relationships
- Migration management
- Connection string configuration

#### Repositories
- `ILinkRepository` / `LinkRepository`
  - Link CRUD operations
  - Hierarchical queries (parent-child)
  - Search with filtering
  
- `ITagRepository` / `TagRepository`
  - Tag persistence
  - Link-tag relationship management
  
- `INotificationRepository` / `NotificationRepository`
  - Notification logging
  - Recent notifications retrieval
  - Unread count queries
  
- `IAppSettingsRepository` / `AppSettingsRepository`
  - Key-value settings storage
  - Setting retrieval and updates

**Technologies:**
- Entity Framework Core 9.0
- SQLite database provider
- LINQ for queries
- Code-first migrations

**Database File:**
- Location: Application data folder
- File: `linker.db`
- Auto-created on first run
- Migrations applied automatically

---

### 4. Domain Models (WinWork.Models)

**Responsibility:** Data structures and business entities

**Core Entities:**

#### Link
```csharp
public class Link
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Url { get; set; }
    public LinkType Type { get; set; }
    public int? ParentId { get; set; }
    public string Description { get; set; }
    public string Notes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    
    // Navigation properties
    public ICollection<LinkTag> LinkTags { get; set; }
}
```

#### Tag
```csharp
public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Color { get; set; }
    
    // Navigation properties
    public ICollection<LinkTag> LinkTags { get; set; }
}
```

#### Notification
```csharp
public class Notification
{
    public int Id { get; set; }
    public string Title { get; set; }
    public string Message { get; set; }
    public int NotificationType { get; set; }
    public int? LinkId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public string? Status { get; set; }
}
```

#### Enumerations
- `LinkType`: WebUrl, File, Folder, Application, Notes, System, AppStore
- `NotificationType`: Info, Success, Warning, Error

---

## Design Patterns and Principles

### MVVM Pattern

**Model:** Domain entities (Link, Tag, Notification)

**View:** XAML files defining UI structure
- Data binding to ViewModel properties
- Commands bound to ViewModel methods
- Converters for data transformation

**ViewModel:** UI logic and state management
- Implements INotifyPropertyChanged
- Exposes properties for data binding
- Implements ICommand for actions
- No direct View references

### Dependency Injection

**Service Registration (App.xaml.cs):**
```csharp
// Core services (Singleton)
services.AddSingleton<ISettingsService, SettingsService>();
services.AddSingleton<ILinkOpenerService, LinkOpenerService>();

// Data services (Scoped - per operation)
services.AddScoped<ILinkService, LinkService>();
services.AddScoped<ITagService, TagService>();
services.AddScoped<INotificationService, NotificationService>();

// DbContext (Scoped)
services.AddDbContext<AppDbContext>(options => 
    options.UseSqlite(connectionString), 
    ServiceLifetime.Scoped);

// ViewModels (Transient - new instance each time)
services.AddTransient<MainWindowViewModel>();
services.AddTransient<NotificationsViewModel>();
```

**Service Lifetimes:**
- **Singleton:** Created once, shared across app (settings, configuration)
- **Scoped:** Created per logical operation/scope (database services)
- **Transient:** Created each time requested (ViewModels, dialogs)

### Repository Pattern

Abstracts data access logic from business logic:

```csharp
public interface ILinkRepository
{
    Task<IEnumerable<Link>> GetAllAsync();
    Task<Link?> GetByIdAsync(int id);
    Task<Link> AddAsync(Link link);
    Task<Link> UpdateAsync(Link link);
    Task DeleteAsync(int id);
}
```

Benefits:
- Testable business logic (mock repositories)
- Centralized data access
- Easy to switch database providers
- Consistent error handling

### Async/Await Pattern

All I/O operations use async methods:

```csharp
// Service layer
public async Task<IEnumerable<Link>> GetAllLinksAsync()
{
    return await _linkRepository.GetAllAsync();
}

// ViewModel
private async Task LoadLinksAsync()
{
    IsLoading = true;
    try
    {
        var links = await _linkService.GetAllLinksAsync();
        // Update UI-bound properties
    }
    finally
    {
        IsLoading = false;
    }
}
```

Benefits:
- Non-blocking UI
- Better responsiveness
- Scalable for large datasets

---

## Data Flow

### Example: Opening Notifications Window

1. **User clicks bell icon in MainWindow**
   - Bound to `OpenNotificationsCommand` in MainWindowViewModel

2. **MainWindowViewModel.OpenNotificationsAsync()**
   ```csharp
   var scope = services.CreateScope();
   var viewModel = scope.ServiceProvider.GetService<NotificationsViewModel>();
   var window = new NotificationsWindow(viewModel);
   window.Closed += (_, __) => scope.Dispose();
   window.Show();
   ```

3. **NotificationsWindow constructor**
   - Adds custom converters to Resources (before InitializeComponent)
   - Sets DataContext to NotificationsViewModel
   - Applies styling

4. **NotificationsViewModel.LoadAsync()**
   - Calls `INotificationService.GetRecentAsync()`
   - Service calls `INotificationRepository.GetRecentAsync()`
   - Repository queries SQLite via EF Core
   - Results flow back to ViewModel
   - UI updates via data binding

5. **User clicks "Mark All Read"**
   - Bound to `MarkAllReadCommand`
   - Calls `INotificationService.MarkAllReadAsync()`
   - Repository updates database
   - ViewModel refreshes data
   - UI updates automatically

---

## WPF-Specific Patterns

### StaticResource Loading

**Critical Rule:** Resources must be added BEFORE InitializeComponent()

```csharp
public NotificationsWindow(NotificationsViewModel viewModel)
{
    // 1. Add resources FIRST
    Resources.Add("MyConverter", new MyConverter());
    
    // 2. THEN parse XAML (StaticResource lookups happen here)
    InitializeComponent();
    
    // 3. Set DataContext and other initialization
    DataContext = viewModel;
}
```

### Window Construction with DI

Windows with constructor parameters can't be auto-resolved:

```csharp
// ❌ WRONG - DI can't resolve window with parameters
var window = services.GetService<NotificationsWindow>();

// ✅ CORRECT - Manual construction with DI dependencies
var scope = services.CreateScope();
var viewModel = scope.ServiceProvider.GetService<NotificationsViewModel>();
var window = new NotificationsWindow(viewModel);
window.Closed += (_, __) => scope.Dispose();
```

### Value Converter Pattern

```csharp
public class ZeroToCollapsedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, 
        object parameter, CultureInfo culture)
    {
        if (value is int count)
            return count > 0 ? Visibility.Visible : Visibility.Collapsed;
        return Visibility.Collapsed;
    }
    
    public object ConvertBack(object value, Type targetType, 
        object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
```

Usage in XAML:
```xaml
<Border Visibility="{Binding UnreadCount, Converter={StaticResource ZeroToCollapsedConverter}}">
    <TextBlock Text="{Binding UnreadCount}"/>
</Border>
```

---

## Error Handling Strategy

### Try-Catch Blocks
```csharp
try
{
    await _notificationService.LoadAsync();
}
catch (Exception ex)
{
    FileLogger.LogException(ex, "NotificationsViewModel.LoadAsync");
    MessageBox.Show($"Failed to load notifications: {ex.Message}", 
        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
}
```

### FileLogger Utility
- Writes to `logs/debug/WinWork_YYYYMMDD.log`
- Auto-cleanup of logs older than 3 days
- Exception stack traces
- Diagnostic information

### User Feedback
- MessageBox for critical errors
- Toast notifications for success/info
- Inline validation messages in dialogs
- Status bar updates

---

## Performance Considerations

### Database Optimization
- Indexes on frequently queried columns (ParentId, Type)
- Eager loading for navigation properties when needed
- Lazy loading for large hierarchies
- Connection pooling via EF Core

### UI Responsiveness
- Async operations for all I/O
- Background thread for long-running tasks
- Virtual scrolling for large lists
- Debouncing for search input

### Memory Management
- Dispose IDisposable resources (scopes, contexts)
- Unsubscribe event handlers
- Clear large collections when not needed
- Weak references for event subscriptions

---

## Security Considerations

### Input Validation
- URL validation for web links
- Path validation for file/folder links
- Executable validation for applications
- SQL injection prevention (parameterized queries via EF)

### Data Protection
- Local SQLite database (no network exposure)
- File system permissions for database file
- No sensitive data storage (passwords, keys)
- User-controlled data only

---

## Testing Strategy

### Unit Tests
- Service layer logic
- Repository operations
- ViewModel commands and properties
- Converter logic

### Integration Tests
- Database migrations
- Service integration
- Import/export workflows

### Manual Testing
- UI workflows
- Link opening for all types
- System tray functionality
- Startup behavior

---

## Future Architecture Considerations

### Potential Enhancements
- Plugin system for custom link types
- Cloud sync capability (optional)
- Multi-user support
- Portable mode (self-contained database)
- API for external integrations

### Scalability
- Support for 10,000+ links
- Efficient search with full-text indexing
- Pagination for large result sets
- Caching layer for frequently accessed data

---

## References

- [MVVM Pattern](https://docs.microsoft.com/en-us/archive/msdn-magazine/2009/february/patterns-wpf-apps-with-the-model-view-viewmodel-design-pattern)
- [Entity Framework Core](https://docs.microsoft.com/en-us/ef/core/)
- [WPF Architecture](https://docs.microsoft.com/en-us/dotnet/desktop/wpf/advanced/wpf-architecture)
- [Dependency Injection in .NET](https://docs.microsoft.com/en-us/dotnet/core/extensions/dependency-injection)
- [Repository Pattern](https://docs.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design)
