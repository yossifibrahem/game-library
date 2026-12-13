using Launcher.Core.Data;
using Launcher.Core.Models;

namespace Launcher.Tests;

public sealed class LibraryStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"CozyLauncher.Tests-{Guid.NewGuid():N}");

    [Fact]
    public void MigrationPreservesLibraryAndThemeAcrossReopening()
    {
        var dbPath = Path.Combine(root, "Library.db");
        var store = new LibraryStore(dbPath);
        store.Initialize();
        Assert.Equal(LauncherTheme.FollowWindows, store.ReadTheme());
        var game = store.Save(MakeGame("painter.exe") with { WorkingDirectory = "   " });
        store.SaveTheme(LauncherTheme.Dusk);
        var played = DateTime.UtcNow;
        store.MarkPlayed(game.Id, played);

        var reopened = new LibraryStore(dbPath);
        reopened.Initialize();
        Assert.Equal(LauncherTheme.Dusk, reopened.ReadTheme());
        var saved = Assert.Single(reopened.ListGames());
        Assert.Equal(game.Id, saved.Id);
        Assert.Equal(DateTimeKind.Utc, saved.DateAddedUtc.Kind);
        Assert.Equal(played, saved.LastPlayedUtc);
        Assert.Equal(DateTimeKind.Utc, saved.LastPlayedUtc!.Value.Kind);
        Assert.Null(saved.WorkingDirectory);

        var edited = reopened.Save(game with { Title = "Paint Garden" });
        Assert.Equal(played, edited.LastPlayedUtc);
        Assert.Equal("Paint Garden", Assert.Single(reopened.ListGames()).Title);
        reopened.Remove(game.Id);
        Assert.Empty(reopened.ListGames());
        Assert.True(File.Exists(game.LaunchPath));
    }

    [Fact]
    public void DuplicateUsesResolvedPathAndArgumentsForAddsAndEdits()
    {
        var store = new LibraryStore(Path.Combine(root, "Library.db"));
        store.Initialize();
        var game = store.Save(MakeGame("Painter.exe") with { Arguments = "-Mode Calm" });
        var sameTarget = game with { Id = Guid.NewGuid(), LaunchPath = game.LaunchPath.ToUpperInvariant() };

        Assert.Throws<DuplicateGameException>(() => store.Save(sameTarget));
        var second = store.Save(sameTarget with { Arguments = "-Mode calm" });
        Assert.Throws<DuplicateGameException>(() => store.Save(second with { Arguments = "-Mode Calm" }));
        Assert.Equal(2, store.ListGames().Count);
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private Game MakeGame(string fileName)
    {
        Directory.CreateDirectory(root);
        var target = Path.Combine(root, fileName);
        File.WriteAllText(target, "");
        return new Game { Title = "Painter", LaunchPath = target };
    }
}
