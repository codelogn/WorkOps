# WinWork Documentation Index

Welcome to the WinWork documentation! This index will help you find the information you need.

---

## 📚 Documentation Overview

### For Users

- **[User Manual](USER_MANUAL.md)** - Complete guide for using WinWork
  - Getting started
  - Interface overview
  - Managing links, folders, and tags
  - Search and filtering
  - Import/export functionality
  - System tray and startup
  - Apps Management (Workflow Automation)
  - Keyboard shortcuts

- **[Apps Management](APPS_MANAGEMENT.md)** - Complete workflow automation guide
  - Visual workflow designer
  - 11 built-in components
  - Trigger system (cron, startup, hotkey)
  - Connection system with variable mapping
  - Execution engine and history
  - Component configuration examples
  - User guide and best practices

- **[How to Use](HOW-TO-USE.md)** - Quick reference guide
  - Common tasks
  - Tips and tricks
  - Best practices

### For Developers

- **[Development Guide](DEVELOPMENT.md)** - Setup and development workflow
  - Prerequisites and installation
  - Project structure
  - Building and running
  - Database management
  - WPF XAML patterns
  - Dependency injection in WPF
  - Testing

- **[Architecture](ARCHITECTURE.md)** - System design and architecture
  - Project structure
  - Layer responsibilities
  - Design patterns (MVVM, Repository, DI)
  - Data flow examples
  - WPF-specific patterns
  - Performance considerations

- **[API Documentation](API.md)** - Service layer reference
  - ILinkService
  - ITagService
  - INotificationService
  - IImportExportService
  - ILinkOpenerService
  - IAppService, IComponentTypeService
  - IAppStepService, IAppTriggerService
  - ICronSchedulerService
  - IAppComponent interface
  - Method signatures and usage

- **[Database Schema](database.md)** - Database structure
  - Table definitions
  - Relationships
  - Migrations
  - Entity models

### Project Information

- **[Project Status](PROJECT_STATUS.md)** - Current state and progress
  - Latest features (v1.3.0)
  - Apps Management implementation
  - Feature implementation status
  - Build and testing status
  - Technical implementation details

- **[Recent Improvements](RECENT_IMPROVEMENTS.md)** - Changelog
  - Version history
  - Bug fixes
  - New features
  - Breaking changes

- **[TODO List](TODO.md)** - Planned features and known issues
  - Upcoming features
  - Enhancement ideas
  - Known bugs
  - Prioritization

### Support and Troubleshooting

- **[Troubleshooting Guide](TROUBLESHOOTING.md)** - Common issues and solutions
  - Build and compilation issues
  - Dependency injection problems
  - Database errors
  - UI/display issues
  - System tray problems
  - Performance issues
  - Diagnostic tools

- **[Debug Guide](DEBUG.md)** - Debugging techniques
  - Logging
  - Breakpoints
  - Common error patterns

### Deployment

- **[Release Process](RELEASE.md)** - Publishing and distribution
  - Build configuration
  - Publishing steps
  - Version management
  - Distribution

- **[HTTPS Setup](HTTPS_SETUP.md)** - HTTPS configuration (if applicable)

- **[Test Checklist](TEST_CHECKLIST.md)** - Pre-release testing

### Web Application

- **[Web App](WEB_APP.md)** - React frontend documentation
  - Architecture and tech stack
  - Authentication (JWT flow)
  - Routing and page features
  - API client and proxy config
  - Admin pages (users, logs, monitoring)
  - Development and build instructions

- **[Sync Technical](SYNC_TECHNICAL.md)** - Sync system deep dive
  - Storage modes and DI wiring
  - Sync tracking and SyncService
  - Server-side locking
  - Conflict resolution
  - Backend sync endpoints
  - Feature testing
  - Regression testing
  - Performance testing

---

## 🚀 Quick Links

### Getting Started
1. [Installation Guide](USER_MANUAL.md#-installation)
2. [First Run](USER_MANUAL.md#-getting-started)
3. [Adding Your First Link](USER_MANUAL.md#-main-interface)

### Common Tasks
- [Organizing Links with Folders](USER_MANUAL.md#-folder-management)
- [Using Tags](USER_MANUAL.md#-tag-management)
- [Searching Links](USER_MANUAL.md#-search-functionality)
- [Importing Browser Bookmarks](USER_MANUAL.md#-importexport)
- [Setting Up System Tray](USER_MANUAL.md#-system-tray--startup)
- [Viewing Notifications](USER_MANUAL.md#notifications)

### Development
- [Setting Up Dev Environment](DEVELOPMENT.md#prerequisites)
- [Building the Project](DEVELOPMENT.md#building-the-solution)
- [Running Tests](DEVELOPMENT.md#testing)
- [Understanding MVVM Pattern](ARCHITECTURE.md#mvvm-pattern)
- [Working with Database](database.md)
- [Web App Development](WEB_APP.md#development)
- [Sync Architecture](SYNC_TECHNICAL.md#architecture-overview)

---

## 📋 Feature Documentation

### Core Features
- **Link Management**: [User Manual](USER_MANUAL.md#-link-management) | [API](API.md#ilinkservice)
- **Tag System**: [User Manual](USER_MANUAL.md#-tag-management) | [API](API.md#itagservice)
- **Notifications**: [User Manual](USER_MANUAL.md#notifications) | [API](API.md#inotificationservice) | [Recent Changes](RECENT_IMPROVEMENTS.md#version-122---december-14-2025)
- **Search**: [User Manual](USER_MANUAL.md#-search-functionality) | [Implementation](ARCHITECTURE.md#data-flow)
- **Import/Export**: [User Manual](USER_MANUAL.md#-importexport) | [API](API.md#iimportexportservice)

### Advanced Features
- **System Tray**: [User Manual](USER_MANUAL.md#-system-tray--startup) | [Architecture](ARCHITECTURE.md#isystemtrayservice--unifiedtrayservice)
- **Startup Integration**: [User Manual](USER_MANUAL.md#-system-tray--startup)
- **Global Hotkeys**: [Development](DEVELOPMENT.md) | [Architecture](ARCHITECTURE.md#iglobalhotkeysservice--globalhotkeysservice)

---

## 🔧 Technical Reference

### Architecture Components
- [MVVM Pattern](ARCHITECTURE.md#mvvm-pattern)
- [Dependency Injection](ARCHITECTURE.md#dependency-injection)
- [Repository Pattern](ARCHITECTURE.md#repository-pattern)
- [Service Layer](ARCHITECTURE.md#2-business-logic-layer-winworkcore)
- [Data Access](ARCHITECTURE.md#3-data-access-layer-winworkdata)

### WPF Patterns
- [StaticResource Loading](ARCHITECTURE.md#staticresource-loading)
- [Window Construction with DI](ARCHITECTURE.md#window-construction-with-di)
- [Value Converters](ARCHITECTURE.md#value-converter-pattern)
- [Custom Controls](ARCHITECTURE.md#custom-controls)

### Database
- [Schema Overview](database.md#schema-summary)
- [Entity Relationships](database.md#relationships)
- [Migrations](database.md#migrations--versioning)

---

## 🆕 What's New

### Version 1.2.2 (December 14, 2025)
- 🔔 **Notifications System** - Activity logging with unread tracking
- 🎨 **Custom XAML Converters** - Enhanced UI data binding
- 🔧 **Improved DI Patterns** - Better service lifetime management
- 📊 **Database Schema Update** - New Notifications table

[Full Changelog](RECENT_IMPROVEMENTS.md#version-122---december-14-2025)

### Version 1.2.1 (October 24, 2025)
- 📦 **Single-File Executable** - Self-contained deployment
- 🎨 **Custom Application Icon** - Multi-size ICO branding
- ⚡ **PowerShell Automation** - Build and publish scripts
- 🪟 **No Console Window** - Pure GUI application

[Full Changelog](RECENT_IMPROVEMENTS.md#version-121---october-24-2025)

---

## 📞 Getting Help

1. **Check Documentation**: Use this index to find relevant guides
2. **Search Existing Issues**: Look for similar problems in [TODO.md](TODO.md)
3. **Review Troubleshooting**: See [TROUBLESHOOTING.md](TROUBLESHOOTING.md) for common issues
4. **Check Logs**: Review `logs/debug/` for error details
5. **Create Issue**: If problem persists, create detailed bug report

---

## 🤝 Contributing

- See [DEVELOPMENT.md](DEVELOPMENT.md) for contribution guidelines
- Review [ARCHITECTURE.md](ARCHITECTURE.md) to understand system design
- Follow existing code patterns and conventions
- Update documentation with changes
- Add tests for new features

---

## 📄 License

This project is licensed under the MIT License. See the LICENSE file for details.

---

**Last Updated:** December 14, 2025  
**Current Version:** 1.2.2  
**Documentation Status:** ✅ Complete
