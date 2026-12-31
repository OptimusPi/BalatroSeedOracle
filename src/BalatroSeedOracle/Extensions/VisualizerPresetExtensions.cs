using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Extensions
{
    public static class VisualizerPresetExtensions
    {
        /// <summary>The look that a saved preset describes.</summary>
        public static ShaderParameters ToShaderParameters(this VisualizerPreset preset)
        {
            var usual = new ShaderParameters();
            return usual with
            {
                TimeSpeed = preset.TimeSpeed,
                SpinTimeSpeed = preset.TimeSpeed * ShaderParameters.SpinPerTime,
                MainColor = VisualizerColors.FromIndex(preset.MainColor),
                AccentColor = VisualizerColors.FromIndex(preset.AccentColor),
                SpinAmount = usual.SpinAmount * preset.AudioIntensity,
                SaturationAmount = preset.AudioIntensity * 0.5f,
                SaturationAmount2 = preset.AudioIntensity * 0.3f,
            };
        }
    }
}
