using BalatroSeedOracle.ViewModels;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The filter picker: what a filter's preview shows, and where the list lands after a delete or rename.</summary>
public sealed class FilterBrowserTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("bso-browser").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Write(string file, string body, int ageInDays = 0)
    {
        var path = Path.Combine(_dir, file);
        File.WriteAllText(path, body);
        File.SetLastWriteTime(path, DateTime.Now.AddDays(-1 - ageInDays));
        return path;
    }

    private static string Filter(string name) => $"name: {name}\nmust:\n  - joker: Blueprint\n";

    private FilterSelectionModalViewModel Open() =>
        new(new PaginatedFilterBrowserViewModel(listFilters: () => Directory.GetFiles(_dir)));

    [Theory]
    [InlineData("joker: Blueprint", "Blueprint", 1)]
    [InlineData("commonJoker: Joker", "Joker", 1)]
    [InlineData("uncommonJoker: Hack", "Hack", 1)]
    [InlineData("rareJoker: any", "Any Rare Joker", 1)]
    [InlineData("legendaryJoker: Perkeo", "Perkeo", 1)]
    [InlineData("jokers: [Blueprint, Brainstorm]", "Blueprint or Brainstorm", 2)]
    [InlineData("tarotCard: TheFool", "The Fool", 1)]
    [InlineData("planetCard: Pluto", "Pluto", 1)]
    [InlineData("spectralCard: Ankh", "Ankh", 1)]
    [InlineData("voucher: Telescope", "Telescope", 1)]
    [InlineData("tag: NegativeTag", "Negative Tag", 1)]
    [InlineData("smallBlindTag: NegativeTag", "Negative Tag on the small blind", 1)]
    [InlineData("boss: TheEye", "The Eye", 1)]
    [InlineData("standardCard: AceOfSpades", "Ace of Spades", 1)]
    [InlineData("standardCard:\n      suit: Hearts\n      seal: Red\n      enhancement: Glass", "Red Seal Glass Hearts card", 0)]
    [InlineData("luckyMoney: 1", "Lucky Money", 0)]
    [InlineData("erraticRank: Ace", "Ace in the Erratic Deck", 0)]
    public void The_preview_shows_every_kind_of_item(string clause, string text, int cards)
    {
        Write("one.yaml", $"name: One\nmust:\n  - {clause}\n");

        var filter = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem;

        Assert.Null(filter.LoadError);
        Assert.Equal(text, Assert.Single(filter.Must.Items).ToString());
        Assert.Equal(cards, filter.Must.Cards.Count);
    }

    [Fact]
    public void Deleting_the_only_filter_on_the_last_page_shows_the_page_before()
    {
        for (int i = 0; i < 11; i++)
            Write($"f{i:00}.yaml", Filter($"F{i:00}"), ageInDays: i);
        var vm = Open();
        vm.FilterList.NextPageCommand.Execute(null);
        vm.FilterList.SelectFilterCommand.Execute(Assert.Single(vm.FilterList.CurrentPageFilters));

        vm.ConfirmDelete();

        Assert.Equal(10, vm.FilterList.CurrentPageFilters.Count);
        Assert.Equal("Page 1/1", vm.FilterList.PageIndicatorText);
        Assert.NotNull(vm.SelectedFilter);
    }

    [Theory]
    [InlineData(".yaml")]
    [InlineData(".yml")]
    [InlineData(".jaml")]
    public void Renaming_keeps_the_filter_selected_and_in_view(string extension)
    {
        for (int i = 0; i < 11; i++)
            Write($"f{i:00}.yaml", Filter($"F{i:00}"), ageInDays: i);
        var path = Write("old" + extension, Filter("Old"), ageInDays: 50);
        var vm = Open();
        vm.FilterList.NextPageCommand.Execute(null);
        vm.FilterList.SelectFilterCommand.Execute(vm.FilterList.CurrentPageFilters.Last());

        vm.ConfirmRename("Brand New");

        Assert.Contains("Brand New", File.ReadAllText(path));
        Assert.Equal("Brand New", vm.SelectedFilter?.Name);
        Assert.Equal("Brand New", Assert.Single(vm.FilterList.CurrentPageFilters, f => f.IsSelected).DisplayText);
    }

    [Fact]
    public void An_empty_folder_is_page_one_of_one() =>
        Assert.Equal("Page 1/1", Open().FilterList.PageIndicatorText);

    [Fact]
    public void Scores_and_the_cutoff_are_the_filters_own()
    {
        Write("one.yaml", "name: One\ncutoff: 7\nshould:\n  - joker: Blueprint\n    score: 5\n");

        var filter = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem;

        Assert.Null(filter.LoadError);
        Assert.Equal(7, filter.Cutoff);
        Assert.Equal(5, Assert.Single(filter.Should.Items).Score);
    }
}
