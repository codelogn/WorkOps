using System.Diagnostics;

namespace WorkOps.Mac.Platform;

public sealed record CommandResult(int ExitCode, string Output, string Error);

/// <summary>Fixed executable + argument-list execution, never a shell command.</summary>
public interface IMacProcess
{
    Task<CommandResult> RunAsync(string executable, IEnumerable<string> arguments,
        string? input = null, CancellationToken cancellationToken = default);
}

public sealed class MacProcess : IMacProcess
{
    public async Task<CommandResult> RunAsync(string executable, IEnumerable<string> arguments,
        string? input = null, CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("macOS is required.");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = input != null, CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Unable to start macOS helper.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            if (input != null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
                process.StandardInput.Close();
            }
            await process.WaitForExitAsync(timeout.Token);
            return new(process.ExitCode, await stdout, await stderr);
        }
        catch
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
    }
}
