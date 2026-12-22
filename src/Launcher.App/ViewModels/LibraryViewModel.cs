using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Launcher.App.Services;
using Launcher.App.Views;
using Launcher.Core.Data;
using Launcher.Core.Models;
using Launcher.Core.Services;

namespace Launcher.App.ViewModels;

public partial class LibraryViewModel(
    IGameRepository games, ISettingsService settings, IGameLaunchService launcher,
    GameFilePicker picker, ThemeService themes, ArtworkLibrary artwork) : ObservableObject
{
    private readonly List<GameRow> allGames = [];
    private bool loaded;
    private bool savingTheme;
    private bool updatingFilters;
    private int columns = 1;
    private Task preferenceSave = Task.CompletedTask;

    public IReadOnlyList<Choice<LauncherTheme>> ThemeOptions { get; } =
    [
        new("Follow Windows", LauncherTheme.FollowWindows), new("Cream", LauncherTheme.Cream), new("Dusk", LauncherTheme.Dusk)
    ];

    public IReadOnlyList<Choice<LibrarySort>> SortOptions { get; } =
    [
        new("Name", LibrarySort.Name), new("Last played", LibrarySort.LastPlayed), new("Date added", LibrarySort.DateAdded)
    ];

    public ObservableCollection<FilterOption> GenreFilters { get; } = [];
    public ObservableCollection<FilterOption> TagFilters { get; } = [];
    public ObservableCollection<FilterOption> StatusFilters { get; } = [];
    public IReadOnlyList<FilterOption> ActiveFilters => GenreFilters.Concat(TagFilters).Concat(StatusFilters)
        .Where(option => option.Selected).ToArray();

    [ObservableProperty] private LauncherTheme selectedTheme;
    [ObservableProperty] private GameRow? selection;
    [ObservableProperty] private GameRow? details;
    [ObservableProperty] private string notice = "";
    [ObservableProperty] private string search = "";
    [ObservableProperty] private LibrarySection section;
    [ObservableProperty] private LibraryViewMode viewMode;
    [ObservableProperty] private LibrarySort sort;
    [ObservableProperty] private bool descending;
    [ObservableProperty] private int coverWidth = 170;
    [ObservableProperty] private bool filtersOpen;
    [ObservableProperty] private bool isImporting;
    [ObservableProperty] private IReadOnlyList<GameRow> visibleGames = [];
    [ObservableProperty] private IReadOnlyList<GameRow[]> coverRows = [];

    public bool IsGrid => ViewMode == LibraryViewMode.Grid;
    public bool IsList => ViewMode == LibraryViewMode.List;
    public bool HasDetails => Details is not null;
    public bool IsLibrary => !HasDetails;
    public bool IsEmpty => VisibleGames.Count == 0;
    public bool IsAll => Section == LibrarySection.All;
    public bool IsFavorites => Section == LibrarySection.Favorites;
    public bool IsHiddenSection => Section == LibrarySection.Hidden;
    public string CountLabel => VisibleGames.Count == 1 ? "1 game" : $"{VisibleGames.Count} games";
    public string SortDirectionLabel => Descending ? "Descending" : "Ascending";
    public string EmptyTitle => Search.Length > 0 || ActiveFilters.Count > 0 ? "No games match."
        : Section switch
        {
            LibrarySection.Favorites => "No favorites yet.",
            LibrarySection.Hidden => "No hidden games.",
            _ => "Your shelf is empty."
        };
    public string EmptyHint => Search.Length > 0 || ActiveFilters.Count > 0 ? "Try another search or clear your filters."
        : Section switch
        {
            LibrarySection.Favorites => "Use the heart button to save a favorite.",
            LibrarySection.Hidden => "Games you hide will appear here.",
            _ => "Add a game or drop its file here."
        };

    public Task PendingPreferences => preferenceSave;

    public async Task LoadAsync()
    {
        var (savedGames, theme, preferences) = await Task.Run(() =>
            (games.ListGames(), settings.ReadTheme(), settings.ReadLibraryPreferences()));
        allGames.AddRange(savedGames.Select(game => new GameRow(game)));
        SelectedTheme = theme;
        themes.Apply(theme);
        ViewMode = preferences.View;
        Sort = preferences.Sort;
        Descending = preferences.Descending;
        CoverWidth = Math.Clamp(preferences.CoverWidth, LibraryPreferences.MinimumCoverWidth, LibraryPreferences.MaximumCoverWidth);
        foreach (var status in Enum.GetValues<GameStatus>())
            StatusFilters.Add(CreateOption(status.ToString(), "Status"));
        UpdateLabels();
        loaded = true;
        Refresh();
    }

    async partial void OnSelectedThemeChanged(LauncherTheme value)
    {
        if (!loaded)
            return;
        themes.Apply(value);
        if (savingTheme)
            return;
        savingTheme = true;
        try
        {
            LauncherTheme latest;
            do
            {
                latest = SelectedTheme;
                await Task.Run(() => settings.SaveTheme(latest));
            } while (latest != SelectedTheme);
        }
        catch (Exception exception)
        {
            Notice = $"Couldn't save the theme. {exception.Message}";
        }
        finally
        {
            savingTheme = false;
        }
    }

    public void UpdateColumns(int value)
    {
        if (columns == value)
            return;
        columns = value;
        Reflow();
    }

    partial void OnSearchChanged(string value) => Refresh();
    partial void OnDetailsChanged(GameRow? value)
    {
        OnPropertyChanged(nameof(HasDetails));
        OnPropertyChanged(nameof(IsLibrary));
    }
    partial void OnSelectionChanged(GameRow? oldValue, GameRow? newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        if (newValue is not null) newValue.IsCurrent = true;
    }
    partial void OnSectionChanged(LibrarySection value)
    {
        OnPropertyChanged(nameof(IsAll));
        OnPropertyChanged(nameof(IsFavorites));
        OnPropertyChanged(nameof(IsHiddenSection));
        Refresh();
    }
    partial void OnViewModeChanged(LibraryViewMode value)
    {
        OnPropertyChanged(nameof(IsGrid));
        OnPropertyChanged(nameof(IsList));
        SavePreferences();
    }
    partial void OnCoverWidthChanged(int value) => SavePreferences();
    partial void OnSortChanged(LibrarySort value)
    {
        if (loaded)
        {
            var defaultDirection = value != LibrarySort.Name;
            if (Descending != defaultDirection)
            {
                Descending = defaultDirection;
                return;
            }
        }
        Refresh();
        SavePreferences();
    }
    partial void OnDescendingChanged(bool value)
    {
        OnPropertyChanged(nameof(SortDirectionLabel));
        Refresh();
        SavePreferences();
    }

    private LibraryPreferences Preferences() => new(ViewMode, CoverWidth, Sort, Descending);

    private void SavePreferences()
    {
        if (loaded && preferenceSave.IsCompleted)
            preferenceSave = SavePreferencesAsync();
    }

    private async Task SavePreferencesAsync()
    {
        try
        {
            LibraryPreferences snapshot;
            do
            {
                snapshot = Preferences();
                await Task.Run(() => settings.SaveLibraryPreferences(snapshot));
            } while (snapshot != Preferences());
        }
        catch (Exception exception)
        {
            Notice = $"Couldn't save library preferences. {exception.Message}";
        }
    }

    private void Refresh()
    {
        if (!loaded)
            return;
        var filter = new LibraryFilter(Search, Section, SelectedLabels(GenreFilters), SelectedLabels(TagFilters),
            SelectedLabels(StatusFilters).Select(Enum.Parse<GameStatus>).ToArray());
        var selected = Selection;
        var matches = LibraryQuery.Apply(allGames, row => row.Game, filter, Preferences()).ToArray();
        if (!matches.SequenceEqual(VisibleGames))
            VisibleGames = matches;
        Selection = selected is not null && VisibleGames.Contains(selected) ? selected : null;
        Reflow();
        OnPropertyChanged(nameof(CountLabel));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(ActiveFilters));
    }

    private void Reflow()
    {
        var rows = VisibleGames.Chunk(columns).ToArray();
        if (rows.Length != CoverRows.Count || rows.Where((row, index) => !row.SequenceEqual(CoverRows[index])).Any())
            CoverRows = rows;
    }

    private static string[] SelectedLabels(IEnumerable<FilterOption> options) =>
        options.Where(option => option.Selected).Select(option => option.Label).ToArray();

    private FilterOption CreateOption(string label, string category)
    {
        var option = new FilterOption(label, category);
        option.PropertyChanged += (_, _) =>
        {
            if (!updatingFilters)
                Refresh();
        };
        return option;
    }

    private void UpdateLabels()
    {
        UpdateOptions(GenreFilters, allGames.SelectMany(row => row.Game.Genres), "Genre");
        UpdateOptions(TagFilters, allGames.SelectMany(row => row.Game.Tags), "Tag");
    }

    private void UpdateOptions(ObservableCollection<FilterOption> options, IEnumerable<string> values, string category)
    {
        var labels = LibraryQuery.NormalizeLabels(values).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var selected = options.Where(option => option.Selected).ToDictionary(option => option.Label, LibraryQuery.LabelComparer);
        labels.AddRange(selected.Keys.Except(labels, LibraryQuery.LabelComparer));
        options.Clear();
        foreach (var label in labels)
            options.Add(selected.TryGetValue(label, out var option) ? option : CreateOption(label, category));
    }

    [RelayCommand] private void ShowSection(LibrarySection value) => Section = value;
    [RelayCommand] private void SetView(LibraryViewMode value) => ViewMode = value;
    [RelayCommand] private void ToggleSort() => Descending = !Descending;
    [RelayCommand] private void ToggleFilters() => FiltersOpen = !FiltersOpen;
    [RelayCommand] private void RemoveFilter(FilterOption? option) { if (option is not null) option.Selected = false; }

    [RelayCommand]
    private void ClearFilters()
    {
        updatingFilters = true;
        foreach (var option in ActiveFilters)
            option.Selected = false;
        Search = "";
        updatingFilters = false;
        Refresh();
    }

    [RelayCommand]
    private void OpenDetails(GameRow? row)
    {
        if (row is null)
            return;
        Selection = row;
        Details = row;
    }

    [RelayCommand]
    private void BackToLibrary() => Details = null;

    [RelayCommand]
    private void AddGame()
    {
        try
        {
            if (picker.Pick(Owner) is { } file)
                AddWithEditor(GameImport.Create(file));
        }
        catch (Exception exception)
        {
            Notice = exception.Message;
        }
    }

    private void AddWithEditor(Game game)
    {
        if (EditInDialog(game, "Add game", adding: true) is not { } added)
            return;
        AddRows([added]);
        Notice = "";
    }

    private void AddRows(IEnumerable<Game> added)
    {
        var rows = added.Select(game => new GameRow(game)).ToArray();
        allGames.AddRange(rows);
        UpdateLabels();
        Refresh();
        if (rows.LastOrDefault() is { } row && VisibleGames.Contains(row))
            Selection = row;
    }

    public async Task ImportFilesAsync(string[] paths)
    {
        if (paths.Length == 0 || IsImporting)
            return;
        IsImporting = true;
        try
        {
            var snapshot = allGames.Select(row => row.Game).ToArray();
            var candidates = await Task.Run(() => GameImport.Review(paths, snapshot));
            if (candidates.Count == 1 && candidates[0].Game is { } game)
            {
                AddWithEditor(game);
                return;
            }
            var review = new ImportReviewWindow(candidates) { Owner = Owner };
            if (review.ShowDialog() != true)
                return;
            var (saved, errors) = await Task.Run(() =>
            {
                var imported = new List<Game>();
                var failures = new List<string>();
                foreach (var entry in review.SelectedGames)
                {
                    try
                    {
                        if (!File.Exists(entry.LaunchPath))
                            throw new FileNotFoundException("The file is missing.");
                        imported.Add(games.Save(entry));
                    }
                    catch (Exception exception)
                    {
                        failures.Add($"{entry.Title} — {exception.Message}");
                    }
                }
                return (imported, failures);
            });
            AddRows(saved);
            Notice = errors.Count == 0 ? $"Added {saved.Count} {(saved.Count == 1 ? "game" : "games")}."
                : $"Added {saved.Count}. {string.Join("  ", errors)}";
        }
        catch (Exception exception)
        {
            Notice = $"Couldn't import games. {exception.Message}";
        }
        finally
        {
            IsImporting = false;
        }
    }

    [RelayCommand]
    private void EditGame(GameRow? row)
    {
        if (row is null || row.IsBusy || row.IsUpdating)
            return;
        if (EditInDialog(row.Game, "Edit game") is { } saved)
        {
            row.Game = saved;
            UpdateLabels();
            Refresh();
            Notice = "";
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleFavoriteAsync(GameRow? row) => ChangeFlagsAsync(row, favorite: true);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleHiddenAsync(GameRow? row) => ChangeFlagsAsync(row, favorite: false);

    private async Task ChangeFlagsAsync(GameRow? row, bool favorite)
    {
        if (row is null || row.IsUpdating || row.IsRemoving)
            return;
        row.IsUpdating = true;
        try
        {
            var id = row.Game.Id;
            if (favorite)
            {
                var value = !row.Game.IsFavorite;
                await Task.Run(() => games.SetFavorite(id, value));
                row.Game = row.Game with { IsFavorite = value };
            }
            else
            {
                var value = !row.Game.IsHidden;
                await Task.Run(() => games.SetHidden(id, value));
                row.Game = row.Game with { IsHidden = value };
                if (ReferenceEquals(Details, row))
                    Details = null;
            }
            Refresh();
            Notice = "";
        }
        catch (Exception exception)
        {
            Notice = $"Couldn't update the game. {exception.Message}";
        }
        finally
        {
            row.IsUpdating = false;
        }
    }

    [RelayCommand]
    private async Task RemoveGameAsync(GameRow? row)
    {
        if (row is null || row.IsBusy || row.IsUpdating)
            return;
        var answer = MessageBox.Show(Owner, $"Remove “{row.Game.Title}” from your shelf? Its files will stay on your PC.",
            "Remove game", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
            return;
        row.IsRemoving = true;
        try
        {
            var game = row.Game;
            await Task.Run(() =>
            {
                games.Remove(game.Id);
                artwork.Delete(game.Id, game.Artwork);
            });
            if (ReferenceEquals(Details, row))
                Details = null;
            allGames.Remove(row);
            UpdateLabels();
            Refresh();
            Notice = "";
        }
        catch (Exception exception)
        {
            Notice = $"Couldn't remove the game. {exception.Message}";
        }
        finally
        {
            row.IsRemoving = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayAsync(GameRow? row)
    {
        if (row is null || row.IsBusy)
            return;
        row.IsStarting = true;
        var game = row.Game;
        Notice = "";
        try
        {
            var check = launcher.Check(game);
            if (check.Status == LaunchStatus.MissingFile)
            {
                var locate = new MissingGameWindow(game.Title, game.LaunchPath) { Owner = Owner };
                if (locate.ShowDialog() == true && picker.Pick(Owner) is { } file
                    && EditInDialog(game with { LaunchPath = file.Path }, "Locate game", locating: true) is { } relocated)
                {
                    row.Game = relocated;
                    Notice = $"Found {relocated.Title}. You can play it now.";
                }
                return;
            }
            if (check.Status != LaunchStatus.Ready)
            {
                Notice = check.Message ?? "Couldn't open the game.";
                return;
            }
            var isBatch = Path.GetExtension(game.LaunchPath).Equals(".bat", StringComparison.OrdinalIgnoreCase);
            if (isBatch && MessageBox.Show(Owner,
                    $"Run this batch file{(game.RunAsAdmin ? " as administrator" : "")}?\n\n{game.LaunchPath}",
                    "Confirm batch file", MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            var result = await Task.Run(() => launcher.Start(game, scriptConfirmed: isBatch));
            if (result.Completion is not { } completion)
            {
                if (result.Status == LaunchStatus.MissingFile)
                    Notice = "The game file moved before it could start. Press Play to locate it.";
                else if (result.Status is not LaunchStatus.Cancelled and not LaunchStatus.AlreadyRunning)
                    Notice = $"Couldn't launch {game.Title}. {result.Message}";
                return;
            }
            row.IsRunning = true;
            row.IsStarting = false;
            var played = DateTime.UtcNow;
            row.Game = row.Game with { LastPlayedUtc = played };
            if (Sort == LibrarySort.LastPlayed)
                Refresh();
            try
            {
                await Task.Run(() => games.MarkPlayed(game.Id, played));
            }
            catch (Exception exception)
            {
                Notice = $"The game started, but Last Played couldn't be saved. {exception.Message}";
            }
            await completion;
        }
        catch (Exception exception)
        {
            Notice = $"Couldn't finish the launch for {game.Title}. {exception.Message}";
        }
        finally
        {
            row.IsStarting = false;
            row.IsRunning = false;
        }
    }

    private Game? EditInDialog(Game game, string title, bool adding = false, bool locating = false)
    {
        var editor = new GameEditorWindow(game, title, games, picker, artwork,
            allGames.Select(row => row.Game), adding, locating) { Owner = Owner };
        return editor.ShowDialog() == true ? editor.SavedGame : null;
    }

    private static Window Owner => Application.Current.MainWindow;
}

public sealed record Choice<T>(string Label, T Value);

public sealed partial class FilterOption(string label, string category) : ObservableObject
{
    public string Label { get; } = label;
    public string ChipLabel => $"{category} · {Label}  ×";
    [ObservableProperty] private bool selected;
}

public sealed partial class GameRow(Game game) : ObservableObject
{
    private Game game = game;
    public Game Game
    {
        get => game;
        set
        {
            if (SetProperty(ref game, value))
                OnPropertyChanged(string.Empty);
        }
    }

    [ObservableProperty] private bool isCurrent;
    [ObservableProperty] private bool isUpdating;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanPlay), nameof(PlayLabel))]
    private bool isStarting;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanPlay), nameof(PlayLabel))]
    private bool isRunning;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanPlay), nameof(PlayLabel))]
    private bool isRemoving;

    public bool IsBusy => IsStarting || IsRunning || IsRemoving;
    public bool CanPlay => !IsBusy;
    public string PlayLabel => IsRemoving ? "Removing…" : IsStarting ? "Starting…" : IsRunning ? "Running" : "Play";
    public string LastPlayedLabel => Game.LastPlayedUtc is { } played ? $"Last played {played.ToLocalTime():MMM d, yyyy}" : "Never played";
    public string GenreLabel => string.Join(", ", Game.Genres);
    public string FavoriteGlyph => Game.IsFavorite ? "♥" : "♡";
    public string FavoriteLabel => Game.IsFavorite ? "Remove from favorites" : "Add to favorites";
    public string HiddenLabel => Game.IsHidden ? "Unhide game" : "Hide game";
    public string? Cover => ArtworkPath(ArtworkKind.Cover);
    public string? Hero => ArtworkPath(ArtworkKind.Hero);
    public string? Logo => ArtworkPath(ArtworkKind.Logo);
    public IReadOnlyList<ArtworkReference> Screenshots => Game.Artwork.Where(item => item.Kind == ArtworkKind.Screenshot).OrderBy(item => item.Position).ToArray();
    public IReadOnlyList<string> Labels => Game.Genres.Concat(Game.Tags).ToArray();
    public IReadOnlyList<MetadataLine> Metadata =>
        new MetadataLine[]
        {
            new("Released", Game.ReleaseDate?.ToString("MMM d, yyyy") ?? ""),
            new("Developers", string.Join(", ", Game.Developers)),
            new("Publishers", string.Join(", ", Game.Publishers)),
            new("Last played", Game.LastPlayedUtc?.ToLocalTime().ToString("MMM d, yyyy") ?? "Never")
        }.Where(line => line.Value.Length > 0).ToArray();
    public bool HasScreenshots => Screenshots.Count > 0;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Game.Description);

    private string? ArtworkPath(ArtworkKind kind) => Game.Artwork.FirstOrDefault(item => item.Kind == kind)?.RelativePath;
}

public sealed record MetadataLine(string Label, string Value);
