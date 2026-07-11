using System.Collections.Generic;
using WinWork.Models;

namespace WinWork.UI.ViewModels;

public static class LinkTypeProvider
{
    // Single source of truth for available link types
    public static IReadOnlyList<LinkTypeItem> DefaultLinkTypes { get; } = new List<LinkTypeItem>
    {
        new(LinkType.Folder, "📁 Folder", "Organize items into groups"),
        new(LinkType.WebUrl, "🌐 Web URL", "Website or web page"),
        new(LinkType.FilePath, "📄 File", "Local file or document"),
        new(LinkType.FolderPath, "📂 Folder Path", "Open folder in Explorer and/or shells"),
        new(LinkType.Application, "💻 Application", "Executable program"),
        new(LinkType.Notes, "📝 Notes", "Text notes and memos"),
        new(LinkType.Terminal, "🖥️ Terminal", "Open a terminal and execute commands"),
        new(LinkType.ToDo, "☑️ To Do", "Task or reminder with optional schedule and recurrence"),
        new(LinkType.WebView, "🌐 Web View", "Embedded mini browser window"),
        new(LinkType.Slideshow, "🖼️ Slideshow", "Cycle through URLs in browser panels"),
        new(LinkType.StickyNote, "📌 Sticky Note", "Quick notes with customizable colors and fonts"),
        new(LinkType.EventAutomation, "🤖 Event Automation", "Monitor events and trigger automated responses"),
        new(LinkType.WebService, "🌍 Web Service", "Custom HTTP API calls with headers, body, and auth"),
        new(LinkType.Terminals, "🖥️ Terminal Workspace", "Multi-session tabbed terminal workspace"),
        new(LinkType.Server, "🗄️ Server", "SSH or RDP server with stored credentials"),
        new(LinkType.Whiteboard, "🎨 Whiteboard", "Infinite canvas for drawings, diagrams, and notes"),
        new(LinkType.Spreadsheet, "📊 Spreadsheet", "Excel-like grid with multiple sheet tabs")
    };
}
