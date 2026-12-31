using BalatroSeedOracle.ViewModels;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The filter picker: what a filter's preview shows, and where the list lands after a delete or rename.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class FilterBrowserTests(HeadlessAvaloniaFixture avalonia) : IDisposable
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
        avalonia.Run(() =>
        {
            Write("one.yaml", $"name: One\nmust:\n  - {clause}\n");

            var filter = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem;

            Assert.Null(filter.LoadError);
            Assert.Equal(text, Assert.Single(filter.Must.Items).ToString());
            Assert.Equal(cards, filter.Must.Cards.Count);

            return 0;
        });
    }

    [Fact]
    public void The_preview_draws_what_is_asked_of_a_card()
    {
        avalonia.Run(() =>
        {
            Write("one.yaml", "name: One\nmust:\n  - joker: Blueprint\n    edition: Negative\n    stickers: [Eternal]\n  - legendaryJoker: Perkeo\n    edition: Foil\n");

            var cards = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem.Must.Cards;

            Assert.Same(Services.SpriteService.Instance.GetJokerImage("Blueprint", "negative"), cards[0].ItemImage);
            Assert.NotNull(cards[0].EternalStickerImage);
            Assert.Contains("Negative", cards[0].DisplayName);
            Assert.NotNull(cards[1].EditionImage);
            Assert.Null(cards[1].EternalStickerImage);
            Assert.NotNull(cards[1].ItemImage);

            return 0;
        });
    }

    [Fact]
    public void Deleting_the_only_filter_on_the_last_page_shows_the_page_before()
    {
        avalonia.Run(() =>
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

            return 0;
        });
    }

    [Theory]
    [InlineData(".yaml")]
    [InlineData(".yml")]
    [InlineData(".jaml")]
    public void Renaming_keeps_the_filter_selected_and_in_view(string extension)
    {
        avalonia.Run(() =>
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

            return 0;
        });
    }

    [Theory]
    [InlineData("# mine\nname: Old  # for now\nmust:\n  # the good one\n  - joker: Blueprint\n", "# mine\nname: New\nmust:\n  # the good one\n  - joker: Blueprint\n")]
    [InlineData("# no name yet\r\n\r\nmust:\r\n  - joker: Blueprint # yes\r\n", "# no name yet\r\n\r\nname: New\r\nmust:\r\n  - joker: Blueprint # yes\r\n")]
    public void Renaming_changes_the_name_and_nothing_else(string before, string after)
    {
        avalonia.Run(() =>
        {
            var path = Write("mine.yaml", before);
            var vm = Open();
            vm.FilterList.SelectFilterCommand.Execute(Assert.Single(vm.FilterList.CurrentPageFilters));

            Assert.Null(vm.ConfirmRename("New"));

            Assert.Equal(after.ReplaceLineEndings("\n"), File.ReadAllText(path).ReplaceLineEndings("\n"));

            return 0;
        });
    }

    [Theory]
    [InlineData("Yes: \"no\" # 1", "name: Old\nmust:\n  - joker: Blueprint\n")]
    [InlineData("007", "name: Old\nmust:\n  - joker: Blueprint\n")]
    [InlineData("$1 'x'", "name: |\n  Over\n  lines\nmust:\n  - joker: Blueprint\n")]
    public void Any_name_can_be_given_to_any_filter(string name, string text)
    {
        avalonia.Run(() =>
        {
            var path = Write("mine.yaml", text);
            var vm = Open();
            vm.FilterList.SelectFilterCommand.Execute(Assert.Single(vm.FilterList.CurrentPageFilters));

            Assert.Null(vm.ConfirmRename(name));

            var config = Services.FilterFiles.Load(path, out var error);
            Assert.True(config is not null, error);
            Assert.Equal(name, config.Name);
            Assert.Single(config.Must);

            return 0;
        });
    }

    [Fact]
    public void A_deleted_filter_leaves_a_copy()
    {
        avalonia.Run(() =>
        {
            var text = Filter("Mine") + "# a note\n";
            Write("mine.yaml", text);
            var vm = Open();
            vm.FilterList.SelectFilterCommand.Execute(Assert.Single(vm.FilterList.CurrentPageFilters));

            Assert.Null(vm.ConfirmDelete());

            Assert.Empty(Directory.GetFiles(_dir));
            Assert.Equal(text, File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(_dir, ".history")))));

            return 0;
        });
    }

    [Fact]
    public void A_filter_that_cannot_be_deleted_stays_and_says_so()
    {
        if (!OperatingSystem.IsWindows())
            return; // only Windows refuses to delete a file that is open

        avalonia.Run(() =>
        {
            var path = Write("held.yaml", Filter("Held"));
            var vm = Open();
            vm.FilterList.SelectFilterCommand.Execute(Assert.Single(vm.FilterList.CurrentPageFilters));

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Contains("held.yaml", vm.ConfirmDelete());

            Assert.Equal("Held", vm.SelectedFilter?.Name);
            Assert.Null(vm.ConfirmDelete());
            Assert.False(File.Exists(path));

            return 0;
        });
    }

    [Fact]
    public void A_filter_broken_since_it_was_listed_is_not_renamed_and_says_so()
    {
        avalonia.Run(() =>
        {
            var path = Write("mine.yaml", Filter("Mine"));
            var vm = Open();
            vm.FilterList.SelectFilterCommand.Execute(Assert.Single(vm.FilterList.CurrentPageFilters));
            File.WriteAllText(path, "must:\n  - joker: NotAJoker\n");

            Assert.Contains("doesn't load", vm.ConfirmRename("Other"));
            Assert.Contains("NotAJoker", File.ReadAllText(path));

            return 0;
        });
    }

    [Fact]
    public void Filters_that_differ_only_in_extension_are_told_apart()
    {
        avalonia.Run(() =>
        {
            Write("mine.yaml", Filter("First"));
            Write("mine.jaml", Filter("Second"));

            var filters = Open().FilterList.CurrentPageFilters.Select(f => f.FilterBrowserItem).ToList();

            foreach (var filter in filters)
                Assert.Equal(filter.FilePath, Services.FilterFiles.Resolve(filter.FilterId, _dir));

            return 0;
        });
    }

    [Fact]
    public void An_empty_folder_is_page_one_of_one() =>
        Assert.Equal("Page 1/1", avalonia.Run(() => Open().FilterList.PageIndicatorText));

    [Fact]
    public void Scores_and_the_cutoff_are_the_filters_own()
    {
        avalonia.Run(() =>
        {
            Write("one.yaml", "name: One\ncutoff: 7\nshould:\n  - joker: Blueprint\n    score: 5\n");

            var filter = Assert.Single(Open().FilterList.CurrentPageFilters).FilterBrowserItem;

            Assert.Null(filter.LoadError);
            Assert.Equal(7, filter.Cutoff);
            Assert.Equal(5, Assert.Single(filter.Should.Items).Score);

            return 0;
        });
    }
}
