namespace Launcher.Core.Models;

public sealed record Game
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Title { get; init; }
    public required string LaunchPath { get; init; }
    public string NormalizedPath { get; private set; } = "";
    public string Arguments { get; init; } = "";
    public string? WorkingDirectory { get; init; }
    public bool RunAsAdmin { get; init; }
    public DateTime DateAddedUtc { get; init; } = DateTime.UtcNow;
    public DateTime? LastPlayedUtc { get; init; }
    public bool IsFavorite { get; init; }
    public bool IsHidden { get; init; }
    public GameStatus Status { get; init; }
    public string? Description { get; init; }
    public DateOnly? ReleaseDate { get; init; }
    public string[] Developers { get; init; } = [];
    public string[] Publishers { get; init; } = [];
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<ArtworkReference> Artwork { get; init; } = [];
    public IReadOnlySet<GameField> ManualFields { get; init; } = new HashSet<GameField>();

    internal void UpdateNormalizedPath() => NormalizedPath = LaunchPath.ToUpperInvariant();
}

public enum LauncherTheme
{
    FollowWindows,
    Cream,
    Dusk
}
