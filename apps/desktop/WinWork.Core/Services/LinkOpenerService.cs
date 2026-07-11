using System.Diagnostics;
using System.Text.RegularExpressions;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Service implementation for opening various types of links
/// </summary>
public class LinkOpenerService : ILinkOpenerService
{
    private readonly ISettingsService? _settingsService;
    private readonly ILinkRuleEngine? _ruleEngine;
    private readonly EventAutomationEvaluator? _eventAutomationEvaluator;
    private readonly ISecretStorage? _secrets;

    public LinkOpenerService(ISettingsService? settingsService = null, ILinkRuleEngine? ruleEngine = null, EventAutomationEvaluator? eventAutomationEvaluator = null, ISecretStorage? secrets = null)
    {
        _settingsService = settingsService;
        _ruleEngine = ruleEngine;
        _eventAutomationEvaluator = eventAutomationEvaluator;
        _secrets = secrets;
    }

    /// <summary>
    /// Event fired when a Notes link needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<NotesOpenRequestEventArgs>? NotesOpenRequested;
    
    /// <summary>
    /// Event fired when a WebView link needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<WebViewOpenRequestEventArgs>? WebViewOpenRequested;
    
    /// <summary>
    /// Event fired when a Slideshow link needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<SlideshowOpenRequestEventArgs>? SlideshowOpenRequested;

    /// <summary>
    /// Event fired when a StickyNote link needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<StickyNoteOpenRequestEventArgs>? StickyNoteOpenRequested;

    /// <summary>
    /// Event fired when a Terminals workspace needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<TerminalsOpenRequestEventArgs>? TerminalsOpenRequested;

    /// <summary>
    /// Event fired when a Linux Server's SSH session needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<ServerSshOpenRequestEventArgs>? ServerSshOpenRequested;

    /// <summary>
    /// Event fired when a Whiteboard link needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<WhiteboardOpenRequestEventArgs>? WhiteboardOpenRequested;

    /// <summary>
    /// Event fired when a Spreadsheet link needs to be opened (requires UI interaction)
    /// </summary>
    public event EventHandler<SpreadsheetOpenRequestEventArgs>? SpreadsheetOpenRequested;

    // Convert a Windows path (C:\...) to a MSYS-style path (/c/...) for bash/mintty
    private static string ConvertToMsysPath(string windowsPath)
    {
        if (string.IsNullOrWhiteSpace(windowsPath)) return windowsPath;
        try
        {
            var full = Path.GetFullPath(windowsPath).Replace('\\', '/');
            // C:/path -> /c/path
            if (Regex.IsMatch(full, "^[A-Za-z]:/"))
            {
                var drive = char.ToLower(full[0]);
                return "/" + drive + full.Substring(2);
            }
            return full;
        }
        catch
        {
            return windowsPath;
        }
    }
    public async Task<bool> OpenAsync(Link link) =>
        await OpenAsync(link, spreadsheetOpenContext: null, searchQuery: null);

    public async Task<bool> OpenAsync(Link link, SpreadsheetOpenContext? spreadsheetOpenContext, string? searchQuery)
    {
        if (link == null)
            return false;

        bool success = false;

        if (link.Type == LinkType.Terminal)
        {
            // For Terminal type, use TerminalType first; fallback to Url for older entries
            var shell = !string.IsNullOrWhiteSpace(link.TerminalType) ? link.TerminalType : (link.Url ?? string.Empty);
            success = await OpenTerminalAsync(shell, link.Command);
        }
        else if (link.Type == LinkType.Notes)
        {
            // For Notes type, fire event to let UI layer handle window opening
            NotesOpenRequested?.Invoke(this, new NotesOpenRequestEventArgs(link));
            success = true;
        }
        else if (link.Type == LinkType.WebView)
        {
            // For WebView type, fire event to let UI layer handle window opening
            WebViewOpenRequested?.Invoke(this, new WebViewOpenRequestEventArgs(link));
            success = true;
        }
        else if (link.Type == LinkType.Slideshow)
        {
            // For Slideshow type, parse config and fire event to let UI layer handle
            var config = !string.IsNullOrWhiteSpace(link.SlideshowConfigJson)
                ? SlideshowConfig.FromJson(link.SlideshowConfigJson)
                : SlideshowConfig.CreateDefault();
            SlideshowOpenRequested?.Invoke(this, new SlideshowOpenRequestEventArgs(link, config));
            success = true;
        }
        else if (link.Type == LinkType.StickyNote)
        {
            // For StickyNote type, fire event to let UI layer handle window opening
            StickyNoteOpenRequested?.Invoke(this, new StickyNoteOpenRequestEventArgs(link));
            success = true;
        }
        else if (link.Type == LinkType.EventAutomation)
        {
            if (_eventAutomationEvaluator != null)
            {
                await _eventAutomationEvaluator.EvaluateAsync(link);
                success = true;
            }
        }
        else if (link.Type == LinkType.WebService)
        {
            success = await ExecuteWebServiceAsync(link);
        }
        else if (link.Type == LinkType.Terminals)
        {
            var config = TerminalsConfig.FromJson(link.TerminalsConfigJson);
            TerminalsOpenRequested?.Invoke(this, new TerminalsOpenRequestEventArgs(link, config));
            success = true;
        }
        else if (link.Type == LinkType.Server)
        {
            success = await OpenServerAsync(link);
        }
        else if (link.Type == LinkType.Whiteboard)
        {
            var config = WhiteboardConfig.FromJson(link.WhiteboardConfigJson) ?? WhiteboardConfig.CreateDefault();
            WhiteboardOpenRequested?.Invoke(this, new WhiteboardOpenRequestEventArgs(link, config));
            success = true;
        }
        else if (link.Type == LinkType.Spreadsheet)
        {
            var config = SpreadsheetConfig.FromJson(link.SpreadsheetConfigJson) ?? SpreadsheetConfig.CreateDefault();
            SpreadsheetOpenRequested?.Invoke(this, new SpreadsheetOpenRequestEventArgs(
                link, config, spreadsheetOpenContext, searchQuery));
            success = true;
        }
        else if (link.Type == LinkType.FolderPath)
        {
            success = await OpenFolderPathWithTargetsAsync(link.Url, link.FolderOpenTargets);
        }
        else if (!string.IsNullOrWhiteSpace(link.Url))
        {
            success = await OpenAsync(link.Url, link.Type);
        }

        // Fire-and-forget rule evaluation after successful open
        if (success && _ruleEngine != null)
        {
            _ = Task.Run(async () =>
            {
                try { await _ruleEngine.EvaluateAsync(link, RuleTriggerEvent.OnOpen); }
                catch (Exception ex) { Debug.WriteLine($"Rule evaluation error: {ex.Message}"); }
            });
        }

        return success;
    }

    public async Task<bool> OpenAsync(string url, LinkType type)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        try
        {
            return type switch
            {
                LinkType.WebUrl => await OpenWebUrlAsync(url),
                LinkType.FilePath => await OpenFilePathAsync(url),
                LinkType.FolderPath => await OpenFolderPathAsync(url),
                LinkType.Application => await OpenApplicationAsync(url),
                LinkType.WindowsStoreApp => await OpenWindowsStoreAppAsync(url),
                LinkType.SystemLocation => await OpenSystemLocationAsync(url),
                LinkType.Terminal => await OpenTerminalAsync(url, null),
                _ => false
            };
        }
        catch (Exception ex)
        {
            // Log the exception (in a real app, use proper logging)
            Console.WriteLine($"Error opening link {url}: {ex.Message}");
            return false;
        }
    }

    public bool CanOpen(LinkType type)
    {
        return type switch
        {
            LinkType.Folder => false, // Folders can't be opened directly
            LinkType.WebUrl => true,
            LinkType.FilePath => true,
            LinkType.FolderPath => true,
            LinkType.Application => true,
            LinkType.WindowsStoreApp => true,
            LinkType.SystemLocation => true,
            LinkType.Notes => true,
            LinkType.Terminal => true,
            LinkType.WebView => true,
            LinkType.Slideshow => true,
            LinkType.StickyNote => true,
            LinkType.EventAutomation => true,
            LinkType.WebService => true,
            LinkType.Terminals => true,
            LinkType.Server => true,
            LinkType.Whiteboard => true,
            LinkType.Spreadsheet => true,
            _ => false
        };
    }

    public bool ValidateLink(string url, LinkType type)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            // These types don't require a URL
            return type == LinkType.Notes || type == LinkType.StickyNote || type == LinkType.Whiteboard || type == LinkType.Spreadsheet;
        }

        return type switch
        {
            LinkType.WebUrl => ValidateWebUrl(url),
            LinkType.FilePath => ValidateFilePath(url),
            LinkType.FolderPath => ValidateFolderPath(url),
            LinkType.Application => ValidateApplicationPath(url),
            LinkType.WindowsStoreApp => ValidateWindowsStoreApp(url),
            LinkType.SystemLocation => ValidateSystemLocation(url),
            LinkType.Notes => true, // Notes can contain any text content
            LinkType.WebView => ValidateWebUrl(url),
            LinkType.Slideshow => true, // Slideshow validation is handled by config JSON
            LinkType.StickyNote => true, // StickyNote can contain any text content
            _ => false
        };
    }

    private async Task<bool> OpenWebUrlAsync(string url)
    {
        try
        {
            // Ensure URL has protocol
            if (!url.StartsWith("http://") && !url.StartsWith("https://"))
            {
                url = "https://" + url;
            }

            // Validate the URL format
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || 
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return false;
            }


            var psi = new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
                ErrorDialog = false,
                CreateNoWindow = true
            };

            var result = await StartProcessAsync(psi);
            return result;
        }
        catch (Exception ex)
        {
            return false;
        }
    }

    private async Task<bool> OpenFilePathAsync(string filePath)
    {
        if (!File.Exists(filePath))
            return false;

        var psi = new ProcessStartInfo
        {
            FileName = filePath,
            UseShellExecute = true
        };

        return await StartProcessAsync(psi);
    }

    private async Task<bool> OpenFolderPathAsync(string folderPath)
    {
        if (!Directory.Exists(folderPath))
            return false;

        var psi = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{folderPath}\"",
            UseShellExecute = false
        };

        return await StartProcessAsync(psi);
    }

    /// <summary>
    /// Open a Folder Path link using configured targets (Explorer and/or shells).
    /// Null/empty targets keep legacy Explorer-only behavior. Success if at least one target opens.
    /// </summary>
    private async Task<bool> OpenFolderPathWithTargetsAsync(string? folderPath, string? folderOpenTargets)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return false;

        var targets = FolderOpenTargetsHelper.ResolveForOpen(folderOpenTargets);
        var anySuccess = false;

        foreach (var target in targets)
        {
            try
            {
                bool opened;
                if (target.Equals(FolderOpenTargetsHelper.Explorer, StringComparison.OrdinalIgnoreCase))
                {
                    opened = await OpenFolderPathAsync(folderPath);
                }
                else
                {
                    // Shells start at the folder; no command (interactive shell only).
                    opened = await OpenTerminalAsync(target, command: null, workingDirectory: folderPath);
                }

                if (opened)
                    anySuccess = true;
                else
                    Debug.WriteLine($"Folder open target '{target}' failed for '{folderPath}'");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Folder open target '{target}' error: {ex.Message}");
            }
        }

        return anySuccess;
    }

    private async Task<bool> OpenApplicationAsync(string appPath)
    {
        if (string.IsNullOrWhiteSpace(appPath))
            return false;

        try
        {
            // Parse the application path and arguments
            var (fileName, arguments) = ParseApplicationPath(appPath);
            
            if (!File.Exists(fileName))
                return false;

            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true
            };

            return await StartProcessAsync(psi);
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> OpenWindowsStoreAppAsync(string appUri)
    {
        // Windows Store apps use ms-windows-store: or custom protocols
        var psi = new ProcessStartInfo
        {
            FileName = appUri,
            UseShellExecute = true
        };

        return await StartProcessAsync(psi);
    }

    private async Task<bool> OpenSystemLocationAsync(string location)
    {
        // System locations like ms-settings:, shell: commands, etc.
        var psi = new ProcessStartInfo
        {
            FileName = location,
            UseShellExecute = true
        };

        return await StartProcessAsync(psi);
    }

    private async Task<bool> StartProcessAsync(ProcessStartInfo psi)
    {
        return await Task.Run(() =>
        {
            try
            {
                using var process = Process.Start(psi);
                var success = process != null;
                return success;
            }
            catch (Exception ex)
            {
                return false;
            }
        });
    }

    private bool ValidateWebUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        // Use Uri.TryCreate for robust validation (accepts fragments, queries, etc.)
        if (Uri.TryCreate(url, UriKind.Absolute, out var uriResult))
        {
            return uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps;
        }
        return false;
    }

    private bool ValidateFilePath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        try
        {
            // Check if path is valid format (doesn't need to exist for validation)
            var fullPath = Path.GetFullPath(filePath);
            return !string.IsNullOrWhiteSpace(Path.GetFileName(fullPath));
        }
        catch
        {
            return false;
        }
    }

    private bool ValidateFolderPath(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            return false;

        try
        {
            // Check if path is valid format
            Path.GetFullPath(folderPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool ValidateApplicationPath(string appPath)
    {
        if (string.IsNullOrWhiteSpace(appPath))
            return false;

        try
        {
            // Parse the application path to separate executable from arguments
            var (fileName, _) = ParseApplicationPath(appPath);
            
            if (string.IsNullOrWhiteSpace(fileName))
                return false;
                
            var extension = Path.GetExtension(fileName)?.ToLower();

            // If the file exists on disk, accept it regardless of extension. This allows
            // shortcuts (.lnk), various launchers, scripts, or any custom launcher files.
            try
            {
                if (Path.IsPathRooted(fileName))
                {
                    if (File.Exists(fileName)) return true;
                    // If it doesn't exist as provided but has an extension, we still reject.
                    if (!string.IsNullOrWhiteSpace(extension)) return false;
                }

                // If an extension is present and the file wasn't found as a rooted path above,
                // still accept common executable-like extensions even if the file may be relative
                // (the final resolution will be attempted when launching).
                var validExtensions = new[] { ".exe", ".bat", ".cmd", ".com", ".msi", ".lnk", ".appref-ms" };
                if (!string.IsNullOrWhiteSpace(extension))
                {
                    return validExtensions.Contains(extension);
                }

                // No extension provided - try to resolve the executable by searching PATH with PATHEXT
                // If we find a candidate in PATH, accept it.
                var resolved = ResolveExecutableInPath(fileName);
                if (resolved != null) return true;

                // Last resort: if it's a relative path pointing to an existing file, accept it
                try
                {
                    var relativeFull = Path.GetFullPath(fileName);
                    if (File.Exists(relativeFull)) return true;
                }
                catch { }

                return false;
            }
            catch { return false; }
        }
        catch
        {
            return false;
        }
    }

    private string? ResolveExecutableInPath(string fileNameWithoutExt)
    {
        try
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            var pathextEnv = Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.BAT;.CMD;.COM";
            var paths = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            var exts = pathextEnv.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim().ToLower()).ToArray();

            foreach (var dir in paths)
            {
                try
                {
                    foreach (var ext in exts)
                    {
                        var candidate = Path.Combine(dir, fileNameWithoutExt + ext);
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                catch { }
            }

            return null;
        }
        catch { return null; }
    }

    private (string fileName, string arguments) ParseApplicationPath(string appPath)
    {
        if (string.IsNullOrWhiteSpace(appPath))
            return (string.Empty, string.Empty);

        appPath = appPath.Trim();

        // Handle quoted paths
        if (appPath.StartsWith("\""))
        {
            var endQuoteIndex = appPath.IndexOf("\"", 1);
            if (endQuoteIndex > 0)
            {
                var fileName = appPath.Substring(1, endQuoteIndex - 1);
                var arguments = appPath.Length > endQuoteIndex + 1 ? 
                    appPath.Substring(endQuoteIndex + 1).Trim() : string.Empty;
                return (fileName, arguments);
            }
        }

        // Handle unquoted paths - split on first space that's not part of a path
        var parts = appPath.Split(' ', 2);
        if (parts.Length == 1)
        {
            return (parts[0], string.Empty);
        }

        // Check if the first part is a valid file path
        if (File.Exists(parts[0]))
        {
            return (parts[0], parts[1]);
        }

        // If not, try to find the executable by looking for common patterns
        var words = appPath.Split(' ');
        for (int i = 1; i < words.Length; i++)
        {
            var potentialPath = string.Join(" ", words.Take(i + 1));
            if (File.Exists(potentialPath))
            {
                var remainingArgs = i + 1 < words.Length ? 
                    string.Join(" ", words.Skip(i + 1)) : string.Empty;
                return (potentialPath, remainingArgs);
            }
        }

        // Fallback - assume first part is the executable
        return (parts[0], parts[1]);
    }

    private bool ValidateWindowsStoreApp(string appUri)
    {
        if (string.IsNullOrWhiteSpace(appUri))
            return false;

        // Windows Store URIs typically start with ms-windows-store: or custom protocol
        return appUri.Contains("://") || appUri.StartsWith("ms-");
    }

    private bool ValidateSystemLocation(string location)
    {
        if (string.IsNullOrWhiteSpace(location))
            return false;

        // System locations: shell:, ms-settings:, etc.
        var systemPrefixes = new[] { "shell:", "ms-settings:", "ms-", "control.exe", "rundll32.exe" };
        return systemPrefixes.Any(prefix => location.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> OpenTerminalAsync(string shell, string? command, string? workingDirectory = null)
    {
        // shell: expected values like "PowerShell", "Git Bash", "CMD" or path to shell
        // command: command(s) to run in the terminal
        // workingDirectory: optional cwd (used by Folder Path multi-open; Terminal links leave null)
        if (string.IsNullOrWhiteSpace(shell)) return false;

        async Task<bool> StartShellProcessAsync(ProcessStartInfo psi)
        {
            if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                psi.WorkingDirectory = workingDirectory;
            return await StartProcessAsync(psi);
        }

        try
        {
            shell = shell.Trim();

            if (shell.Equals("PowerShell", StringComparison.OrdinalIgnoreCase))
            {
                // Prefer configured PowerShell path if available
                var psPath = _settingsService != null ? await _settingsService.GetTerminalPowerShellPathAsync() : "powershell.exe";
                var psi = new ProcessStartInfo
                {
                    FileName = string.IsNullOrWhiteSpace(psPath) ? "powershell.exe" : psPath,
                    Arguments = $"-NoExit -Command \"{(command ?? string.Empty).Replace("\"", "\\\"") }\"",
                    UseShellExecute = true
                };
                return await StartShellProcessAsync(psi);
            }

            if (shell.Equals("Git Bash", StringComparison.OrdinalIgnoreCase) || shell.Equals("GitBash", StringComparison.OrdinalIgnoreCase))
            {
                // Prefer configured Git Bash path if available
                var configuredGit = _settingsService != null ? await _settingsService.GetTerminalGitBashPathAsync() : string.Empty;
                if (!string.IsNullOrWhiteSpace(configuredGit))
                {
                    // Support configured value that may include arguments (exe + args). Parse it.
                    var (configuredExe, configuredArgs) = ParseApplicationPath(configuredGit);
                    if (!string.IsNullOrWhiteSpace(configuredExe) && File.Exists(configuredExe))
                    {
                        // Build arguments by merging configured args with the command wrapper.
                        if (string.IsNullOrWhiteSpace(command))
                        {
                            var startInfo = new ProcessStartInfo
                            {
                                FileName = configuredExe,
                                Arguments = configuredArgs,
                                UseShellExecute = true
                            };
                            if (await StartShellProcessAsync(startInfo)) return true;
                        }
                        else
                        {
                            var cmdEscaped = (command ?? string.Empty).Replace("\"", "\\\"");
                            var exeName = Path.GetFileName(configuredExe).ToLowerInvariant();

                            // Merge configured args then append a wrapper that keeps bash interactive.
                            string finalArgs;
                            bool useShellExecute = true;

                            if (exeName.Contains("mintty"))
                            {
                                // mintty: pass through configured args and then run bash -lc "...; exec bash"
                                finalArgs = (string.IsNullOrWhiteSpace(configuredArgs) ? string.Empty : configuredArgs + " ")
                                    + $"-e \"/usr/bin/bash\" -lc \"{cmdEscaped}; exec bash\"";
                                useShellExecute = false;
                            }
                            else if (exeName.Contains("bash"))
                            {
                                // bash.exe: pass configured args then -lc
                                finalArgs = (string.IsNullOrWhiteSpace(configuredArgs) ? string.Empty : configuredArgs + " ")
                                    + $"-lc \"{cmdEscaped}; exec bash\"";
                            }
                            else if (exeName.Contains("git-bash"))
                            {
                                // git-bash.exe launcher: append configured args and a -c wrapper (may not be supported by launcher)
                                finalArgs = (string.IsNullOrWhiteSpace(configuredArgs) ? string.Empty : configuredArgs + " ")
                                    + $"--login -i -c \"{cmdEscaped}; exec bash\"";
                            }
                            else
                            {
                                // Generic executable: pass configured args and the command as-is
                                finalArgs = (string.IsNullOrWhiteSpace(configuredArgs) ? string.Empty : configuredArgs + " ") + cmdEscaped;
                            }

                            var startInfo = new ProcessStartInfo
                            {
                                FileName = configuredExe,
                                Arguments = finalArgs,
                                UseShellExecute = useShellExecute
                            };
                            if (await StartShellProcessAsync(startInfo)) return true;
                        }
                    }

                    // If configured path didn't start (or didn't exist), fall back to searching common locations
                    try
                    {
                        var dir = Path.GetDirectoryName(configuredGit) ?? string.Empty;
                        var possibleMintty = Path.Combine(dir, "usr", "bin", "mintty.exe");
                        var possibleBash = Path.Combine(dir, "usr", "bin", "bash.exe");

                        if (File.Exists(possibleMintty))
                        {
                            if (string.IsNullOrWhiteSpace(command))
                            {
                                var startInfo = new ProcessStartInfo
                                {
                                    FileName = possibleMintty,
                                    Arguments = "-e \"/usr/bin/bash\" -i -l",
                                    UseShellExecute = false
                                };
                                return await StartShellProcessAsync(startInfo);
                            }

                            var tempPath = Path.Combine(Path.GetTempPath(), $"winwork_cmd_{Guid.NewGuid():N}.sh");
                            var scriptContent = command + Environment.NewLine + "exec bash" + Environment.NewLine;
                            File.WriteAllText(tempPath, scriptContent);
                            var msysPath = ConvertToMsysPath(tempPath);

                            var args = $"-e \"/usr/bin/bash\" -lc \"source {msysPath}; exec bash\"";

                            var startInfo2 = new ProcessStartInfo
                            {
                                FileName = possibleMintty,
                                Arguments = args,
                                UseShellExecute = false
                            };
                            return await StartShellProcessAsync(startInfo2);
                        }

                        if (File.Exists(possibleBash))
                        {
                            if (string.IsNullOrWhiteSpace(command))
                            {
                                var startInfo = new ProcessStartInfo
                                {
                                    FileName = possibleBash,
                                    Arguments = "-i",
                                    UseShellExecute = true
                                };
                                return await StartShellProcessAsync(startInfo);
                            }

                            var tempPath = Path.Combine(Path.GetTempPath(), $"winwork_cmd_{Guid.NewGuid():N}.sh");
                            var scriptContent = command + Environment.NewLine + "exec bash" + Environment.NewLine;
                            File.WriteAllText(tempPath, scriptContent);
                            var msysPath = ConvertToMsysPath(tempPath);

                            var args = $"-lc \"source {msysPath}; exec bash\"";

                            var startInfo3 = new ProcessStartInfo
                            {
                                FileName = possibleBash,
                                Arguments = args,
                                UseShellExecute = true
                            };
                            return await StartShellProcessAsync(startInfo3);
                        }
                    }
                    catch
                    {
                        // fallthrough
                    }

                    return false;
                }

                // Try common Git Bash path
                var gitBashPath = "C:\\Program Files\\Git\\git-bash.exe";
                if (File.Exists(gitBashPath))
                {
                    // Prefer the underlying bash.exe located relative to git-bash.exe
                    try
                    {
                        var dir = Path.GetDirectoryName(gitBashPath) ?? string.Empty;
                        var possibleMintty = Path.Combine(dir, "usr", "bin", "mintty.exe");
                        var possibleBash = Path.Combine(dir, "usr", "bin", "bash.exe");

                        if (File.Exists(possibleMintty))
                        {
                            var cmdEscaped = (command ?? string.Empty).Replace("\"", "\\\"");
                            var args = string.IsNullOrWhiteSpace(cmdEscaped)
                                ? "-e \"/usr/bin/bash\" -i -l"
                                : $"-e \"/usr/bin/bash\" -lc \"{cmdEscaped}; exec bash\"";

                            var psi = new ProcessStartInfo
                            {
                                FileName = possibleMintty,
                                Arguments = args,
                                UseShellExecute = false
                            };
                            return await StartShellProcessAsync(psi);
                        }

                        if (File.Exists(possibleBash))
                        {
                            var cmdEscaped = (command ?? string.Empty).Replace("\"", "\\\"");
                            var args = string.IsNullOrWhiteSpace(cmdEscaped)
                                ? "-i"
                                : $"-lc \"{cmdEscaped}; exec bash\"";

                            var psi = new ProcessStartInfo
                            {
                                FileName = possibleBash,
                                Arguments = args,
                                UseShellExecute = true
                            };
                            return await StartShellProcessAsync(psi);
                        }
                    }
                    catch
                    {
                        // fallthrough to launching git-bash.exe
                    }

                    // Fallback: start git-bash.exe directly
                    var cmdEscapedFallback2 = (command ?? string.Empty).Replace("\"", "\\\"");
                    var argsFallback2 = string.IsNullOrWhiteSpace(cmdEscapedFallback2)
                        ? "--login -i"
                        : $"--login -i -c \"{cmdEscapedFallback2}; exec bash\"";

                    var psi2 = new ProcessStartInfo
                    {
                        FileName = gitBashPath,
                        Arguments = argsFallback2,
                        UseShellExecute = true
                    };
                    return await StartShellProcessAsync(psi2);
                }

                // Fallback to bash if available
                var bashPath = "C:\\Program Files\\Git\\usr\\bin\\bash.exe";
                if (File.Exists(bashPath))
                {
                    var cmdEscaped = (command ?? string.Empty).Replace("\"", "\\\"");
                    var args = string.IsNullOrWhiteSpace(cmdEscaped)
                        ? "-i"
                        : $"-lc \"{cmdEscaped}; exec bash\"";

                    var psi = new ProcessStartInfo
                    {
                        FileName = bashPath,
                        Arguments = args,
                        UseShellExecute = true
                    };
                    return await StartShellProcessAsync(psi);
                }

                return false;
            }

            if (shell.Equals("CMD", StringComparison.OrdinalIgnoreCase) || shell.Equals("Command Prompt", StringComparison.OrdinalIgnoreCase))
            {
                var configuredCmd = _settingsService != null ? await _settingsService.GetTerminalCmdPathAsync() : "cmd.exe";
                var psi = new ProcessStartInfo
                {
                    FileName = string.IsNullOrWhiteSpace(configuredCmd) ? "cmd.exe" : configuredCmd,
                    Arguments = $"/k {(command ?? string.Empty)}",
                    UseShellExecute = true
                };
                return await StartShellProcessAsync(psi);
            }

            // If shell is a path to an executable, just start it with the command as arguments
            if (File.Exists(shell))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = shell,
                    Arguments = command ?? string.Empty,
                    UseShellExecute = true
                };
                return await StartShellProcessAsync(psi);
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> ExecuteWebServiceAsync(Link link)
    {
        try
        {
            var config = WebServiceConfig.FromJson(link.WebServiceConfigJson);
            if (config == null || string.IsNullOrWhiteSpace(config.Url))
                return false;

            using var request = new System.Net.Http.HttpRequestMessage(new System.Net.Http.HttpMethod(config.Method), config.Url);

            // Add headers
            foreach (var h in config.Headers)
                request.Headers.TryAddWithoutValidation(h.Key, h.Value);

            // Add auth
            switch (config.AuthType)
            {
                case HttpAuthType.Bearer:
                    request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {config.AuthValue}");
                    break;
                case HttpAuthType.Basic:
                    var basicBytes = System.Text.Encoding.UTF8.GetBytes(config.AuthValue ?? "");
                    request.Headers.TryAddWithoutValidation("Authorization", $"Basic {Convert.ToBase64String(basicBytes)}");
                    break;
                case HttpAuthType.ApiKey:
                    request.Headers.TryAddWithoutValidation(config.ApiKeyHeader ?? "X-API-Key", config.AuthValue ?? "");
                    break;
            }

            // Add body
            if (config.BodyType != HttpBodyType.None && config.Method != "GET" && config.Method != "HEAD")
            {
                switch (config.BodyType)
                {
                    case HttpBodyType.Json:
                        request.Content = new System.Net.Http.StringContent(config.Body ?? "", System.Text.Encoding.UTF8, "application/json");
                        break;
                    case HttpBodyType.Xml:
                        request.Content = new System.Net.Http.StringContent(config.Body ?? "", System.Text.Encoding.UTF8, "application/xml");
                        break;
                    case HttpBodyType.RawText:
                        request.Content = new System.Net.Http.StringContent(config.Body ?? "", System.Text.Encoding.UTF8, "text/plain");
                        break;
                    case HttpBodyType.FormData:
                        var formContent = new System.Net.Http.FormUrlEncodedContent(
                            config.FormFields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));
                        request.Content = formContent;
                        break;
                }
            }

            using var handler = new System.Net.Http.HttpClientHandler { AllowAutoRedirect = config.FollowRedirects };
            using var client = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds) };
            var response = await client.SendAsync(request);

            config.LastResponseStatus = $"{(int)response.StatusCode} {response.ReasonPhrase}";
            config.LastResponseBody = await response.Content.ReadAsStringAsync();
            config.LastResponseHeaders = string.Join("\n", response.Headers.Select(h => $"{h.Key}: {string.Join(", ", h.Value)}"));
            config.LastExecutedAt = DateTime.UtcNow;
            link.WebServiceConfigJson = config.ToJson();
            return true;
        }
        catch (Exception ex)
        {
            return false;
        }
    }

    private async Task<bool> OpenServerAsync(Link link)
    {
        var config = ServerConfig.FromJson(link.ServerConfigJson);
        if (config == null || string.IsNullOrWhiteSpace(config.Host))
            return false;

        if (config.OS == ServerOS.Windows)
        {
            string? password = null;
            if (config.CredentialKey != null && _secrets != null)
                password = await _secrets.RetrieveAsync(config.CredentialKey);

            await RdpLauncher.LaunchAsync(config.Host, config.Port, config.Username, password);
            return true;
        }

        // Linux: open the same way Terminal Workspace opens an SSH tab — fire an event so the
        // UI layer can open the in-app terminal window (this service has no UI dependency).
        var profile = new TerminalProfile
        {
            Id = $"server-{link.Id}",
            Name = link.Name,
            Mode = TerminalProfileMode.SSH,
            Ssh = new SshProfileConfig
            {
                Host = config.Host,
                Port = config.Port,
                Username = config.Username,
                AuthType = config.AuthType,
                KeyPath = config.KeyPath,
                CredentialKey = config.CredentialKey
            }
        };
        ServerSshOpenRequested?.Invoke(this, new ServerSshOpenRequestEventArgs(link, profile));
        return true;
    }
}
