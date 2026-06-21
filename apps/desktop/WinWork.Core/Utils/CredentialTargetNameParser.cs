namespace WinWork.Core.Utils;

/// <summary>
/// Converts a WinWork Windows Credential Manager target name into a human-friendly
/// description. Recognized patterns:
///   WinWork:server:{linkId}:password                  -> "Server profile #{linkId} — password"
///   WinWork:server:{linkId}:passphrase                 -> "Server profile #{linkId} — SSH passphrase"
///   WinWork:terminal:{linkId}:{profileId}:password     -> "Terminal profile #{profileId} (link #{linkId}) — password"
///   WinWork:terminal:{linkId}:{profileId}:passphrase   -> "Terminal profile #{profileId} (link #{linkId}) — SSH passphrase"
/// Anything else falls back to the raw target name unchanged.
/// </summary>
public static class CredentialTargetNameParser
{
    public static string Describe(string targetName)
    {
        if (string.IsNullOrEmpty(targetName))
            return targetName;

        var parts = targetName.Split(':');

        if (parts.Length == 4 && parts[0] == "WinWork" && parts[1] == "server" &&
            int.TryParse(parts[2], out var serverLinkId) && TryDescribeSecretKind(parts[3], out var serverKind))
        {
            return $"Server profile #{serverLinkId} — {serverKind}";
        }

        if (parts.Length == 5 && parts[0] == "WinWork" && parts[1] == "terminal" &&
            int.TryParse(parts[2], out var terminalLinkId) && int.TryParse(parts[3], out var profileId) &&
            TryDescribeSecretKind(parts[4], out var terminalKind))
        {
            return $"Terminal profile #{profileId} (link #{terminalLinkId}) — {terminalKind}";
        }

        if (parts.Length == 4 && parts[0] == "WinWork" && parts[1] == "AiChat" && parts[3] == "ApiKey")
            return $"AI Chat — {parts[2]} API key";

        return targetName;
    }

    private static bool TryDescribeSecretKind(string segment, out string description)
    {
        switch (segment)
        {
            case "password":
                description = "password";
                return true;
            case "passphrase":
                description = "SSH passphrase";
                return true;
            default:
                description = "";
                return false;
        }
    }
}
