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
    GameFilePicker picker, ThemeService themes) : ObservableObject
{
    public ObservableCollection<GameRow> Games { get; } = [];

    public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
    [
        new("Follow Windows", LauncherTheme.FollowWindows),
        new("Cream", LauncherTheme.Cream),
        new("Dusk", LauncherTheme.Dusk)
    ];

    [ObservableProperty]
    private LauncherTheme selectedTheme;
    [ObservableProperty]
    private GameRow? selection;
    [ObservableProperty]
    private string notice = "";

    private bool savingTheme;
    private bool loaded;
    public bool HasGames => Games.Count > 0;

    public async Task LoadAsync()
    {
        var (savedGames, theme) = await Task.Run(() => (games.ListGames(), settings.ReadTheme()));
        foreach (var game in savedGames)
            Games.Add(new(game));
        SelectedTheme = theme;
        themes.Apply(theme);
        loaded = true;
        OnPropertyChanged(nameof(HasGames));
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
            var latest = value;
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

    [RelayCommand]
    private void AddGame()
    {
        try
        {
            var file = picker.Pick(Owner);
            if (file is null)
                return;
            var game = new Game
            {
                Title = LaunchTarget.SuggestTitle(file.Path),
                LaunchPath = file.Path,
                Arguments = file.Arguments,
                WorkingDirectory = file.WorkingDirectory
            };
            if (EditInDialog(game, "Add game") is { } added)
            {
                var row = new GameRow(added);
                Games.Add(row);
                Selection = row;
                OnPropertyChanged(nameof(HasGames));
                Notice = "";
            }
        }
        catch (Exception exception)
        {
            Notice = exception.Message;
        }
    }

    [RelayCommand]
    private void EditGame(GameRow? row)
    {
        if (row is null || row.IsBusy)
            return;
        if (EditInDialog(row.Game, "Edit game") is { } saved)
        {
            row.Game = saved;
            Notice = "";
        }
    }

    [RelayCommand]
    private async Task RemoveGameAsync(GameRow? row)
    {
        if (row is null || row.IsBusy)
            return;
        var answer = MessageBox.Show(Owner, $"Remove “{row.Game.Title}” from your shelf? Its files will stay on your PC.",
            "Remove game", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
            return;
        row.IsRemoving = true;
        try
        {
            await Task.Run(() => games.Remove(row.Game.Id));
            Games.Remove(row);
            OnPropertyChanged(nameof(HasGames));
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
                    && EditInDialog(game with { LaunchPath = file.Path }, "Locate game") is { } relocated)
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

    private Game? EditInDialog(Game game, string title)
    {
        var editor = new GameEditorWindow(game, title, games, picker) { Owner = Owner };
        return editor.ShowDialog() == true ? editor.SavedGame : null;
    }

    private static Window Owner => Application.Current.MainWindow;
}

public sealed record ThemeOption(string Label, LauncherTheme Value);

public partial class GameRow(Game game) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastPlayedLabel))]
    private Game game = game;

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
    public string PlayLabel => IsRemoving ? "Removing…" : IsStarting ? "Starting…" : IsRunning ? "Playing" : "Play";
    public string LastPlayedLabel => Game.LastPlayedUtc is { } lastPlayed
        ? $"Last played {lastPlayed.ToLocalTime():MMM d, yyyy}"
        : "Never played";
}
