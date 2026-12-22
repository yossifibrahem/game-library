using Launcher.Core.Models;

namespace Launcher.Core.Data;

internal sealed class Genre
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

internal sealed class Tag
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

internal sealed class GameGenre
{
    public Guid GameId { get; set; }
    public string GenreId { get; set; } = "";
    public Genre Genre { get; set; } = null!;
}

internal sealed class GameTag
{
    public Guid GameId { get; set; }
    public string TagId { get; set; } = "";
    public Tag Tag { get; set; } = null!;
}

internal sealed class GameArtwork
{
    public Guid GameId { get; set; }
    public ArtworkKind Kind { get; set; }
    public int Position { get; set; }
    public string RelativePath { get; set; } = "";
}

internal sealed class GameFieldOverride
{
    public Guid GameId { get; set; }
    public GameField Field { get; set; }
}
