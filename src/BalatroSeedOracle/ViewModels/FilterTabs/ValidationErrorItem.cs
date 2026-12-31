using Avalonia.Media;
using BalatroSeedOracle.Constants;
using BalatroSeedOracle.Helpers;

namespace BalatroSeedOracle.ViewModels.FilterTabs
{
    /// <summary>One line of the code tab's "Errors &amp; Warnings" list.</summary>
    public sealed record ValidationErrorItem(int LineNumber, int Column, string Message, JamlDiagnosticSeverity Severity)
    {
        public string SeverityIcon => Severity == JamlDiagnosticSeverity.Error ? "✗" : "⚠";

        public IBrush SeverityColor =>
            Severity == JamlDiagnosticSeverity.Error ? UIColors.StatusBad : UIColors.StatusWarn;
    }
}
