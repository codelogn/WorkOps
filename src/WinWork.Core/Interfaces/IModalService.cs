using System.Threading.Tasks;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Modal dialog result
/// </summary>
public enum ModalResult
{
    None,
    Ok,
    Cancel,
    Yes,
    No
}

/// <summary>
/// Modal button types
/// </summary>
public enum ModalButtons
{
    Ok,
    OkCancel,
    YesNo,
    YesNoCancel
}

/// <summary>
/// Modal icon types
/// </summary>
public enum ModalIcon
{
    None,
    Information,
    Warning,
    Error,
    Question
}

/// <summary>
/// Service for showing modal dialogs
/// </summary>
public interface IModalService
{
    Task ShowModalAsync(string title, string message);
    Task<ModalResult> ShowModalAsync(string title, string message, ModalButtons buttons, ModalIcon icon = ModalIcon.Information);
    Task<string?> ShowInputAsync(string prompt, string defaultValue = "", string placeholder = "");
    string? ShowInputDialog(string prompt, string title = "Input");
}
