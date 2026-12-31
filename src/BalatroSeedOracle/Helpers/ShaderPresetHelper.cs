using System;
using BalatroSeedOracle.Extensions;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Helpers;

public static class ShaderPresetHelper
{
    /// <summary>The look of the user's preset with this name, or <paramref name="otherwise"/> when there is none.</summary>
    public static ShaderParameters Load(string? name, ShaderParameters otherwise) =>
        string.IsNullOrWhiteSpace(name)
            ? otherwise
            : PresetHelper.LoadAllPresets().Find(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.ToShaderParameters()
                ?? otherwise;
}
