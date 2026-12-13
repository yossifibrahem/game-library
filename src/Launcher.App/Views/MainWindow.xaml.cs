using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Launcher.App.ViewModels;

namespace Launcher.App.Views;

public partial class MainWindow : Window
{
    private readonly LibraryViewModel library;

    public MainWindow(LibraryViewModel library)
    {
        this.library = library;
        InitializeComponent();
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, workArea.Width);
        Height = Math.Min(Height, workArea.Height);
        DataContext = library;
    }

    private void GameDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source)
            return;
        if (!IsInsideButton(source, sender) && sender is ListBoxItem { DataContext: GameRow row })
        {
            e.Handled = true;
            library.PlayCommand.Execute(row);
        }
    }

    private void GameEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.OriginalSource is DependencyObject source && !IsInsideButton(source, sender)
            && library.Selection is { } row)
        {
            e.Handled = true;
            library.PlayCommand.Execute(row);
        }
    }

    private static bool IsInsideButton(DependencyObject source, object boundary)
    {
        for (var current = source; current is not null && current != boundary; current = GetParent(current))
        {
            if (current is ButtonBase)
                return true;
        }
        return false;
    }

    private static DependencyObject? GetParent(DependencyObject child) =>
        child is Visual ? VisualTreeHelper.GetParent(child) : LogicalTreeHelper.GetParent(child);
}
