using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Xaml.Interactivity;
using BalatroSeedOracle.Constants;

namespace BalatroSeedOracle.Behaviors
{
    /// <summary>
    /// Moves a card as Balatro does (card.lua, moveable.lua): it sways a little, and under the
    /// pointer it bounces, grows and tilts.
    /// </summary>
    public class CardDragBehavior : Behavior<Control>
    {
        /// <summary>The most a card tilts toward the pointer, in degrees.</summary>
        private const double TiltStrength = 8;

        private static readonly object _timerLock = new();
        private static readonly HashSet<CardDragBehavior> _activeBehaviors = new();
        private static DispatcherTimer? _sharedTimer;

        private static void RegisterActive(CardDragBehavior behavior)
        {
            lock (_timerLock)
            {
                _activeBehaviors.Add(behavior);
                if (_sharedTimer == null)
                {
                    _sharedTimer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(UIConstants.AnimationFrameRateMs),
                    };
                    _sharedTimer.Tick += OnSharedTimerTick;
                }
                if (!_sharedTimer.IsEnabled)
                {
                    _sharedTimer.Start();
                }
            }
        }

        private static void UnregisterActive(CardDragBehavior behavior)
        {
            lock (_timerLock)
            {
                _activeBehaviors.Remove(behavior);
                if (_activeBehaviors.Count == 0 && _sharedTimer is { IsEnabled: true })
                {
                    _sharedTimer.Stop();
                }
            }
        }

        private static void OnSharedTimerTick(object? sender, EventArgs e)
        {
            CardDragBehavior[] snapshot;
            lock (_timerLock)
            {
                if (_activeBehaviors.Count == 0)
                {
                    _sharedTimer?.Stop();
                    return;
                }
                snapshot = new CardDragBehavior[_activeBehaviors.Count];
                _activeBehaviors.CopyTo(snapshot);
            }

            foreach (var behavior in snapshot)
            {
                behavior.UpdateTransforms();
            }
        }

        private DateTime _startTime;
        private double _cardId;
        private Point? _pointer; // on the hitbox, while it is over the card
        private bool _isPressed;
        private DateTime? _juiceStartTime;
        private readonly SkewTransform _skew = new();
        private readonly RotateTransform _rotate = new();
        private readonly ScaleTransform _scale = new(1, 1);
        private readonly TranslateTransform _translate = new();
        private Control? _hitbox;

        /// <summary>How strongly the card bounces when the pointer comes over it.</summary>
        public static readonly StyledProperty<double> JuiceAmountProperty =
            AvaloniaProperty.Register<CardDragBehavior, double>(
                nameof(JuiceAmount),
                UIConstants.CardJuiceScaleFactor
            );

        public double JuiceAmount
        {
            get => GetValue(JuiceAmountProperty);
            set => SetValue(JuiceAmountProperty, value);
        }

        protected override void OnAttached()
        {
            base.OnAttached();

            if (AssociatedObject is not { } card)
                return;

            // Each card sways in its own time.
            _cardId = Random.Shared.NextDouble() * 100;
            _startTime = DateTime.Now;

            // The picture moves; what the pointer touches stands still, or the card would move
            // away from under it. In a panel those are two children, told apart by hit testing.
            var children = (card as Panel)?.Children;
            _hitbox = children?.FirstOrDefault(c => c.IsHitTestVisible) ?? card;
            var picture =
                children?.FirstOrDefault(c => !c.IsHitTestVisible)
                ?? children?.FirstOrDefault()
                ?? (card as Decorator)?.Child
                ?? card;
            picture.RenderTransformOrigin = RelativePoint.Center;
            picture.RenderTransform = new TransformGroup { Children = { _skew, _rotate, _scale, _translate } };

            _hitbox.PointerEntered += OnPointerEntered;
            _hitbox.PointerExited += OnPointerExited;
            _hitbox.PointerMoved += OnPointerMoved;
            _hitbox.PointerPressed += OnPointerPressed;
            _hitbox.PointerReleased += OnPointerReleased;
            _hitbox.PointerCaptureLost += OnPointerCaptureLost;

            card.AttachedToVisualTree += OnVisualTreeAttached;
            card.DetachedFromVisualTree += OnVisualTreeDetached;

            if (TopLevel.GetTopLevel(card) != null)
                RegisterActive(this);
        }

        protected override void OnDetaching()
        {
            base.OnDetaching();

            if (AssociatedObject != null)
            {
                AssociatedObject.AttachedToVisualTree -= OnVisualTreeAttached;
                AssociatedObject.DetachedFromVisualTree -= OnVisualTreeDetached;
            }

            if (_hitbox != null)
            {
                _hitbox.PointerEntered -= OnPointerEntered;
                _hitbox.PointerExited -= OnPointerExited;
                _hitbox.PointerMoved -= OnPointerMoved;
                _hitbox.PointerPressed -= OnPointerPressed;
                _hitbox.PointerReleased -= OnPointerReleased;
                _hitbox.PointerCaptureLost -= OnPointerCaptureLost;
            }

            UnregisterActive(this);
        }

        private void OnVisualTreeAttached(object? sender, VisualTreeAttachmentEventArgs e) => RegisterActive(this);

        private void OnVisualTreeDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            _pointer = null;
            _isPressed = false;
            UnregisterActive(this);
        }

        private void OnPointerEntered(object? sender, PointerEventArgs e)
        {
            _pointer = e.GetPosition(_hitbox);
            // In front of its neighbours, which it grows over.
            AssociatedObject?.ZIndex = 1000;
            // One bounce at a time, or the edge of a card would set it off again and again.
            _juiceStartTime ??= DateTime.Now;
        }

        private void OnPointerExited(object? sender, PointerEventArgs e)
        {
            _pointer = null;
            AssociatedObject?.ZIndex = 0;
        }

        private void OnPointerMoved(object? sender, PointerEventArgs e)
        {
            if (_pointer is null)
                return;
            _pointer = e.GetPosition(_hitbox);
            UpdateTransforms(); // now, not at the next tick
        }

        private void OnPointerPressed(object? sender, PointerPressedEventArgs e) => _isPressed = true;

        private void OnPointerReleased(object? sender, PointerReleasedEventArgs e) => _isPressed = false;

        private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _isPressed = false;

        private void UpdateTransforms()
        {
            if (AssociatedObject is not { IsEffectivelyVisible: true } || _hitbox is null)
                return;

            var now = DateTime.Now;
            double skewX = 0, skewY = 0, angle = 0;
            if (_pointer is { } at && _hitbox.Bounds is { Width: > 0, Height: > 0 } bounds)
            {
                // Tilts toward the pointer (card.lua:4378), and is held still while it is pressed.
                if (!_isPressed)
                {
                    var x = at.X / bounds.Width;
                    var y = at.Y / bounds.Height;
                    var tilt = Math.Abs(x + y - 1) * TiltStrength;
                    skewX = -(2 * y - 1) * tilt;
                    skewY = -(2 * x - 1) * tilt;
                }
            }
            else
            {
                // Breathes.
                var time = (now - _startTime).TotalSeconds * (1.56 + (_cardId / 1.14212) % 1) + _cardId / 1.35122;
                angle = UIConstants.CardAmbientTiltMultiplier * (0.5 + Math.Cos(time)) * 3;
            }
            _skew.AngleX = skewX;
            _skew.AngleY = skewY;
            _rotate.Angle = angle;

            var scale = _pointer is null ? 1 : 1.12;
            double moveX = 0, moveY = 0;
            if (_juiceStartTime is { } started && !_isPressed)
            {
                var elapsed = (now - started).TotalSeconds;
                var left = 1 - elapsed / UIConstants.JuiceDurationSeconds;
                if (left > 0)
                {
                    scale = 1 + JuiceAmount * Math.Sin(UIConstants.JuiceBounceFrequency * elapsed) * Math.Pow(left, 3);
                    var wobble = JuiceAmount * UIConstants.CardJuiceRotationFactor * Math.Pow(left, 2);
                    moveX = wobble * 10 * Math.Sin(UIConstants.JuiceWobbleFrequency * elapsed);
                    moveY = wobble * 5 * Math.Cos(UIConstants.JuiceWobbleFrequency * elapsed * 0.7);
                }
                else
                {
                    _juiceStartTime = null;
                }
            }
            _scale.ScaleX = _scale.ScaleY = scale;
            _translate.X = moveX;
            _translate.Y = moveY;
        }
    }
}
