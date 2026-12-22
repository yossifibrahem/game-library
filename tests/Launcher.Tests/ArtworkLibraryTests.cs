using System.Windows.Media;
using System.Windows.Media.Imaging;
using Launcher.App.Services;
using Launcher.Core.Models;

namespace Launcher.Tests;

public sealed class ArtworkLibraryTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("CozyLauncher.ArtworkTests-").FullName;

    [Fact]
    public async Task ArtworkCopiesValidatesCachesAndRollsBackFailedSaves()
    {
        var source = Path.Combine(root, "portrait.png");
        var corrupt = Path.Combine(root, "invalid.png");
        var bytes = new byte[4 * 6 * 4];
        var bitmap = BitmapSource.Create(4, 6, 96, 96, PixelFormats.Bgra32, null, bytes, 16);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create(source))
            encoder.Save(output);
        File.WriteAllText(corrupt, "invalid");
        var library = new ArtworkLibrary(root);
        var game = new Game { Title = "Art test", LaunchPath = Path.Combine(root, "game.exe") };
        var draft = new ArtworkDraft(ArtworkKind.Cover, source, true);

        Assert.Throws<InvalidOperationException>(() => library.Save(game, [draft], _ => throw new InvalidOperationException()));
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "Artwork"), "*", SearchOption.AllDirectories));
        Assert.Throws<InvalidDataException>(() => library.Save(game, [new(ArtworkKind.Cover, corrupt, true)], entry => entry));

        var saved = library.Save(game, [draft], entry => entry);
        var cover = Assert.Single(saved.Artwork);
        var loaded = await library.LoadAsync(cover.RelativePath, 512, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Equal(4, loaded.PixelWidth);
        Assert.Single(Directory.GetFiles(Path.Combine(root, "Cache", "Thumbnails")));

        var replaced = library.Save(saved, [draft], entry => entry);
        Assert.NotEqual(cover.RelativePath, Assert.Single(replaced.Artwork).RelativePath);
        Assert.False(File.Exists(Path.Combine(root, "Artwork", cover.RelativePath)));
        Assert.True(File.Exists(source));
        Assert.Empty(library.Save(replaced, [], entry => entry).Artwork);
        Assert.True(File.Exists(source));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
