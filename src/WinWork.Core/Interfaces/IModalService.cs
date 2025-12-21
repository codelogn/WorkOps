using System.Threading.Tasks;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Service for showing modal dialogs
/// </summary>
public interface IModalService
{
    Task ShowModalAsync(string title, string message);
    string? ShowInputDialog(string prompt, string title = "Input");
}
