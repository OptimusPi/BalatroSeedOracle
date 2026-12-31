using System;
using SkiaSharp;

namespace BalatroSeedOracle.Models
{
    /// <summary>
    /// How the moving paint behind the menu looks: the values its shader takes. As they stand here
    /// they are the usual Balatro red and blue.
    /// </summary>
    public sealed record ShaderParameters
    {
        /// <summary>The swirl turns half as fast as the paint moves.</summary>
        public const float SpinPerTime = 0.5f;

        public float TimeSpeed { get; init; } = 1f;
        public float SpinTimeSpeed { get; init; } = SpinPerTime;

        public SKColor MainColor { get; init; } = new(255, 76, 64);
        public SKColor AccentColor { get; init; } = new(0, 147, 255);
        public SKColor BackgroundColor { get; init; } = new(30, 43, 45);

        public float Contrast { get; init; } = 2f;
        public float SpinAmount { get; init; } = 0.3f;
        public float ParallaxX { get; init; }
        public float ParallaxY { get; init; }
        public float ZoomScale { get; init; }
        public float SaturationAmount { get; init; }
        public float SaturationAmount2 { get; init; }

        /// <summary>Pixels across the picture: fewer are coarser.</summary>
        public float PixelSize { get; init; } = 1440f;
        public float SpinEase { get; init; } = 0.5f;
        public float LoopCount { get; init; } = 5f;

        /// <summary>Dark, coarse and slow: where a search's fade starts when no preset is named for it.</summary>
        public static ShaderParameters Intro { get; } =
            new()
            {
                TimeSpeed = 0.2f,
                SpinTimeSpeed = 0.1f,
                MainColor = new SKColor(20, 20, 30),
                AccentColor = new SKColor(50, 50, 60),
                BackgroundColor = new SKColor(10, 10, 15),
                Contrast = 1f,
                SpinAmount = 0.1f,
                PixelSize = 200f,
                LoopCount = 2f,
            };

        /// <summary>Part of the way (0 to 1) from one look to another.</summary>
        public static ShaderParameters Mix(ShaderParameters from, ShaderParameters to, float part)
        {
            ArgumentNullException.ThrowIfNull(from);
            ArgumentNullException.ThrowIfNull(to);
            var t = Math.Clamp(part, 0f, 1f);
            return new ShaderParameters
            {
                TimeSpeed = Number(from.TimeSpeed, to.TimeSpeed),
                SpinTimeSpeed = Number(from.SpinTimeSpeed, to.SpinTimeSpeed),
                MainColor = Color(from.MainColor, to.MainColor),
                AccentColor = Color(from.AccentColor, to.AccentColor),
                BackgroundColor = Color(from.BackgroundColor, to.BackgroundColor),
                Contrast = Number(from.Contrast, to.Contrast),
                SpinAmount = Number(from.SpinAmount, to.SpinAmount),
                ParallaxX = Number(from.ParallaxX, to.ParallaxX),
                ParallaxY = Number(from.ParallaxY, to.ParallaxY),
                ZoomScale = Number(from.ZoomScale, to.ZoomScale),
                SaturationAmount = Number(from.SaturationAmount, to.SaturationAmount),
                SaturationAmount2 = Number(from.SaturationAmount2, to.SaturationAmount2),
                PixelSize = Number(from.PixelSize, to.PixelSize),
                SpinEase = Number(from.SpinEase, to.SpinEase),
                LoopCount = Number(from.LoopCount, to.LoopCount),
            };

            float Number(float a, float b) => a + (b - a) * t;
            byte Byte(byte a, byte b) => (byte)MathF.Round(Number(a, b));
            SKColor Color(SKColor a, SKColor b) =>
                new(Byte(a.Red, b.Red), Byte(a.Green, b.Green), Byte(a.Blue, b.Blue), Byte(a.Alpha, b.Alpha));
        }
    }
}
