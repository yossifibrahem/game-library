using System.IO;
using System.Windows;
using Launcher.App.Services;
using Launcher.App.ViewModels;
using Launcher.App.Views;
using Launcher.Core.Data;
using Launcher.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Launcher.App;

public partial class App : Application
{
    private ServiceProvider? services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var databasePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CozyLauncher", "Library.db");
        services = new ServiceCollection()
            .AddSingleton(new LibraryStore(databasePath))
            .AddSingleton<IGameRepository>(provider => provider.GetRequiredService<LibraryStore>())
            .AddSingleton<ISettingsService>(provider => provider.GetRequiredService<LibraryStore>())
            .AddSingleton<IProcessStarter, WindowsProcessStarter>()
            .AddSingleton<IGameLaunchService, GameLaunchService>()
            .AddSingleton<GameFilePicker>()
            .AddSingleton<ThemeService>()
            .AddSingleton<LibraryViewModel>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
        try
        {
            await Task.Run(services.GetRequiredService<LibraryStore>().Initialize);
            await services.GetRequiredService<LibraryViewModel>().LoadAsync();
            MainWindow = services.GetRequiredService<MainWindow>();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow.Show();
        }
        catch (Exception exception)
        {
            MessageBox.Show($"Cozy Launcher couldn't open your library.\n\n{databasePath}\n\n{exception.Message}",
                "Cozy Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        services?.Dispose();
        base.OnExit(e);
    }
}
