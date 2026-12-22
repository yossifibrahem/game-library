using System.Windows;
using System.Windows.Controls;
using Launcher.App.Services;

namespace Launcher.App.Controls;

public sealed class ArtworkImage : Image
{
    public static readonly DependencyProperty ArtworkPathProperty = DependencyProperty.Register(
        nameof(ArtworkPath), typeof(string), typeof(ArtworkImage),
        new PropertyMetadata(null, (owner, _) => ((ArtworkImage)owner).Refresh()));

    public string? ArtworkPath
    {
        get => (string?)GetValue(ArtworkPathProperty);
        set => SetValue(ArtworkPathProperty, value);
    }

    public int DecodeSize { get; set; } = 512;

    private CancellationTokenSource? pending;

    public ArtworkImage()
    {
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) => Reset();
    }

    private async void Refresh()
    {
        Reset();
        if (!IsLoaded || ArtworkPath is not { Length: > 0 } path)
            return;
        var request = new CancellationTokenSource();
        pending = request;
        try
        {
            var image = await App.Artwork.LoadAsync(path, DecodeSize, request.Token);
            if (ReferenceEquals(request, pending))
                Source = image;
        }
        catch (Exception exception) when (exception is OperationCanceledException || ArtworkLibrary.IsImageError(exception))
        {
            // The placeholder remains visible.
        }
        finally
        {
            if (ReferenceEquals(request, pending))
                pending = null;
            request.Dispose();
        }
    }

    private void Reset()
    {
        pending?.Cancel();
        pending = null;
        Source = null;
    }
}
