using System.ComponentModel;
using System.Text.Json;
using Avalonia.Collections;
using Avalonia.Controls;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Windows;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The results window: what it shows is what it copies and exports.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class ResultsWindowTests(HeadlessAvaloniaFixture avalonia)
{
    private static SearchResult Result(string seed, params int[] scores) =>
        new() { Seed = seed, TotalScore = scores.Sum(), Scores = scores, Labels = ["Blueprint, early", "Perkeo", "Perkeo"] };

    private void WithWindow(Action<DataGridResultsWindow> check) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var window = new DataGridResultsWindow();
            try
            {
                window.LoadResults([Result("AAA", 1, 2, 3), Result("BBB", 4, 5, 6), Result("ABC", 0, 1, 0)], "Test");
                check(window);
            }
            finally
            {
                window.Close();
            }
            return true;
        });

    [Fact]
    public void Json_HasEverySeedItsScoreAndEveryClause() =>
        WithWindow(window =>
        {
            using var json = JsonDocument.Parse(window.ToJson(window.Shown));

            Assert.Equal(3, json.RootElement.GetArrayLength());
            var best = json.RootElement[0];
            Assert.Equal("BBB", best.GetProperty("seed").GetString());
            Assert.Equal(15, best.GetProperty("score").GetInt32());
            var tallies = best.GetProperty("tallies");
            Assert.Equal(4, tallies.GetProperty("Blueprint, early").GetInt32());
            Assert.Equal(5, tallies.GetProperty("Perkeo").GetInt32());
            Assert.Equal(6, tallies.GetProperty("Perkeo (2)").GetInt32());
        });

    [Fact]
    public void Csv_NamesEveryColumn() =>
        WithWindow(window =>
        {
            var lines = window.ToTable(window.Shown, ',').Split(Environment.NewLine);

            Assert.Equal("Rank,Seed,Total Score,\"Blueprint, early\",Perkeo,Perkeo (2)", lines[0]);
            Assert.Equal("1,BBB,15,4,5,6", lines[1]);
        });

    [Fact]
    public void RowsReadFromAFile_GetTheirNamesFromTheSearch() =>
        WithWindow(window =>
        {
            window.LoadResults([new SearchResult { Seed = "AAA", TotalScore = 3, Scores = [3] }], null, ["Blueprint"]);
            Assert.StartsWith("Rank,Seed,Total Score,Blueprint" + Environment.NewLine, window.ToTable(window.Shown, ','));
        });

    [Fact]
    public void FindingAndSorting_DecideWhatIsExported() =>
        WithWindow(window =>
        {
            window.FindControl<TextBox>("QuickSearchBox")!.Text = "a";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(["AAA", "ABC"], window.Shown.Select(r => r.Seed));
            Assert.Equal("2 of 3 results", window.FindControl<SelectableTextBlock>("StatusText")!.Text);

            var view = (DataGridCollectionView)window.FindControl<DataGrid>("ResultsGrid")!.ItemsSource;
            view.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(ResultRow.TotalScore), ListSortDirection.Ascending));
            Assert.Equal(["ABC", "AAA"], window.Shown.Select(r => r.Seed));
        });
}
