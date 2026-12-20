# Portable shared-logic tests

Run `dotnet test tests/WinWork.Portable.Tests/WinWork.Portable.Tests.csproj`
on Linux, macOS or Windows. This project references the actual `net9.0` Core,
Data and Models builds and links the existing xUnit sources. It deliberately keeps
the test assembly name for existing InternalsVisibleTo access.

The two HotNavsTray test classes are excluded because their implementation is a
WinForms adapter. They continue to run in the full Windows test project unchanged.
This is not a replacement for that suite or desktop integration testing.

ShellPathResolverTests and TerminalCwdResolverTests also remain Windows-only:
they assert Windows system-directory and drive/UNC Path.IsPathRooted semantics.
No assertions or production Windows path behavior are weakened to run on Unix.
