using BalatroSeedOracle.Models;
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
}
