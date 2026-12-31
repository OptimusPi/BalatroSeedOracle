using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Constants;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels.FilterTabs;

namespace BalatroSeedOracle.Components.FilterTabs
{
    /// <summary>
    /// The card builder's view: cards are dragged from the shelf, the tray and the two boxes with
    /// the mouse, and a right-click on a card in a box opens its settings.
    /// </summary>
    public partial class VisualBuilderTab : UserControl
    {
        private const string MustBox = "MustDropZone";
        private const string ShouldBox = "ShouldDropZone";

        /// <summary>How far the pointer goes before a press is a drag; less is a click.</summary>
        private const double DragThreshold = 6;

        /// <summary>
        /// What is dragged, from the press on. Every point is in the coordinates of
        /// <c>DragAdornerLayer</c>: the window scales the whole app, so its own points don't fit here.
        /// </summary>
        private sealed class Drag(FilterItem item, Control source, string? fromBox, Point pressed)
        {
            public FilterItem Item { get; } = item;
            public Control Source { get; } = source;

            /// <summary>The box it is in, or null when it comes from the shelf or the tray.</summary>
            public string? FromBox { get; } = fromBox;
            public Point Pressed { get; } = pressed;

            /// <summary>The picture under the cursor, once the drag has begun.</summary>
            public Border? Ghost { get; set; }
            public TranslateTransform Position { get; } = new();
            public RotateTransform Lean { get; } = new();
            public Point Home { get; set; }
            public Point Grip { get; set; }
            public Point Target { get; set; }

            /// <summary>Let go where nothing takes it: it slides back and is no longer led by the mouse.</summary>
            public bool IsReturning { get; set; }
        }

        private Drag? _drag;
        private TopLevel? _topLevel;
        private ObservableCollection<FilterItem>? _tray;
        private readonly DispatcherTimer _ghostTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

        public VisualBuilderTab()
        {
            InitializeComponent();
            _ghostTimer.Tick += (_, _) => MoveGhost();
            // The parent sets the DataContext; this view is kept and shown again between tabs.
            DataContextChanged += (_, _) => WatchTray();
        }

        private VisualBuilderTabViewModel? ViewModel => DataContext as VisualBuilderTabViewModel;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            // On the window, so a drag is followed wherever the pointer goes.
            _topLevel = TopLevel.GetTopLevel(this);
            if (_topLevel is not null)
            {
                _topLevel.PointerMoved += OnPointerMovedOnWindow;
                _topLevel.PointerReleased += OnPointerReleasedOnWindow;
            }
            WatchTray();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            EndDrag();
            if (_topLevel is not null)
            {
                _topLevel.PointerMoved -= OnPointerMovedOnWindow;
                _topLevel.PointerReleased -= OnPointerReleasedOnWindow;
                _topLevel = null;
            }
            WatchTray(stop: true);
            base.OnDetachedFromVisualTree(e);
        }

        #region The tray's fan of cards

        private void WatchTray(bool stop = false)
        {
            if (_tray is not null)
                _tray.CollectionChanged -= OnTrayChanged;
            _tray = stop ? null : ViewModel?.UnifiedOperator.Children;
            if (_tray is null)
                return;
            _tray.CollectionChanged += OnTrayChanged;
            OnTrayChanged(null, null);
        }

        // Once the new card is in the visual tree.
        private void OnTrayChanged(object? sender, NotifyCollectionChangedEventArgs? e) =>
            Dispatcher.UIThread.Post(FanTray, DispatcherPriority.Background);

        private void FanTray()
        {
            int count = _tray?.Count ?? 0;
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
                xOffset = 25.0;
                yArcHeight = 3.0;
            }
            else if (count <= 4)
            {
                // 3-4 cards - moderate fan
                baseAngle = -12.0;
                angleDelta = 24.0 / (count - 1);
                xOffset = 22.0;
                yArcHeight = 8.0;
            }
            else if (count <= 6)
            {
                // 5-6 cards - fuller fan
                baseAngle = -15.0;
                angleDelta = 30.0 / (count - 1);
                xOffset = 20.0;
                yArcHeight = 12.0;
            }
            else
            {
                // 7+ cards - dramatic poker hand fan
                baseAngle = -18.0;
                angleDelta = 36.0 / (count - 1);
                xOffset = 17.0;
                yArcHeight = 15.0;
            }

            // Center the fan horizontally
            double totalWidth = (count - 1) * xOffset + cardWidth;
            double startX = -totalWidth / 2.0 + cardWidth / 2.0;

            // Apply transforms to each card container. Match only the tagged
            // top-level transform Border (the card now contains a FilterItemCard
            // and a remove button with their own inner Borders).
            var containers = UnifiedTrayItemsControl
                .GetVisualDescendants()
                .OfType<Border>()
                .Where(b => (b.Tag as string) == "trayCard")
                .ToList();

            for (int i = 0; i < Math.Min(count, containers.Count); i++)
            {
                var container = containers[i];
                if (container.RenderTransform is not TransformGroup transformGroup)
                    continue;

                // Calculate angle for this card
                double normalizedPosition = count > 1 ? (double)i / (count - 1) : 0.5;
                double angle = baseAngle + (i * angleDelta);

                // Calculate position with arc effect
                double x = startX + (i * xOffset);

                // Parabolic arc: the middle card is highest, the outer ones hang lower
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
                container.ZIndex = 100 + i;
            }
        }

        #endregion

        #region Dragging

        private void OnItemPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (sender is not Control { DataContext: FilterItem item } card)
                return;
            // A right-click opens the shelf card's menu, when the button is let go.
            if (e.GetCurrentPoint(card).Properties.IsRightButtonPressed)
                e.Handled = true;
            else
                Press(item, card, null, e);
        }

        private void OnDropZoneOperatorPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            // The settings of what was clicked: a card in the group, or the group itself.
            if (e.GetCurrentPoint(sender as Control).Properties.IsRightButtonPressed)
            {
                if ((e.Source as StyledElement)?.DataContext is FilterItem item)
                    ShowItemConfigPopup(item, sender as Control);
                e.Handled = true;
                return;
            }
            OnDropZoneItemPointerPressed(sender, e);
        }

        private void OnDropZoneItemPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (sender is not Control { DataContext: FilterItem item } card || ViewModel is not { } vm)
                return;
            if (e.GetCurrentPoint(card).Properties.IsRightButtonPressed)
            {
                ShowItemConfigPopup(item, card);
                e.Handled = true;
                return;
            }
            Press(item, card, vm.SelectedMust.Contains(item) ? MustBox : ShouldBox, e);
        }

        private void OnUnifiedTrayPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (sender is Control tray && ViewModel is { UnifiedOperator: { Children.Count: > 0 } group })
                Press(group, tray, null, e);
        }

        private void Press(FilterItem item, Control source, string? fromBox, PointerPressedEventArgs e)
        {
            if (_drag?.Ghost is null && e.GetCurrentPoint(source).Properties.IsLeftButtonPressed)
                _drag = new Drag(item, source, fromBox, e.GetPosition(DragAdornerLayer));
        }

        private void OnPointerMovedOnWindow(object? sender, PointerEventArgs e)
        {
            if (_drag is not { IsReturning: false } drag)
                return;
            // The button was let go where the app couldn't see it.
            if (!e.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
            {
                EndDrag();
                return;
            }

            var at = e.GetPosition(DragAdornerLayer);
            if (drag.Ghost is null)
            {
                var moved = at - drag.Pressed;
                if (moved.X * moved.X + moved.Y * moved.Y < DragThreshold * DragThreshold)
                    return;
                BeginDrag(drag);
            }

            drag.Target = at - drag.Grip;
            UnifiedTray.BorderThickness = new Thickness(drag.Item is not FilterOperatorItem && IsOver(at, UnifiedTray) ? 3 : 2);
        }

        private async void OnPointerReleasedOnWindow(object? sender, PointerReleasedEventArgs e)
        {
            if (e.InitialPressMouseButton != MouseButton.Left || _drag is not { IsReturning: false } drag)
                return;
            try
            {
                if (drag.Ghost is null || ViewModel is not { } vm || Drop(vm, drag, e.GetPosition(DragAdornerLayer)))
                    return;

                // Nowhere it can go: it slides back. It never left the place it came from.
                drag.IsReturning = true;
                drag.Target = drag.Home;
                await Task.Delay(250);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("VisualBuilderTab", $"Dropping {drag.Item.Name} failed: {ex.Message}");
            }
            finally
            {
                if (_drag == drag)
                    EndDrag();
            }
        }

        /// <summary>Lift the card: its picture goes under the cursor and the places that take it light up.</summary>
        private void BeginDrag(Drag drag)
        {
            var group = drag.Item as FilterOperatorItem;
            var picture = PictureOf(drag);
            drag.Home = picture.TranslatePoint(default, DragAdornerLayer) ?? drag.Pressed;
            drag.Target = drag.Home;
            (drag.Position.X, drag.Position.Y) = (drag.Home.X, drag.Home.Y);

            Control card = group is null
                ? new FilterItemCard { DataContext = CloneFilterItem(drag.Item) }
                : new FilterOperatorControl { DataContext = group, MinWidth = 300, Opacity = 0.95 };
            // A wide tray is dragged by a smaller picture, which has to stay under the cursor.
            var grip = drag.Pressed - drag.Home;
            drag.Grip = group is null ? grip : new Point(Math.Clamp(grip.X, 0, 280), Math.Clamp(grip.Y, 0, 110));

            drag.Ghost = new Border
            {
                Background = Brushes.Transparent,
                Child = card,
                RenderTransform = new TransformGroup { Children = { drag.Lean, drag.Position } },
                RenderTransformOrigin = new RelativePoint(0.5, 0.8, RelativeUnit.Relative),
            };
            DragAdornerLayer.Children.Add(drag.Ghost);
            _ghostTimer.Start();

            if (drag.Source != UnifiedTray)
                drag.Source.Opacity = 0;
            drag.Item.IsBeingDragged = group is null;

            MustDropOverlay.IsVisible = drag.FromBox != MustBox;
            // Banned cards only make sense in Must.
            ShouldDropOverlay.IsVisible = drag.FromBox != ShouldBox && group is not { OperatorType: "BannedItems" };
            ReturnOverlay.IsVisible = drag.FromBox is not null;
            FavoritesDropOverlay.IsVisible = group is null;
        }

        /// <summary>The part of what was pressed that looks like the card, without the space around it.</summary>
        private static Control PictureOf(Drag drag)
        {
            // A shelf card is pressed through a transparent border that lies beside it.
            var around = (drag.Source.GetVisualParent() ?? drag.Source).GetVisualDescendants().OfType<UserControl>()
                .FirstOrDefault(c => c.DataContext == drag.Item && c is FilterItemCard or FilterOperatorControl);
            return around is FilterItemCard { Content: Control card } ? card : around ?? drag.Source;
        }

        private void MoveGhost()
        {
            if (_drag is not { Ghost: not null } drag)
                return;
            var left = drag.Target - new Point(drag.Position.X, drag.Position.Y);
            drag.Position.X += left.X * 0.3;
            drag.Position.Y += left.Y * 0.3;
            drag.Lean.Angle = Math.Clamp(left.X * -0.5, -15, 15);
        }

        private void EndDrag()
        {
            if (_drag is not { } drag)
                return;
            _drag = null;
            _ghostTimer.Stop();
            if (drag.Ghost is null)
                return;

            DragAdornerLayer.Children.Remove(drag.Ghost);
            drag.Source.Opacity = 1;
            drag.Item.IsBeingDragged = false;
            UnifiedTray.BorderThickness = new Thickness(2);
            foreach (var overlay in new[] { MustDropOverlay, ShouldDropOverlay, ReturnOverlay, FavoritesDropOverlay })
                overlay.IsVisible = false;
        }

        private bool IsOver(Point at, Control control) =>
            DragAdornerLayer.TranslatePoint(at, control) is { } inside && new Rect(control.Bounds.Size).Contains(inside);

        /// <summary>
        /// Put a dragged card or group where it was let go. A card in the filter is moved there as
        /// it is; one from the shelf stays on the shelf and a copy is added. False when nothing
        /// there takes it.
        /// </summary>
        private bool Drop(VisualBuilderTabViewModel vm, Drag drag, Point at)
        {
            var dragged = drag.Item;
            var group = dragged as FilterOperatorItem;

            FilterItem Take()
            {
                if (drag.FromBox is null)
                    return CloneFilterItem(dragged);
                vm.RemoveItem(dragged);
                return dragged;
            }

            if (group is null && IsOver(at, UnifiedTray))
            {
                vm.UnifiedOperator.Children.Add(Take());
            }
            else if (group is null && IsOver(at, FavoritesDropOverlay))
            {
                vm.AddFavorite(dragged);
            }
            else if (IsOver(at, ItemGridBorder))
            {
                if (drag.FromBox is null)
                    return false;
                vm.RemoveItem(dragged);
            }
            else if (IsOver(at, MustDropZone) || IsOver(at, ShouldDropZone))
            {
                var must = IsOver(at, MustDropZone);
                if (drag.FromBox == (must ? MustBox : ShouldBox))
                    return true; // it is there already
                if (!must && group is { OperatorType: "BannedItems" })
                    return false;

                var box = must ? vm.SelectedMust : vm.SelectedShould;
                if (group is not null && group == vm.UnifiedOperator)
                    DropTray(group, box);
                else
                    box.Add(Take());
            }
            else
            {
                return false;
            }

            SoundEffectService.Instance.PlayCardDrop();
            return true;
        }

        /// <summary>Move the tray's cards into a box, as a group of their own; the tray is then empty.</summary>
        private static void DropTray(
            FilterOperatorItem tray,
            ObservableCollection<FilterItem> box
        )
        {
            var cards = tray.Children.ToList();
            tray.Children.Clear();

            // All banned cards are in one group.
            var banned = tray.OperatorType == "BannedItems";
            var group = banned
                ? box.OfType<FilterOperatorItem>().FirstOrDefault(g => g.OperatorType == "BannedItems")
                : null;
            var isNew = group is null;
            group ??= new FilterOperatorItem(tray.OperatorType)
            {
                DisplayName = tray.DisplayName,
                Name = tray.Name,
                Type = tray.Type,
                Category = tray.Category,
            };
            foreach (var card in cards)
            {
                card.IsInBannedItemsTray = banned;
                group.Children.Add(card);
            }
            if (isNew)
                box.Add(group);
        }

        private static FilterItem CloneFilterItem(FilterItem source)
        {
            return new FilterItem
            {
                Name = source.Name,
                Type = source.Type,
                Category = source.Category,
                DisplayName = source.DisplayName,
                ItemKey = source.ItemKey,
                ItemImage = source.ItemImage,
                IsFavorite = source.IsFavorite,
                Status = source.Status,
                Value = source.Value,
                Label = source.Label,
                Score = source.Score,
                MinCount = source.MinCount,
                Antes = source.Antes != null ? (int[])source.Antes.Clone() : null,
                Edition = source.Edition,
                Rank = source.Rank,
                Suit = source.Suit,
                Enhancement = source.Enhancement,
                Seal = source.Seal,
                Stickers =
                    source.Stickers != null ? new List<string>(source.Stickers) : null,
                IsInBannedItemsTray = source.IsInBannedItemsTray,
                Clause = source.Clause,
            };
        }

        #endregion

        #region A card's settings, and Start Over

        private void ShowItemConfigPopup(FilterItem item, Control? sourceControl)
        {
            var vm = DataContext as VisualBuilderTabViewModel;
            if (vm == null)
                return;

            if (PopupOverlay == null || PopupContent == null)
            {
                DebugLogger.LogError(
                    "VisualBuilderTab",
                    "Could not find PopupOverlay or PopupContent controls"
                );
                return;
            }

            // An empty and/or, or the Banned Items tray, has nothing to set.
            if (ViewModels.FiltersModalViewModel.ClauseFor(item) is not { } clause)
                return;

            var popupViewModel = new ViewModels.ItemConfigPanelViewModel(
                item,
                clause,
                isScored: !Holds(vm.SelectedMust, item),
                onApply: vm.TriggerAutoSave,
                onClose: () =>
                {
                    PopupOverlay.IsVisible = false;
                    PopupContent.Content = null;
                }
            );
            var configPanel = new Components.ItemConfigPanel { DataContext = popupViewModel };
            if (ItemPreviewContent != null)
                ItemPreviewContent.Content = new Components.FilterItemCard { DataContext = popupViewModel.Preview };

            // Show the overlay with the popup
            PopupContent.Content = configPanel;
            PopupOverlay.IsVisible = true;

            DebugLogger.Log("ItemConfig", $"Opened configuration panel for {item.DisplayName}");
        }

        /// <summary>Whether a zone holds the card, itself or inside an and/or.</summary>
        private static bool Holds(IEnumerable<FilterItem> zone, FilterItem item) =>
            zone.Any(card => card == item || (card is FilterOperatorItem group && Holds(group.Children, item)));

        /// <summary>
        /// Handle clicks on the overlay background (dismiss popup)
        /// </summary>
        private void OnOverlayBackgroundClick(object? sender, PointerPressedEventArgs e)
        {
            if (PopupOverlay != null && PopupContent != null)
            {
                PopupOverlay.IsVisible = false;
                PopupContent.Content = null;
            }

            e.Handled = true;
        }

        /// <summary>
        /// Handle clicks on popup content (prevent dismissal)
        /// </summary>
        private void OnPopupContentClick(object? sender, PointerPressedEventArgs e)
        {
            // Stop propagation to prevent overlay background click
            e.Handled = true;
        }

        // No pagination - categories are now directly clickable in left nav

        private async void OnStartOverClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (DataContext is not VisualBuilderTabViewModel vm)
                return;
            if (!await Helpers.ModalHelper.ShowConfirmationAsync("Start over?", "Clear everything in this filter and start fresh?", "Start over"))
                return;

            vm.ClearAllCommand.Execute(null);
            vm.SearchFilter = "";
            vm.SetCategory("Joker");
        }

        // NOTE: No hand-written InitializeComponent() override here. A parameterless
        // override shadows the source-generated InitializeComponent(bool) that wires the
        // x:Name fields (MustDropZone, ShouldDropZone, UnifiedTray, DragAdornerLayer, ...),
        // leaving them null -> SetupDropZones() silently attaches nothing and drag/drop dies.
        // The constructor's InitializeComponent() call binds to the generated overload.

        #endregion
    }
}
