using System.Runtime.InteropServices;
using System.Text;

namespace WinWork.Core.Utils;

/// <summary>
/// Detects whether the running process has package identity (i.e. was launched from an installed
/// MSIX, as opposed to the portable/unpackaged build). Several features need to branch on this:
/// registry-based integrations that MSIX virtualizes away, and startup-at-login, which uses a
/// different API once packaged.
///
/// Uses the standard <c>GetCurrentPackageFullName</c> probe rather than
/// <c>Windows.ApplicationModel.Package.Current</c>, which throws when unpackaged instead of
/// returning a clean answer.
/// </summary>
public static class PackagedAppHelper
{
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, StringBuilder? packageFullName);

    public static bool IsPackaged { get; } = Detect();

    private static bool Detect()
    {
        try
        {
            int length = 0;
            int result = GetCurrentPackageFullName(ref length, null);
            return result != APPMODEL_ERROR_NO_PACKAGE;
        }
        catch
        {
            return false;
        }
    }
}
