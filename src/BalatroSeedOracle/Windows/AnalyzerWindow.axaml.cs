using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using BalatroSeedOracle.Features.Analyzer;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.ViewModels;

namespace BalatroSeedOracle.Windows
{
    /// <summary>
    /// Analyzer window for seed analysis.
    /// Uses direct x:Name field access (no FindControl anti-pattern).
    /// </summary>
    public partial class AnalyzerWindow : Window
    {
        private readonly AnalyzerViewModel _viewModel;

        public AnalyzerWindow()
            : this(new AnalyzerViewModel()) { }

        public AnalyzerWindow(AnalyzerViewModel viewModel)
        {
            _viewModel = viewModel;
            InitializeComponent();

            DataContext = _viewModel;

            // Direct x:Name field access - no FindControl!
            if (AnalyzerViewContent != null)
            {
                AnalyzerViewContent.DataContext = _viewModel;
            }
        }
    }
}
