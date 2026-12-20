using System.Text.RegularExpressions;
using WinWork.Core.Interfaces;

namespace WorkOps.Mac.Platform;

public sealed class MacSecretStorage(IMacProcess process) : ISecretStorage
{
    private const string Service = "WorkOps";
    public async Task StoreAsync(string key, string secret) =>
        Check(await process.RunAsync("/usr/bin/security",
            ["add-generic-password", "-U", "-s", Service, "-a", key, "-w", secret]));
    public async Task<string?> RetrieveAsync(string key)
    {
        var result = await process.RunAsync("/usr/bin/security",
            ["find-generic-password", "-s", Service, "-a", key, "-w"]);
        if (result.ExitCode == 44) return null;
        Check(result);
        // security appends one LF; preserve any newline that belongs to the secret.
        return result.Output.EndsWith('\\n') ? result.Output[..^1] : result.Output;
    }
    public async Task DeleteAsync(string key)
    {
        var result = await process.RunAsync("/usr/bin/security",
            ["delete-generic-password", "-s", Service, "-a", key]);
        if (result.ExitCode != 44) Check(result);
    }
    public async Task<bool> ExistsAsync(string key)
    {
        var result = await process.RunAsync("/usr/bin/security",
            ["find-generic-password", "-s", Service, "-a", key]);
        if (result.ExitCode == 44) return false;
        Check(result);
        return true;
    }
    public async Task<IReadOnlyList<CredentialMetadata>> ListAsync(string targetNamePrefix)
    {
        var result = await process.RunAsync("/usr/bin/security", ["dump-keychain"]);
        Check(result);
        return ParseMetadata(result.Output, targetNamePrefix);
    }
    public static IReadOnlyList<CredentialMetadata> ParseMetadata(string dump, string prefix) =>
        dump.Split("keychain:", StringSplitOptions.RemoveEmptyEntries)
            .Where(entry => Regex.IsMatch(entry, "\"svce\"<blob>=\"WorkOps\""))
            .Select(entry => Regex.Match(entry, "\"acct\"<blob>=\"([^\"]*)\""))
            .Where(match => match.Success && match.Groups[1].Value.StartsWith(prefix, StringComparison.Ordinal))
            .Select(match => new CredentialMetadata(match.Groups[1].Value, 1, null)).ToArray();
    private static void Check(CommandResult result)
    {
        // Deliberately do not include helper output or arguments (may contain secrets).
        if (result.ExitCode != 0) throw new IOException($"Keychain operation failed ({result.ExitCode}).");
    }
}
