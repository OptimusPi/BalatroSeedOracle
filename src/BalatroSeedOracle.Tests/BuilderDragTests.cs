using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using BalatroSeedOracle.Components;
using BalatroSeedOracle.Components.FilterTabs;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Building a filter with the mouse: where a dragged card ends up, and what it keeps.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class BuilderDragTests(HeadlessAvaloniaFixture avalonia)
{
    private const string Two =
        "name: Drags\ndeck: Red\nstake: White\nmust:\n  - joker: Blueprint\n    antes: [2, 3]\n  - joker: Baron\n    antes: [1]\nshould:\n  - joker: Blueprint\n    antes: [7]\n    score: 5\n";

    private static void Pump(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }

    private sealed record Designer(Window Window, FiltersModalViewModel Filter, VisualBuilderTabViewModel Cards)
    {
        public Control Named(string name) =>
            Window.GetVisualDescendants().OfType<VisualBuilderTab>().Single()
                .GetVisualDescendants().OfType<Control>().First(c => c.Name == name);

        public Point In(Control control, double x = 0.5, double y = 0.5) =>
            control.TranslatePoint(new Point(control.Bounds.Width * x, control.Bounds.Height * y), Window)!.Value;

        public Point Card(string zone, string name) =>
            In(Named(zone).GetVisualDescendants().OfType<FilterItemCard>()
                .First(c => c.IsEffectivelyVisible && c.DataContext is FilterItem item && item.Name == name));

        public void Drag(Point from, Point to)
        {
            Window.MouseMove(from);
            Window.MouseDown(from, MouseButton.Left);
            for (var step = 1; step <= 5; step++)
            {
                Window.MouseMove(from + (to - from) * (step / 5.0), RawInputModifiers.LeftMouseButton);
                Pump(2);
            }
            Window.MouseUp(to, MouseButton.Left);
            Pump(30);
        }

        public string Saved() => JamlConfigText.ToJaml(Filter.BuildConfigFromCurrentState() with { Id = "" });
    }

    private void WithDesigner(string filter, Action<Designer> test, double scale = 1) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var parent = new FiltersModalViewModel();
            // As the main window does: one canvas, scaled to the window.
            var window = new Window
            {
                Width = 1400 * scale,
                Height = 800 * scale,
                Content = new LayoutTransformControl
                {
                    LayoutTransform = new ScaleTransform(scale, scale),
                    Child = new Panel { Width = 1400, Height = 800, Children = { new Views.Modals.FiltersModal(parent) } },
                },
            };
            window.Show();
            try
            {
                Pump(15);
                parent.LoadConfigIntoState(JamlConfig.FromJaml(filter));
                Pump(15);
                test(new Designer(window, parent, (VisualBuilderTabViewModel)parent.VisualBuilderTab!));
            }
            finally
            {
                window.Close();
            }
            return true;
        });

    [Fact]
    public void ACardMovedToTheOtherBox_KeepsWhatItHad_AndTakesNothingFromTheShelf() =>
        WithDesigner(Two, d =>
        {
            d.Cards.SetEditionCommand.Execute("Negative");
            d.Cards.ToggleStickerEternalCommand.Execute(null);
            Pump(10);

            d.Drag(d.Card("MustDropZone", "Baron"), d.In(d.Named("ShouldDropZone")));

            Assert.Equal(["Blueprint"], d.Cards.SelectedMust.Select(c => c.Name));
            Assert.Equal(["Blueprint", "Baron"], d.Cards.SelectedShould.Select(c => c.Name));
            var moved = Assert.IsAssignableFrom<MotelyClause>(d.Filter.BuildConfigFromCurrentState().Should[1]);
            Assert.Equal([1], moved.GetAntes());
            Assert.DoesNotContain("egative", d.Saved());
            Assert.DoesNotContain("ternal", d.Saved());
        });

    [Fact]
    public void ACardDraggedToTheShelf_IsTheOneThatGoes() =>
        WithDesigner(Two, d =>
        {
            d.Drag(d.Card("ShouldDropZone", "Blueprint"), d.In(d.Named("ItemGridBorder")));

            Assert.Empty(d.Cards.SelectedShould);
            Assert.Equal(["Blueprint", "Baron"], d.Cards.SelectedMust.Select(c => c.Name));
            Assert.Equal([2, 3], d.Filter.BuildConfigFromCurrentState().Must[0].GetAntes());
        });

    [Fact]
    public void ACardDraggedToTheTray_MovesThere_AndTheGroupKeepsItsAntes() =>
        WithDesigner(Two, d =>
        {
            d.Drag(d.Card("MustDropZone", "Blueprint"), d.In(d.Named("UnifiedTray")));
            Assert.Equal(["Baron"], d.Cards.SelectedMust.Select(c => c.Name));
            Assert.Equal(["Blueprint"], d.Cards.UnifiedOperator.Children.Select(c => c.Name));

            d.Drag(d.In(d.Named("UnifiedTray")), d.In(d.Named("MustDropZone")));
            Assert.Empty(d.Cards.UnifiedOperator.Children);
            var group = Assert.IsType<OrClause>(d.Filter.BuildConfigFromCurrentState().Must[1]);
            Assert.Equal([2, 3], Assert.Single(group.Clauses).GetAntes());
        });

    [Fact]
    public void AnEmptyTray_CannotBeDropped() =>
        WithDesigner(Two, d =>
        {
            d.Drag(d.In(d.Named("UnifiedTray")), d.In(d.Named("MustDropZone")));
            Assert.Equal(2, d.Cards.SelectedMust.Count);
        });

    [Fact]
    public void AShelfCard_IsAddedWithTheShelfsEdition_AndStaysOnTheShelf() =>
        WithDesigner("name: Empty\ndeck: Red\nstake: White\n", d =>
        {
            d.Cards.SetEditionCommand.Execute("Negative");
            Pump(20);
            var shelf = d.Named("ItemGridBorder").GetVisualDescendants().OfType<FilterItemCard>()
                .First(c => c.IsEffectivelyVisible && c.DataContext is FilterItem { Type: "Joker" });
            var name = ((FilterItem)shelf.DataContext!).Name;

            d.Drag(d.In(shelf), d.In(d.Named("MustDropZone")));
            d.Drag(d.In(shelf), d.In(d.Named("ShouldDropZone")));

            Assert.Equal(name, Assert.Single(d.Cards.SelectedMust).Name);
            Assert.Equal(name, Assert.Single(d.Cards.SelectedShould).Name);
            Assert.NotSame(d.Cards.SelectedMust[0], d.Cards.SelectedShould[0]);
            Assert.Equal("Negative", d.Filter.BuildConfigFromCurrentState().Must[0].GetEditionString(), ignoreCase: true);
        });

    [Fact]
    public void ADropOutsideEveryBox_ChangesNothing() =>
        WithDesigner(Two, d =>
        {
            var before = d.Saved();
            d.Drag(d.Card("MustDropZone", "Baron"), new Point(3, 3));
            Assert.Equal(before, d.Saved());
            Assert.False(d.Cards.SelectedMust[1].IsBeingDragged);
        });

    private const string Group =
        "name: Drags\ndeck: Red\nstake: White\nshould:\n  - or:\n      - joker: Blueprint\n        antes: [2]\n      - joker: Baron\n    score: 5\n";

    [Fact]
    public void ClickingACardInAGroup_ChangesNothing() =>
        WithDesigner(Group, d =>
        {
            var before = d.Saved();
            var card = d.Card("ShouldDropZone", "Blueprint");
            d.Window.MouseMove(card);
            d.Window.MouseDown(card, MouseButton.Left);
            d.Window.MouseUp(card, MouseButton.Left);
            Pump(20);
            Assert.Equal(before, d.Saved());
        });

    [Fact]
    public void AGroup_IsDraggedByItsCardsToo() =>
        WithDesigner(Group, d =>
        {
            d.Drag(d.Card("ShouldDropZone", "Blueprint"), d.In(d.Named("MustDropZone")));
            Assert.Empty(d.Cards.SelectedShould);
            var group = Assert.IsType<OrClause>(Assert.Single(d.Filter.BuildConfigFromCurrentState().Must));
            Assert.Equal(2, group.Clauses.Length);
            Assert.Equal([2], group.Clauses[0].GetAntes());
        });

    [Fact]
    public void AGroupMadeInTheTray_TakesNothingFromTheShelfWhenItIsDropped() =>
        WithDesigner(Two, d =>
        {
            d.Drag(d.Card("MustDropZone", "Baron"), d.In(d.Named("UnifiedTray")));
            d.Cards.SetEditionCommand.Execute("Negative");
            d.Drag(d.In(d.Named("UnifiedTray")), d.In(d.Named("ShouldDropZone")));
            Assert.Equal(2, d.Cards.SelectedShould.Count);
            Assert.DoesNotContain("egative", d.Saved());
        });

    [Fact]
    public void ACardDroppedOnFavorites_BecomesOne_AndStaysInTheFilter() =>
        WithDesigner(Two, d =>
        {
            var before = d.Saved();
            var baron = d.Cards.AllJokers.First(c => c.Name == "Baron");
            Assert.False(baron.IsFavorite);
            d.Drag(d.Card("MustDropZone", "Baron"), d.In(d.Named("CategoryNav")));
            try
            {
                Assert.True(baron.IsFavorite);
                Assert.Equal(before, d.Saved());
            }
            finally
            {
                d.Cards.RemoveFromFavoritesCommand.Execute(baron);
            }
        });

    [Fact]
    public void NoTwoCardsOnTheShelf_AreTheSameFavorite() =>
        WithDesigner(Two, d =>
        {
            var c = d.Cards;
            var all = new[] { c.AllJokers, c.AllVouchers, c.AllTarots, c.AllPlanets, c.AllSpectrals, c.AllTags, c.AllBosses, c.AllWildcards, c.AllStandardCards }.SelectMany(g => g).ToList();
            Assert.True(all.Count > 500, $"{all.Count} cards");
            Assert.Empty(all.GroupBy(i => i.ItemKey, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key));
        });

    [Fact]
    public void BannedCards_GoToMustOnly_AndShareOneGroup() =>
        WithDesigner(Two, d =>
        {
            d.Cards.UnifiedOperator.OperatorType = "BannedItems";
            foreach (var name in new[] { "Baron", "Blueprint" })
            {
                d.Drag(d.Card("MustDropZone", name), d.In(d.Named("UnifiedTray")));
                d.Drag(d.In(d.Named("UnifiedTray")), d.In(d.Named("ShouldDropZone")));
                Assert.Single(d.Cards.UnifiedOperator.Children); // refused, so still in the tray
                d.Drag(d.In(d.Named("UnifiedTray")), d.In(d.Named("MustDropZone")));
                Assert.Empty(d.Cards.UnifiedOperator.Children);
            }
            var config = d.Filter.BuildConfigFromCurrentState();
            Assert.Empty(config.Must);
            Assert.Equal(2, config.MustNot.Count);
            Assert.Single(d.Cards.SelectedMust);
        });

    private static FilterItem Shelf(Designer d, string name) => d.Cards.AllJokers.First(c => c.Name == name);

    private static void DragFromShelf(Designer d, FilterItem card)
    {
        var shown = d.Named("ItemGridBorder").GetVisualDescendants().OfType<FilterItemCard>().First(c => c.DataContext == card);
        shown.BringIntoView();
        Pump(10);
        d.Drag(d.In(shown), d.In(d.Named("MustDropZone")));
    }

    [Theory]
    [InlineData("Blueprint", "Perishable,Rental")]
    [InlineData("Perkeo", "")] // legendary jokers never have a sticker
    public void AShelfCard_IsDroppedWithTheStickersItShows(string name, string stickers) =>
        WithDesigner("name: Empty\ndeck: Red\nstake: Gold\n", d =>
        {
            d.Cards.ToggleStickerPerishableCommand.Execute(null);
            d.Cards.ToggleStickerRentalCommand.Execute(null);
            Pump(5);
            DragFromShelf(d, Shelf(d, name));
            var clause = Assert.Single(d.Filter.BuildConfigFromCurrentState().Must);
            Assert.Equal(stickers, string.Join(",", clause.GetStickerStrings() ?? []), ignoreCase: true);
            Assert.Equal(stickers, string.Join(",", d.Cards.SelectedMust[0].Stickers ?? []), ignoreCase: true);
        });

    [Fact]
    public void AFavorite_ShowsTheChosenEdition_AndAnotherCategoryStartsAfresh() =>
        WithDesigner("name: Empty\ndeck: Red\nstake: White\n", d =>
        {
            var blueprint = Shelf(d, "Blueprint");
            d.Cards.SelectCategoryCommand.Execute("Favorites");
            d.Cards.SelectCategoryCommand.Execute("Joker");
            d.Cards.AddToFavoritesCommand.Execute(blueprint);
            try
            {
                d.Cards.SetEditionCommand.Execute("Negative");
                Assert.Equal("Negative", blueprint.Edition);

                d.Cards.SelectCategoryCommand.Execute("Favorites");
                Assert.Contains(blueprint, d.Cards.GroupedItems.SelectMany(g => g.Items));
                Assert.Equal("None", d.Cards.SelectedEdition);
                Assert.Null(blueprint.Edition);
                Assert.Null(Shelf(d, "Baron").Edition);
            }
            finally
            {
                d.Cards.RemoveFromFavoritesCommand.Execute(blueprint);
            }
        });

    [Fact]
    public void ACardFoundBySearching_IsDroppedAsItLooks() =>
        WithDesigner("name: Empty\ndeck: Red\nstake: White\n", d =>
        {
            d.Cards.SetEditionCommand.Execute("Negative");
            d.Cards.SearchFilter = "Fool";
            Pump(10);
            var fool = d.Cards.GroupedItems.SelectMany(g => g.Items).FirstOrDefault(c => c.Name == "TheFool");
            Assert.True(fool is not null, string.Join(", ", d.Cards.GroupedItems.SelectMany(g => g.Items).Select(c => c.Name)));
            Assert.Null(fool.Edition);
            DragFromShelf(d, fool);
            Assert.Null(Assert.Single(d.Cards.SelectedMust).Edition);
            Assert.DoesNotContain("egative", d.Saved());
        });

    [Theory]
    [InlineData(1.5)]
    [InlineData(0.75)]
    public void InAnyWindowSize_TheCardStaysUnderTheCursor_AndTheWholeBoxTakesIt(double scale) =>
        WithDesigner(Two, d =>
        {
            var from = d.Card("MustDropZone", "Baron");
            var card = d.Named("MustDropZone").GetVisualDescendants().OfType<FilterItemCard>().First(c => c.DataContext == d.Cards.SelectedMust[1]);
            var home = ((Control)card.Content!).TranslatePoint(default, d.Window)!.Value;

            d.Window.MouseMove(from);
            d.Window.MouseDown(from, MouseButton.Left);
            foreach (var (x, y) in new[] { (0.97, 0.97), (0.03, 0.05), (0.97, 0.9) })
            {
                var at = d.In(d.Named("ShouldDropZone"), x, y);
                d.Window.MouseMove(at, RawInputModifiers.LeftMouseButton);
                d.Window.MouseMove(at + new Point(1, 0), RawInputModifiers.LeftMouseButton);
                Pump(40);
                var ghost = Assert.Single(((Canvas)d.Named("DragAdornerLayer")).Children);
                var off = ghost.TranslatePoint(default, d.Window)!.Value - (home + (at - from));
                Assert.True(Math.Abs(off.X) < 8 && Math.Abs(off.Y) < 8, $"the card is {off} away from the cursor at {x}, {y}");
            }
            d.Window.MouseUp(d.In(d.Named("ShouldDropZone"), 0.97, 0.97), MouseButton.Left);
            Pump(30);
            Assert.Equal(["Blueprint", "Baron"], d.Cards.SelectedShould.Select(c => c.Name));
        }, scale);

    [Fact]
    public void TheRightButton_DoesNotDropWhatTheLeftOneDrags() =>
        WithDesigner(Two, d =>
        {
            var before = d.Saved();
            var from = d.Card("MustDropZone", "Baron");
            var to = d.In(d.Named("ShouldDropZone"));
            d.Window.MouseMove(from);
            d.Window.MouseDown(from, MouseButton.Left);
            d.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            d.Window.MouseDown(to, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            d.Window.MouseUp(to, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            Pump(10);
            Assert.Equal(before, d.Saved());
            d.Window.MouseUp(to, MouseButton.Left);
            Pump(30);
            Assert.Equal(["Blueprint", "Baron"], d.Cards.SelectedShould.Select(c => c.Name));
        });

    [Fact]
    public void AClickOnTheTray_IsNotADrag() =>
        WithDesigner(Two, d =>
        {
            d.Drag(d.Card("MustDropZone", "Baron"), d.In(d.Named("UnifiedTray")));
            var tray = d.In(d.Named("UnifiedTray"), 0.9, 0.7);
            d.Window.MouseMove(tray);
            d.Window.MouseDown(tray, MouseButton.Left);
            Pump(3);
            Assert.False(d.Named("MustDropOverlay").IsVisible);
            Assert.Empty(((Canvas)d.Named("DragAdornerLayer")).Children);
            d.Window.MouseUp(tray, MouseButton.Left);
        });

    [Fact]
    public void ADragWhoseReleaseWasMissed_EndsWhenTheMouseComesBack() =>
        WithDesigner(Two, d =>
        {
            var before = d.Saved();
            var from = d.Card("MustDropZone", "Baron");
            var to = d.In(d.Named("ShouldDropZone"));
            d.Window.MouseMove(from);
            d.Window.MouseDown(from, MouseButton.Left);
            d.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Pump(5);
            d.Window.MouseMove(to + new Point(5, 5)); // no button held
            Pump(30);
            Assert.Empty(((Canvas)d.Named("DragAdornerLayer")).Children);
            Assert.False(d.Named("MustDropOverlay").IsVisible);
            Assert.Equal(before, d.Saved());

            d.Window.MouseUp(to, MouseButton.Left);
            d.Drag(d.Card("MustDropZone", "Baron"), to);
            Assert.Equal(["Blueprint", "Baron"], d.Cards.SelectedShould.Select(c => c.Name));
        });

    private static string Many(int cards) =>
        "name: Many\ndeck: Red\nstake: White\nshould:\n  - or:\n" + string.Concat(Enumerable.Repeat("      - joker: Baron\n", cards)) + "    score: 5\n";

    [Theory]
    [InlineData(5)]
    [InlineData(14)]
    [InlineData(40)]
    public void AGroup_HoldsAllItsCards(int count) =>
        WithDesigner(Many(count), d =>
        {
            var box = d.Named("ShouldDropZone");
            var group = box.GetVisualDescendants().OfType<FilterOperatorControl>().Single();
            AssertInside(group, box);
            var cards = group.GetVisualDescendants().OfType<FilterItemCard>().Where(c => c.IsEffectivelyVisible).ToList();
            Assert.Equal(count, cards.Count);
            Assert.All(cards, card => AssertInside(card, group));
        });

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(30)]
    public void TheTray_ShowsEveryCardWhole_AndAnyCanBeTakenOut(int count) =>
        WithDesigner(Two, d =>
        {
            var tray = d.Named("UnifiedTray");
            for (var i = 0; i < count; i++)
                d.Cards.UnifiedOperator.Children.Add(new FilterItem { Name = $"Card{i}", DisplayName = $"Card {i}", Type = "Joker", Category = "Jokers" });
            Pump(10);
            var cards = tray.GetVisualDescendants().OfType<FilterItemCard>().ToList();
            Assert.Equal(count, cards.Count);
            Assert.All(cards, card => AssertInside(card, tray));

            var at = cards[0].TranslatePoint(new Point(16, 16), d.Window)!.Value;
            d.Window.MouseMove(at);
            Pump(3);
            d.Window.MouseDown(at, MouseButton.Left);
            d.Window.MouseUp(at, MouseButton.Left);
            Pump(3);
            Assert.Equal(count - 1, d.Cards.UnifiedOperator.Children.Count);
            Assert.DoesNotContain(d.Cards.UnifiedOperator.Children, c => c.Name == "Card0");
        });

    private static void AssertInside(Control inner, Control outer)
    {
        var bounds = new Rect(inner.Bounds.Size).TransformToAABB(inner.TransformToVisual(outer)!.Value);
        Assert.True(new Rect(outer.Bounds.Size).Inflate(1).Contains(bounds), $"{bounds} is outside {outer.Bounds.Size}");
    }
}
