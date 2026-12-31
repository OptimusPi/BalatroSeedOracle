using System;
using System.Collections.Generic;
using System.Linq;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Factory + mutation helpers for engine filter clauses, used by the visual filter builder when
/// it assembles <see cref="MotelyClause"/> objects from picked items. Clauses are built by the
/// engine's own loader from a one-clause JAML document, so the engine stays the single source of
/// truth for clause construction (names, "any" wildcards, aliases); decorations are set through
/// the engine's bindable properties, so every clause type works without a per-type switch here.
/// </summary>
public static class JamlClauseExtensions
{
    /// <summary>
    /// Visual-builder item types → JAML clause keys. Order matters for the reverse lookup
    /// (<see cref="BuilderTypeFor"/>): the first builder type naming a key is the one reported.
    /// Any other engine clause key is accepted as a builder type as-is (<c>luckyMoney</c>).
    /// </summary>
    private static readonly (string BuilderType, string ClauseKey)[] BuilderTypes =
    [
        ("Joker", "joker"),
        ("SoulJoker", "legendaryJoker"),
        ("CommonJoker", "commonJoker"),
        ("UncommonJoker", "uncommonJoker"),
        ("RareJoker", "rareJoker"),
        ("Tarot", "tarotCard"),
        ("Planet", "planetCard"),
        ("Spectral", "spectralCard"),
        ("Voucher", "voucher"),
        ("Tag", "tag"),
        ("SmallBlindTag", "smallBlindTag"),
        ("BigBlindTag", "bigBlindTag"),
        ("Boss", "boss"),
        ("BoosterPack", "boosterPack"),
        ("PokerHand", "pokerHand"),
        ("StandardCard", "standardCard"),
        ("PlayingCard", "standardCard"),
        ("And", "and"),
        ("Or", "or"),
    ];

    /// <summary>The JAML clause key for a visual-builder item type, or null when the engine has none.</summary>
    public static string? ClauseKeyForBuilderType(string type)
    {
        foreach (var (builderType, clauseKey) in BuilderTypes)
            if (builderType.Equals(type, StringComparison.OrdinalIgnoreCase))
                return clauseKey;
        return FilterVocabulary.IsDiscriminator(type)
            ? FilterVocabulary.Discriminators.First(k => k.Equals(type, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>The visual-builder item type for a clause ("Joker", "SoulJoker", "Tarot", "Or", "LuckyMoney", …).</summary>
    public static string? BuilderTypeFor(MotelyClause clause)
    {
        var key = JamlConfigText.ClauseKeyFor(clause.GetType());
        if (key is null)
            return null;
        foreach (var (builderType, clauseKey) in BuilderTypes)
            if (clauseKey == key)
                return builderType;
        return char.ToUpperInvariant(key[0]) + key[1..];
    }

    /// <summary>
    /// The builder's "Any …" cards: the name and type the palette gives each one, and the builder
    /// type whose clause it is (every one saves as that clause naming <c>any</c>:
    /// <c>commonJoker: any</c>, <c>tarotCard: any</c>). The rarity cards sit in the palette as
    /// plain "Joker" cards, so the name, not the type, says which clause they are. Read in both
    /// directions: card → clause on build, clause → card on load.
    /// </summary>
    private static readonly (string Name, string PaletteType, string ClauseType)[] Wildcards =
    [
        ("Wildcard_Joker", "Joker", "Joker"),
        ("Wildcard_JokerCommon", "Joker", "CommonJoker"),
        ("Wildcard_JokerUncommon", "Joker", "UncommonJoker"),
        ("Wildcard_JokerRare", "Joker", "RareJoker"),
        ("Wildcard_JokerLegendary", "SoulJoker", "SoulJoker"),
        ("Wildcard_Tarot", "Tarot", "Tarot"),
        ("Wildcard_Planet", "Planet", "Planet"),
        ("Wildcard_Spectral", "Spectral", "Spectral"),
    ];

    /// <summary>The builder type whose clause a wildcard card (<c>Wildcard_JokerRare</c>) saves as, or null when the name is not one of the cards.</summary>
    public static string? WildcardClauseType(string itemName)
    {
        foreach (var (name, _, clauseType) in Wildcards)
            if (name.Equals(itemName, StringComparison.OrdinalIgnoreCase))
                return clauseType;
        return null;
    }

    /// <summary>
    /// The wildcard card (name and palette type) that an <c>any</c> clause of this builder type
    /// ("RareJoker", "Tarot") loads back as, or null when the palette has no card for it
    /// (<c>voucher: any</c>, <c>tag: any</c>).
    /// </summary>
    public static (string Name, string Type)? WildcardCardFor(string clauseBuilderType)
    {
        foreach (var (name, paletteType, clauseType) in Wildcards)
            if (clauseType.Equals(clauseBuilderType, StringComparison.OrdinalIgnoreCase))
                return (name, paletteType);
        return null;
    }

    /// <summary>
    /// Build the engine clause for a visual-builder item (e.g. type "Joker", value "LuckyCat"
    /// or the wildcard value "any"). The value is handed to the engine's own JAML loader,
    /// which understands enum names and "any" wildcards.
    /// </summary>
    public static MotelyClause CreateClauseForDiscriminator(string type, string clauseValue)
    {
        var clauseKey = ClauseKeyForBuilderType(type)
            ?? throw new InvalidOperationException($"Visual builder produced unknown filter item type '{type}'.");

        // The engine refuses an and/or with no clauses, so a new empty group is made directly.
        if (clauseKey is "and")
            return new AndClause();
        if (clauseKey is "or")
            return new OrClause();

        var escaped = clauseValue.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var jaml = $"must:\n  - {clauseKey}: \"{escaped}\"\n";
        var config = JamlConfigLoader.FromJaml(jaml);
        return config.Must[0];
    }

    private static readonly System.Reflection.MethodInfo MemberwiseCloneMethod =
        typeof(object).GetMethod(
            "MemberwiseClone",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
        )!;

    /// <summary>
    /// A copy to edit, so a loaded clause (or its sources) never changes under whoever else holds
    /// it. Shallow is enough: edits replace values and arrays, never change them in place.
    /// </summary>
    public static T ShallowCopy<T>(this T original)
        where T : class => (T)MemberwiseCloneMethod.Invoke(original, null)!;

    /// <summary>Scope the clause to the given antes (or roll indices for roll-scoped clauses).</summary>
    public static void SetAntes(this MotelyClause clause, int[] antes)
    {
        switch (clause)
        {
            case IAnteScopedClause ante:
                ante.Antes = antes;
                break;
            case IRollScopedClause roll:
                roll.Rolls = antes;
                break;
        }
    }

    /// <summary>Attach an edition decoration ("Foil", …) when the clause supports one.</summary>
    public static void SetEditionString(this MotelyClause clause, string edition) =>
        SetEnumProperty(clause, "Edition", edition);

    /// <summary>Attach a seal decoration ("Red", …) when the clause supports one.</summary>
    public static void SetSealString(this MotelyClause clause, string seal) =>
        SetEnumProperty(clause, "Seal", seal);

    /// <summary>Attach an enhancement decoration ("Gold", …) when the clause supports one.</summary>
    public static void SetEnhancementString(this MotelyClause clause, string enhancement) =>
        SetEnumProperty(clause, "Enhancement", enhancement);

    /// <summary>Attach sticker decorations (rental/eternal/perishable) when the clause supports them.</summary>
    public static void SetStickerStrings(this MotelyClause clause, string[] stickers)
    {
        var property = clause.GetType().GetProperty("Stickers");
        if (property is null || !property.CanWrite || property.PropertyType != typeof(MotelyJokerSticker[]))
            return;
        var parsed = new List<MotelyJokerSticker>();
        foreach (var name in stickers)
            if (Enum.TryParse<MotelyJokerSticker>(name, ignoreCase: true, out var sticker))
                parsed.Add(sticker);
        property.SetValue(clause, parsed.ToArray());
    }

    /// <summary>
    /// Remove an enum-valued decoration (<c>Edition</c>, <c>Seal</c>, <c>Enhancement</c>) so the clause
    /// matches any: the property goes back to null. A clause without it is left alone.
    /// </summary>
    public static void ClearDecoration(this MotelyClause clause, string propertyName)
    {
        var property = clause.GetType().GetProperty(propertyName);
        if (property is { CanWrite: true } && Nullable.GetUnderlyingType(property.PropertyType) is not null)
            property.SetValue(clause, null);
    }

    /// <summary>
    /// Set an enum-valued decoration (<c>Edition</c>, <c>Seal</c>, …) by name. A name the enum does
    /// not know is ignored, as is a clause without that property — the builder offers decorations
    /// for every item and only some clauses carry them.
    /// </summary>
    private static void SetEnumProperty(MotelyClause clause, string propertyName, string value)
    {
        var property = clause.GetType().GetProperty(propertyName);
        if (property is null || !property.CanWrite)
            return;
        var target = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (target.IsEnum && Enum.TryParse(target, value, ignoreCase: true, out var parsed))
            property.SetValue(clause, parsed);
    }
}
