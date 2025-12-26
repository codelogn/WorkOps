# WinWork - Universal Link Management Application

<div align="center">

**A modern, feature-rich link management application for Windows**

[![.NET 9](https://img.shields.io/badge/.NET-9-512BD4?style=flat-square)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/WPF-Windows-0078D4?style=flat-square)](https://docs.microsoft.com/en-us/dotnet/desktop/wpf/)
[![SQLite](https://img.shields.io/badge/SQLite-Database-003B57?style=flat-square)](https://sqlite.org/)
[![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)](LICENSE)

[Features](#-features) • [Installation](#-installation) • [Quick Start](#-quick-start) • [Documentation](#-documentation)

</div>

---

## 🚀 Latest Release - v1.3.0 (December 2025)

### 🤖 Apps Management - Complete Workflow Automation System
Build Power Automate-style workflows with visual drag-and-drop designer:

**Visual Designer & Canvas**
- **2000x1500 Designer Canvas**: Drag-and-drop components to design workflows visually
- **Component Positioning**: Save and restore exact positions of workflow components
- **Connection Lines**: Visual data flow with variable mapping between steps
- **Right-Click Context**: Configure components, delete steps, manage connections
- **Component Library Browser**: Categorized palette with enable/disable controls

**11 Workflow Components**
- **Logic**: VariableSet (store data), Condition (if/then branching), Wait (delays), InvokeApp (nested workflows)
- **DataSource**: HttpRequest (REST APIs), Database (SQL queries), WebSearch (Bing search)
- **Action**: DisplayModal (user prompts), Notification (toast messages), TextToSpeech (audio output)
- **Input**: Form (user data collection with validation)

**Advanced Features**
- **Variable System**: Pass data between components using {{variableName}} syntax
- **Conditional Branching**: 10+ operators (equals, contains, regex, greaterthan, isempty, etc.)
- **Nested Execution**: Apps can invoke other apps with input/output variable mapping
- **Circular Detection**: Prevents infinite loops in nested app calls
- **JSON Configuration**: Each component configured via structured JSON editor

**Trigger System**
- **Cron Scheduling**: Time-based triggers with full cron expression support (e.g., `0 9 * * 1-5` = weekdays 9am)
- **Startup Triggers**: Auto-run apps when WinWork launches
- **Hotkey Triggers**: Global keyboard shortcuts (e.g., Ctrl+Alt+A)
- **Manual Execution**: Run apps on-demand from management window
- **Trigger Management**: Enable/disable triggers without deleting workflows

**Execution & History**
- **Execution Engine**: Full step-by-step workflow processing with error handling
- **History Tracking**: Complete execution logs with timestamps, duration, status
- **Variable Inspection**: View all variables at any execution point (JSON format)
- **Status Filtering**: Filter history by Success, Failed, Running, Cancelled
- **Clear History**: Remove old execution records
- **Error Details**: Capture and display detailed error messages

**UI Integration**
- **🧩 Apps Button**: Main navigation integration for quick access
- **GoToApp Dropdown**: Quick-launch menu showing all active apps
- **Management Window**: Full CRUD operations (Create, Run, Design, Edit, Delete, Triggers)
- **Modern Glassmorphism**: Transparent windows with acrylic effects

### 🔔 Notification System (v1.2.2)
Complete activity logging and notification management:
- **Bell Icon (🔔)**: Top navigation with real-time unread count badge
- **Notification History**: Modern card-based window with glassmorphism effects
- **Smart Management**: Mark individual/all as read, clear all notifications
- **Activity Types**: Info, Success, Warning, Error with color coding
- **Real-time Updates**: Badge updates automatically when notifications arrive
- **Persistent Storage**: All notifications saved to database

### 🎨 UI/UX Enhancements (v1.2.1)
- **Self-Contained Executable**: Single-file portable .exe (~180MB) with .NET 9 runtime included
- **Custom Application Icon**: Multi-size ICO (16, 32, 48, 256px) embedded in executable
- **No Console Window**: Pure GUI application with no terminal flashes
- **Save Button**: Added to edit dialog for improved workflow
- **Smart Add Dialog**: Preselects current item as parent when adding new links
- **Background Color Picker**: Customize app background in Settings → Interface
- **Inline Validation**: Error messages displayed in dialogs without closing
- **ComboBox Fixes**: All dropdowns now show white text clearly on dark backgrounds
- **Resizable Dialogs**: Larger default size (650×800) with resize capability
- **Browse Buttons**: Quick file/folder/application selection (🔧📁📄)

### 🔧 Technical Improvements
- ✅ 6 new database tables for Apps Management (ComponentTypes, Apps, AppSteps, StepConnections, AppTriggers, AppExecutionLog)
- ✅ Modal service abstraction (Core layer can show dialogs without WPF dependencies)
- ✅ Enhanced dependency injection with scoped service resolution
- ✅ Custom XAML value converters (Status→Color, Bool→Status, Null→Visibility, Zero→Collapsed)
- ✅ Application path parsing (supports command-line arguments like `"git-bash.exe --cd-to-home"`)
- ✅ Cron scheduler with System.Threading.Timer implementation
- ✅ Global hotkey registration system
- ✅ Circular dependency detection in nested app execution
- ✅ INotificationService with full CRUD operations
- ✅ PowerShell automation scripts for build, publish, and icon generation

---

## 🚀 Features

### Apps Management - Workflow Automation 🤖
- **🎨 Visual Designer** - Drag-and-drop canvas (2000×1500) to build automated workflows
- **🧩 11 Components** - Logic, DataSource, Action, Input categories with rich functionality
- **⏰ Multi-Trigger System** - Cron scheduling, startup execution, global hotkeys
- **🔗 Connection System** - Visual data flow lines with variable mapping and conditional branching
- **🔄 Nested Execution** - Apps can invoke other apps with circular dependency protection
- **📊 Execution History** - Complete logs with variable inspection and status tracking
- **📝 JSON Configuration** - Structured component settings with validation
- **🚀 Quick Launch** - GoToApp dropdown in main navigation for instant access

### Core Link Management
- **🗂️ Hierarchical Organization** - Folders and subfolders with unlimited nesting
- **🔗 Universal Links** - Web URLs, files, folders, applications, system locations
- **🏷️ Tag System** - Color-coded tags for powerful categorization and filtering
- **🔍 Real-time Search** - Instant filtering across names, URLs, descriptions, notes, and tags
- **📋 Notes Support** - Freeform text notes without requiring URLs
- **🎯 Context Menus** - Right-click Open/Edit/Add/Delete actions
- **👨‍👩‍👧‍👦 Parent Selection** - Any item can be a parent (folders, links, notes)

### Advanced Features
- **🔔 Notification System** - Activity log with bell icon, unread badges, and full history
- **📥 Import/Export** - Browser bookmarks (Chrome, Firefox, Edge), JSON, HTML, CSV formats
- **🖼️ System Tray** - Quick access to Hotnavs and Hotclicks menus
- **🚀 Startup Integration** - Run silently on Windows startup (configurable)
- **🎨 Modern UI** - Glassmorphism effects, transparent windows, custom styling, acrylic backgrounds
- **🎨 Customization** - Background color picker, theme options
- **⚡ Performance** - Single-file executable, ~180MB with full .NET 9 runtime included
- **🔧 Browse Buttons** - Quick file/folder/application selection with Windows Explorer
- **💾 Auto-Save** - Changes persist automatically to SQLite database
- **✅ Inline Validation** - Real-time error messages in dialogs without disrupting workflow

### Workflow Components (11 Total)
**Logic Components:**
- **VariableSet** - Store and manage workflow variables
- **Condition** - If/then branching with 10+ comparison operators
- **Wait** - Delays and pauses in workflow execution
- **InvokeApp** - Call other workflows with variable passing

**DataSource Components:**
- **HttpRequest** - REST API calls (GET, POST, PUT, DELETE)
- **Database** - Execute SQL queries on databases
- **WebSearch** - Bing search integration with result parsing

**Action Components:**
- **DisplayModal** - Show user prompts and dialogs
- **Notification** - Toast notifications with variable replacement
- **TextToSpeech** - Audio output for accessibility

**Input Components:**
- **Form** - Collect user input with field validation

### Technical Highlights
- **.NET 9** with Windows-optimized WPF
- **Entity Framework Core 9** with SQLite database
- **MVVM Architecture** with proper separation of concerns
- **Dependency Injection** using Microsoft.Extensions.DependencyInjection
- **Custom Value Converters** for advanced XAML data binding
- **Scoped Services** with proper lifetime management
- **Async/Await** patterns throughout for responsive UI
- **Cron Expression Support** for flexible scheduling
- **Global Hotkey Registration** for keyboard shortcuts
- **Modal Service Abstraction** for cross-layer UI interactions

---

## 🛠️ Installation

### **Prerequisites**
- **Windows 10/11** (x64)
- **.NET 9 Runtime** ([Download here](https://dotnet.microsoft.com/download/dotnet/9.0)) - *Only if not using self-contained build*

### **Option 1: Self-Contained Executable** *(Recommended)*

1. Download the latest release from [Releases](../../releases)
2. Extract the ZIP file to any location
3. Run `WinWork.UI.exe` - no installation needed!
4. The app creates its database automatically on first run

**Note**: Single-file portable executable with full .NET 9 runtime included (~180MB)

### **Option 2: Build from Source**

```bash
# Clone the repository
git clone https://github.com/yourusername/WinWork.git
cd WinWork

# Restore dependencies
dotnet restore

# Build the application
dotnet build

# Run the application
dotnet run --project src/WinWork.UI

# Or publish as self-contained executable
.\run_and_publish.ps1
```

---

## ⚡ Quick Start

### **First Launch**
1. **Launch WinWork.UI.exe** - The application creates a local SQLite database automatically
2. **Default Structure** - Pre-created folders: "📁 Bookmarks" and "📁 Development Tools"
3. **Explore Features** - Try the 🧩 Apps Management, 🔔 Notifications, and link management

### **Creating Your First Workflow (Apps)**
1. **Click "🧩 Apps"** button in the top navigation
2. **Click "New App"** and enter a name (e.g., "Morning Routine")
3. **Click "Design"** to open the visual workflow designer
4. **Drag Components** from the palette onto the canvas:
   - Add a **Notification** component (shows a message)
   - Add a **Wait** component (5 second delay)
   - Add another **Notification** component
5. **Configure Components** - Right-click each component and select "Configure"
   - First Notification: `{"Title": "Good Morning!", "Message": "Starting your day..."}`
   - Wait: `{"Seconds": 5}`
   - Second Notification: `{"Title": "Ready!", "Message": "Let's get to work!"}`
6. **Save** the workflow
7. **Run** to test your automation!

### **Setting Up Triggers**
1. In Apps Management, select your app and click **"Triggers"**
2. **Add Trigger** and choose type:
   - **Cron**: Enter `0 9 * * 1-5` (weekdays at 9am)
   - **Startup**: Runs when WinWork launches
   - **Hotkey**: Set global shortcut like Ctrl+Alt+M
3. **Enable** the trigger to activate

### **Adding Links**
1. **Click "+" button** or **right-click** in the tree view → "Add New"
2. **Fill in details**:
   - **Name**: Display name (e.g., "GitHub Dashboard")
   - **Type**: Auto-detected from URL (Web, Application, File, Folder)
   - **URL/Path**: The actual link destination
   - **Parent Item**: Choose where to organize it (can be any item type)
   - **Description**: Optional notes
   - **Tags**: Add color-coded tags for organization
3. **Browse Buttons**: Use 🔧 browse for applications, 📁 for folders, 📄 for files
4. **Save** - Your link is ready!

### **Managing Tags**
1. **Click "Manage Tags"** button in toolbar
2. **Add Tag**: Enter name and pick a color
3. **Assign Tags**: In Add/Edit dialog, select from dropdown
4. **Filter**: Click tags in main window to filter by tag

### **Using Links**
- **Double-click** any link to open it (web, file, folder, or application)
- **Edit**: Click once to select, view/edit details in right panel
- **Search**: Type in search bar to filter across all fields (name, URL, description, notes, tags)
- **Context Menu**: Right-click for Open/Edit/Add/Delete options
- **Organize**: Drag items to different folders or use edit dialog

### **Import Bookmarks**
1. **File → Import → Browser Bookmarks**
2. Select your browser (Chrome, Firefox, Edge)
3. Choose the bookmarks HTML file (usually in browser profile folder)
4. All bookmarks import with folder structure preserved

### **Viewing Notifications**
1. **Click 🔔 Bell Icon** in top navigation
2. View all activity logs and notifications
3. **Mark as Read** - Click individual notification or "Mark All Read"
4. **Clear History** - Remove old notifications

---

## 📚 Documentation

| Document | Description |
|----------|-------------|
| **[User Manual](docs/USER_MANUAL.md)** | Complete guide for end users |
| **[Development Guide](docs/DEVELOPMENT.md)** | Setup and development instructions |
| **[API Documentation](docs/API.md)** | Technical API reference |
| **[Project Status](docs/PROJECT_STATUS.md)** | Current status and roadmap |
| **[How to Use Guide](docs/HOW-TO-USE.md)** | Step-by-step usage tutorials |
| **[Recent Improvements](docs/RECENT_IMPROVEMENTS.md)** | Latest updates and fixes |
| **[Apps Management Guide](docs/APPS_MANAGEMENT.md)** | Workflow automation documentation |

---

## 🏗️ Architecture

```
WinWork/
├── src/
│   ├── WinWork.UI/          # 🎨 WPF Application & ViewModels
│   │   ├── Views/           # XAML windows and user controls
│   │   ├── ViewModels/      # MVVM view models
│   │   ├── Converters/      # XAML value converters
│   │   ├── Services/        # UI-specific services
│   │   └── Controls/        # Custom WPF controls
│   ├── WinWork.Core/        # ⚙️ Business Logic & Services
│   │   ├── Services/        # Business logic services
│   │   ├── Components/      # Workflow component implementations
│   │   ├── Interfaces/      # Service abstractions
│   │   └── Utils/           # Utility classes
│   ├── WinWork.Data/        # 💾 Entity Framework & Repositories
│   │   ├── Repositories/    # Data access repositories
│   │   ├── Migrations/      # EF Core database migrations
│   │   └── WinWorkDbContext.cs
│   └── WinWork.Models/      # 📋 Domain Models & Entities
│       └── *.cs             # Entity models (Link, App, Tag, etc.)
├── docs/                    # 📖 All Documentation
├── tests/                   # 🧪 Unit & Integration Tests
├── tools/                   # 🔧 Database utilities and scripts
└── WinWork.sln             # 🛠️ Visual Studio Solution
```

**Tech Stack:**
- **Frontend**: WPF with MVVM pattern, modern glassmorphism UI
- **Backend**: .NET 9 with Entity Framework Core 9
- **Database**: SQLite with automatic migrations
- **DI Container**: Microsoft.Extensions.Hosting with dependency injection
- **Architecture**: Clean separation (Presentation → Business → Data → Models)

---

## ✨ Recent Updates

### **v1.3.0 - December 2025** 🤖
**Apps Management - Complete Workflow Automation**
- ✅ Visual workflow designer with 2000×1500 canvas
- ✅ 11 workflow components (Logic, DataSource, Action, Input)
- ✅ Cron scheduling, startup triggers, global hotkeys
- ✅ Component library browser with enable/disable
- ✅ Execution history with variable inspection
- ✅ Nested app invocation with circular detection
- ✅ Connection editor with variable mapping
- ✅ JSON configuration dialogs
- ✅ GoToApp quick-launch dropdown
- ✅ 6 new database tables for Apps ecosystem

### **v1.2.2 - December 2025** 🔔
**Notification System**
- ✅ Bell icon (🔔) with unread count badge
- ✅ Notification history window with modern UI
- ✅ Mark as read, mark all read, clear all
- ✅ Activity logging for system events
- ✅ Database persistence with Notifications table
- ✅ Custom XAML converters (Zero→Collapsed, Null→Visibility)

### **v1.2.1 - October 2025** 🎨
**Branding & UX Improvements**
- ✅ Self-contained single-file executable (~180MB)
- ✅ Custom multi-size application icon (16, 32, 48, 256px)
- ✅ No console window (pure GUI)
- ✅ Save button in edit dialog
- ✅ Smart parent selection in Add dialog
- ✅ Background color picker
- ✅ Inline validation messages
- ✅ PowerShell automation scripts

### **v1.2.0 - October 2025** 🔧
**UI/UX & Technical Fixes**
- ✅ Fixed ComboBox visibility (white text on dark backgrounds)
- ✅ Enhanced dialog size (650×800) and resizable
- ✅ Browse buttons for files/folders/applications
- ✅ Application arguments support (e.g., `"git-bash.exe --cd-to-home"`)
- ✅ Database persistence fixes
- ✅ Entity Framework tracking improvements
- ✅ Toast notification system
- ✅ Real-time tree refresh
- ✅ Enhanced search capabilities

| **[Development Guide](docs/DEVELOPMENT.md)** | Setup and development instructions |├─────────────────────┤

| **[API Documentation](docs/API.md)** | Technical API reference |│   Business Logic    │

| **[Project Status](docs/PROJECT_STATUS.md)** | Current status and roadmap |│   (ViewModels)      │

| **[How to Use Guide](docs/HOW-TO-USE.md)** | Step-by-step usage tutorials |├─────────────────────┤

| **[Recent Improvements](docs/RECENT_IMPROVEMENTS.md)** | Latest updates and fixes |│   Data Access       │

│   (Entity Framework)│

---├─────────────────────┤

│   Database          │

## 🏗️ Architecture│   (SQLite)          │

└─────────────────────┘

``````

WinWork/

├── src/## Project Structure

│   ├── WinWork.UI/          # 🎨 WPF Application & ViewModels```

│   ├── WinWork.Core/        # ⚙️ Business Logic & ServicesWinWork/

│   ├── WinWork.Data/        # 💾 Entity Framework & Repositories├── src/

│   └── WinWork.Models/      # 📋 Domain Models & Entities│   ├── WinWork.UI/          # WPF Application

├── docs/                      # 📖 All Documentation│   ├── WinWork.Core/        # Business Logic

├── tests/                     # 🧪 Unit & Integration Tests│   ├── WinWork.Data/        # Data Access Layer

└── WinWork.sln              # 🛠️ Visual Studio Solution│   └── WinWork.Models/      # Data Models

```├── tests/

├── docs/

**Tech Stack:**└── database/

- **Frontend**: WPF with MVVM pattern```
- **Backend**: .NET 9 with Entity Framework Core
- **Database**: SQLite with automatic migrations
- **DI Container**: Microsoft.Extensions.Hosting

---

## ✨ Recent Updates

### **v1.2.0 - October 2025**
- ✅ **Fixed ComboBox Visibility** - All dropdowns now have proper white text on dark backgrounds
- ✅ **Enhanced Dialog Size** - Link/Folder dialogs are now larger (650x800) and resizable
- ✅ **Browse Buttons** - Added browse buttons for applications (🔧), files (📄), and folders (📁)
- ✅ **Application Arguments Support** - Apps with command-line arguments now work (e.g., `"git-bash.exe --cd-to-home"`)
- ✅ **Database Persistence** - Data now persists properly between app sessions
- ✅ **Entity Framework Fix** - Resolved tracking issues when saving edits

### **v1.1.0 - Earlier Updates**
- ✅ **Toast Notifications** - Success/error feedback system
- ✅ **Real-time Tree Refresh** - UI updates immediately after changes
- ✅ **Tag Management** - Complete tagging system with colors
- ✅ **Search Enhancement** - Improved filtering and search capabilities

---

## 🤝 Contributing

We welcome contributions! Here's how to get started:

### **Development Setup**
```bash
# Clone and setup
git clone https://github.com/yourusername/WinWork.git
cd WinWork

# Install tools
dotnet tool install --global dotnet-ef

# Setup development environment
dotnet restore
dotnet build
```

### **Contributing Guidelines**
1. **Fork** the repository
2. **Create** a feature branch (`git checkout -b feature/amazing-feature`)
3. **Commit** your changes (`git commit -m 'Add amazing feature'`)
4. **Push** to the branch (`git push origin feature/amazing-feature`)
5. **Open** a Pull Request

See [Development Guide](docs/DEVELOPMENT.md) for detailed information.

---

## 📄 License

This project is licensed under the **MIT License** - see the [LICENSE](LICENSE) file for details.

---

## 🆘 Support

- 📖 **Documentation**: Check the [docs/](docs/) folder
- 🐛 **Bug Reports**: [Create an issue](../../issues)
- 💡 **Feature Requests**: [Create an issue](../../issues)
- 💬 **Questions**: [Discussions](../../discussions)

---

## 🌟 Acknowledgments

- **Microsoft** for .NET 9 and WPF
- **Entity Framework Team** for the excellent ORM
- **SQLite** for the lightweight database
- **Community** for feedback and contributions

---

<div align="center">

**⭐ Star this repository if you find it helpful!**

Made with ❤️ for the Windows community

</div>
