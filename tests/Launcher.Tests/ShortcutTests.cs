using System.Runtime.InteropServices;
using Launcher.Core.Services;

namespace Launcher.Tests;

public sealed class ShortcutTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("CozyLauncher.Tests-").FullName;

    [Fact]
    public void ReadsSavedShellLinkSettingsAndRejectsStoreArguments()
    {
        var executable = Path.Combine(Environment.SystemDirectory, "charmap.exe");
        var link = Path.Combine(root, "My game.lnk");
        SaveShortcut(link, executable, "\"two words\" -MODE", root);

        var imported = WindowsGameFile.Resolve(link);
        Assert.Equal(executable, imported.Path, ignoreCase: true);
        Assert.Equal("\"two words\" -MODE", imported.Arguments);
        Assert.Equal(root, imported.WorkingDirectory);
        SaveShortcut(link, executable, "steam://rungameid/1", root);

        Assert.Throws<ArgumentException>(() => WindowsGameFile.Resolve(link));
        Assert.Equal("\"two words\" -MODE", imported.Arguments);
    }

    private static void SaveShortcut(string path, string target, string arguments, string workingDirectory)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            try
            {
                shortcut.TargetPath = target;
                shortcut.Arguments = arguments;
                shortcut.WorkingDirectory = workingDirectory;
                shortcut.Save();
            }
            finally
            {
                Marshal.FinalReleaseComObject((object)shortcut);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject((object)shell);
        }
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
