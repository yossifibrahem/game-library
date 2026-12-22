using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Launcher.App.Controls;
using Launcher.Core.Models;

namespace Launcher.App.Views;

public partial class GameDetailsView : UserControl
{
    public GameDetailsView() => InitializeComponent();

    public void FocusBack()
    {
        DetailsScroll.ScrollToTop();
        Back.Focus();
    }

    private void ShowScreenshot(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ArtworkReference reference })
            return;
        var owner = Window.GetWindow(this);
        var area = SystemParameters.WorkArea;
        var grid = new Grid { Margin = new Thickness(12) };
        grid.Children.Add(new TextBlock
        {
            Text = "Screenshot unavailable", HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        grid.Children.Add(new ArtworkImage { ArtworkPath = reference.RelativePath, DecodeSize = 1800, Stretch = Stretch.Uniform });
        var close = new Button
        {
            Content = "Close", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        grid.Children.Add(close);
        var window = new Window
        {
            Owner = owner, Title = "Screenshot", ShowInTaskbar = false, Content = grid,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Min(area.Width - 25, 970), Height = Math.Min(area.Height - 35, 650),
            Style = (Style)FindResource("AppWindow")
        };
        window.Loaded += (_, _) => close.Focus();
        window.ShowDialog();
    }
}
