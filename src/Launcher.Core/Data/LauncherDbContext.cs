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
            game.Ignore(x => x.Genres);
            game.Ignore(x => x.Tags);
            game.Ignore(x => x.Artwork);
            game.Ignore(x => x.ManualFields);
            game.PrimitiveCollection(x => x.Developers).HasDefaultValueSql("'[]'");
            game.PrimitiveCollection(x => x.Publishers).HasDefaultValueSql("'[]'");
            game.HasIndex(x => new { x.NormalizedPath, x.Arguments }).IsUnique();
            game.Property(x => x.DateAddedUtc)
                .HasConversion(x => x, x => DateTime.SpecifyKind(x, DateTimeKind.Utc));
            game.Property(x => x.LastPlayedUtc)
                .HasConversion(x => x, x => x.HasValue ? DateTime.SpecifyKind(x.Value, DateTimeKind.Utc) : (DateTime?)null);
        });
        modelBuilder.Entity<AppSettings>().Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<AppSettings>().Property(x => x.CoverWidth).HasDefaultValue(170);
        modelBuilder.Entity<Genre>().ToTable("Genres");
        modelBuilder.Entity<Tag>().ToTable("Tags");
        modelBuilder.Entity<GameGenre>(entity =>
        {
            entity.ToTable("GameGenres").HasKey(item => new { item.GameId, item.GenreId });
            entity.HasOne<Game>().WithMany().HasForeignKey(item => item.GameId);
            entity.HasOne(item => item.Genre).WithMany().HasForeignKey(item => item.GenreId);
        });
        modelBuilder.Entity<GameTag>(entity =>
        {
            entity.ToTable("GameTags").HasKey(item => new { item.GameId, item.TagId });
            entity.HasOne<Game>().WithMany().HasForeignKey(item => item.GameId);
            entity.HasOne(item => item.Tag).WithMany().HasForeignKey(item => item.TagId);
        });
        modelBuilder.Entity<GameArtwork>(entity =>
        {
            entity.ToTable("GameArtwork").HasKey(item => new { item.GameId, item.Kind, item.Position });
            entity.HasOne<Game>().WithMany().HasForeignKey(item => item.GameId);
        });
        modelBuilder.Entity<GameFieldOverride>(entity =>
        {
            entity.ToTable("GameFieldOverrides").HasKey(item => new { item.GameId, item.Field });
            entity.HasOne<Game>().WithMany().HasForeignKey(item => item.GameId);
        });
    }

    public static DbContextOptions<LauncherDbContext> OptionsFor(string path) =>
        new DbContextOptionsBuilder<LauncherDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, ForeignKeys = true }.ToString())
            .Options;
}

public sealed class AppSettings
{
    public int Id { get; init; } = 1;
    public LauncherTheme Theme { get; set; }
    public LibraryViewMode View { get; set; }
    public int CoverWidth { get; set; } = 170;
    public LibrarySort Sort { get; set; }
    public bool Descending { get; set; }
}

public sealed class LauncherDesignTimeFactory : IDesignTimeDbContextFactory<LauncherDbContext>
{
    public LauncherDbContext CreateDbContext(string[] args) =>
        new(LauncherDbContext.OptionsFor(Path.Combine(Path.GetTempPath(), "CozyLauncher.Design.db")));
}
