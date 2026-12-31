using System.Collections.Generic;

namespace BalatroSeedOracle.Models;

/// <summary>One result in an exported JSON file.</summary>
public class ExportedResult
{
    public string Seed { get; set; } = "";
    public int Score { get; set; }

    /// <summary>What each should-clause added, by its label.</summary>
    public Dictionary<string, int> Tallies { get; set; } = [];
}
