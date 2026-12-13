using System.Windows;

namespace Launcher.App.Views;

public partial class MissingGameWindow : Window
{
    public MissingGameWindow(string title, string path)
    {
        InitializeComponent();
        Detail.Text = $"Cozy Launcher couldn't find the file for {title}.";
        MissingPath.Text = path;
    }

    private void Locate(object sender, RoutedEventArgs e) => DialogResult = true;
}
