using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.Tests;

public class PortableAssemblyTests
{
    [Fact]
    public void Core_PortableTarget_HasNoWindowsDesktopReference()
    {
        var references = typeof(QuickNoteService).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(references, r => r.Name == "System.Windows.Forms");
        Assert.DoesNotContain(references, r => r.Name == "System.Speech");
        Assert.Equal(typeof(HotkeyKey),
            typeof(IGlobalHotkeysService).GetMethod("RegisterHotKey")!.GetParameters()[1].ParameterType);
    }
}
