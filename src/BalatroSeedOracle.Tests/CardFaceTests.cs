using BalatroSeedOracle.Helpers;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Every kind of clause shows in the builder as a card with a picture and a name.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class CardFaceTests(HeadlessAvaloniaFixture avalonia)
{
    public static TheoryData<Type> ClauseTypes =>
        new(typeof(MotelyClause).Assembly.GetTypes().Where(t =>
            t.IsSubclassOf(typeof(MotelyClause)) && !t.IsAbstract && !t.IsSubclassOf(typeof(LogicClause))
            && JamlConfigText.ClauseKeyFor(t) is not null));

    [Theory]
    [MemberData(nameof(ClauseTypes))]
    public void EveryClause_HasAPictureAndAName(Type type)
    {
        var (name, hasArt) = avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var clause = (MotelyClause)Activator.CreateInstance(type)!;
            return (CardFace.Name(clause), CardFace.Art(clause) is not null);
        });
        Assert.False(string.IsNullOrWhiteSpace(name));
        Assert.True(hasArt, $"{type.Name} ({name}) has no picture");
    }

    [Theory]
    [InlineData("joker: [Hack, HangingChad]", "Hack or Hanging Chad", "Hack or Hanging Chad")]
    [InlineData("joker: [Blueprint, Brainstorm, Baron]", "Blueprint or 2 more", "Blueprint or Brainstorm or Baron")]
    [InlineData("luckyMoney: any\n    rolls: [0]", "Lucky Money", "Lucky Money")]
    [InlineData("erraticRank: Ten", "10s in deck", "10s in deck")]
    [InlineData("rareJoker: any", "Any Rare", "Any Rare")]
    [InlineData("voucher: any", "Any Voucher", "Any Voucher")]
    [InlineData("standardCard: KingOfClubs", "King of Clubs", "King of Clubs")]
    public void Names(string clause, string caption, string full)
    {
        var loaded = JamlConfig.FromJaml($"must:\n  - {clause}\n").Must.Single();
        Assert.Equal((caption, full), (CardFace.Name(loaded), CardFace.FullName(loaded)));
    }
}
