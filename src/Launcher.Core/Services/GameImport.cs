using System.Runtime.Versioning;
using Launcher.Core.Models;

namespace Launcher.Core.Services;

public sealed record ImportCandidate(string Source, Game? Game, string? Issue);

[SupportedOSPlatform("windows")]
public static class GameImport
{
    public static Game Create(SelectedGameFile file) => new()
    {
        Title = LaunchTarget.SuggestTitle(file.Path),
        LaunchPath = file.Path,
        Arguments = file.Arguments,
        WorkingDirectory = file.WorkingDirectory
    };

    public static IReadOnlyList<ImportCandidate> Review(IEnumerable<string> files, IEnumerable<Game> existing)
    {
        var known = existing.Select(Identity).ToHashSet();
        return files.Select(path =>
        {
            try
            {
                if (!File.Exists(path))
                    return new ImportCandidate(path, null, "Choose an existing game file. Folder scanning comes later.");
                var game = Create(WindowsGameFile.Resolve(path));
                return known.Add(Identity(game))
                    ? new ImportCandidate(path, game, null)
                    : new ImportCandidate(path, null, "This file and its launch arguments are already in the library or this drop.");
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException
                or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                return new ImportCandidate(path, null, exception.Message);
            }
        }).ToArray();
    }

    internal static (string Path, string Arguments) Identity(Game game) =>
        (LaunchTarget.Normalize(game.LaunchPath).ToUpperInvariant(),
            string.IsNullOrWhiteSpace(game.Arguments) ? "" : game.Arguments);
}
