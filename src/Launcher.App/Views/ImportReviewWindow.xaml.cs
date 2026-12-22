using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Launcher.Core.Models;
using Launcher.Core.Services;

namespace Launcher.App.Views;

public partial class ImportReviewWindow : Window
{
    private readonly ImportRow[] rows;
    public IReadOnlyList<Game> SelectedGames { get; private set; } = [];

    public ImportReviewWindow(IEnumerable<ImportCandidate> candidates)
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
        rows = candidates.Select(candidate => new ImportRow(candidate)).ToArray();
        foreach (var row in rows)
            row.PropertyChanged += (_, _) => UpdateCount();
        Entries.ItemsSource = rows;
        UpdateCount();
    }

    private void UpdateCount()
    {
        var count = rows.Count(row => row.Selected && row.CanImport);
        CountText.Text = $"{count} selected";
        ImportButton.IsEnabled = count > 0;
    }

    private void Import(object sender, RoutedEventArgs e)
    {
        SelectedGames = rows.Where(row => row.Selected && row.CanImport).Select(row => row.Candidate.Game!).ToArray();
        if (SelectedGames.Count > 0)
            DialogResult = true;
    }
}

public sealed partial class ImportRow(ImportCandidate candidate) : ObservableObject
{
    public ImportCandidate Candidate { get; } = candidate;
    public bool CanImport => Candidate.Game is not null;
    public string Title => Candidate.Game?.Title ?? System.IO.Path.GetFileName(Candidate.Source);
    public string Path => Candidate.Game?.LaunchPath ?? Candidate.Source;
    [ObservableProperty] private bool selected = candidate.Game is not null;
}
