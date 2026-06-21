using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Resolves a Terminal Workspace profile that references a saved Server item (live reference)
/// into a concrete SSH profile, reading the Server's current connection details/credential
/// reference at resolve time so a Server edited later affects every tab referencing it.
/// </summary>
public static class ServerProfileResolver
{
    public static SshProfileConfig ToSshProfileConfig(ServerConfig config) => new()
    {
        Host = config.Host,
        Port = config.Port,
        Username = config.Username,
        AuthType = config.AuthType,
        KeyPath = config.KeyPath,
        CredentialKey = config.CredentialKey
    };

    /// <summary>
    /// Returns <paramref name="profile"/> unchanged unless its Mode is ServerRef, in which case
    /// it resolves the referenced Server Link into an equivalent SSH profile.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The profile is a Server reference but no Server is selected, or the referenced Server
    /// Link no longer exists.
    /// </exception>
    public static async Task<TerminalProfile> ResolveAsync(TerminalProfile profile, ILinkRepository linkRepository)
    {
        if (profile.Mode != TerminalProfileMode.ServerRef)
            return profile;

        if (profile.ServerLinkId == null)
            throw new InvalidOperationException($"'{profile.Name}' has no saved Server selected.");

        var link = await linkRepository.GetByIdAsync(profile.ServerLinkId.Value);
        var config = link != null ? ServerConfig.FromJson(link.ServerConfigJson) : null;
        if (config == null)
            throw new InvalidOperationException($"The Server saved for '{profile.Name}' no longer exists.");

        return new TerminalProfile
        {
            Id = profile.Id,
            Name = profile.Name,
            Order = profile.Order,
            Mode = TerminalProfileMode.SSH,
            Ssh = ToSshProfileConfig(config)
        };
    }
}
