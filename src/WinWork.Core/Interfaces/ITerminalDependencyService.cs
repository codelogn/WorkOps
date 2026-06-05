using WinWork.Models;

namespace WinWork.Core.Interfaces;

public class TerminalDependencyWarning
{
    public string Message { get; init; } = string.Empty;
}

public interface ITerminalDependencyService
{
    Task<string?> FindSshExeAsync();
    Task<string?> FindShellAsync(string shell);
    Task<List<TerminalDependencyWarning>> CheckProfilesAsync(TerminalsConfig config);
}
