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
    [InlineData("joker: Blueprint", "Jokers", "Blueprint")]
    [InlineData("commonJoker: Joker", "Jokers", "Joker")]
    [InlineData("uncommonJoker: Hack", "Jokers", "Hack")]
    [InlineData("rareJoker: Blueprint", "Jokers", "Blueprint")]
    [InlineData("legendaryJoker: Perkeo", "Jokers", "Perkeo")]
    [InlineData("tarotCard: TheFool", "Consumables", "TheFool")]
    [InlineData("planetCard: Pluto", "Consumables", "Pluto")]
    [InlineData("spectralCard: Ankh", "Consumables", "Ankh")]
    [InlineData("voucher: Telescope", "Vouchers", "Telescope")]
    [InlineData("tag: NegativeTag", "Tags", "NegativeTag")]
    [InlineData("smallBlindTag: NegativeTag", "Tags", "NegativeTag")]
    [InlineData("boss: TheEye", "Bosses", "TheEye")]
    public void The_preview_shows_every_kind_of_item(string clause, string group, string item)
    {
        Write("one.yaml", $"name: One\nmust:\n  - {clause}\n");

        var filter = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem;

        Assert.Null(filter.LoadError);
        var items = (List<Models.ItemConfig>)typeof(FilterItemCollections).GetProperty(group)!.GetValue(filter.Must)!;
        Assert.Equal(item, Assert.Single(items).ItemName);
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
    public void The_card_fan_shows_one_card_for_each_name_in_a_clause()
    {
        Write("one.yaml", "name: One\nmust:\n  - jokers: [Blueprint, Brainstorm]\n");

        var filter = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem;

        Assert.Null(filter.LoadError);
        Assert.Equal(["Blueprint", "Brainstorm"], filter.Must.AllItems.Select(i => i.ItemName));
    }
}
