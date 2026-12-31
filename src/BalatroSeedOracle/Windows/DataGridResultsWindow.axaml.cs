using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Json;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Windows
{
    /// <summary>A search's results in a window of their own, to sort, find seeds in, copy and export.</summary>
    public partial class DataGridResultsWindow : Window
    {
        /// <summary>The rows as shown: in the order they are sorted by, and only those found.</summary>
        private DataGridCollectionView _view = new(Array.Empty<ResultRow>());
        private string[] _labels = [];
        private int _total;

        /// <summary>The deck and stake the seeds were searched with.</summary>
        public (Motely.Enums.MotelyDeck Deck, Motely.Enums.MotelyStake Stake) SearchedWith { get; init; }

        public DataGridResultsWindow()
        {
            InitializeComponent();
            QuickSearchBox.TextChanged += (_, _) => Find(QuickSearchBox.Text);
            KeyDown += OnKeyDown;
        }

        /// <summary>The rows on screen, top to bottom.</summary>
        public IReadOnlyList<ResultRow> Shown => _view.Cast<ResultRow>().ToList();

        private List<ResultRow> Selected
        {
            get
            {
                var picked = ResultsGrid.SelectedItems.Cast<ResultRow>().ToHashSet();
                return _view.Cast<ResultRow>().Where(picked.Contains).ToList();
            }
        }

        public void LoadResults(
            IEnumerable<SearchResult> results,
            string? filterName = null,
            IReadOnlyList<string>? labels = null
        )
        {
            if (!string.IsNullOrWhiteSpace(filterName))
                Title = $"Search Results - {filterName}";

            var sorted = results.OrderByDescending(r => r.TotalScore).ToList();
            var sample = sorted.FirstOrDefault(r => r.Scores is { Length: > 0 });
            _labels = UniqueLabels(sample?.Scores?.Length ?? 0, labels is { Count: > 0 } ? labels : sample?.Labels);

            ResultsGrid.Columns.Clear();
            AddColumn("Rank", nameof(ResultRow.Rank), new DataGridLength(80));
            AddColumn("Seed", nameof(ResultRow.Seed), new DataGridLength(140));
            AddColumn("Total Score", nameof(ResultRow.TotalScore), new DataGridLength(130));
            // Wide enough for the clause's name, which is the header.
            for (var i = 0; i < _labels.Length; i++)
                AddColumn(_labels[i], $"{nameof(ResultRow.TallyScores)}[{i}]", DataGridLength.Auto);

            _total = sorted.Count;
            _view = new DataGridCollectionView(
                sorted.Select((r, i) => new ResultRow(i + 1, r.Seed, r.TotalScore, r.Scores ?? [])).ToList()
            );
            ResultsGrid.ItemsSource = _view;
            Find(QuickSearchBox.Text);
        }

        private void AddColumn(string header, string path, DataGridLength width) =>
            ResultsGrid.Columns.Add(
                new DataGridTextColumn
                {
                    Header = header,
                    Binding = new Binding(path),
                    Width = width,
                    MinWidth = 80,
                }
            );

        /// <summary>A name for every score column. Two clauses may share a label; the columns may not.</summary>
        private static string[] UniqueLabels(int count, IReadOnlyList<string>? labels)
        {
            var names = new List<string>(count);
            for (var i = 0; i < count; i++)
            {
                var label = labels is not null && i < labels.Count && !string.IsNullOrWhiteSpace(labels[i])
                    ? labels[i]
                    : $"Tally {i + 1}";
                var name = label;
                for (var n = 2; names.Contains(name); n++)
                    name = $"{label} ({n})";
                names.Add(name);
            }
            return [.. names];
        }

        private void Find(string? text)
        {
            var wanted = text?.Trim() ?? "";
            _view.Filter = wanted.Length == 0
                ? null
                : row => ((ResultRow)row).Seed.Contains(wanted, StringComparison.OrdinalIgnoreCase);
            StatusText.Text = wanted.Length == 0
                ? $"{_total:N0} results"
                : $"{_view.Count:N0} of {_total:N0} results";
        }

        /// <summary>The rows as text with a header line. Commas and quotes in a CSV cell are quoted.</summary>
        public string ToTable(IEnumerable<ResultRow> rows, char separator)
        {
            string Cell(string text) =>
                separator == ',' && text.IndexOfAny([',', '"', '\n']) >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;

            var lines = rows.Select(r => string.Join(separator, [$"{r.Rank}", r.Seed, $"{r.TotalScore}", .. r.TallyScores]))
                .Prepend(string.Join(separator, new[] { "Rank", "Seed", "Total Score" }.Concat(_labels).Select(Cell)));
            return string.Join(Environment.NewLine, lines) + Environment.NewLine;
        }

        /// <summary>The rows as JSON: each seed with its score and what every clause added to it.</summary>
        public string ToJson(IEnumerable<ResultRow> rows) =>
            JsonSerializer.Serialize(
                rows.Select(r => new ExportedResult
                    {
                        Seed = r.Seed,
                        Score = r.TotalScore,
                        Tallies = _labels.Zip(r.TallyScores).ToDictionary(p => p.First, p => p.Second),
                    })
                    .ToList(),
                BsoJsonSerializerContext.Default.ListExportedResult
            );

        private async void OnExportCsv(object? sender, RoutedEventArgs e) =>
            await SaveAsync("CSV", "csv", ToTable(Shown, ','));

        private async void OnExportJson(object? sender, RoutedEventArgs e) =>
            await SaveAsync("JSON", "json", ToJson(Shown));

        private async void OnExportWordList(object? sender, RoutedEventArgs e) =>
            await SaveAsync("Word list", "txt", string.Concat(Shown.Select(r => r.Seed + Environment.NewLine)));

        private async Task SaveAsync(string kind, string extension, string text)
        {
            try
            {
                var file = await StorageProvider.SaveFilePickerAsync(
                    new FilePickerSaveOptions
                    {
                        Title = "Export results",
                        DefaultExtension = extension,
                        SuggestedFileName = "results",
                        FileTypeChoices = [new FilePickerFileType(kind) { Patterns = [$"*.{extension}"] }],
                    }
                );
                if (file is null)
                    return;

                await using (var stream = await file.OpenWriteAsync())
                await using (var writer = new StreamWriter(stream))
                    await writer.WriteAsync(text);
                StatusText.Text = $"Saved {file.Name}";
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("DataGridResultsWindow", $"Export failed: {ex}");
                StatusText.Text = $"Not saved: {ex.Message}";
            }
        }

        private async void OnCopySeed(object? sender, RoutedEventArgs e) =>
            await CopyAsync(string.Join(Environment.NewLine, Selected.Select(r => r.Seed)));

        private async void OnCopyRows(object? sender, RoutedEventArgs e) => await CopyAsync(ToTable(Selected, '\t'));

        private async void OnCopyJson(object? sender, RoutedEventArgs e) => await CopyAsync(ToJson(Selected));

        private async Task CopyAsync(string text)
        {
            var count = ResultsGrid.SelectedItems.Count;
            if (count == 0 || Clipboard is null)
            {
                StatusText.Text = "Select the rows to copy first";
                return;
            }

            try
            {
                await Clipboard.SetTextAsync(text);
                StatusText.Text = count == 1 ? "Copied 1 row" : $"Copied {count:N0} rows";
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("DataGridResultsWindow", $"Copy failed: {ex}");
                StatusText.Text = $"Not copied: {ex.Message}";
            }
        }

        private void OnAnalyze(object? sender, RoutedEventArgs e)
        {
            if (ResultsGrid.SelectedItem is not ResultRow row)
            {
                StatusText.Text = "Select a seed to analyze first";
                return;
            }
            if (App.GetService<Views.BalatroMainMenu>() is not { } menu)
                return;

            // The rows as shown, so Left/Right in the analyzer follow them.
            menu.ShowAnalyzerForSeed(row.Seed, SearchedWith, Shown.Select(r => r.Seed).ToList());
            // The analyzer opens in the main window, which is behind this one or minimized.
            if (GetTopLevel(menu) is not Window main)
                return;
            if (main.WindowState == WindowState.Minimized)
                main.WindowState = WindowState.Normal;
            main.Activate();
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
                QuickSearchBox.Focus();
            else if (e.Key == Key.F11)
                WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
            else if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
                WindowState = WindowState.Normal;
            else
                return;
            e.Handled = true;
        }
    }

    /// <summary>One line of the results table.</summary>
    public sealed record ResultRow(int Rank, string Seed, int TotalScore, int[] TallyScores);
}
