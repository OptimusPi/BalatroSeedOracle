using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// One entry in the editor's completion list. Picking it replaces the token being typed
/// (identifier characters only — the completion window's segment may include a leading
/// <c>-</c> or quote, which is kept) with <see cref="Text"/>, plus <see cref="Suffix"/>.
/// </summary>
public sealed class JamlCompletionData : ICompletionData
{
    public JamlCompletionData(JamlCompletion completion, string suffix = "")
    {
        Completion = completion;
        Suffix = suffix;
    }

    public JamlCompletion Completion { get; }

    /// <summary>Text appended after the name, e.g. <c>": "</c> after a clause key.</summary>
    public string Suffix { get; }

    public IImage? Image => null;

    public string Text => Completion.Text;

    public object Content => Completion.Text;

    public object Description => $"{Completion.Text} — {Completion.Detail}";

    public double Priority => 0;

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
    {
        var document = textArea.Document;
        var end = Math.Min(completionSegment.EndOffset, document.TextLength);
        // Replace the identifier being typed, not the whole segment: the window may have opened
        // on the "-" of a list item or a quote, which stay.
        var start = JamlLanguage.TokenStart(document.GetText(0, end), end);
        var nextChar = end < document.TextLength ? document.GetCharAt(end) : '\n';
        var insert = Text + (nextChar is ':' or '"' ? "" : Suffix);

        // "boss:" + pick → "boss: TheEye", not "boss:TheEye".
        if (start > 0 && document.GetCharAt(start - 1) is ':' or '-' or ',')
            insert = " " + insert;

        // A picked key leaves the caret at "key: "; the first letter typed there opens the
        // key's values (boss names after "boss: "), via the editor's auto-trigger.
        document.Replace(start, end - start, insert);
    }
}

/// <summary>
/// Context-aware completions for the JAML filter editor, straight from the engine's vocabulary
/// (<see cref="FilterVocabulary"/>): root keys at column zero, clause keys after <c>- </c> in a
/// must/should/mustNot list, a clause's own keys under it, and the enum names a key takes after
/// <c>key: </c> (boss names after <c>boss: </c>, decks after <c>deck: </c>, …).
/// </summary>
public static class JamlAutocompletionHelper
{
    public static IReadOnlyList<ICompletionData> GetCompletionsForContext(string textBeforeCursor) =>
        [.. JamlLanguage.Complete(textBeforeCursor).Select(c => new JamlCompletionData(c, SuffixFor(c)))];

    /// <summary>Keys complete as <c>key: </c> so the value can be typed straight away.</summary>
    private static string SuffixFor(JamlCompletion completion) =>
        completion.Kind == JamlCompletionKind.Value ? "" : ": ";
}
