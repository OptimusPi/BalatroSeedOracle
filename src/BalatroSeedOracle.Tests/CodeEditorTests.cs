using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using BalatroSeedOracle.Components.FilterTabs;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The code tab of the filter designer, used with the keyboard.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class CodeEditorTests(HeadlessAvaloniaFixture avalonia)
{
    private const string Filter = """
        name: Test
        description: the *best* one
        # keep this note
        must:
          - joker: Blueprint
        """;

    private void Editing(string text, Action<Window, TextEditor, JamlEditorTabViewModel> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var model = new JamlEditorTabViewModel { YamlContent = text };
            var window = new Window { Width = 1100, Height = 700, Content = new YAMLEditorTab { DataContext = model } };
            window.Show();
            Settle();
            try
            {
                var editor = window.GetVisualDescendants().OfType<TextEditor>().Single();
                editor.TextArea.Focus();
                test(window, editor, model);
            }
            finally
            {
                window.Close();
                model.Dispose();
            }
            return 0;
        });

    private static void Settle(int milliseconds = 40)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        do
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        } while (DateTime.UtcNow < until);
    }

    [Fact]
    public void Tab_ExpandsAClause() =>
        Editing("must:\n  - joker", (window, editor, _) =>
        {
            editor.CaretOffset = editor.Document.TextLength;
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Settle();
            Assert.Equal("must:\n  - joker: \n    antes: [1, 2, 3]", editor.Text.ReplaceLineEndings("\n"));
        });

    [Fact]
    public void AStarInADescription_IsNotAnError() =>
        Editing(Filter, (_, _, model) =>
        {
            Settle(800);
            Assert.Empty(model.ValidationErrors);
            Assert.False(model.HasError);
        });

    [Fact]
    public void Format_CanBeUndone() =>
        Editing(Filter, (window, editor, model) =>
        {
            Settle(800);
            var written = editor.Text;
            model.FormatYAMLCommand.Execute(null);
            Settle();
            Assert.NotEqual(written, editor.Text);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Settle();
            Assert.Equal(written, editor.Text);
            Assert.Equal(written, model.YamlContent);
        });

    [Fact]
    public void AClauseThatNeverMatches_IsListed_AndStillSyncs() =>
        Editing("must:\n  - joker: Blueprint\n  - boss: TheEye\n    antes: [1]\n", (_, editor, model) =>
        {
            Settle(800);
            var found = Assert.Single(model.ValidationErrors);
            Assert.Equal(3, found.LineNumber);
            Assert.Contains("never match", found.Message);
            Assert.True(model.HasErrors);
            Assert.False(model.HasError);

            model.RequestJumpToError(found.LineNumber, found.Column);
            Assert.StartsWith("TheEye", editor.Text[editor.CaretOffset..]);
        });

    [Fact]
    public void AnUnknownName_IsListed_AndStopsSyncing_UntilItIsFixed() =>
        Editing("must:\n  - joker: Bluprint\n", (_, editor, model) =>
        {
            Settle(800);
            Assert.Contains("Bluprint", Assert.Single(model.ValidationErrors).Message);
            Assert.True(model.HasError);

            editor.Text = "must:\n  - joker: Blueprint\n";
            Settle(800);
            Assert.Empty(model.ValidationErrors);
            Assert.False(model.HasError);
            Assert.Equal("", model.ErrorMessage);
        });

    [Fact]
    public void ThePreview_ShowsWhatTheFilterForbids() =>
        Editing("must:\n  - joker: Blueprint\nmustNot:\n  - joker: Joker\n", (_, _, model) =>
        {
            Settle(800);
            Assert.Equal(["Blueprint", "Joker"], model.PreviewItems.Select(i => i.Name));
            Assert.Equal([false, true], model.PreviewItems.Select(i => i.DebuffedOverlayImage is not null));
        });

    [Fact]
    public void AnotherFiltersText_CannotComeBackWithUndo() =>
        Editing(Filter, (window, editor, model) =>
        {
            model.YamlContent = "must:\n  - joker: Perkeo\n";
            Settle();
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Settle();
            Assert.Equal("must:\n  - joker: Perkeo\n", editor.Text);
        });
}
