---

## 🚀 Deployment & Branding

- **Self-contained, single-file .exe**: Just copy and run. No .NET install needed.
- **Custom icon**: Your logo appears in Explorer, taskbar, and window. If not, try renaming the EXE or clearing the Windows icon cache.
- **PowerShell automation**: Use `run_and_publish.ps1` to build, publish, and brand the app automatically.

## 🛠️ Troubleshooting

- **Icon not showing?** Rename the EXE or clear the Windows icon cache.
- **No console window**: The app is pure GUI, no terminal flashes.

---

## � System Tray & Startup

- WinWork runs a single system tray icon that provides quick access to your links. The tray menu contains two primary sections:
  - "📁 Hotnavs": A hierarchical, tree-style menu that mirrors the left-tree folder structure in the main window. Expand folders in the tray menu to reveal nested folders and links.
  - "🔗 Hotclicks": A flat favorites-style list for frequently-used links.

- Clicking a link from either section opens it using the same logic as double-clicking in the main UI (web links open in your default browser, files/folders open in Explorer or their associated app, and application links launch with arguments when specified).

- Quick actions included in the tray menu:
  - "Hotnavs Manager" — opens the Hotnavs management window (main navigation editor).
  - "Hotclicks Manager" — opens the Hotclicks/favorites manager window.
  - "Exit WinWork" — cleanly exits the application.

- Start with Windows behavior:
  - Enabling "Start with Windows" in Settings creates a Run registry entry under HKCU that launches WinWork with a `--startup` argument. When the app is launched with `--startup` (for example by Windows at user login), it starts silently in the system tray and does not show the main window.
  - The app will display a short balloon/notification from the tray when started this way to confirm successful startup.

**Troubleshooting startup**:
- If "Start with Windows" does not appear to work:
  1. Ensure the setting is enabled in Settings and saved.
  2. Check that the application path in the Run registry value points to the correct executable (the published `WinWork.UI.exe` if you published the app).
  3. Some antivirus or security policies can block automatic startup entries — test by running the registered command manually (open Run -> paste the command) to confirm it launches correctly.

---

## �🚀 Getting Started
- **Runtime**: .NET 9 Runtime ([Download here](https://dotnet.microsoft.com/download/dotnet/9.0))
- **Storage**: ~50MB for application + your database size
- **Memory**: 100MB+ RAM recommended

### **Installation**
3. **Run `WinWork.UI.exe`** to launch the application

- ✅ **Database Creation**: Automatic SQLite database setup (`linker.db`)
- ✅ **Schema Initialization**: All database tables created automatically
- ✅ **Sample Data**: Pre-created folders "📁 Bookmarks" and "📁 Development Tools" with sample links
- ✅ **Ready to Use**: Interface loads with example structure for immediate use

---

## 🖥️ Main Interface

### **Layout Overview**
```
┌─────────────────────────────────────────────────────┐
│  [🔍 Search Box]  [+] [🏷️] [📁] [🔄]              │
├─────────────────┬───────────────────────────────────┤
│                 │                                   │
│   Tree View     │         Edit Panel                │
│   (Left Panel)  │        (Right Panel)              │
│                 │                                   │
│  📁 Bookmarks   │  ┌─ Edit Item ─────────────────┐  │
│    🔗 Google    │  │ Name: [____________]         │  │
│    🔗 GitHub    │  │ Type: [Dropdown ▼]          │  │
│  📁 Dev Tools   │  │ URL:  [____________] [🔧]    │  │
│    🔗 VS Code   │  │ Desc: [____________]         │  │
│  🔗 Stack O.    │  │        [Save] [Cancel]       │  │
│                 │  └─────────────────────────────┘  │
└─────────────────┴───────────────────────────────────┘
```

### **Key Components**

#### **🔍 Search Bar**
- **Real-time filtering** as you type
- **Searches**: Names, URLs, descriptions, and tags
- **Clear**: Empty the search to see all links
- **Case insensitive** for easier searching

#### **🛠️ Toolbar Buttons**
- **[+] Add Link**: Create new link or folder
- **[🏷️] Manage Tags**: Tag creation and management
- **[📁] Add Folder**: Quick folder creation
- **[🔔] Notifications**: View notification history (badge shows unread count)
- **[🔄] Refresh**: Reload data from database

#### **🌳 Tree View (Left Panel)**
- **Hierarchical Display**: Folders and links in organized tree structure
- **Expandable Folders**: Click arrows to expand/collapse
- **Type Icons**: Visual indicators for different link types
- **Context Menus**: Right-click for additional actions
- **Single Click**: Select item for editing
- **Double Click**: Open/launch the selected link

#### **✏️ Edit Panel (Right Panel)**
- **Dynamic Content**: Shows edit form when item is selected
- **Real-time Validation**: Immediate feedback on required fields
- **Resizable Interface**: Panel adjusts to content
- **Save/Cancel**: Clear action buttons

---

## 🔗 Managing Links

### **Adding a New Link**

#### **Method 1: Quick Add**
1. **Click the [+] button** in toolbar
2. **Choose link type** from the dropdown
3. **Fill in details** (see form fields below)
4. **Click "Save"**

#### **Method 2: Context Menu**
1. **Right-click** where you want to add the link
2. **Select "Add Link Here"** or "Add Folder Here"
3. **Complete the form**
4. **Save your changes**

### **Link Dialog Fields**

#### **📝 Required Fields**
- **Name*** (Display name): What you'll see in the tree
- **Type**: Automatically detected, but can be changed
- **URL/Path*** (Destination): Where the link goes

#### **📋 Optional Fields**
- **Description**: Notes about this link
- **Parent Folder**: Where to organize this link
- **Tags**: Categorization labels (color-coded)

### **🎯 Supported Link Types**

| Type | Description | Examples |
|------|-------------|----------|
| **🌐 Web URL** | Internet websites | `https://github.com` |
| **📄 File Path** | Local files | `C:\Documents\report.pdf` |
| **📁 Folder Path** | Local directories | `C:\Users\Username\Documents` |
| **⚙️ Application** | Executable programs | `C:\Program Files\Git\git-bash.exe` |
| **📱 Windows Store App** | Store applications | `ms-windows-store://...` |
| **🖥️ System Location** | Windows locations | `shell:desktop`, `ms-settings:display` |

### **🔧 Application Links with Arguments**
WinWork supports complex application launches:
```
"C:\Program Files\Git\git-bash.exe" --cd-to-home
notepad.exe C:\temp\notes.txt
code --new-window --goto package.json:25
```

---

## 📁 Browse Buttons & File Selection

### **🔧 Browse Application Button**
- **When**: Appears when Type = "Application"
- **Function**: Opens file dialog filtered for executables
- **Filters**: .exe, .bat, .cmd files (with "All Files" fallback)
- **Result**: Automatically populates URL/Path field

### **📁 Browse Folder Button**  
- **When**: Appears when Type = "Folder Path"
- **Function**: Opens Windows folder picker dialog
- **Result**: Selects directory path for the link

### **📄 Browse File Button**
- **When**: Appears when Type = "File Path" 
- **Function**: Opens file selection dialog
- **Filters**: All files (*.*) with type detection
- **Result**: Sets path to selected file

### **💡 Pro Tips**
- **Manual Entry**: You can still type paths manually even with browse buttons
- **Copy-Paste**: Drag files from Explorer or copy-paste paths
- **Arguments**: Add command-line arguments after browsing for executables
- **Validation**: Browse buttons ensure valid paths, but manual entry allows flexibility

---

## 📂 Organizing with Folders

### **Creating Folders**
1. **Use [📁] button** or **right-click → "Add Folder Here"**
2. **Set Name**: Descriptive folder name
3. **Choose Parent**: Where to place this folder (optional)
4. **Save**: Folder appears in tree immediately

### **Folder Features**
- **Unlimited Nesting**: Folders within folders, any depth
- **Visual Hierarchy**: Tree lines show parent-child relationships
- **Drag Targets**: Future drag & drop support
- **Context Actions**: Right-click for folder-specific options

### **Best Practices**
- **Categorize by Purpose**: "Work", "Personal", "Development"
- **Group by Type**: "Applications", "Documents", "Websites"
- **Use Descriptive Names**: Clear, meaningful folder names
- **Avoid Deep Nesting**: 2-3 levels maximum for usability

---

## 🏷️ Tag Management

### **Creating Tags**
1. **Click [🏷️] Manage Tags** button
2. **Enter tag name** in the input field
3. **Choose color** using the color picker
4. **Click "Add Tag"** to create

### **Assigning Tags to Links**
1. **Edit a link** (click to select, edit in right panel)
2. **In Tags section**: Select from available tags
3. **Multiple tags**: Links can have multiple tags
4. **Save changes** to apply tags

### **Tag Colors & Organization**
- **Visual Coding**: Each tag has a unique color
- **Quick Recognition**: Spot categorized links instantly  
- **Filtering**: Future search by tag functionality
- **Customization**: Choose colors that make sense to you

---

## ✏️ Editing & Updates

### **Edit Any Link**
1. **Single-click** a link in the tree view
2. **Edit panel appears** on the right side
3. **Modify any fields**: Name, URL, description, type
4. **Click "Save"** to apply changes
5. **Click "Cancel"** to discard changes

### **Real-time Validation**
- **Required Fields**: Marked with * and validated
- **URL Validation**: Checks for proper format
- **File Existence**: Validates file paths when possible
- **Immediate Feedback**: Error messages appear instantly

### **Data Persistence**
- **Auto-Save**: Changes saved to SQLite database
- **Session Persistence**: Data survives app restarts
- **No Data Loss**: Robust error handling protects your data

---

## 🔍 Search & Navigation

### **Real-time Search**
- **Type anywhere**: Search box always accessible
- **Instant Results**: Filtering happens as you type
- **Multi-field Search**: Searches names, URLs, descriptions
- **Case Insensitive**: "GitHub" matches "github", "GITHUB"

### **Opening Links**
- **Double-click**: Primary method to launch links
- **Default Applications**: Uses Windows file associations
- **Web Links**: Open in your default browser
- **Applications**: Launch directly with any arguments

### **Navigation Tips**
- **Expand/Collapse**: Click arrows to show/hide folder contents
- **Clear Search**: Empty search box to see all links
- **Refresh Data**: Use [🔄] button if data seems stale

---

## ⌨️ Keyboard Shortcuts

### **Currently Available**
- **Enter**: Save when editing (in text fields)
- **Escape**: Cancel current edit operation
- **Tab**: Navigate between form fields
- **Space**: Expand/collapse selected tree item

### **Planned Shortcuts** (Future Updates)
- **Ctrl+N**: New link
- **Ctrl+F**: Focus search box  
- **Delete**: Delete selected link
- **F2**: Rename selected item

---

## 🛠️ Troubleshooting

### **Common Issues & Solutions**

#### **🚫 "Application won't start"**
- **Check .NET 9 Runtime**: Must be installed
- **Run as Administrator**: Try elevated permissions
- **Check Windows version**: Requires Windows 10/11

#### **📄 "Database errors on startup"**
- **File Permissions**: Ensure write access to app folder
- **Antivirus**: Temporarily disable to test
- **Disk Space**: Ensure adequate free space

#### **🔗 "Links won't open"**
- **File Paths**: Verify files still exist at specified paths
- **Applications**: Check if executable paths are correct
- **Permissions**: Some system locations require admin rights

#### **🎨 "Can't see dropdown text"**
- **This is fixed** in version 1.2.0+
- **Update**: Get the latest version of WinWork
- **Theme**: Ensure you're not using high contrast mode

### **Performance Tips**
- **Regular Cleanup**: Remove broken or unused links
- **Organize Folders**: Use folders to keep tree manageable
- **Limit Nesting**: Avoid excessive folder depth
- **Database Maintenance**: Restart app occasionally to refresh

### **Getting Help**
- **Documentation**: Check other files in `/docs/` folder
- **Issues**: Report bugs on the project repository
- **Community**: Join discussions for tips and tricks

---

## 🎓 Advanced Usage

### **Power User Features**
- **Batch Operations**: Select multiple items (planned)
- **Import/Export**: Backup and restore data (planned)
- **Custom Hotkeys**: Global shortcuts (planned)
- **System Integration**: Tray icon, context menus (planned)

### **Data Management**
- **Database Location**: `linker.db` in application folder
- **Backup Strategy**: Copy database file for backup
- **Migration**: Move database file to transfer data
- **Reset**: Delete database file to start fresh

---

*This manual covers WinWork version 1.2.0. For the latest updates and features, check the project documentation and release notes.*

## Latest Features & Changes (v1.2.0)
- Unified add/edit dialog for all item types (Links, Folders, Notes)
- Notes type (freeform text, no URL required)
- Tagging system with color-coded tags
- Hierarchical folders and subfolders (unlimited nesting)
- Browse buttons for applications, files, folders
- Application links with command-line arguments
- Context menu with Open/Edit/Add/Delete
- Real-time search includes Notes field
- Loading spinner for async operations
- "Parent Folder" renamed to "Parent Item" (can be any type)
- Export includes timestamp

**Web URLs:**
- `https://www.example.com`
- `http://site.org`
- `ftp://files.example.com`

**File Paths:**
- `C:\Documents\report.pdf`
- `D:\Photos\vacation.jpg`
- `\\server\share\document.docx`

**Folder Paths:**
- `C:\Projects\`
- `D:\Downloads\`
- `\\network\shared\`

**Applications:**
- `C:\Program Files\App\program.exe`
- `notepad.exe`
- `calculator.exe`

**Windows Store Apps:**
- `ms-windows-store://pdp/?productid=...`
- Custom protocol URLs

**System Locations:**
- `shell:desktop` (Desktop folder)
- `shell:documents` (Documents folder)
- `ms-settings:display` (Display settings)
- `control.exe` (Control Panel)

#### Editing Links
1. **Right-click** on a link and select **"Edit"**
2. **Modify** any fields in the dialog
3. **Click "Save"** to apply changes

#### Organizing Links
- **Create folders** by setting Link Type to "Folder"
- **Drag and drop** links between folders (coming soon)
- **Use the Parent Folder** dropdown when adding/editing links
- **Create nested structures** with folders inside folders

#### Opening Links
- **Double-click** any link to open it
- **Web URLs** open in your default browser
- **Files** open with their associated application
- **Folders** open in Windows Explorer
- **Applications** launch directly

### Tag Management

#### Creating Tags
1. **Click "Manage Tags"** button
2. **Click "Add Tag"** 
3. **Enter tag name** and **choose a color**
4. **Click "Save"** to create the tag

#### Using Tags
- **Assign tags** when adding or editing links
- **Multiple tags** can be assigned to one link
- **Filter by tags** (coming in future update)
- **Color coding** helps visually organize links

#### Managing Existing Tags
- **Edit tags** to change name or color
- **Delete unused tags** 
- **View tag assignments** in the tag management dialog

### Search and Filter

#### Real-time Search
- **Type in search box** for instant results
- **Searches through:**
  - Link names
  - URLs and file paths  
  - Link descriptions
- **Partial matches** are highlighted
- **Case-insensitive** search

#### Advanced Features (Coming Soon)
- **Filter by tags**
- **Filter by link type**
- **Date range filtering**
- **Recent links view**

### Import and Export

#### Importing Bookmarks
WinWork can import from popular browsers:

**Chrome/Edge Bookmarks:**
1. **Export bookmarks** from Chrome/Edge as HTML or find the bookmarks JSON file
2. **Use File → Import** (coming soon) or use the import service
3. **Select the bookmarks file**
4. **Choose import location** in your link tree

**Firefox Bookmarks:**
1. **Export bookmarks** from Firefox as HTML
2. **Use the Firefox import option**
3. **Bookmarks maintain their folder structure**

#### Exporting Your Links
**Available formats:**
- **JSON** - Complete data including tags and metadata
- **HTML** - Browser-compatible bookmarks format
- **CSV** - Spreadsheet format for analysis

**Export process:**
1. **Select export format**
2. **Choose file location**
3. **Export maintains** hierarchical structure where possible

## Keyboard Shortcuts

### Current Shortcuts
- **Ctrl+F** - Focus search box (coming soon)
- **Delete** - Delete selected link (coming soon)
- **F2** - Rename selected link (coming soon)
- **Enter** - Open selected link (coming soon)

### Global Hotkeys (Coming Soon)
- **Configure custom shortcuts** for quick access
- **Show/hide WinWork** with global hotkey
- **Quick add link** from anywhere in Windows

## System Integration

### System Tray
WinWork can minimize to the system tray:
- **Right-click tray icon** for context menu
- **Double-click** to restore main window
- **Exit** from tray menu to close completely

### Notifications

**Accessing Notifications:**
- Click the 🔔 bell icon in the top toolbar
- Unread count badge displays on the bell icon when you have unread notifications
- Opens the Notifications window showing your activity log

**Notification Window Features:**
- **Notification Cards**: Each notification displays as a card with:
  - Title and message content
  - Timestamp showing when it was created
  - Read/unread status indicator
  - "Mark Read" button for unread notifications
- **Action Buttons**:
  - **Refresh**: Reload notifications from database
  - **Mark All Read**: Mark all notifications as read at once
  - **Clear All**: Delete all notifications permanently
- **Modern UI**: Transparent window with glassmorphism effects and custom styling

**Notification Types:**
- **Info** (ℹ️): General information messages
- **Success** (✅): Operation completed successfully
- **Warning** (⚠️): Warning or caution messages  
- **Error** (❌): Error or failure notifications

**Managing Notifications:**
1. Click individual "Mark Read" buttons to mark specific notifications
2. Use "Mark All Read" to clear the unread badge
3. Use "Clear All" to permanently delete all notifications
4. Notifications persist across application sessions

**Activity Logging:**
- Import/export operations are logged
- System events and errors are recorded
- User actions can trigger notifications
- Notifications may reference specific links for context

---

### Notifications
- **Balloon tips** for important updates
- **Link opening** confirmations for potentially unsafe links
- **Import/export** status notifications

## Tips and Best Practices

### Organization Strategy
1. **Create main categories** as top-level folders (Work, Personal, Projects)
2. **Use descriptive names** for links and folders
3. **Add descriptions** for complex or important links
4. **Tag consistently** for better search and filtering
5. **Regular cleanup** - remove outdated links

### Performance Tips
- **Avoid very deep nesting** (more than 5 levels)
- **Use search** instead of browsing for large collections
- **Regular backups** via export functionality
- **Keep descriptions concise** but informative

### Security Considerations
- **Be careful** with links to executable files
- **Verify URLs** before adding suspicious links
- **Backup your database** regularly
- **Don't store sensitive information** in link descriptions

## Troubleshooting

### Common Issues

**Application won't start:**
- Verify .NET 9 Runtime is installed
- Check Windows compatibility (Windows 10/11 required)
- Run as administrator if permission issues occur

**Links won't open:**
- Verify the file or URL still exists
- Check that associated applications are installed
- Update file paths if files have moved

**Search not working:**
- Check for special characters in search terms
- Verify database isn't corrupted
- Restart application to refresh search index

**Database issues:**
- Locate `linker.db` file in application folder
- Create backup before troubleshooting
- Delete database file to reset (loses all data)

### Getting Help
- **Check documentation** in the `docs/` folder
- **Review error messages** for specific guidance
- **Submit issues** via the project repository
- **Check compatibility** requirements

### Performance Issues
- **Large numbers of links** may slow tree view
- **Frequent searches** are optimized for performance
- **Database file** grows with usage (normal)
- **Memory usage** increases with many open folders

## Advanced Usage

### Database Location
- **Default location:** Application folder
- **Backup regularly** by copying `linker.db` file
- **Portable usage** - copy entire application folder
- **Multiple databases** - run from different folders

### Customization Options
- **Window size and position** are remembered
- **Tree view expansion state** is preserved
- **Search history** (coming soon)
- **Theme customization** (coming soon)

### Integration with Other Tools
- **Browser integration** via bookmark import
- **File manager** integration for folder links
- **Command line** access (future feature)
- **API access** for external applications (future feature)

---

## Version Information

**Current Version:** 1.3.0  
**Release Date:** October 2025  
**Platform:** Windows 10/11 with .NET 9  
**License:** MIT License  

For the latest updates and documentation, visit the project repository.

---

## 🤖 Apps Management (Workflow Automation)

Apps Management is a powerful workflow automation system built into WinWork, similar to Microsoft Power Automate. Build visual workflows with drag-and-drop components, connect them with data flow lines, and trigger execution on schedule, at startup, or with hotkeys.

### **Accessing Apps Management**
1. Click the **"Apps"** button in the main toolbar
2. The Apps Management window opens, showing your workflow list

### **Creating Your First App**
1. Click **[+ New App]** in toolbar
2. Enter app details:
   - **Name**: "My First Workflow"
   - **Description**: "Example automation"
   - **ShowInMenu**: Check to add to GoToApp dropdown
3. Click **Save**
4. Click **[🎨 Design]** to open the workflow designer

### **Workflow Designer**

The designer has three sections:
- **Left Panel**: Component palette (categorized: Logic, DataSource, Action, Input)
- **Center Canvas**: Drag-and-drop design area
- **Component Blocks**: Visual elements with icons

**Adding Components:**
1. Click a component in the left palette
2. The component appears on canvas
3. Drag to reposition

**Connecting Components:**
1. Right-click source component
2. Select "Create Connection From Here"
3. Click target component
4. Fill in connection details:
   - **FromOutput**: Variable name from source (e.g., `ResponseBody`)
   - **ToInput**: Variable name for target (e.g., `Message`)
   - **Condition** (optional): Conditional expression

**Configuring Components:**
1. Double-click any component
2. Edit JSON configuration
3. Save changes

### **Available Components**

#### Logic Components
- **VariableSet** 📝 - Set static values
- **Condition** 🔀 - If/Else branching
- **Wait** ⏸️ - Pause execution
- **InvokeApp** 📱 - Call another workflow

#### Data Source Components
- **HttpRequest** 📡 - API calls (GET/POST/PUT/DELETE)
- **Database** 💾 - SQL queries (SQLite/MySQL/PostgreSQL)
- **WebSearch** 🔍 - Search Google/Bing/DuckDuckGo

#### Action Components
- **DisplayModal** 💬 - Show message dialogs
- **Notification** 🔔 - Toast/Email/Telegram/Sound alerts
- **TextToSpeech** 🔊 - Convert text to audio

#### Input Components
- **Form** 📋 - Collect user input with dialog forms

### **Trigger System**

Apps can be triggered automatically using three methods:

#### **1. Cron Triggers** (Schedule)
Schedule workflows using cron expressions:
- **Every 5 minutes**: `*/5 * * * *`
- **Daily at 9 AM**: `0 9 * * *`
- **Every hour**: `0 * * * *`

**To add:**
1. Select app in Apps Management
2. Click **[⏰ Triggers]**
3. Click **[Add]**
4. Type: **Cron**
5. Expression: Enter cron pattern
6. Enable: Check
7. Save

#### **2. Startup Triggers**
Execute workflows when WinWork starts:
1. Click **[⏰ Triggers]**
2. Type: **Startup**
3. Enable: Check
4. Save

#### **3. Hotkey Triggers**
Bind workflows to keyboard shortcuts:
1. Click **[⏰ Triggers]**
2. Type: **Hotkey**
3. Hotkey: Enter combo (e.g., `Ctrl+Alt+A`, `Win+Shift+F`)
4. Enable: Check
5. Save

### **GoToApp Dropdown**

For apps with **ShowInMenu** enabled:
1. Click the **GoToApp** dropdown in main navigation
2. Select an app
3. It executes immediately

### **Execution History**

View all app executions:
1. Select app in Apps Management
2. Click **[📊 History]**
3. Filter by status: All, Success, Failed, Running
4. See duration, trigger source, error messages

### **Example Workflows**

#### **Daily Weather Email**
1. **HttpRequest** - Fetch weather data from API
2. **Notification** (Type: email) - Send report email
3. **Trigger**: Cron `0 8 * * *` (8 AM daily)

#### **Form to Database**
1. **Form** - Collect username and email
2. **Database** - INSERT into SQLite
3. **Notification** (Type: toast) - Confirm success
4. **Trigger**: Hotkey `Ctrl+Alt+D`

#### **Web Search Automation**
1. **VariableSet** - Set search term
2. **WebSearch** - Search Google
3. **Condition** - Check if results found
4. **TextToSpeech** - Announce result count
5. **Trigger**: Hotkey `Ctrl+Alt+S`

### **Component Configuration Examples**

#### HttpRequest Component
```json
{
  "Url": "https://api.weather.com/v1/current?city=Seattle",
  "Method": "GET",
  "Headers": {
    "Authorization": "Bearer YOUR_TOKEN"
  }
}
```

#### Database Component
```json
{
  "DatabaseType": "sqlite",
  "ConnectionString": "Data Source=myapp.db",
  "Query": "INSERT INTO Users (Name, Email) VALUES ('{{Username}}', '{{Email}}')"
}
```

#### Notification Component (Email)
```json
{
  "Type": "email",
  "Title": "Daily Report",
  "Message": "Weather: {{ResponseBody}}",
  "EmailTo": "user@example.com",
  "SmtpHost": "smtp.gmail.com",
  "SmtpPort": 587,
  "SmtpUseSsl": true,
  "SmtpUsername": "sender@gmail.com",
  "SmtpPassword": "app-password"
}
```

#### Form Component
```json
{
  "Title": "User Registration",
  "Fields": [
    {
      "Name": "Username",
      "Label": "Enter your name:",
      "Type": "text",
      "Required": true
    },
    {
      "Name": "Email",
      "Label": "Enter your email:",
      "Type": "text",
      "Required": true
    }
  ]
}
```

### **Best Practices**

- **Name steps clearly**: Use descriptive names for debugging
- **Test connections**: Verify variable names match outputs
- **Use conditions**: Control data flow with If/Else logic
- **Enable/Disable triggers**: Test workflows manually first
- **Check execution history**: Monitor for errors and performance
- **Avoid circular dependencies**: Apps calling themselves infinitely
- **Backup database**: Before making major workflow changes

### **Troubleshooting Apps**

**App won't execute:**
- Check execution history for error messages
- Verify trigger is enabled
- Test components individually

**Connection errors:**
- Ensure FromOutput variable exists in source component
- Check ToInput variable name is valid
- Verify condition syntax if used

**Component configuration errors:**
- Validate JSON syntax
- Check required fields are filled
- Test with sample data

**Cron trigger not firing:**
- Verify cron expression syntax
- Check trigger is enabled
- WinWork must be running for cron triggers

**Database component errors:**
- Verify connection string is correct
- Check database file exists and has permissions
- Test SQL query syntax

For complete documentation, see [APPS_MANAGEMENT.md](APPS_MANAGEMENT.md).

---

