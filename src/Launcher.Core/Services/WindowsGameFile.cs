using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Launcher.Core.Services;

public sealed record SelectedGameFile(string Path, string Arguments = "", string? WorkingDirectory = null);

[SupportedOSPlatform("windows")]
public static class WindowsGameFile
{
    public static SelectedGameFile Resolve(string path)
    {
        if (!Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            return new(LaunchTarget.Normalize(path));

        var shellType = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!;
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)!;
            shortcut = ((dynamic)shell).CreateShortcut(path);
            dynamic link = shortcut;
            string target = Environment.ExpandEnvironmentVariables((string)link.TargetPath);
            string arguments = (string)link.Arguments;
            string folder = Environment.ExpandEnvironmentVariables((string)link.WorkingDirectory);
            var resolvedPath = LaunchTarget.Normalize(target);
            if (LaunchTarget.UsesStoreProtocol(arguments))
                throw new ArgumentException("This shortcut uses a store launcher protocol. Choose a local game file.");
            if (!File.Exists(resolvedPath))
                throw new FileNotFoundException("This shortcut points to a missing file. Choose the game file directly.");
            return new(resolvedPath, arguments,
                string.IsNullOrWhiteSpace(folder) ? null : LaunchTarget.NormalizeDirectory(folder));
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException("Windows couldn't read this shortcut. Choose a local game file.", exception);
        }
        finally
        {
            if (shortcut is not null)
                Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null)
                Marshal.FinalReleaseComObject(shell);
        }
    }
}
