using System.Reflection;
using System.Diagnostics;

namespace WinWork.Core.Utils
{
    /// <summary>
    /// Helper class to retrieve Git commit information for versioning
    /// </summary>
    public static class GitVersionHelper
    {
        /// <summary>
        /// Gets the current Git commit hash. Returns "unknown" if unable to determine.
        /// </summary>
        /// <returns>The short Git commit hash or "unknown"</returns>
        public static string GetCommitHash()
        {
            try
            {
                // First, try to get it from assembly metadata (if built with Git hash)
                var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
                var gitHashAttribute = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "GitCommitHash");
                
                if (gitHashAttribute != null && !string.IsNullOrWhiteSpace(gitHashAttribute.Value))
                {
                    return gitHashAttribute.Value.Length > 8 ? gitHashAttribute.Value[..8] : gitHashAttribute.Value;
                }

                // Fallback: Try to execute git command if we're in a git repository
                return GetCommitHashFromGit();
            }
            catch
            {
                return "unknown";
            }
        }

        /// <summary>
        /// Gets the full Git commit hash
        /// </summary>
        /// <returns>The full Git commit hash or "unknown"</returns>
        public static string GetFullCommitHash()
        {
            try
            {
                // First, try to get it from assembly metadata
                var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
                var gitHashAttribute = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "GitCommitHash");
                
                if (gitHashAttribute != null && !string.IsNullOrWhiteSpace(gitHashAttribute.Value))
                {
                    return gitHashAttribute.Value;
                }

                // Fallback: Try to execute git command
                return GetCommitHashFromGit(false);
            }
            catch
            {
                return "unknown";
            }
        }

        /// <summary>
        /// Attempts to get Git commit hash by executing git command
        /// </summary>
        /// <param name="shortHash">If true, returns 8-character short hash</param>
        /// <returns>Git commit hash or "unknown"</returns>
        private static string GetCommitHashFromGit(bool shortHash = true)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = shortHash ? "rev-parse --short=8 HEAD" : "rev-parse HEAD",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = GetRepositoryRoot() ?? Environment.CurrentDirectory
                };

                using var process = Process.Start(startInfo);
                if (process != null)
                {
                    process.WaitForExit(5000); // 5 second timeout
                    if (process.ExitCode == 0)
                    {
                        var output = process.StandardOutput.ReadToEnd().Trim();
                        if (!string.IsNullOrWhiteSpace(output))
                        {
                            return output;
                        }
                    }
                }
            }
            catch
            {
                // Git not available or not in a git repository
            }

            return "unknown";
        }

        /// <summary>
        /// Attempts to find the Git repository root directory
        /// </summary>
        /// <returns>Path to repository root or null if not found</returns>
        private static string? GetRepositoryRoot()
        {
            try
            {
                // For single-file apps, use AppContext.BaseDirectory instead of Assembly.Location
                var startDir = AppContext.BaseDirectory;
                var currentDir = startDir;

                while (!string.IsNullOrEmpty(currentDir))
                {
                    if (Directory.Exists(Path.Combine(currentDir, ".git")))
                    {
                        return currentDir;
                    }

                    var parent = Directory.GetParent(currentDir);
                    if (parent == null)
                        break;
                    
                    currentDir = parent.FullName;
                }
            }
            catch
            {
                // Unable to determine repository root
            }

            return null;
        }

        /// <summary>
        /// Gets build date information
        /// </summary>
        /// <returns>Build date as string</returns>
        public static string GetBuildDate()
        {
            try
            {
                var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
                var buildDateAttribute = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "BuildDate");
                
                if (buildDateAttribute != null && !string.IsNullOrWhiteSpace(buildDateAttribute.Value))
                {
                    return buildDateAttribute.Value;
                }

                // Fallback to file creation time
                var assemblyPath = AppContext.BaseDirectory;
                if (!string.IsNullOrEmpty(assemblyPath))
                {
                    // Try to find the main executable
                    var exeFiles = Directory.GetFiles(assemblyPath, "*.exe");
                    if (exeFiles.Length > 0)
                    {
                        return File.GetCreationTime(exeFiles[0]).ToString("yyyy-MM-dd HH:mm");
                    }
                }
            }
            catch
            {
                // Unable to determine build date
            }

            return DateTime.Now.ToString("yyyy-MM-dd");
        }

        /// <summary>
        /// Gets formatted version info including commit hash
        /// </summary>
        /// <returns>Formatted version string with commit hash</returns>
        public static string GetVersionWithCommit()
        {
            try
            {
                var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
                var version = assembly.GetName().Version?.ToString() ?? "1.0.0";
                var commitHash = GetCommitHash();

                if (commitHash != "unknown")
                {
                    return $"{version}+{commitHash}";
                }

                return version;
            }
            catch
            {
                return "1.0.0";
            }
        }
    }
}