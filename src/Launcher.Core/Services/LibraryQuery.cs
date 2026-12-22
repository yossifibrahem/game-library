using Launcher.Core.Models;

namespace Launcher.Core.Services;

public sealed record LibraryFilter(
    string Search, LibrarySection Section, IReadOnlyCollection<string> Genres,
    IReadOnlyCollection<string> Tags, IReadOnlyCollection<GameStatus> Statuses);

public static class LibraryQuery
{
    public static readonly StringComparer LabelComparer = StringComparer.OrdinalIgnoreCase;

    public static string[] NormalizeLabels(IEnumerable<string> values) =>
        values.Select(value => value.Trim()).Where(value => value.Length > 0)
            .Distinct(LabelComparer).ToArray();

    public static IEnumerable<T> Apply<T>(IEnumerable<T> entries, Func<T, Game> getGame,
        LibraryFilter filter, LibraryPreferences preferences)
    {
        var search = filter.Search.Trim();
        var matches = entries.Where(entry => Matches(getGame(entry), search, filter));
        IOrderedEnumerable<T> ordered = preferences.Sort switch
        {
            LibrarySort.LastPlayed => matches.OrderBy(entry => getGame(entry).LastPlayedUtc is null)
                .ThenByDirection(entry => getGame(entry).LastPlayedUtc, preferences.Descending),
            LibrarySort.DateAdded when preferences.Descending => matches.OrderByDescending(entry => getGame(entry).DateAddedUtc),
            LibrarySort.DateAdded => matches.OrderBy(entry => getGame(entry).DateAddedUtc),
            _ when preferences.Descending => matches.OrderByDescending(entry => getGame(entry).Title, StringComparer.CurrentCultureIgnoreCase),
            _ => matches.OrderBy(entry => getGame(entry).Title, StringComparer.CurrentCultureIgnoreCase)
        };
        return ordered.ThenBy(entry => getGame(entry).Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(entry => getGame(entry).Id);
    }

    private static bool Matches(Game game, string search, LibraryFilter filter) =>
        game.IsHidden == (filter.Section == LibrarySection.Hidden)
        && (filter.Section != LibrarySection.Favorites || game.IsFavorite)
        && (search.Length == 0 || game.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
            || game.Genres.Any(value => value.Contains(search, StringComparison.OrdinalIgnoreCase))
            || game.Tags.Any(value => value.Contains(search, StringComparison.OrdinalIgnoreCase)))
        && (filter.Genres.Count == 0 || game.Genres.Intersect(filter.Genres, LabelComparer).Any())
        && (filter.Tags.Count == 0 || game.Tags.Intersect(filter.Tags, LabelComparer).Any())
        && (filter.Statuses.Count == 0 || filter.Statuses.Contains(game.Status));

    private static IOrderedEnumerable<T> ThenByDirection<T, TKey>(this IOrderedEnumerable<T> values,
        Func<T, TKey> key, bool descending) =>
        descending ? values.ThenByDescending(key) : values.ThenBy(key);
}
