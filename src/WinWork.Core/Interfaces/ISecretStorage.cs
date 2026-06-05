namespace WinWork.Core.Interfaces;

public interface ISecretStorage
{
    Task StoreAsync(string key, string secret);
    Task<string?> RetrieveAsync(string key);
    Task DeleteAsync(string key);
    Task<bool> ExistsAsync(string key);
}
