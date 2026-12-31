using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using BalatroSeedOracle.Constants;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using SkiaSharp;

namespace BalatroSeedOracle.Controls
{
    /// <summary>What the music adds to the picture right now. The levels go from 0 to 1.</summary>
    public readonly record struct BackgroundMusic(AudioReactiveOffsets Boost, float Melody, float Chords, float Bass);

    /// <summary>The psychedelic picture drawn over the paint. At blend 0, as here, it isn't drawn.</summary>
    public sealed record PsychedelicOverlay(
        float Blend = 0f,
        float Speed = 1f,
        float Complexity = 1f,
        float ColorCycle = 1f,
        float Kaleidoscope = 0f,
        float FluidFlow = 0f
    );

    /// <summary>
    /// The moving Balatro paint. What it should look like is set here on the UI thread and sent to
    /// the renderer as messages, because the renderer lives on the render thread.
    /// </summary>
    public class BalatroShaderBackground : Control
    {
        private CompositionCustomVisual? _visual;
        private ShaderParameters _parameters = new();
        private PsychedelicOverlay _overlay = new();
        private BackgroundMusic _music;
        private bool _animationEnabled = true;

        public ShaderParameters Parameters
        {
            get => _parameters;
            set => Send(_parameters = value ?? throw new ArgumentNullException(nameof(value)));
        }

        public PsychedelicOverlay Overlay
        {
            get => _overlay;
            set => Send(_overlay = value ?? throw new ArgumentNullException(nameof(value)));
        }

        public BackgroundMusic Music
        {
            get => _music;
            set => Send(_music = value);
        }

        public bool AnimationEnabled
        {
            get => _animationEnabled;
            set => Send(_animationEnabled = value);
        }

        /// <summary>Until it is on screen there is nobody to send to; it all goes over then.</summary>
        private void Send(object value) => _visual?.SendHandlerMessage(value);

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            if (ElementComposition.GetElementVisual(this)?.Compositor is not { } compositor)
                return;

            _visual = compositor.CreateCustomVisual(new Renderer());
            _visual.Size = new Vector(Bounds.Width, Bounds.Height);
            ElementComposition.SetElementChildVisual(this, _visual);
            Send(_parameters);
            Send(_overlay);
            Send(_music);
            Send(_animationEnabled);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);

            Send(Renderer.Stop);
            ElementComposition.SetElementChildVisual(this, null);
            _visual = null;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var result = base.ArrangeOverride(finalSize);
            if (_visual != null)
                _visual.Size = new Vector(finalSize.Width, finalSize.Height);
            return result;
        }

        /// <summary>Draws the paint. All of it runs on the render thread.</summary>
        private sealed class Renderer : CompositionCustomVisualHandler
        {
            /// <summary>The message that ends it.</summary>
            public static readonly object Stop = new();

            private readonly PaintClock _clock = new();
            private SKRuntimeShaderBuilder? _paint;
            private SKRuntimeShaderBuilder? _psychedelic;
            private ShaderParameters _parameters = new();
            private PsychedelicOverlay _overlay = new();
            private BackgroundMusic _music;
            private bool _animating = true;
            private bool _compiled;
            private bool _stopped;

            public override void OnMessage(object message)
            {
                if (_stopped)
                    return;

                switch (message)
                {
                    case ShaderParameters parameters:
                        _parameters = parameters;
                        break;
                    case PsychedelicOverlay overlay:
                        _overlay = overlay;
                        break;
                    case BackgroundMusic music:
                        _music = music;
                        // Paused, it stands still, whatever the music does. Moving, it is drawn anyway.
                        return;
                    case bool animating:
                        _animating = animating;
                        break;
                    default:
                        _stopped = true;
                        _paint?.Dispose();
                        _psychedelic?.Dispose();
                        return;
                }
                Invalidate();
            }

            public override void OnAnimationFrameUpdate()
            {
                // Only ask for a repaint here. Do NOT register for the next frame from this
                // callback: when the window is minimized the compositor stops presenting,
                // OnRender never runs, and a loop that keeps itself going here spins the render
                // thread forever ("Not Responding"). OnRender registers, and it runs only when
                // the picture is shown, so without that the loop comes to rest.
                if (!_stopped && _animating)
                    Invalidate();
            }

            public override void OnRender(ImmediateDrawingContext context)
            {
                if (_stopped || context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature feature)
                    return;

                if (!_compiled)
                {
                    _compiled = true;
                    _paint = Compile("Balatro", ShaderConstants.BALATRO_SHADER);
                    _psychedelic = Compile("Psychedelic", ShaderConstants.PSYCHEDELIC_SHADER);
                }

                _clock.Tick(Stopwatch.GetElapsedTime(0), _animating ? _parameters.TimeSpeed : 0, _animating ? _parameters.SpinTimeSpeed : 0);

                using (var lease = feature.Lease())
                    Draw(lease.SkCanvas);

                if (_animating)
                    RegisterForNextAnimationFrameUpdate();
            }

            private static SKRuntimeShaderBuilder? Compile(string name, string source)
            {
                if (SKRuntimeEffect.CreateShader(source, out var error) is { } effect)
                    return new SKRuntimeShaderBuilder(effect);

                DebugLogger.LogError("Shader", $"{name} shader compilation failed: {error}");
                return null;
            }

            private void Draw(SKCanvas canvas)
            {
                var bounds = GetRenderBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0 || _paint is null)
                    return;

                var size = new SKSize((float)bounds.Width, (float)bounds.Height);
                var music = _animating ? _music : default;
                var look = _parameters;

                var u = _paint.Uniforms;
                u["resolution"] = size;
                u["time"] = (float)_clock.Time;
                u["spin_time"] = (float)_clock.SpinTime;
                u["colour_1"] = Rgb(look.MainColor, 0.9f);
                u["colour_2"] = Rgb(look.AccentColor, 1.3f);
                u["colour_3"] = Rgb(look.BackgroundColor, 0.7f);
                u["contrast"] = look.Contrast;
                u["spin_amount"] = look.SpinAmount + music.Boost.Spin;
                u["parallax_x"] = look.ParallaxX;
                u["parallax_y"] = look.ParallaxY;
                u["zoom_scale"] = look.ZoomScale + music.Boost.Zoom;
                u["saturation_amount"] = look.SaturationAmount + music.Boost.Saturation;
                u["saturation_amount_2"] = look.SaturationAmount2;
                u["pixel_size"] = look.PixelSize;
                u["spin_ease"] = look.SpinEase;
                u["loop_count"] = look.LoopCount;
                Fill(canvas, size, _paint, 1f);

                if (_psychedelic is null || _overlay.Blend <= 0.001f)
                    return;

                u = _psychedelic.Uniforms;
                u["resolution"] = size;
                u["time"] = (float)_clock.Time;
                u["speed"] = _overlay.Speed;
                u["fractal_complexity"] = _overlay.Complexity;
                u["color_cycle"] = _overlay.ColorCycle;
                u["kaleidoscope"] = _overlay.Kaleidoscope;
                u["fluid_flow"] = _overlay.FluidFlow;
                u["mouse"] = new[] { 0.5f, 0.5f };
                u["melody"] = music.Melody;
                u["chords"] = music.Chords;
                u["bass"] = music.Bass;
                Fill(canvas, size, _psychedelic, _overlay.Blend);
            }

            private static void Fill(SKCanvas canvas, SKSize size, SKRuntimeShaderBuilder builder, float opacity)
            {
                using var shader = builder.Build();
                using var paint = new SKPaint { Shader = shader };
                paint.Color = SKColors.White.WithAlpha((byte)(Math.Clamp(opacity, 0f, 1f) * 255));
                canvas.DrawRect(new SKRect(0, 0, size.Width, size.Height), paint);
            }

            private static float[] Rgb(SKColor color, float strength) =>
                [color.Red / 255f * strength, color.Green / 255f * strength, color.Blue / 255f * strength, 1f];
        }
    }

    /// <summary>
    /// How far the paint has moved. It adds up what each frame moved: time since the start times the
    /// speed would throw the picture far ahead or back whenever the speed changes.
    /// </summary>
    public sealed class PaintClock
    {
        /// <summary>After a pause or a minimized window it goes on from where it was.</summary>
        private const double LongestFrame = 0.1;

        private TimeSpan? _last;

        public double Time { get; private set; }
        public double SpinTime { get; private set; }

        public void Tick(TimeSpan now, float speed, float spinSpeed)
        {
            var seconds = Math.Clamp((now - (_last ?? now)).TotalSeconds, 0, LongestFrame);
            _last = now;
            Time += seconds * speed;
            SpinTime += seconds * spinSpeed;
        }
    }
}
