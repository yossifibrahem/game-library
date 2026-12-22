using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Launcher.App.ViewModels;

namespace Launcher.App.Views;

public partial class MainWindow : Window
{
    private readonly LibraryViewModel library;
    private int columns = 1;
    private bool waitingToClose;

    private static readonly DependencyPropertyKey CoverHeightPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(CoverHeight), typeof(double), typeof(MainWindow), new PropertyMetadata(230d));
    public static readonly DependencyProperty CoverHeightProperty = CoverHeightPropertyKey.DependencyProperty;
    public double CoverHeight => (double)GetValue(CoverHeightProperty);

    private static readonly DependencyPropertyKey WideLayoutPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(WideLayout), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));
    public static readonly DependencyProperty WideLayoutProperty = WideLayoutPropertyKey.DependencyProperty;
    public bool WideLayout => (bool)GetValue(WideLayoutProperty);

    public MainWindow(LibraryViewModel library)
    {
        this.library = library;
        InitializeComponent();
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, workArea.Width);
        Height = Math.Min(Height, workArea.Height);
        DataContext = library;
        library.PropertyChanged += LibraryChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        library.PropertyChanged -= LibraryChanged;
        base.OnClosed(e);
    }

    private void LibraryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.CoverWidth))
            LayoutShelf();
        if (e.PropertyName == nameof(LibraryViewModel.HasDetails))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (library.HasDetails)
                    DetailsPage.FocusBack();
                else if (library.Selection is { } selected)
                    FocusGame(selected);
                else
                    SearchBox.Focus();
            });
        }
        if (e.PropertyName == nameof(LibraryViewModel.ViewMode) && library.Selection is { } row)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ScrollToGame(row));
        }
    }

    private void ShelfSizeChanged(object sender, SizeChangedEventArgs e) => LayoutShelf();

    private void LayoutShelf()
    {
        SetValue(CoverHeightPropertyKey, Math.Max(60, (library.CoverWidth - 16) * 1.5));
        SetValue(WideLayoutPropertyKey, ShelfArea.ActualWidth >= 700);
        columns = Math.Max(1, (int)((ShelfArea.ActualWidth - SystemParameters.VerticalScrollBarWidth)
            / (library.CoverWidth + 12)));
        library.UpdateColumns(columns);
    }

    private async void ClosingWindow(object? sender, CancelEventArgs e)
    {
        if (library.PendingPreferences.IsCompleted)
            return;
        e.Cancel = true;
        if (waitingToClose)
            return;
        waitingToClose = true;
        await library.PendingPreferences;
        Close();
    }

    private void CardMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: GameRow row } card
            || e.OriginalSource is not DependencyObject source || IsInsideButton(source, card))
            return;
        library.Selection = row;
        card.Focus();
        e.Handled = true;
        if (e.ClickCount == 2)
            library.PlayCommand.Execute(row);
    }

    private void CardFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Border { DataContext: GameRow row })
            library.Selection = row;
    }

    private void ListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject source
            && !IsInsideButton(source, sender) && sender is ListBoxItem { DataContext: GameRow row })
        {
            e.Handled = true;
            library.PlayCommand.Execute(row);
        }
    }

    private void ShelfKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source || IsInsideButton(source, ShelfArea))
            return;
        var focusedGame = source.DataContext as GameRow ?? library.Selection;
        if (e.Key == Key.Enter && focusedGame is not null)
        {
            library.PlayCommand.Execute(focusedGame);
            e.Handled = true;
            return;
        }
        if (focusedGame is null || !library.IsGrid)
            return;
        var step = e.Key switch
        {
            Key.Left => -1, Key.Right => 1, Key.Up => -columns, Key.Down => columns, _ => 0
        };
        if (step == 0)
            return;
        var index = Array.IndexOf(library.VisibleGames.ToArray(), focusedGame);
        if (index < 0)
            return;
        var next = Math.Clamp(index + step, 0, library.VisibleGames.Count - 1);
        if (next != index)
            FocusGame(library.VisibleGames[next]);
        e.Handled = true;
    }

    private object? ScrollToGame(GameRow game)
    {
        if (!library.VisibleGames.Contains(game))
            return null;
        if (library.IsList)
        {
            ListShelf.ScrollIntoView(game);
            return game;
        }
        var row = library.CoverRows.FirstOrDefault(row => row.Contains(game));
        if (row is not null)
            GridShelf.ScrollIntoView(row);
        return row;
    }

    private void FocusGame(GameRow game)
    {
        var item = ScrollToGame(game);
        if (item is null)
            return;
        library.Selection = game;
        var shelf = library.IsList ? ListShelf : GridShelf;
        shelf.UpdateLayout();
        if (shelf.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem container)
            return;
        if (library.IsList)
            container.Focus();
        else
            FindCard(container, game)?.Focus();
    }

    private static Border? FindCard(DependencyObject element, GameRow game)
    {
        if (element is Border { Focusable: true } card && ReferenceEquals(card.DataContext, game))
            return card;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
        {
            if (FindCard(VisualTreeHelper.GetChild(element, index), game) is { } child)
                return child;
        }
        return null;
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && library.HasDetails)
        {
            library.BackToLibraryCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && library.IsLibrary)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    private void DragOverWindow(object sender, DragEventArgs e)
    {
        var paths = DraggedFiles(e.Data);
        var canReview = paths.Length > 0 && !library.IsImporting;
        DropHint.Text = paths.Any(IsSupportedDrop) ? "Drop to add games" : "Choose an .exe, .lnk or .bat game file";
        DropOverlay.Visibility = canReview ? Visibility.Visible : Visibility.Collapsed;
        e.Effects = canReview ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void LeaveWindow(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void DropOnWindow(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        e.Handled = true;
        var paths = DraggedFiles(e.Data);
        await library.ImportFilesAsync(paths);
    }

    private static string[] DraggedFiles(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] paths ? paths : [];

    private static bool IsSupportedDrop(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".bat";

    private static bool IsInsideButton(DependencyObject source, object boundary)
    {
        for (var current = source; current is not null && current != boundary;)
        {
            if (current is ButtonBase)
                return true;
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }
}
