using System.IO;
using System.Windows.Media.Imaging;
using Launcher.Core.Models;

namespace Launcher.App.Services;

public sealed record ArtworkDraft(ArtworkKind Kind, string Path, bool IsNew)
{
    public string Name => IsNew ? System.IO.Path.GetFileName(Path) : "Saved image";
    public string? PreviewPath => IsNew ? null : Path;
}

public sealed class ArtworkLibrary(string dataDirectory)
{
    private readonly string artRoot = Path.Combine(dataDirectory, "Artwork");
    private readonly string cacheRoot = Path.Combine(dataDirectory, "Cache", "Thumbnails");
    private readonly SemaphoreSlim decoders = new(2);
    private readonly Dictionary<(string Path, int Width), LinkedListNode<CacheEntry>> cached = [];
    private readonly LinkedList<CacheEntry> recent = [];
    private const int MaxCachedBytes = 48 * 1024 * 1024;
    private int cachedBytes;

    public Game Save(Game game, IReadOnlyList<ArtworkDraft> drafts, Func<Game, Game> save)
    {
        var imported = new List<string>();
        var references = new List<ArtworkReference>();
        Game saved;
        try
        {
            foreach (var group in drafts.GroupBy(draft => draft.Kind))
            {
                foreach (var (draft, position) in group.Select((draft, index) => (draft, index)))
                {
                    var relative = draft.IsNew ? Import(game.Id, draft, imported) : draft.Path;
                    references.Add(new(draft.Kind, position, relative));
                }
            }
            saved = save(game with { Artwork = references });
        }
        catch
        {
            foreach (var path in imported)
                DeleteIfPossible(path);
            throw;
        }
        var kept = references.Select(item => item.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Delete(game.Id, game.Artwork.Where(item => !kept.Contains(item.RelativePath)));
        return saved;
    }

    private string Import(Guid id, ArtworkDraft draft, List<string> imported)
    {
        var extension = Path.GetExtension(draft.Path).ToLowerInvariant();
        using var source = File.OpenRead(draft.Path);
        if (!IsSupported(source, extension))
            throw new InvalidDataException($"“{draft.Name}” is not a supported PNG, JPEG or BMP image.");
        var directory = Path.Combine(artRoot, id.ToString("N"), draft.Kind.ToString());
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, $"{Guid.NewGuid():N}{extension}");
        imported.Add(destination);
        using (var output = File.Create(destination))
            source.CopyTo(output);
        Decode(destination, 320);
        return Path.GetRelativePath(artRoot, destination);
    }

    public void Delete(Guid id, IEnumerable<ArtworkReference> artwork)
    {
        var gameDirectory = Path.Combine(artRoot, id.ToString("N")) + Path.DirectorySeparatorChar;
        foreach (var entry in artwork)
        {
            if (Resolve(entry.RelativePath) is not { } fullPath
                || !fullPath.StartsWith(gameDirectory, StringComparison.OrdinalIgnoreCase))
                continue;
            DeleteIfPossible(fullPath);
            DeleteIfPossible(ThumbnailPath(fullPath));
        }
    }

    public async Task<BitmapSource?> LoadAsync(string relativePath, int width, CancellationToken cancellation)
    {
        var path = Resolve(relativePath);
        if (path is null)
            return null;
        width = width <= 512 ? 512 : width;
        var key = (path, width);
        lock (cached)
        {
            if (cached.TryGetValue(key, out var entry))
            {
                recent.Remove(entry);
                recent.AddFirst(entry);
                return entry.Value.Image;
            }
        }

        await decoders.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var image = await Task.Run(() => LoadFromDisk(path, width), cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            if (image is null)
                return null;
            var size = checked(image.PixelWidth * image.PixelHeight * 4);
            lock (cached)
            {
                if (size <= MaxCachedBytes && !cached.ContainsKey(key))
                {
                    while (cachedBytes > MaxCachedBytes - size && recent.Last is { } old)
                    {
                        cached.Remove(old.Value.Key);
                        cachedBytes -= old.Value.Bytes;
                        recent.RemoveLast();
                    }
                    cached[key] = recent.AddFirst(new CacheEntry(key, image, size));
                    cachedBytes += size;
                }
            }
            return image;
        }
        finally
        {
            decoders.Release();
        }
    }

    private BitmapSource? LoadFromDisk(string path, int width)
    {
        if (!File.Exists(path))
            return null;
        if (width != 512 || Path.GetFileName(Path.GetDirectoryName(path)) != nameof(ArtworkKind.Cover))
            return Decode(path, width);

        var thumbnail = ThumbnailPath(path);
        if (File.Exists(thumbnail))
        {
            try { return Decode(thumbnail, width); }
            catch (Exception exception) when (IsImageError(exception)) { DeleteIfPossible(thumbnail); }
        }
        var image = Decode(path, width);
        var temporary = $"{thumbnail}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(cacheRoot);
            using (var output = File.Create(temporary))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(output);
            }
            File.Move(temporary, thumbnail, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The thumbnail is reusable even when the on-disk cache is unavailable.
        }
        finally
        {
            DeleteIfPossible(temporary);
        }
        return image;
    }

    private string ThumbnailPath(string source) => Path.Combine(cacheRoot, Path.GetFileNameWithoutExtension(source) + ".png");

    private string? Resolve(string path)
    {
        if (Path.IsPathRooted(path))
            return null;
        var full = Path.GetFullPath(Path.Combine(artRoot, path));
        return full.StartsWith(artRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    private static BitmapSource Decode(string path, int bound)
    {
        using var stream = File.OpenRead(path);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var portrait = frame.PixelHeight > frame.PixelWidth;
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (portrait)
            image.DecodePixelHeight = Math.Min(bound, frame.PixelHeight);
        else
            image.DecodePixelWidth = Math.Min(bound, frame.PixelWidth);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static bool IsSupported(Stream stream, string extension)
    {
        Span<byte> header = stackalloc byte[8];
        var count = stream.ReadAtLeast(header, header.Length, false);
        stream.Position = 0;
        return extension switch
        {
            ".png" => count >= 8 && header.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            ".jpg" or ".jpeg" => count >= 3 && header[0] == 255 && header[1] == 216 && header[2] == 255,
            ".bmp" => count >= 2 && header[0] == 'B' && header[1] == 'M',
            _ => false
        };
    }

    public static bool IsImageError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or NotSupportedException or FormatException
            or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException;

    private static void DeleteIfPossible(string path)
    {
        try { File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private sealed record CacheEntry((string Path, int Width) Key, BitmapSource Image, int Bytes);
}
