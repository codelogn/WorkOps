namespace WinWork.Core.Interfaces;

/// <summary>
/// Adds a small set of example Links/ToDo items so a first-time user has something to look at
/// and click on, instead of an empty tree. Opt-in — only invoked if the user accepts the
/// first-run prompt (see MainWindow.xaml.cs) — and safe to call more than once, since it always
/// creates a fresh, clearly-labeled "Sample Data" folder rather than checking for prior runs.
/// </summary>
public interface ISampleDataSeedService
{
    Task SeedAsync();
}
