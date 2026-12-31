using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using BalatroSeedOracle.Controls;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using SkiaSharp;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The moving paint behind the main menu.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class BackgroundTests(HeadlessAvaloniaFixture avalonia)
{
    private static readonly ShaderParameters Green =
        new() { MainColor = SKColors.Lime, AccentColor = SKColors.Lime, BackgroundColor = SKColors.Lime };

    private void WithBackground(Action<BalatroShaderBackground, Window> test) =>
        avalonia.Run(() =>
        {
            var background = new BalatroShaderBackground();
            var window = new Window { Width = 160, Height = 90, Content = background };
            window.Show();
            try
            {
                test(background, window);
            }
            finally
            {
                window.Close();
            }
            return 0;
        });

    /// <summary>The picture a moment from now.</summary>
    private static byte[] Picture(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Thread.Sleep(30);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var bytes = new byte[pixels.RowBytes * pixels.Size.Height];
        Marshal.Copy(pixels.Address, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>Red and blue are the first and third byte of a pixel, in one order or the other.</summary>
    private static bool IsGreen(byte[] picture)
    {
        var middle = picture.Length / 2 / 4 * 4;
        return picture[middle + 1] > 60 && picture[middle] < 40 && picture[middle + 2] < 40;
    }

    [Fact]
    public void ItMoves_StandsStillWhenPaused_AndGoesOnAgain() =>
        WithBackground((background, window) =>
        {
            Assert.NotEqual(Picture(window), Picture(window));

            background.AnimationEnabled = false;
            var still = Picture(window);
            background.Music = new BackgroundMusic(new AudioReactiveOffsets(0.4f, 5f, 1f), 1, 1, 1);
            Assert.Equal(still, Picture(window));

            // Colors chosen meanwhile do show.
            background.Parameters = Green;
            Assert.True(IsGreen(Picture(window)));

            background.AnimationEnabled = true;
            Assert.NotEqual(Picture(window), Picture(window));
        });

    [Fact]
    public void ItKeepsItsLook_BeforeItIsShown_AndWhenPutBack() =>
        avalonia.Run(() =>
        {
            var background = new BalatroShaderBackground { Parameters = Green, AnimationEnabled = false };
            var window = new Window { Width = 160, Height = 90, Content = background };
            window.Show();
            try
            {
                var first = Picture(window);
                Assert.True(IsGreen(first));

                window.Content = null;
                Picture(window);
                window.Content = background;
                Assert.Equal(first, Picture(window));
            }
            finally
            {
                window.Close();
            }
            return 0;
        });

    [Fact]
    public void AnotherSpeed_DoesNotThrowThePaintAhead()
    {
        var clock = new PaintClock();
        var now = TimeSpan.Zero;
        for (var frame = 0; frame <= 60 * 60; frame++, now += TimeSpan.FromSeconds(1 / 60.0))
            clock.Tick(now, 1f, 0.5f);
        Assert.Equal(60, clock.Time, 0.01);
        Assert.Equal(30, clock.SpinTime, 0.01);

        clock.Tick(now, 3f, 1.5f);
        Assert.Equal(60 + 3 / 60.0, clock.Time, 0.01);

        // An hour minimized.
        now += TimeSpan.FromHours(1);
        clock.Tick(now, 1f, 0.5f);
        Assert.InRange(clock.Time, 60, 60.3);
    }

    [Fact]
    public void AMix_GoesFromOneLookToTheOther()
    {
        var to = new ShaderParameters();
        Assert.Equal(ShaderParameters.Intro, ShaderParameters.Mix(ShaderParameters.Intro, to, 0));
        Assert.Equal(to, ShaderParameters.Mix(ShaderParameters.Intro, to, 1));
        Assert.Equal(to, ShaderParameters.Mix(ShaderParameters.Intro, to, 7));
        Assert.Equal(1.5f, ShaderParameters.Mix(ShaderParameters.Intro, to, 0.5f).Contrast);
    }
}
