using Launcher.Core.Data;
using Launcher.Core.Models;
using Launcher.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Launcher.Tests;

public sealed class MilestoneTwoTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("CozyLauncher.LibraryTests-").FullName;

    [Fact]
    public void UpgradesTheMilestoneOneDatabaseAndPreservesLaunchAndTheme()
    {
        var databasePath = Path.Combine(root, "Library.db");
        var id = Guid.NewGuid();
        var path = Path.Combine(root, "old.exe");
        var added = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var played = added.AddDays(2);
        using (var migration = new LauncherDbContext(LauncherDbContext.OptionsFor(databasePath)))
        {
            migration.GetService<IMigrator>().Migrate("20261213204143_InitialLibrary");
            migration.Database.ExecuteSqlInterpolated($"""
                INSERT INTO "Games" ("Id","Title","LaunchPath","NormalizedPath","Arguments","WorkingDirectory","RunAsAdmin","DateAddedUtc","LastPlayedUtc")
                VALUES ({id}, {"Existing game"}, {path}, {path.ToUpperInvariant()}, {"--demo"}, {root}, {true}, {added}, {played})
                """);
            migration.Database.ExecuteSqlRaw("""INSERT INTO "AppSettings" ("Id","Theme") VALUES (1,2)""");
        }

        var store = new LibraryStore(databasePath);
        store.Initialize();
        var game = Assert.Single(store.ListGames());
        Assert.Equal(id, game.Id);
        Assert.Equal(path, game.LaunchPath);
        Assert.Equal("--demo", game.Arguments);
        Assert.Equal(root, game.WorkingDirectory);
        Assert.True(game.RunAsAdmin);
        Assert.Equal(added, game.DateAddedUtc);
        Assert.Equal(played, game.LastPlayedUtc);
        Assert.Equal(LauncherTheme.Dusk, store.ReadTheme());
        Assert.Equal(new LibraryPreferences(), store.ReadLibraryPreferences());
        Assert.Equal(GameStatus.Backlog, game.Status);
        Assert.False(game.IsFavorite);
        Assert.False(game.IsHidden);
        Assert.Empty(game.Developers);
        Assert.Empty(game.Genres);
        Assert.Empty(game.Artwork);
    }

    [Fact]
    public void PersistsMetadataAndManualClearsAlongsideIndependentFlags()
    {
        var databasePath = Path.Combine(root, "Library.db");
        var store = new LibraryStore(databasePath);
        store.Initialize();
        var first = store.Save(Game("One") with
        {
            Genres = [" RPG ", "rpg"], Tags = ["Cozy", "COZY  "],
            Developers = [" First Studio "], Publishers = [" Publisher "], Status = GameStatus.Finished,
            Description = "A manual description", ReleaseDate = new DateOnly(2025, 4, 17),
            Artwork = [new(ArtworkKind.Screenshot, 0, "first.png"), new(ArtworkKind.Screenshot, 1, "second.png")],
            ManualFields = new HashSet<GameField> { GameField.Description, GameField.Screenshots }
        });
        store.SetFavorite(first.Id, true);
        store.SetHidden(first.Id, true);
        store.Save(Game("Two") with { Genres = ["rPg"], Tags = ["cozy"] });
        store.Save(first with { Description = null });
        store.SaveLibraryPreferences(new(LibraryViewMode.List, 230, LibrarySort.DateAdded, true));
        store.SaveTheme(LauncherTheme.Cream);

        var reopened = new LibraryStore(databasePath);
        reopened.Initialize();
        var saved = reopened.ListGames();
        var restored = saved[0];
        Assert.Equal(GameStatus.Finished, restored.Status);
        Assert.Equal(new DateOnly(2025, 4, 17), restored.ReleaseDate);
        Assert.Equal("First Studio", Assert.Single(restored.Developers));
        Assert.Equal("Publisher", Assert.Single(restored.Publishers));
        Assert.Equal("RPG", Assert.Single(restored.Genres));
        Assert.Equal("RPG", Assert.Single(saved[1].Genres));
        Assert.Equal("Cozy", Assert.Single(saved[1].Tags));
        Assert.True(restored.IsFavorite);
        Assert.True(restored.IsHidden);
        Assert.Null(restored.Description);
        Assert.Contains(GameField.Description, restored.ManualFields);
        Assert.Equal(new[] { "first.png", "second.png" }, restored.Artwork.Select(item => item.RelativePath));
        Assert.Equal(LauncherTheme.Cream, reopened.ReadTheme());
        Assert.Equal(new LibraryPreferences(LibraryViewMode.List, 230, LibrarySort.DateAdded, true), reopened.ReadLibraryPreferences());
        store.Remove(first.Id);
        Assert.Single(reopened.ListGames());
        Assert.True(File.Exists(first.LaunchPath));
        using var db = new LauncherDbContext(LauncherDbContext.OptionsFor(databasePath));
        Assert.Equal(0, db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM GameArtwork").Single());
    }

    [Fact]
    public void FiltersAcrossCategoriesAndSortsNeverPlayedLastInBothDirections()
    {
        var early = Game("Alpine") with
        {
            Genres = ["RPG"], Tags = ["Cozy"], Status = GameStatus.Playing,
            IsFavorite = true, LastPlayedUtc = DateTime.UtcNow.AddDays(-3)
        };
        var late = Game("Birch") with { Genres = ["Adventure"], Tags = ["Cozy"], Status = GameStatus.Playing, LastPlayedUtc = DateTime.UtcNow };
        var never = Game("Cedar") with { Genres = ["RPG"], Tags = ["Cozy"], Status = GameStatus.Finished };
        var hidden = Game("Dahlia") with { IsHidden = true, IsFavorite = true, Tags = ["Cozy"] };
        var entries = new[] { hidden, never, late, early };
        var filter = new LibraryFilter("cOz", LibrarySection.All, ["rpg", "Adventure"], ["cozy"], [GameStatus.Playing, GameStatus.Finished]);

        Assert.Equal(new[] { late, early, never }, Query(filter, true));
        Assert.Equal(new[] { early, late, never }, Query(filter, false));
        Assert.Equal(early, Assert.Single(Query(filter with { Section = LibrarySection.Favorites }, true)));
        Assert.Equal(hidden, Assert.Single(Query(filter with
        {
            Section = LibrarySection.Hidden, Genres = [], Statuses = []
        }, true)));
        Assert.Equal(early, Assert.Single(Query(filter with { Search = "alpine" }, true)));
        Assert.Empty(Query(filter with { Genres = ["Puzzle"] }, true));

        Game[] Query(LibraryFilter current, bool descending) =>
            LibraryQuery.Apply(entries, item => item, current, new(Sort: LibrarySort.LastPlayed, Descending: descending)).ToArray();
    }

    [Fact]
    public void ReviewsExistingAndBatchDuplicatesAndKeepsGoodFiles()
    {
        var existing = Game("Existing");
        var newcomer = Game("New");
        var invalid = Path.Combine(root, "broken.lnk");
        var unsupported = Path.Combine(root, "file.txt");
        File.WriteAllText(invalid, "not a shortcut");
        File.WriteAllText(unsupported, "");
        var review = GameImport.Review([existing.LaunchPath, newcomer.LaunchPath, newcomer.LaunchPath, invalid, unsupported], [existing]);

        Assert.Equal(5, review.Count);
        Assert.Equal(newcomer.LaunchPath, Assert.Single(review, item => item.Game is not null).Game!.LaunchPath);
        Assert.All(review.Where(item => item.Game is null), item => Assert.False(string.IsNullOrWhiteSpace(item.Issue)));
    }

    private Game Game(string title)
    {
        var target = Path.Combine(root, title + ".exe");
        File.WriteAllText(target, "");
        return new Game { Title = title, LaunchPath = target };
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
