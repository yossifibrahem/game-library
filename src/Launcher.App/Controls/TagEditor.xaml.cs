using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Launcher.Core.Services;

namespace Launcher.App.Controls;

public partial class TagEditor : UserControl
{
    private readonly ObservableCollection<string> values = [];
    private string[] known = [];

    public TagEditor()
    {
        InitializeComponent();
        Chips.ItemsSource = values;
    }

    public void Initialize(IEnumerable<string> current, IEnumerable<string> all)
    {
        known = LibraryQuery.NormalizeLabels(all).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        foreach (var value in current)
            values.Add(value);
    }

    public string[] ReadValues() => LibraryQuery.NormalizeLabels(values.Concat([Entry.Text]));

    private void Add(object sender, RoutedEventArgs e) => AddValue(Entry.Text);
    private void UseSuggestion(object sender, RoutedEventArgs e) => AddValue((string)((Button)sender).Tag);
    private void Remove(object sender, RoutedEventArgs e)
    {
        values.Remove((string)((Button)sender).Tag);
        UpdateSuggestions();
        Entry.Focus();
    }

    private void EntryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(Entry.Text))
        {
            e.Handled = true;
            AddValue(Entry.Text);
        }
    }

    private void AddValue(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length > 0 && !values.Contains(trimmed, LibraryQuery.LabelComparer))
            values.Add(known.FirstOrDefault(option => LibraryQuery.LabelComparer.Equals(option, trimmed)) ?? trimmed);
        Entry.Clear();
        Entry.Focus();
    }

    private void EntryChanged(object sender, TextChangedEventArgs e) => UpdateSuggestions();

    private void UpdateSuggestions()
    {
        if (Suggestions is null)
            return;
        var search = Entry.Text.Trim();
        Suggestions.ItemsSource = search.Length == 0 ? [] : known.Where(option =>
            option.Contains(search, StringComparison.OrdinalIgnoreCase) && !values.Contains(option, LibraryQuery.LabelComparer))
            .Take(5).ToArray();
    }
}
