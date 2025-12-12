namespace WinWork.Core.Interfaces;

public interface IToastService : IDisposable
{
    void ShowReminder(string title, string message, int notificationType = 0);
}