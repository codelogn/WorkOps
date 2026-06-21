namespace WinWork.Core.Interfaces;

public interface ISecretStorage
{
    Task StoreAsync(string key, string secret);
    Task<string?> RetrieveAsync(string key);
    Task DeleteAsync(string key);
    Task<bool> ExistsAsync(string key);

    /// <summary>
    /// Lists stored credential metadata matching a target-name filter (e.g. "WinWork:*").
    /// Never returns the secret value itself.
    /// </summary>
    Task<IReadOnlyList<CredentialMetadata>> ListAsync(string targetNamePrefix);
}

/// <summary>Metadata about a stored credential, without the secret value.</summary>
public record CredentialMetadata(string TargetName, int CredentialType, DateTime? LastWritten);
