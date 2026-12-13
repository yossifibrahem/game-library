using Launcher.Core.Models;
using Launcher.Core.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Launcher.Core.Data;

public interface IGameRepository
{
    IReadOnlyList<Game> ListGames();
    Game Save(Game game);
    void Remove(Guid id);
    void MarkPlayed(Guid id, DateTime playedUtc);
}

public interface ISettingsService
{
    LauncherTheme ReadTheme();
    void SaveTheme(LauncherTheme theme);
}

public sealed class DuplicateGameException()
    : InvalidOperationException("A game with this file and launch arguments is already on your shelf.");

public sealed class LibraryStore(string databasePath) : IGameRepository, ISettingsService
{
    private readonly DbContextOptions<LauncherDbContext> options = LauncherDbContext.OptionsFor(databasePath);

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        using var db = new LauncherDbContext(options);
        db.Database.Migrate();
    }

    public IReadOnlyList<Game> ListGames()
    {
        using var db = new LauncherDbContext(options);
        return db.Games.AsNoTracking().OrderBy(g => g.Title).ToList();
    }

    public Game Save(Game game)
    {
        var sanitized = game with
        {
            Title = game.Title.Trim(),
            LaunchPath = LaunchTarget.Normalize(game.LaunchPath),
            Arguments = string.IsNullOrWhiteSpace(game.Arguments) ? "" : game.Arguments,
            WorkingDirectory = string.IsNullOrWhiteSpace(game.WorkingDirectory)
                ? null : LaunchTarget.NormalizeDirectory(game.WorkingDirectory)
        };
        if (sanitized.Title.Length == 0)
            throw new ArgumentException("Enter a title for this game.");

        sanitized.UpdateNormalizedPath();
        using var db = new LauncherDbContext(options);
        if (db.Games.Any(g => g.Id != sanitized.Id
                && g.NormalizedPath == sanitized.NormalizedPath && g.Arguments == sanitized.Arguments))
            throw new DuplicateGameException();

        var previous = db.Games.Find(sanitized.Id);
        if (previous is null)
            db.Games.Add(sanitized);
        else
        {
            sanitized = sanitized with { DateAddedUtc = previous.DateAddedUtc, LastPlayedUtc = previous.LastPlayedUtc };
            db.Entry(previous).CurrentValues.SetValues(sanitized);
        }

        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            throw new DuplicateGameException();
        }

        return sanitized;
    }

    public void Remove(Guid id)
    {
        using var db = new LauncherDbContext(options);
        db.Games.Where(game => game.Id == id).ExecuteDelete();
    }

    public void MarkPlayed(Guid id, DateTime playedUtc)
    {
        using var db = new LauncherDbContext(options);
        db.Games.Where(game => game.Id == id).ExecuteUpdate(
            setter => setter.SetProperty(game => game.LastPlayedUtc, playedUtc));
    }

    public LauncherTheme ReadTheme()
    {
        using var db = new LauncherDbContext(options);
        return db.AppSettings.Find(1)?.Theme ?? LauncherTheme.FollowWindows;
    }

    public void SaveTheme(LauncherTheme theme)
    {
        using var db = new LauncherDbContext(options);
        var settings = db.AppSettings.Find(1);
        if (settings is null)
            db.AppSettings.Add(new AppSettings { Theme = theme });
        else
            settings.Theme = theme;
        db.SaveChanges();
    }
}
