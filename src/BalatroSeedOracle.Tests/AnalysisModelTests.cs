using BalatroSeedOracle.Analysis;
using BalatroSeedOracle.Models;
using Motely;
using Motely.Enums;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>What the analyzer calls the things it shows.</summary>
public sealed class AnalysisModelTests
{
    [Theory]
    [InlineData(MotelyItemType.OopsAll6s, MotelyItemEdition.None, "Oops! All 6s")]
    [InlineData(MotelyItemType.OopsAll6s, MotelyItemEdition.Negative, "Negative Oops! All 6s")]
    [InlineData(MotelyItemType.ChaostheClown, MotelyItemEdition.None, "Chaos the Clown")]
    [InlineData(MotelyItemType.Seance, MotelyItemEdition.Foil, "Foil Séance")]
    [InlineData(MotelyItemType.FourOfClubs, MotelyItemEdition.None, "Four of Clubs")]
    public void AShopItem_IsNamedAsTheGameNamesIt(MotelyItemType type, MotelyItemEdition edition, string name) =>
        Assert.Equal(name, new ShopItemModel { ItemType = type, Edition = edition }.DisplayName);

    [Theory]
    [InlineData(MotelyBoosterPack.Arcana, "Arcana Pack")]
    [InlineData(MotelyBoosterPack.JumboArcana, "Jumbo Arcana Pack")]
    [InlineData(MotelyBoosterPack.MegaBuffoon, "Mega Buffoon Pack")]
    public void APack_IsNamedWithItsSize(MotelyBoosterPack pack, string name) =>
        Assert.Equal(name, new BoosterPackModel { Pack = pack }.PackName);

    [Fact]
    public void AnAnte_KeepsEverythingTheEngineFound()
    {
        var analysis = MotelyUnitTestAnalyzer.Analyze(
            new MotelyUnitTestAnalysisConfig("ALEEB", MotelyDeck.Red, MotelyStake.White) { MaxAnte = 2 }
        );
        Assert.Null(analysis.Error);

        foreach (var ante in analysis.Antes)
        {
            var model = AnteAnalysisModel.From(ante);
            Assert.Equal(ante.Ante, model.AnteNumber);
            Assert.Equal(ante.ShopQueue.Select(i => i.Type), model.ShopItems.Select(i => i.ItemType));
            Assert.Equal(ante.Packs.Select(p => p.Type), model.BoosterPacks.Select(p => p.Pack));
            Assert.Equal(ante.Packs.Select(p => p.Items.Count), model.BoosterPacks.Select(p => p.Items.Count));
            Assert.Equal((ante.SmallBlindTag, ante.BigBlindTag), (model.SmallBlindTag.Tag, model.BigBlindTag.Tag));
        }
        Assert.Contains(analysis.Antes, a => a.Packs.Count > 0);
    }
}
