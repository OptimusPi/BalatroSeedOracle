using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// The app's small dialogs: a message, a yes or no, a line of text. The main window owns them, so
/// they are truly modal, centered on the app and cannot fall behind it. Escape and closing the
/// dialog mean no. Calls from background threads are marshalled to the UI thread.
/// </summary>
public static class ModalHelper
{
    public static Task ShowMessageAsync(string title, string message) => ShowAsync(title, Message(message), null, "OK");

    /// <summary>True only when the confirming button, labelled with what it does, was pressed.</summary>
    public static Task<bool> ShowConfirmationAsync(string title, string message, string confirm, Window? owner = null) =>
        ShowAsync(title, Message(message), confirm, "Cancel", owner: owner);

    /// <summary>
    /// Ask what to do with unsaved changes. Escape and closing the dialog mean stay, so nothing is
    /// thrown away without its own button being pressed.
    /// </summary>
    public static async Task<UnsavedChoice> AskToSaveAsync(string title, string message, Window? owner)
    {
        var discarded = false;
        var save = await ShowAsync(title, Message(message), "Save", "Keep editing", danger: false, ("Don't save", () => discarded = true), owner);
        return save ? UnsavedChoice.Save : discarded ? UnsavedChoice.Discard : UnsavedChoice.Stay;
    }

    /// <summary>The trimmed text, or null when it was cancelled or left empty.</summary>
    public static async Task<string?> PromptAsync(string title, string text, string confirm)
    {
        TextBox? input = null;
        var confirmed = await ShowAsync(title, () => input = new TextBox { Text = text, FontSize = 18 }, confirm, "Cancel", danger: false);
        var typed = input?.Text?.Trim();
        return confirmed && !string.IsNullOrEmpty(typed) ? typed : null;
    }

    private static Func<Control> Message(string text) =>
        () => new TextBlock
        {
            Text = text,
            FontSize = 18,
            Foreground = Brush("White"),
            TextWrapping = TextWrapping.Wrap,
        };

    private static async Task<bool> ShowAsync(string title, Func<Control> content, string? confirm, string close, bool danger = true, (string Text, Action Chosen)? other = null, Window? owner = null)
    {
        if (!Dispatcher.UIThread.CheckAccess())
            return await Dispatcher.UIThread.InvokeAsync(() => ShowAsync(title, content, confirm, close, danger, other, owner));

        try
        {
            var dialog = Build(title, content(), confirm, close, danger, other);
            if ((owner ?? TopLevelHelper.GetTopLevel()) is Window { IsVisible: true } window)
                return await dialog.ShowDialog<bool?>(window) == true;

            DebugLogger.LogError(nameof(ModalHelper), $"No window to show '{title}' on");
        }
        catch (Exception ex)
        {
            DebugLogger.LogError(nameof(ModalHelper), $"Cannot show dialog '{title}': {ex.Message}");
        }
        return false;
    }

    /// <summary>
    /// The dialog itself. It closes with true for the confirming button, and with false for the
    /// others, after calling <paramref name="other"/>'s action when it was that one.
    /// </summary>
    public static Window Build(string title, Control content, string? confirm, string close, bool danger, (string Text, Action Chosen)? other = null)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 480,
            MaxHeight = 640,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowDecorations = WindowDecorations.None,
            Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 12,
            Margin = new Thickness(20, 0, 20, 20),
        };
        if (confirm is not null)
            buttons.Children.Add(Button(confirm, danger ? "btn-red" : "btn-blue", isDefault: !danger, result: true));
        if (other is { } third)
        {
            var button = Button(third.Text, "btn-red", isDefault: false, result: false, third.Chosen);
            buttons.Children.Add(button);
        }
        // Enter never confirms something destructive.
        buttons.Children.Add(Button(close, danger ? "btn-blue" : other is null ? "btn-red" : "btn-orange", isDefault: danger, result: false));

        var header = new Border
        {
            Background = Brush("ModalGrey"),
            CornerRadius = new CornerRadius(13, 13, 0, 0),
            Padding = new Thickness(20, 12),
            Child = new TextBlock
            {
                Text = title,
                FontSize = 20,
                Foreground = Brush("White"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
            },
        };
        var body = new ScrollViewer { Content = content, Padding = new Thickness(24) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        dialog.Content = new Border
        {
            Background = Brush("DarkBackground"),
            BorderBrush = Brush("ModalBorder"),
            BorderThickness = new Thickness(3),
            CornerRadius = new CornerRadius(16),
            Child = new DockPanel { Children = { header, buttons, body } },
        };

        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                dialog.Close(false);
        };
        if (content is TextBox input)
            dialog.Opened += (_, _) =>
            {
                input.Focus();
                input.SelectAll();
            };
        return dialog;

        Button Button(string text, string style, bool isDefault, bool result, Action? chosen = null)
        {
            var button = new Button { Content = text, Classes = { style }, MinWidth = 120, Height = 45, IsDefault = isDefault };
            button.Click += (_, _) =>
            {
                chosen?.Invoke();
                dialog.Close(result);
            };
            return button;
        }
    }

    private static IBrush? Brush(string key) => Application.Current?.FindResource(key) as IBrush;
}

/// <summary>What to do with changes that aren't saved.</summary>
public enum UnsavedChoice
{
    Stay,
    Save,
    Discard,
}
