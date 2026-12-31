using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using Motely.Filters;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Serializes a <see cref="JamlConfig"/> to JAML text. The engine reads JAML
/// (<see cref="JamlConfigLoader"/>) and converts JSON → YAML text, but has no config → text
/// writer, so this walks the config into a JSON tree in the engine's own clause shape and lets
/// <see cref="JamlConfigLoader.ToYaml"/> render it.
/// <para>
/// Clause shape is the one every engine filter uses: a flat mapping whose discriminator key holds
/// the clause's names (<c>- boss: TheEye</c> then <c>antes: [3]</c> as a sibling); and/or carry
/// their children as a list under the key. Keys and their spelling come from
/// <see cref="FilterVocabulary"/> (the loader's binding table), and properties still at their
/// default are left out, so the text reads like a hand-written filter and loads back to the same
/// config.
/// </para>
/// </summary>
public static class JamlConfigText
{
    /// <summary>Clause type → its canonical discriminator key (the first, singular spelling in the engine table).</summary>
    private static readonly IReadOnlyDictionary<Type, string> KeyByClauseType = FilterVocabulary
        .DiscriminatorTable.GroupBy(d => d.ClauseType)
        .ToDictionary(g => g.Key, g => g.First().Key);

    /// <summary>The canonical JAML key for a clause type (<c>joker</c>, <c>boss</c>, <c>or</c>, …), or null.</summary>
    public static string? ClauseKeyFor(Type clauseType) => KeyByClauseType.GetValueOrDefault(clauseType);

    /// <summary>The filter as JAML text, loadable again through <see cref="JamlConfigLoader.TryLoad"/>.</summary>
    public static string ToJaml(JamlConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var root = new JsonObject();
        if (!string.IsNullOrEmpty(config.Id))
            root["id"] = config.Id;
        if (config.Name is not null)
            root["name"] = config.Name;
        if (config.Description is not null)
            root["description"] = config.Description;
        if (config.Author is not null)
            root["author"] = config.Author;
        if (!string.IsNullOrEmpty(config.DateCreated))
            root["dateCreated"] = config.DateCreated;
        root["deck"] = config.Deck.ToString();
        root["stake"] = config.Stake.ToString();
        if (config.Seeds is { Count: > 0 } seeds)
            root["seeds"] = new JsonArray(seeds.Select(seed => (JsonNode)seed).ToArray());
        if (config.Cutoff is { } cutoff)
            root["cutoff"] = cutoff;
        root["must"] = ClauseArray(config.Must);
        root["should"] = ClauseArray(config.Should);
        root["mustNot"] = ClauseArray(config.MustNot);

        // The engine's own JSON → YAML conversion guarantees the loader reads the result
        // back exactly as it reads the original document.
        return JamlConfigLoader.ToYaml(root.ToJsonString());
    }

    private static JsonArray ClauseArray(IEnumerable<MotelyClause> clauses) =>
        new(clauses.Select(clause => (JsonNode)ClauseNode(clause)).ToArray());

    /// <summary>One clause item in the engine's shape (see the class remarks).</summary>
    private static JsonObject ClauseNode(MotelyClause clause)
    {
        var type = clause.GetType();
        var key = ClauseKeyFor(type)
            ?? throw new InvalidOperationException(
                $"JamlConfigText: the engine has no JAML key for clause type {type.Name}."
            );

        if (clause is LogicClause logic)
            return LogicNode(key, logic);

        var node = new JsonObject();
        var valueProperty = FilterVocabulary.ValuePropertyFor(key);
        var value = valueProperty?.GetValue(clause);
        // A whole playing card is its name (`standardCard: KingOfClubs`), not a rank and a suit.
        var wholeCard = clause switch
        {
            StandardCardClause card => WholeCard(card.Rank, card.Suit),
            StartingDrawClause draw => WholeCard(draw.Rank, draw.Suit),
            _ => null,
        };
        node[key] = value switch
        {
            _ when wholeCard is not null => wholeCard,
            // Event clauses: the key holds the roll list (which is also the plain rolls property).
            JamlEventRolls rolls => new JsonArray(rolls.Rolls.Select(r => (JsonNode)r).ToArray()),
            // Names: one reads as a scalar; none (or a write-only slot key) is the category "any".
            null or IList { Count: 0 } => "any",
            IList { Count: 1 } single when single[0] is Enum e => EnumName(e),
            _ => WalkValue(value),
        };

        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (value is IList { Count: > 0 })
            seen.Add(value);
        AddProperties(node, clause, seen, property =>
            property != valueProperty
            && !FilterVocabulary.IsDiscriminator(Camel(property.Name))
            && property.PropertyType != typeof(JamlEventRolls)
            && !(value is JamlEventRolls && property.Name == "Rolls")
            // Said by the key already.
            && !(property.Name is "Card" or "Rank" or "Suit" && (wholeCard is not null || clause is ErraticRankClause or ErraticSuitClause)));
        return node;
    }

    private static string? WholeCard(MotelyStandardcardRank? rank, MotelyStandardcardSuit? suit) =>
        rank is not null && suit is not null ? $"{rank}Of{suit}" : null;

    /// <summary>
    /// Add the bindable properties of <paramref name="instance"/> to <paramref name="map"/>,
    /// leaving out nulls, values equal to a fresh instance's (defaults), and a non-empty list
    /// already written under another name (the engine's alias properties share one array).
    /// </summary>
    private static void AddProperties(JsonObject map, object instance, HashSet<object> seen, Func<PropertyInfo, bool> include)
    {
        var type = instance.GetType();
        var defaults = type.GetConstructor(Type.EmptyTypes) is not null ? Activator.CreateInstance(type) : null;
        foreach (var property in FilterVocabulary.ClauseProperties(type))
        {
            if (!property.CanRead || !include(property))
                continue;
            var propertyValue = property.GetValue(instance);
            if (propertyValue is null)
                continue;
            if (propertyValue is IList { Count: > 0 } && !seen.Add(propertyValue))
                continue;
            var walked = WalkValue(propertyValue);
            if (defaults is not null && IsDefault(property, defaults, walked))
                continue;
            map[Camel(property.Name)] = walked;
        }
    }

    /// <summary>
    /// An and/or as engine 32 reads it: the child list under the key, its own settings beside it.
    /// The engine takes no <c>max</c> on either.
    /// </summary>
    private static JsonObject LogicNode(string key, LogicClause logic)
    {
        var node = new JsonObject { [key] = ClauseArray(logic.Clauses) };
        if (logic.Mode != LogicScoreMode.Sum)
            node["mode"] = logic.Mode.ToString();
        if (logic.Min != 1)
            node["min"] = logic.Min;
        if (logic.Score != 1)
            node["score"] = logic.Score;
        if (logic.Label is { } label)
            node["label"] = label;
        return node;
    }

    private static bool IsDefault(PropertyInfo property, object defaults, JsonNode walked)
    {
        var defaultValue = property.GetValue(defaults);
        return defaultValue is not null && WalkValue(defaultValue).ToJsonString() == walked.ToJsonString();
    }

    /// <summary>Public readable properties of a nested block (sources, soul-order entry, …) as a mapping.</summary>
    private static JsonObject WalkObject(object instance)
    {
        var map = new JsonObject();
        AddProperties(map, instance, new HashSet<object>(ReferenceEqualityComparer.Instance), _ => true);
        return map;
    }

    private static JsonNode WalkValue(object value) =>
        value switch
        {
            MotelyClause clause => ClauseNode(clause),
            Enum e => EnumName(e),
            string s => s,
            bool b => b,
            int i => i,
            long l => l,
            double d => d,
            JamlEventRolls rolls => new JsonArray(rolls.Rolls.Select(r => (JsonNode)r).ToArray()),
            IEnumerable items => new JsonArray(items.Cast<object?>().Select(WalkItem).ToArray()),
            _ => WalkObject(value),
        };

    private static JsonNode? WalkItem(object? item) => item is null ? null : WalkValue(item);

    private static string EnumName(Enum value) => Enum.GetName(value.GetType(), value) ?? value.ToString();

    public static string Camel(string name) =>
        name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
