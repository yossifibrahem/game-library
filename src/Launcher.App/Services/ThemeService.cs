using System.Windows;
using Launcher.Core.Models;
using Microsoft.Win32;

namespace Launcher.App.Services;

public sealed class ThemeService : IDisposable
{
    private readonly ResourceDictionary cream = Load("Cream");
    private readonly ResourceDictionary dusk = Load("Dusk");
    private LauncherTheme theme;

    public ThemeService() => SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;

    public void Apply(LauncherTheme selectedTheme)
    {
        theme = selectedTheme;
        var useDusk = theme == LauncherTheme.Dusk || (theme == LauncherTheme.FollowWindows
            && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0);
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var newTheme = useDusk ? dusk : cream;
        if (dictionaries[0] != newTheme)
            dictionaries[0] = newTheme;
    }

    private static ResourceDictionary Load(string name) => new()
    {
        Source = new Uri($"/CozyLauncher;component/Themes/{name}.xaml", UriKind.Relative)
    };

    private void OnWindowsPreferenceChanged(object sender, UserPreferenceChangedEventArgs args) =>
        Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (theme == LauncherTheme.FollowWindows)
                Apply(theme);
        }));

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
}
