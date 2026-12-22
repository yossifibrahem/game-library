using Launcher.Core.Models;
using Launcher.Core.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Launcher.Core.Data;

public interface IGameRepository
{
    IReadOnlyList<Game> ListGames();
    Game Save(Game game);
    void SetFavorite(Guid id, bool value);
    void SetHidden(Guid id, bool value);
    void Remove(Guid id);
    void MarkPlayed(Guid id, DateTime playedUtc);
}

public interface ISettingsService
{
    LauncherTheme ReadTheme();
    void SaveTheme(LauncherTheme theme);
    LibraryPreferences ReadLibraryPreferences();
    void SaveLibraryPreferences(LibraryPreferences preferences);
}

public sealed class DuplicateGameException()
    : InvalidOperationException("A game with this file and launch arguments is already on your shelf.");

public sealed class LibraryStore(string databasePath) : IGameRepository, ISettingsService
{
    private readonly DbContextOptions<LauncherDbContext> options = LauncherDbContext.OptionsFor(databasePath);
    private readonly object writeGate = new();

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        using var db = new LauncherDbContext(options);
        db.Database.Migrate();
    }

    public IReadOnlyList<Game> ListGames()
    {
        using var db = new LauncherDbContext(options);
        var entries = db.Games.AsNoTracking().OrderBy(game => game.Title).ToArray();
        var genres = db.Set<GameGenre>().Select(item => new { item.GameId, item.Genre.Name })
            .ToList().ToLookup(item => item.GameId, item => item.Name);
        var tags = db.Set<GameTag>().Select(item => new { item.GameId, item.Tag.Name })
            .ToList().ToLookup(item => item.GameId, item => item.Name);
        var artwork = db.Set<GameArtwork>().AsNoTracking().OrderBy(item => item.Position).ToList().ToLookup(item => item.GameId);
        var overrides = db.Set<GameFieldOverride>().AsNoTracking().ToList().ToLookup(item => item.GameId, item => item.Field);
        return entries.Select(game => game with
        {
            Genres = genres[game.Id].Order(StringComparer.CurrentCultureIgnoreCase).ToArray(),
            Tags = tags[game.Id].Order(StringComparer.CurrentCultureIgnoreCase).ToArray(),
            Artwork = artwork[game.Id].Select(item => new ArtworkReference(item.Kind, item.Position, item.RelativePath)).ToArray(),
            ManualFields = overrides[game.Id].ToHashSet()
        }).ToArray();
    }

    public Game Save(Game game)
    {
        var sanitized = game with
        {
            Title = game.Title.Trim(),
            LaunchPath = LaunchTarget.Normalize(game.LaunchPath),
            Arguments = string.IsNullOrWhiteSpace(game.Arguments) ? "" : game.Arguments,
            WorkingDirectory = string.IsNullOrWhiteSpace(game.WorkingDirectory)
                ? null : LaunchTarget.NormalizeDirectory(game.WorkingDirectory),
            Genres = LibraryQuery.NormalizeLabels(game.Genres),
            Tags = LibraryQuery.NormalizeLabels(game.Tags),
            Developers = LibraryQuery.NormalizeLabels(game.Developers),
            Publishers = LibraryQuery.NormalizeLabels(game.Publishers)
        };
        if (sanitized.Title.Length == 0)
            throw new ArgumentException("Enter a title for this game.");

        sanitized.UpdateNormalizedPath();
        lock (writeGate)
        {
            using var db = new LauncherDbContext(options);
            if (db.Games.Any(item => item.Id != sanitized.Id
                && item.NormalizedPath == sanitized.NormalizedPath && item.Arguments == sanitized.Arguments))
                throw new DuplicateGameException();

            using var transaction = db.Database.BeginTransaction();
            var previous = db.Games.Find(sanitized.Id);
            if (previous is null)
                db.Games.Add(sanitized);
            else
            {
                sanitized = sanitized with
                {
                    DateAddedUtc = previous.DateAddedUtc, LastPlayedUtc = previous.LastPlayedUtc,
                    IsFavorite = previous.IsFavorite, IsHidden = previous.IsHidden
                };
                db.Entry(previous).CurrentValues.SetValues(sanitized);
            }

            var canonicalGenres = ReplaceGenres(db, sanitized.Id, sanitized.Genres);
            var canonicalTags = ReplaceTags(db, sanitized.Id, sanitized.Tags);
            db.Set<GameArtwork>().Where(item => item.GameId == sanitized.Id).ExecuteDelete();
            foreach (var item in sanitized.Artwork)
                db.Add(new GameArtwork { GameId = sanitized.Id, Kind = item.Kind, Position = item.Position, RelativePath = item.RelativePath });

            var previousOverrides = db.Set<GameFieldOverride>().Where(item => item.GameId == sanitized.Id)
                .Select(item => item.Field).ToHashSet();
            foreach (var field in sanitized.ManualFields.Except(previousOverrides))
                db.Add(new GameFieldOverride { GameId = sanitized.Id, Field = field });

            try
            {
                db.SaveChanges();
                transaction.Commit();
            }
            catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
            {
                throw new DuplicateGameException();
            }

            return sanitized with
            {
                Genres = canonicalGenres, Tags = canonicalTags,
                ManualFields = sanitized.ManualFields.Union(previousOverrides).ToHashSet()
            };
        }
    }

    private static string[] ReplaceGenres(LauncherDbContext db, Guid id, IEnumerable<string> values)
    {
        db.Set<GameGenre>().Where(item => item.GameId == id).ExecuteDelete();
        var names = new List<string>();
        foreach (var value in values)
        {
            var key = value.ToUpperInvariant();
            var genre = db.Set<Genre>().Find(key);
            if (genre is null)
            {
                genre = new Genre { Id = key, Name = value };
                db.Add(genre);
            }
            db.Add(new GameGenre { GameId = id, GenreId = key });
            names.Add(genre.Name);
        }
        return names.ToArray();
    }

    private static string[] ReplaceTags(LauncherDbContext db, Guid id, IEnumerable<string> values)
    {
        db.Set<GameTag>().Where(item => item.GameId == id).ExecuteDelete();
        var names = new List<string>();
        foreach (var value in values)
        {
            var key = value.ToUpperInvariant();
            var tag = db.Set<Tag>().Find(key);
            if (tag is null)
            {
                tag = new Tag { Id = key, Name = value };
                db.Add(tag);
            }
            db.Add(new GameTag { GameId = id, TagId = key });
            names.Add(tag.Name);
        }
        return names.ToArray();
    }

    public void SetFavorite(Guid id, bool value) => Write(db => db.Games.Where(game => game.Id == id)
        .ExecuteUpdate(setter => setter.SetProperty(game => game.IsFavorite, value)));

    public void SetHidden(Guid id, bool value) => Write(db => db.Games.Where(game => game.Id == id)
        .ExecuteUpdate(setter => setter.SetProperty(game => game.IsHidden, value)));

    public void Remove(Guid id) => Write(db => db.Games.Where(game => game.Id == id).ExecuteDelete());

    public void MarkPlayed(Guid id, DateTime playedUtc) => Write(db => db.Games.Where(game => game.Id == id)
        .ExecuteUpdate(setter => setter.SetProperty(game => game.LastPlayedUtc, playedUtc)));

    private void Write(Action<LauncherDbContext> action)
    {
        lock (writeGate)
        {
            using var db = new LauncherDbContext(options);
            action(db);
        }
    }

    public LauncherTheme ReadTheme()
    {
        using var db = new LauncherDbContext(options);
        return db.AppSettings.Find(1)?.Theme ?? LauncherTheme.FollowWindows;
    }

    public void SaveTheme(LauncherTheme theme) => ChangeSettings(settings => settings.Theme = theme);

    public LibraryPreferences ReadLibraryPreferences()
    {
        using var db = new LauncherDbContext(options);
        var settings = db.AppSettings.Find(1);
        return settings is null ? new() : new(settings.View, settings.CoverWidth, settings.Sort, settings.Descending);
    }

    public void SaveLibraryPreferences(LibraryPreferences preferences) => ChangeSettings(settings =>
    {
        settings.View = preferences.View;
        settings.CoverWidth = Math.Clamp(preferences.CoverWidth, LibraryPreferences.MinimumCoverWidth, LibraryPreferences.MaximumCoverWidth);
        settings.Sort = preferences.Sort;
        settings.Descending = preferences.Descending;
    });

    private void ChangeSettings(Action<AppSettings> change) => Write(db =>
    {
        var settings = db.AppSettings.Find(1);
        if (settings is null)
        {
            settings = new AppSettings();
            db.AppSettings.Add(settings);
        }
        change(settings);
        db.SaveChanges();
    });
}
