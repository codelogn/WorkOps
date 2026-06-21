namespace WinWork.Models;

/// <summary>
/// Types of links supported by the application
/// </summary>
public enum LinkType
{
    /// <summary>
    /// A folder that contains other links
    /// </summary>
    Folder = 0,
    
    /// <summary>
    /// Web URL (HTTP/HTTPS)
    /// </summary>
    WebUrl = 1,
    
    /// <summary>
    /// Local file path
    /// </summary>
    FilePath = 2,
    
    /// <summary>
    /// Application executable
    /// </summary>
    Application = 3,
    
    /// <summary>
    /// Folder path (Explorer)
    /// </summary>
    FolderPath = 4,
    
    /// <summary>
    /// Windows Store App
    /// </summary>
    WindowsStoreApp = 5,
    
    /// <summary>
    /// System location (Control Panel, Settings, etc.)
    /// </summary>
    SystemLocation = 6,
    
    /// <summary>
    /// Text notes/memo
    /// </summary>
    Notes = 7,
    
    /// <summary>
    /// Terminal - execute arbitrary commands in a terminal (PowerShell, Git Bash, CMD)
    /// </summary>
    Terminal = 8,
    
    /// <summary>
    /// Time/Reminder item with scheduled notifications
    /// </summary>
    Time = 9,
    
    /// <summary>
    /// To Do task item
    /// </summary>
    ToDo = 10,
    
    /// <summary>
    /// WebView - embedded mini browser window
    /// </summary>
    WebView = 11,
    
    /// <summary>
    /// Slideshow - cycles through URLs in WebView panels with configurable layout
    /// </summary>
    Slideshow = 12,
    
    /// <summary>
    /// Sticky Note - quick notes with customizable background color and font
    /// </summary>
    StickyNote = 13,

    /// <summary>
    /// Event Automation - monitor events from various sources and trigger response actions
    /// </summary>
    EventAutomation = 14,

    /// <summary>
    /// Web Service - custom HTTP API calls with configurable method, headers, body, and auth
    /// </summary>
    WebService = 15,

    /// <summary>
    /// Terminal Workspace - multi-session tabbed terminal workspace (local shells + SSH remotes)
    /// </summary>
    Terminals = 16,

    /// <summary>
    /// Server - SSH (Linux) or RDP (Windows) connection details with stored credentials
    /// </summary>
    Server = 17
}
