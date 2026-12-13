using System.IO;
using System.Windows;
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

    public Game? SavedGame { get; private set; }

    public GameEditorWindow(Game game, string title, IGameRepository repository, GameFilePicker picker)
    {
        original = game;
        this.repository = repository;
        this.picker = picker;
        InitializeComponent();
        Title = title;
        GameTitle.Text = game.Title;
        TargetPath.Text = game.LaunchPath;
        Arguments.Text = game.Arguments;
        WorkingFolder.Text = game.WorkingDirectory ?? "";
        Administrator.IsChecked = game.RunAsAdmin;
        Loaded += (_, _) => { GameTitle.Focus(); GameTitle.SelectAll(); };
    }

    private void BrowseTarget(object sender, RoutedEventArgs e)
    {
        try
        {
            if (picker.Pick(this) is not { } file)
                return;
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

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (!EditorForm.IsEnabled)
            return;
        ErrorText.Text = "";
        var game = original with
        {
            Title = GameTitle.Text,
            LaunchPath = TargetPath.Text,
            Arguments = Arguments.Text,
            WorkingDirectory = WorkingFolder.Text,
            RunAsAdmin = Administrator.IsChecked == true
        };
        try
        {
            if (!File.Exists(game.LaunchPath)
                && !string.Equals(game.LaunchPath, original.LaunchPath, StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("Choose an existing game file.");
            if (LaunchTarget.UsesStoreProtocol(game.Arguments))
                throw new ArgumentException("Store launcher protocols are unsupported.");
            EditorForm.IsEnabled = false;
            SavedGame = await Task.Run(() => repository.Save(game));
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

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!EditorForm.IsEnabled && SavedGame is null)
            e.Cancel = true;
        base.OnClosing(e);
    }
}
