using System.Text.RegularExpressions;

namespace Launcher.Core.Services;

public static partial class LaunchTarget
{
    public static string Normalize(string path)
    {
        var fullPath = NormalizeDirectory(path);
        var extension = Path.GetExtension(fullPath);
        if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".bat", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a local executable or batch file.");
        return fullPath;
    }

    public static string NormalizeDirectory(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Length < 3
            || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/'))
            throw new ArgumentException("Choose an absolute path on a local drive.");
        return Path.GetFullPath(path);
    }

    public static string SuggestTitle(string path)
    {
        var filename = Path.GetFileNameWithoutExtension(path);
        var title = Separators().Replace(filename, " ");
        title = LauncherSuffix().Replace(title, "").Trim();
        return title.Length == 0 ? filename : title;
    }

    public static bool UsesStoreProtocol(string arguments) => StoreProtocol().IsMatch(arguments);

    [GeneratedRegex(@"[_\.\-]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\s+(?:(?:win(?:32|64)|x(?:86|64)|shipping|launcher)\s*)+$", RegexOptions.IgnoreCase)]
    private static partial Regex LauncherSuffix();

    [GeneratedRegex(@"\b(?:steam|steamlink|com\.epicgames\.launcher|epicgames|goggalaxy|uplay|origin|origin2|ea|ms-xbox|xbox)://", RegexOptions.IgnoreCase)]
    private static partial Regex StoreProtocol();
}
