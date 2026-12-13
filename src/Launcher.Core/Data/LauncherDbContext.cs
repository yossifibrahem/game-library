using Launcher.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Launcher.Core.Data;

public sealed class LauncherDbContext(DbContextOptions<LauncherDbContext> options) : DbContext(options)
{
    public DbSet<Game> Games => Set<Game>();
    public DbSet<AppSettings> AppSettings => Set<AppSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Game>(game =>
        {
            game.HasIndex(x => new { x.NormalizedPath, x.Arguments }).IsUnique();
            game.Property(x => x.DateAddedUtc)
                .HasConversion(x => x, x => DateTime.SpecifyKind(x, DateTimeKind.Utc));
            game.Property(x => x.LastPlayedUtc)
                .HasConversion(x => x, x => x.HasValue ? DateTime.SpecifyKind(x.Value, DateTimeKind.Utc) : (DateTime?)null);
        });
        modelBuilder.Entity<AppSettings>().Property(x => x.Id).ValueGeneratedNever();
    }

    public static DbContextOptions<LauncherDbContext> OptionsFor(string path) =>
        new DbContextOptionsBuilder<LauncherDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString())
            .Options;
}

public sealed class AppSettings
{
    public int Id { get; init; } = 1;
    public LauncherTheme Theme { get; set; }
}

public sealed class LauncherDesignTimeFactory : IDesignTimeDbContextFactory<LauncherDbContext>
{
    public LauncherDbContext CreateDbContext(string[] args) =>
        new(LauncherDbContext.OptionsFor(Path.Combine(Path.GetTempPath(), "CozyLauncher.Design.db")));
}
