using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Launcher.App.Services;
using Launcher.Core.Data;
using Launcher.Core.Models;
using Launcher.Core.Services;
using Microsoft.Win32;

namespace Launcher.App.Views;

public partial class GameEditorWindow : Window
{
    private readonly Game original;
    private readonly IGameRepository repository;
    private readonly GameFilePicker picker;
    private readonly ArtworkLibrary artwork;
    private readonly ObservableCollection<ArtworkDraft> drafts;
    private readonly HashSet<ArtworkKind> changedArtwork = [];
    private readonly bool adding;
    public Game? SavedGame { get; private set; }

    public GameEditorWindow(Game game, string title, IGameRepository repository, GameFilePicker picker,
        ArtworkLibrary artwork, IEnumerable<Game> library, bool adding = false, bool locating = false)
    {
        original = game;
        this.repository = repository;
        this.picker = picker;
        this.artwork = artwork;
        this.adding = adding;
        drafts = new(game.Artwork.Select(item => new ArtworkDraft(item.Kind, item.RelativePath, false)));
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
        Title = title;
        GameTitle.Text = game.Title;
        Description.Text = game.Description ?? "";
        ReleaseDate.Text = game.ReleaseDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        Developers.Text = string.Join(", ", game.Developers);
        Publishers.Text = string.Join(", ", game.Publishers);
        Status.ItemsSource = Enum.GetValues<GameStatus>().Select(value => new { Label = value.ToString(), Value = value }).ToArray();
        Status.SelectedValue = game.Status;
        Genres.Initialize(game.Genres, library.SelectMany(item => item.Genres));
        Tags.Initialize(game.Tags, library.SelectMany(item => item.Tags));
        ArtworkItems.ItemsSource = drafts;
        TargetPath.Text = game.LaunchPath;
        Arguments.Text = game.Arguments;
        WorkingFolder.Text = game.WorkingDirectory ?? "";
        Administrator.IsChecked = game.RunAsAdmin;
        if (locating)
            Sections.SelectedIndex = 2;
        else
            Loaded += (_, _) => { GameTitle.Focus(); GameTitle.SelectAll(); };
    }

    private void BrowseTarget(object sender, RoutedEventArgs e)
    {
        try
        {
            if (picker.Pick(this) is { } file)
                TargetPath.Text = file.Path;
        }
        catch (Exception exception)
        {
            ErrorText.Text = exception.Message;
        }
    }

    private void BrowseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a working folder" };
        if (dialog.ShowDialog(this) == true)
            WorkingFolder.Text = dialog.FolderName;
    }

    private void ChooseArtwork(object sender, RoutedEventArgs e)
    {
        var kind = Enum.Parse<ArtworkKind>((string)((Button)sender).Tag);
        var dialog = new OpenFileDialog
        {
            Title = kind == ArtworkKind.Screenshot ? "Choose screenshots" : $"Choose {kind.ToString().ToLowerInvariant()} artwork",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true,
            Multiselect = kind == ArtworkKind.Screenshot
        };
        if (dialog.ShowDialog(this) != true)
            return;
        if (kind != ArtworkKind.Screenshot)
        {
            foreach (var previous in drafts.Where(item => item.Kind == kind).ToArray())
                drafts.Remove(previous);
        }
        foreach (var file in dialog.FileNames)
        {
            if (!drafts.Any(item => item.Kind == kind && item.IsNew && StringComparer.OrdinalIgnoreCase.Equals(item.Path, file)))
                drafts.Add(new ArtworkDraft(kind, file, true));
        }
        changedArtwork.Add(kind);
    }

    private void ClearArtwork(object sender, RoutedEventArgs e)
    {
        var artworkDraft = (ArtworkDraft)((Button)sender).Tag;
        drafts.Remove(artworkDraft);
        changedArtwork.Add(artworkDraft.Kind);
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (!EditorForm.IsEnabled)
            return;
        ErrorText.Text = "";
        try
        {
            var game = ReadGame();
            if (!File.Exists(game.LaunchPath) && (adding || !string.Equals(game.LaunchPath, original.LaunchPath, StringComparison.OrdinalIgnoreCase)))
                throw new FileNotFoundException("Choose an existing game file.");
            if (LaunchTarget.UsesStoreProtocol(game.Arguments))
                throw new ArgumentException("Store launcher protocols are unsupported.");
            EditorForm.IsEnabled = false;
            var snapshot = drafts.ToArray();
            SavedGame = await Task.Run(() => artwork.Save(game, snapshot, repository.Save));
            if (IsLoaded)
                DialogResult = true;
        }
        catch (Exception exception)
        {
            ErrorText.Text = exception.Message;
        }
        finally
        {
            EditorForm.IsEnabled = true;
        }
    }

    private Game ReadGame()
    {
        DateOnly? release = null;
        if (!string.IsNullOrWhiteSpace(ReleaseDate.Text))
        {
            if (!DateOnly.TryParseExact(ReleaseDate.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed))
            {
                Sections.SelectedIndex = 0;
                ReleaseDate.Focus();
                throw new ArgumentException("Enter a valid release date in YYYY-MM-DD format.");
            }
            release = parsed;
        }

        var manual = original.ManualFields.ToHashSet();
        var game = original with
        {
            Title = GameTitle.Text.Trim(), LaunchPath = TargetPath.Text, Arguments = Arguments.Text,
            WorkingDirectory = WorkingFolder.Text, RunAsAdmin = Administrator.IsChecked == true,
            Status = (GameStatus)Status.SelectedValue,
            Description = string.IsNullOrWhiteSpace(Description.Text) ? null : Description.Text.Trim(),
            ReleaseDate = release, Developers = Split(Developers.Text), Publishers = Split(Publishers.Text),
            Genres = Genres.ReadValues(), Tags = Tags.ReadValues(), ManualFields = manual
        };
        if (game.Title != original.Title) manual.Add(GameField.Title);
        if (game.Description != original.Description) manual.Add(GameField.Description);
        if (game.ReleaseDate != original.ReleaseDate) manual.Add(GameField.ReleaseDate);
        if (!game.Developers.SequenceEqual(original.Developers)) manual.Add(GameField.Developers);
        if (!game.Publishers.SequenceEqual(original.Publishers)) manual.Add(GameField.Publishers);
        if (!game.Genres.ToHashSet(LibraryQuery.LabelComparer).SetEquals(original.Genres)) manual.Add(GameField.Genres);
        foreach (var kind in changedArtwork)
        {
            manual.Add(kind switch
            {
                ArtworkKind.Cover => GameField.Cover,
                ArtworkKind.Hero => GameField.Hero,
                ArtworkKind.Logo => GameField.Logo,
                _ => GameField.Screenshots
            });
        }
        return game;
    }

    private static string[] Split(string text) => LibraryQuery.NormalizeLabels(text.Split(','));

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!EditorForm.IsEnabled && SavedGame is null)
            e.Cancel = true;
        base.OnClosing(e);
    }
}
