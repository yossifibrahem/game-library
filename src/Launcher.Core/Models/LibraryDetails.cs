namespace Launcher.Core.Models;

public enum GameStatus { Backlog, Playing, Finished, Dropped }
public enum ArtworkKind { Cover, Hero, Logo, Screenshot }
public enum GameField { Title, Description, ReleaseDate, Developers, Publishers, Genres, Cover, Hero, Logo, Screenshots }
public enum LibraryViewMode { Grid, List }
public enum LibrarySort { Name, LastPlayed, DateAdded }
public enum LibrarySection { All, Favorites, Hidden }

public sealed record LibraryPreferences(
    LibraryViewMode View = LibraryViewMode.Grid, int CoverWidth = 170,
    LibrarySort Sort = LibrarySort.Name, bool Descending = false)
{
    public const int MinimumCoverWidth = 130;
    public const int MaximumCoverWidth = 250;
}

public sealed record ArtworkReference(ArtworkKind Kind, int Position, string RelativePath);
