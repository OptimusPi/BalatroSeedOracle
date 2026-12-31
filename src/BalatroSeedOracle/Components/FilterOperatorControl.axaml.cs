using System;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using BalatroSeedOracle.Constants;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Components
{
    public partial class FilterOperatorControl : UserControl
    {
        // Tracked separately from DataContext so a reassignment unsubscribes the actual
        // previous item's Children collection instead of leaking a subscription to it.
        private FilterOperatorItem? _subscribedOperatorItem;

        public FilterOperatorControl()
        {
            InitializeComponent();

            Helpers.DebugLogger.Log("FilterOperatorControl", "Constructor called");

            // Set up the operator control
            DataContextChanged += (s, e) =>
            {
                if (_subscribedOperatorItem != null)
                {
                    _subscribedOperatorItem.Children.CollectionChanged -=
                        OnChildrenCollectionChanged;
                    _subscribedOperatorItem = null;
                }

                if (DataContext is FilterOperatorItem operatorItem)
                {
                    Helpers.DebugLogger.Log(
                        "FilterOperatorControl",
                        $"DataContext set - Type: {operatorItem.OperatorType}, Children: {operatorItem.Children.Count}"
                    );

                    // Subscribe to Children collection changes to update fanned layout
                    operatorItem.Children.CollectionChanged += OnChildrenCollectionChanged;
                    _subscribedOperatorItem = operatorItem;

                    // Initial layout update
                    UpdateFannedLayout();

                    Helpers.DebugLogger.Log(
                        "FilterOperatorControl",
                        "UpdateFannedLayout() called from DataContext"
                    );
                }
                else
                {
                    Helpers.DebugLogger.Log(
                        "FilterOperatorControl",
                        "DataContext changed but not FilterOperatorItem"
                    );
                }
            };
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (_subscribedOperatorItem == null && DataContext is FilterOperatorItem operatorItem)
            {
                operatorItem.Children.CollectionChanged += OnChildrenCollectionChanged;
                _subscribedOperatorItem = operatorItem;
                UpdateFannedLayout();
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            if (_subscribedOperatorItem != null)
            {
                _subscribedOperatorItem.Children.CollectionChanged -=
                    OnChildrenCollectionChanged;
                _subscribedOperatorItem = null;
            }
            base.OnDetachedFromVisualTree(e);
        }

        private void OnChildrenCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // Update the fanned card layout whenever children change
            UpdateFannedLayout();
        }

        private void UpdateFannedLayout()
        {
            if (DataContext is not FilterOperatorItem operatorItem)
                return;

            if (ChildrenItemsControl == null)
                return;

            // Wait for the visual tree to be FULLY rendered (Background priority runs after layout/render)
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    CalculateFannedPositions(operatorItem);
                },
                Avalonia.Threading.DispatcherPriority.Background
            );
        }

        private void CalculateFannedPositions(FilterOperatorItem operatorItem)
        {
            // Only the 5+ layout (FannedCardsHost) carries the transforms; the
            // side-by-side layout for fewer cards needs none.
            if (FannedCardsHost == null)
                return;

            int count = operatorItem.Children.Count;
            if (count == 0)
                return;

            // Enhanced fanning parameters for dramatic poker hand effect
            double cardWidth = UIConstants.JokerSpriteWidth;

            // Adjust parameters based on card count for optimal visual effect
            double baseAngle;
            double angleDelta;
            double xOffset;
            double yArcHeight;

            if (count == 1)
            {
                // Single card - no rotation, centered
                baseAngle = 0;
                angleDelta = 0;
                xOffset = 0;
                yArcHeight = 0;
            }
            else if (count == 2)
            {
                // Two cards - slight spread
                baseAngle = -8.0;
                angleDelta = 16.0;
                xOffset = 22.0;
                yArcHeight = 3.0;
            }
            else if (count <= 4)
            {
                // 3-4 cards - moderate fan
                baseAngle = -12.0;
                angleDelta = 24.0 / (count - 1);
                xOffset = 20.0;
                yArcHeight = 8.0;
            }
            else if (count <= 6)
            {
                // 5-6 cards - fuller fan
                baseAngle = -15.0;
                angleDelta = 30.0 / (count - 1);
                xOffset = 18.0;
                yArcHeight = 12.0;
            }
            else
            {
                // 7+ cards - dramatic poker hand fan
                baseAngle = -18.0;
                angleDelta = 36.0 / (count - 1);
                xOffset = 15.0;
                yArcHeight = 15.0;
            }

            // Center the fan on the panel's origin, which sits at the host's top centre:
            // the first card's left edge starts half the fan's width to the left of it.
            double totalWidth = (count - 1) * xOffset + cardWidth;
            double startX = -totalWidth / 2.0;

            // Apply transforms to each card container: the tagged top-level Border of each
            // fanned item (the card inside has Borders of its own).
            var containers = FannedCardsHost
                .GetVisualDescendants()
                .OfType<Border>()
                .Where(b => (b.Tag as string) == "fannedCard")
                .ToList();

            for (int i = 0; i < Math.Min(count, containers.Count); i++)
            {
                var container = containers[i];
                if (container.RenderTransform is not TransformGroup transformGroup)
                    continue;

                // Calculate angle for this card (alternating left/right from center)
                double normalizedPosition = count > 1 ? (double)i / (count - 1) : 0.5;
                double angle = baseAngle + (i * angleDelta);

                // Calculate position with arc effect (cards curve upward at edges)
                double x = startX + (i * xOffset);

                // Parabolic arc: higher at edges, lower in center
                double centerOffset = normalizedPosition - 0.5; // -0.5 to 0.5
                double y = yArcHeight * (4 * centerOffset * centerOffset); // Parabola formula

                // Update transforms
                if (transformGroup.Children.Count >= 2)
                {
                    if (transformGroup.Children[0] is RotateTransform rotateTransform)
                    {
                        rotateTransform.Angle = angle;
                    }

                    if (transformGroup.Children[1] is TranslateTransform translateTransform)
                    {
                        translateTransform.X = x;
                        translateTransform.Y = y;
                    }
                }

                // Set Z-Index so cards on the right appear in front
                // Use high base value (100) to ensure cards render above operator borders
                container.ZIndex = 100 + i;
            }
        }
    }
}
