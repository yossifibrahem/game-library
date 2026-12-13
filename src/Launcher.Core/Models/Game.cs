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

    internal void UpdateNormalizedPath() => NormalizedPath = LaunchPath.ToUpperInvariant();
}

public enum LauncherTheme
{
    FollowWindows,
    Cream,
    Dusk
}
