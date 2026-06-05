using System.Runtime.InteropServices;
using System.Text;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

public class WindowsCredentialManagerStorage : ISecretStorage
{
    private const int CRED_TYPE_GENERIC = 1;
    private const int CRED_PERSIST_LOCAL_MACHINE = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? UserName;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CredWriteW(ref CREDENTIAL userCredential, uint flags);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CredReadW(string target, uint type, uint reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);

    public Task StoreAsync(string key, string secret)
    {
        var secretBytes = Encoding.Unicode.GetBytes(secret);
        var credBlob = Marshal.AllocHGlobal(secretBytes.Length);
        try
        {
            Marshal.Copy(secretBytes, 0, credBlob, secretBytes.Length);
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = key,
                CredentialBlobSize = (uint)secretBytes.Length,
                CredentialBlob = credBlob,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
                UserName = key
            };
            if (!CredWriteW(ref cred, 0))
                throw new InvalidOperationException($"CredWrite failed: {Marshal.GetLastWin32Error()}");
        }
        finally
        {
            Marshal.FreeHGlobal(credBlob);
        }
        return Task.CompletedTask;
    }

    public Task<string?> RetrieveAsync(string key)
    {
        if (!CredReadW(key, CRED_TYPE_GENERIC, 0, out var credPtr))
            return Task.FromResult<string?>(null);
        try
        {
            var cred = Marshal.PtrToStructure<CREDENTIAL>(credPtr);
            if (cred.CredentialBlobSize == 0)
                return Task.FromResult<string?>(null);
            var secretBytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, secretBytes, 0, (int)cred.CredentialBlobSize);
            return Task.FromResult<string?>(Encoding.Unicode.GetString(secretBytes));
        }
        finally
        {
            CredFree(credPtr);
        }
    }

    public Task DeleteAsync(string key)
    {
        CredDeleteW(key, CRED_TYPE_GENERIC, 0);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string key)
    {
        if (!CredReadW(key, CRED_TYPE_GENERIC, 0, out var credPtr))
            return Task.FromResult(false);
        CredFree(credPtr);
        return Task.FromResult(true);
    }
}
