using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using BalatroSeedOracle.Extensions;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.Views.Modals;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Motely;
using Motely.Filters;
using BsoLogger = BalatroSeedOracle.Helpers.DebugLogger;

namespace BalatroSeedOracle.ViewModels
{
    // Search mode enum
    public enum SearchMode
    {
        AllSeeds = 0,
        SingleSeed = 1,
        WordList = 2,
    }

    public partial class SearchModalViewModel
        : ObservableObject,
            IDisposable,
            BalatroSeedOracle.Helpers.IModalBackNavigable
    {
        private readonly UserProfileService _userProfileService;

        private Motely.IMotelySearch? _search;
        private System.Threading.CancellationTokenSource? _searchCts;
        private string[] _tallyLabels = Array.Empty<string>();

        /// <summary>A name for each score column, in the order of <see cref="Models.SearchResult.Scores"/>.</summary>
        public IReadOnlyList<string> TallyLabels => _tallyLabels;
        private Task? _searchCompletionTask;
        private SearchMode _runningMode;
        private string _currentSearchId = string.Empty;

        /// <summary>What the search looks for (see <see cref="Services.SearchSignature"/>).</summary>
        private string _searchSignature = string.Empty;

        /// <summary>The seed lake of the search: its id and its signature.</summary>
        private string _lakeId = string.Empty;

        // The search owns its own seed lake (Seeds/<filter>.txt). Matches always land on disk
        // (deduped). The UI list is only fed while the modal is on screen — when
        // minimized we stop posting to the UI entirely so the search never floods
        // the UI thread. Reopen reads counts/results back from here.
        private Services.SeedLakeSink? _resultSink;

        /// <summary>
        /// True while the search modal is off-screen (minimized to a desktop icon).
        /// Set by the View on minimize/restore. When true, result callbacks write to
        /// the seed sink only and skip all UI-thread posts.
        /// </summary>
        public bool IsMinimized { get; set; }

        /// <summary>Max rows kept in the live UI grid. The full set lives in the seed lake file.</summary>
        private const int MaxLiveResults = 5000;

        /// <summary>Most results allowed to wait for the UI thread at once. Past this the live grid
        /// skips a match (the seed lake still has it), so a filter that matches nearly every seed
        /// cannot queue results faster than the UI drains them and fill memory.</summary>
        private const int MaxPendingLiveResults = 256;

        private readonly Helpers.LiveResultGate _liveResults = new(MaxPendingLiveResults);

        /// <summary>Seed lake files are named after the filter — strip anything path-hostile.</summary>
        private static string SanitizeFilterId(string filterId)
        {
            if (string.IsNullOrWhiteSpace(filterId))
                return "search";
            var cleaned = new string(
                filterId.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray()
            );
            return string.IsNullOrWhiteSpace(cleaned) ? "search" : cleaned;
        }

        public Views.BalatroMainMenu? MainMenu { get; set; }

        // Callback for EDIT FILTER button (set by View) - takes filter path
        private Action<string?>? _editFilterRequestedAction;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(StartSearchCommand))]
        private bool _isSearching = false;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(StartSearchCommand))]
        private JamlConfig? _loadedConfig;

        [ObservableProperty]
        private int _selectedTabIndex = 0;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(FoundCount))]
        private MotelyProgress? _latestProgress;

        /// <summary>
        /// Optional: Active shader transition driven by search progress.
        /// When set, search progress (0-100%) will drive shader LERP between Start/End parameters.
        /// User can design custom transitions (e.g., dark red → bright blue as search progresses).
        /// </summary>
        public Models.VisualizerPresetTransition? ActiveSearchTransition { get; set; }

        // PROPER MVVM: Tab visibility controlled by ViewModel, not code-behind



        [ObservableProperty]
        private int _deckIndex = 0;

        [ObservableProperty]
        private int _stakeIndex = 0;

        [ObservableProperty]
        private int _lastKnownResultCount = 0;


        [ObservableProperty]
        private string? _currentFilterPath; // CRITICAL: Store the path to the loaded filter!

        [ObservableProperty]
        private string _deckSelection = "Red Deck";

        [ObservableProperty]
        private string _stakeSelection = "White";

        [ObservableProperty]
        private int _selectedDeckIndex = 0;

        [ObservableProperty]
        private int _selectedStakeIndex = 0;

        // Deck/Stake display properties
        public Avalonia.Media.IImage? DeckImage
        {
            get
            {
                var deckName = DeckDisplayValues[SelectedDeckIndex];
                return SpriteService.Instance.GetDeckImage(deckName);
            }
        }

        public Avalonia.Media.IImage? StakeOverlayImage
        {
            get
            {
                var stakeName = BalatroData.Stakes.Values.ElementAt(SelectedStakeIndex);
                return SpriteService.Instance.GetStakeImage(stakeName);
            }
        }

        public string DeckDescription
        {
            get
            {
                var deckName = DeckDisplayValues[SelectedDeckIndex];
                if (BalatroData.DeckDescriptions.TryGetValue(deckName, out var description))
                {
                    return description;
                }
                return "";
            }
        }

        // Deck/Stake display from Motely enums (no " Deck" / " Stake" suffix)
        public string[] DeckDisplayValues { get; } = Enum.GetNames(typeof(MotelyDeck));
        public string[] StakeDisplayValues { get; } = Enum.GetNames(typeof(MotelyStake));

        [ObservableProperty]
        private ObservableCollection<string> _availableWordLists = new();

        // Search Mode Properties
        [ObservableProperty]
        private SearchMode _selectedSearchMode = SearchMode.AllSeeds;

        public string[] SearchModeDisplayValues { get; } =
            new[] { "All Seeds", "Single Seed", "Word List" };

        [ObservableProperty]
        private string _seedInput = string.Empty;

        [ObservableProperty]
        private bool _continueFromLast = false;

        // Visibility properties for mode-specific controls
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsThreadsVisible), nameof(ThreadsUsed))]
        private bool _isSmartAutoMode = true;

        public bool IsThreadsVisible =>
            SelectedSearchMode == SearchMode.WordList || (SelectedSearchMode == SearchMode.AllSeeds && !IsSmartAutoMode);

        public bool IsSmartAutoVisible => SelectedSearchMode == SearchMode.AllSeeds;


        [ObservableProperty]
        private bool _isSeedInputVisible = false;

        [ObservableProperty]
        private bool _isWordListVisible = false;

        public bool CanMinimizeToDesktopVisible => _search is not null;

        [ObservableProperty]
        private int _selectedWordListIndex = 0;

        // Search parameters
        /// <summary>
        /// The Min Score spinner. -1 is the spinner's "Auto" (SpinnerControl, AllowAuto): the user
        /// has set no minimum, which is how a search starts. 0 and up is a minimum the user set.
        /// </summary>
        [ObservableProperty]
        private int _minScore = -1;

        /// <summary>
        /// The score floor handed to the engine. Null while Min Score is on Auto, so the engine
        /// takes the filter's own <c>cutoff:</c> (no floor when it has none); otherwise the
        /// Min Score the user set, which wins over the filter's.
        /// </summary>
        public int? EngineCutoff => MinScore < 0 ? null : MinScore;

        // Console
        [ObservableProperty]
        private string _consoleText = ConsoleHeader;

        private const string ConsoleHeader = "> Motely Search Console\n> Ready to search...\n";

        /// <summary>Lines the console TextBox shows. Re-shaping its text is the UI thread's
        /// cost per update, so the text is the last <see cref="MaxConsoleLines"/> lines, not
        /// everything since launch: an unbounded string froze the app within seconds of a
        /// search on a loose filter.</summary>
        private const int MaxConsoleLines = 200;

        private readonly Queue<string> _consoleLines = new();

        private DateTime _lastConsoleFlush;

        private bool _consoleFlushScheduled;

        // Stats properties
        [ObservableProperty]
        private double _progressPercent = 0.0;

        [ObservableProperty]
        private string _searchSpeed = "0 seeds/s";



        [ObservableProperty]
        private string _seedsProcessed = "0";

        [ObservableProperty]
        private string _timeElapsed = "00:00:00";

        [ObservableProperty]
        private string _estimatedTimeRemaining = "--:--:--";

        [ObservableProperty]
        private string _findRate = "0.00%";

        [ObservableProperty]
        private string _rarity = "--";

                public string CookButtonText
        {
            get
            {
                if (IsSearching)
                    return "Stop Search";
                return IsContinueVisible && ContinueFromLast ? "Resume Search" : "Start Search";
            }
        }

        public SearchModalViewModel(UserProfileService userProfileService)
        {
            _userProfileService = userProfileService;

            SearchResults = new ObservableCollection<Models.SearchResult>();

            // Set default values
            ThreadCount = Environment.ProcessorCount / 2;

            // Initialize dynamic tabs
            InitializeSearchTabs();
            CurrentTabContent = _searchTab ??= new Views.SearchModalTabs.SearchTab();

            // Initialize control visibility
            UpdateControlVisibility();
        }

        /// <summary>
        /// Open the analyze modal pre-loaded with the given seed. Called from ResultsTab grid event.
        /// </summary>
        /// <param name="seeds">The result list in on-screen order, for Left/Right paging.</param>
        public void OpenAnalyzeModalForSeed(string? seed, IReadOnlyList<string>? seeds = null)
        {
            if (string.IsNullOrWhiteSpace(seed) || MainMenu == null)
            {
                return;
            }

            MainMenu.ShowAnalyzerForSeed(seed, SearchedWith, seeds);
        }

        private (MotelyDeck Deck, MotelyStake Stake)? _searchedWith;

        /// <summary>The deck and stake the results are for: the last search's, whatever is chosen now.</summary>
        public (MotelyDeck Deck, MotelyStake Stake) SearchedWith =>
            _searchedWith ?? (LoadedConfig is { } config ? DeckAndStakeOf(config) : (MotelyDeck.Red, MotelyStake.White));

        /// <summary>True when the last search was stopped before its end.</summary>
        public bool WasStopped { get; private set; }

        /// <summary>
        /// Request the View to open the pop-out DataGridResultsWindow for the active search.
        /// Window construction stays in the View; the VM only supplies the data + raises the event.
        /// </summary>
        public void RequestPopOutResults()
        {
            ShowDataGridResultsRequested?.Invoke(this, (this, LoadedConfig?.Name));
            BsoLogger.Log("SearchModalViewModel", "Requested pop-out results window");
        }

        /// <summary>
        /// Save every seed this search has found, with its score and one column per scored clause,
        /// to a file the user picks.
        /// </summary>
        /// <returns>How it went, or nothing when no file was picked.</returns>
        public async Task<string> ExportSearchResultsAsync(TopLevel? topLevel)
        {
            var rows = ResultsToExport();
            if (topLevel is null || rows.Count == 0)
            {
                return Say("Nothing to export yet.");
            }

            try
            {
                var file = await topLevel.StorageProvider.SaveFilePickerAsync(
                    new Avalonia.Platform.Storage.FilePickerSaveOptions
                    {
                        Title = "Export Search Results",
                        DefaultExtension = "txt",
                        SuggestedFileName = $"search_results_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                    }
                );
                if (file is null)
                    return "";

                await using (var stream = await file.OpenWriteAsync())
                await using (var writer = new StreamWriter(stream))
                    await writer.WriteAsync(ResultsAsText(rows, _tallyLabels));
                return Say($"Exported {rows.Count:N0} seeds to {file.Name}");
            }
            catch (Exception ex)
            {
                BsoLogger.LogError("SearchModalViewModel", $"Export failed: {ex.Message}");
                return Say($"Export failed: {ex.Message}");
            }

            string Say(string message)
            {
                AddConsoleMessage(message);
                return message;
            }
        }

        /// <summary>
        /// The results on show, or everything in the seed lake when the search has found more than
        /// the live grid keeps.
        /// </summary>
        public IReadOnlyList<Models.SearchResult> ResultsToExport()
        {
            var shown = SearchResults.ToList();
            if (Math.Max(FoundCount, LastKnownResultCount) <= shown.Count || string.IsNullOrWhiteSpace(_lakeId))
                return shown;

            _resultSink?.Flush();
            var lakePath = Services.SeedLakeSink.SeedFilePath(null, _lakeId);
            if (!File.Exists(lakePath))
                return shown;

            try
            {
                var all = new List<Models.SearchResult>();
                foreach (var line in Services.SeedLakeSink.ReadLines(lakePath))
                {
                    if (Services.SeedLakeSink.TryParseLine(line, out var seed, out var score, out var scores))
                        all.Add(new Models.SearchResult { Seed = seed, TotalScore = score, Scores = scores });
                }
                return all.Count > shown.Count ? all : shown;
            }
            catch (IOException ex)
            {
                BsoLogger.LogError("SearchModalViewModel", $"Failed to read '{lakePath}': {ex.Message}");
                return shown;
            }
        }

        /// <summary>Tab-separated: Seed, Score, then a column per tally label.</summary>
        public static string ResultsAsText(IEnumerable<Models.SearchResult> results, IReadOnlyList<string> tallyLabels)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join('\t', new[] { "Seed", "Score" }.Concat(tallyLabels)));
            foreach (var result in results)
            {
                sb.Append(result.Seed).Append('\t').Append(result.TotalScore);
                for (int i = 0; i < tallyLabels.Count; i++)
                    sb.Append('\t').Append(i < result.Scores?.Length ? result.Scores[i].ToString() : "");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        public void DetachTabViews()
        {
            DetachControlFromParent(_searchTab);
            DetachControlFromParent(_resultsTab);
        }

        public void RefreshCurrentTabContent()
        {
            CurrentTabContent = null;
            DetachTabViews();
            CurrentTabContent = SelectedTabIndex switch
            {
                0 => _searchTab ??= new Views.SearchModalTabs.SearchTab(),
                1 => _resultsTab ??= new Views.SearchModalTabs.ResultsTab(),
                _ => null,
            };
        }

        internal static void DetachControlFromParent(Control? control)
        {
            if (control is null)
                return;

            if (control.Parent is ContentControl parentControl)
            {
                parentControl.Content = null;
            }
            if (control.Parent is Avalonia.Controls.Presenters.ContentPresenter parentPresenter)
            {
                parentPresenter.Content = null;
            }
            if (
                Avalonia.VisualTree.VisualExtensions.GetVisualParent(control)
                is Avalonia.Controls.Presenters.ContentPresenter visualPresenter
            )
            {
                if (visualPresenter.TemplatedParent is ContentControl templatedParent)
                {
                    templatedParent.Content = null;
                }
                visualPresenter.Content = null;
            }
        }

        partial void OnSelectedTabIndexChanged(int value)
        {
            RefreshCurrentTabContent();
        }

        partial void OnIsSearchingChanged(bool value)
        {
            StopSearchCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(IsContinueVisible));
            OnPropertyChanged(nameof(CookButtonText));
        }

        partial void OnContinueFromLastChanged(bool value) => OnPropertyChanged(nameof(CookButtonText));

        partial void OnMinScoreChanged(int value) => RefreshSavedProgress();

        partial void OnDeckSelectionChanged(string value) => RefreshSavedProgress();

        partial void OnStakeSelectionChanged(string value) => RefreshSavedProgress();

        /// <summary>Where this very search (filter, deck, stake and score) was stopped, or null.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsContinueVisible), nameof(ContinueText), nameof(CookButtonText))]
        private SearchResumeState? _savedProgress;

        public bool IsContinueVisible =>
            SavedProgress is not null && SelectedSearchMode == SearchMode.AllSeeds && !IsSearching;

        public string ContinueText =>
            SavedProgress is { TotalBatches: > 0 } saved
            && 100.0 * saved.LastCompletedBatch / saved.TotalBatches is >= 0.01 and var percent
                ? $"Continue from {percent:0.##}%"
                : "Continue where it stopped";

        /// <summary>Look up the saved progress again; continuing is the default when there is some.</summary>
        private void RefreshSavedProgress()
        {
            SavedProgress = LoadedConfig is { } config && !IsSearching ? FindSavedProgress(SignatureOf(config)) : null;
            ContinueFromLast = SavedProgress is not null;
        }

        private SearchResumeState? FindSavedProgress(string signature) =>
            _userProfileService.GetSearchState() is { LastCompletedBatch: > 0 } state
            && !string.IsNullOrEmpty(CurrentFilterPath)
            && string.Equals(state.ConfigPath, CurrentFilterPath, StringComparison.OrdinalIgnoreCase)
            // Batches an earlier version of the filter passed over may match this one.
            && state.Signature == signature
                ? state
                : null;

        private string SignatureOf(JamlConfig config)
        {
            var (deck, stake) = DeckAndStakeOf(config);
            return Services.SearchSignature.Of(config, deck, stake, EngineCutoff);
        }

        /// <summary>The deck and stake chosen on the screen, or the filter's own.</summary>
        private (MotelyDeck Deck, MotelyStake Stake) DeckAndStakeOf(JamlConfig config) =>
            (
                Enum.TryParse<MotelyDeck>(DeckSelection, true, out var deck) ? deck : config.Deck,
                Enum.TryParse<MotelyStake>(StakeSelection, true, out var stake) ? stake : config.Stake
            );

        /// <summary>
        /// Put back the deck, stake and score the filter was last searched with, if that search
        /// was stopped part way, so it can be continued.
        /// </summary>
        private void RestoreSavedSearch()
        {
            if (
                _userProfileService.GetSearchState() is { } state
                && string.Equals(state.ConfigPath, CurrentFilterPath, StringComparison.OrdinalIgnoreCase)
            )
            {
                var (deckIndex, stakeIndex, minScore) = (SelectedDeckIndex, SelectedStakeIndex, MinScore);
                SelectedDeckIndex = Math.Max(0, Array.IndexOf(DeckDisplayValues, state.Deck));
                SelectedStakeIndex = Math.Max(0, Array.IndexOf(StakeDisplayValues, state.Stake));
                MinScore = state.MinScore;
                RefreshSavedProgress();
                if (SavedProgress is not null)
                    return;
                (SelectedDeckIndex, SelectedStakeIndex, MinScore) = (deckIndex, stakeIndex, minScore);
            }
            RefreshSavedProgress();
        }

        #region Properties

        private Views.SearchModalTabs.SearchTab? _searchTab;
        private Views.SearchModalTabs.ResultsTab? _resultsTab;

        [ObservableProperty]
        private object? _currentTabContent;

        // Commands are auto-generated by [RelayCommand] attributes

        /// <summary>The number of threads chosen; SMART mode uses every one when searching all seeds.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ThreadsUsed))]
        private int _threadCount = Environment.ProcessorCount;

        public int ThreadsUsed =>
            SelectedSearchMode switch
            {
                SearchMode.SingleSeed => 1,
                SearchMode.AllSeeds when IsSmartAutoMode => MaxThreadCount,
                _ => ThreadCount,
            };

        public int MaxThreadCount { get; } = Environment.ProcessorCount; // Auto-detect CPU cores

        public double SearchProgress => LatestProgress?.PercentComplete ?? 0.0;
        public string ProgressText => LatestProgress?.ToString() ?? "No search active";
        public int ResultsCount => SearchResults.Count;

        /// <summary>Every match the running search has found. The live grid keeps only the
        /// best <see cref="MaxLiveResults"/>, so its count stops there; the engine's doesn't.</summary>
        public long FoundCount => Math.Max(Math.Max(LatestProgress?.MatchingSeeds ?? 0, _savedInAll), SearchResults.Count);

        /// <summary>For a continued search: every seed in its file, those from before it was stopped too.</summary>
        private long _savedInAll;
        private bool _isContinued;

        private void CountSavedInAll()
        {
            if (!_isContinued || _resultSink is not { } sink)
                return;
            _savedInAll = sink.Count;
            OnPropertyChanged(nameof(FoundCount));
        }

        public string CurrentSearchId => _currentSearchId;

        public ObservableCollection<TabItemViewModel> TabItems { get; } = new();
        public ObservableCollection<Models.SearchResult> SearchResults { get; }

        #endregion

        #region Events

        public event EventHandler? CloseRequested;
        public event EventHandler<(
            string searchId,
            string? configPath,
            string filterName
        )>? MinimizeToDesktopRequested;

        /// <summary>
        /// Raised by ResultsTab pop-out: the View constructs and shows the DataGridResultsWindow
        /// (window construction is a View concern; VM only supplies the data context).
        /// </summary>
        public event EventHandler<(SearchModalViewModel Search, string? FilterName)>? ShowDataGridResultsRequested;

        #endregion

        #region Command Implementations

        [RelayCommand(CanExecute = nameof(CanStartSearch))]
        private Task StartSearchAsync()
        {
            AddConsoleMessage("Starting search...");

            if (LoadedConfig is null)
            {
                AddConsoleMessage("No filter configuration loaded. Please load a filter first.");
                return Task.CompletedTask;
            }

            AddConsoleMessage($"Filter loaded: {LoadedConfig.Name}");
            AddConsoleMessage($"Search mode: {SearchModeDisplayValues[(int)SelectedSearchMode]}");

            string[]? seedList = null;
            if (SelectedSearchMode == SearchMode.SingleSeed)
            {
                if (!Motely.CliSearchMode.TryNormalizeSeed(SeedInput.Trim(), out var seed) || seed.Length == 0)
                {
                    AddConsoleMessage("Enter a seed: up to 8 letters and numbers.");
                    return Task.CompletedTask;
                }
                seedList = [seed];
            }
            else if (SelectedSearchMode == SearchMode.WordList)
            {
                seedList = SeedsOfChosenWordList();
                if (seedList is null)
                    return Task.CompletedTask;
            }

            try
            {
                RunSearch(LoadedConfig, seedList);
            }
            catch (Exception ex)
            {
                SearchFailed(ex);
            }
            return Task.CompletedTask;
        }

        /// <summary>Start the engine on these seeds, or on all of them. Throws when it won't start.</summary>
        private void RunSearch(JamlConfig config, string[]? seedList)
        {
            // One that finished is still here; its progress isn't this one's.
            _search?.Dispose();
            _search = null;

            var resumes = false;
            string? savedLake = null;
            _runningMode = SelectedSearchMode;
            WasStopped = false;
            _liveResults.ForgetBest();
            IsSearching = true;

            // Fresh search is on-screen by definition.
            IsMinimized = false;

            ClearResults();
            AddConsoleMessage(
                $"Starting search in {SearchModeDisplayValues[(int)SelectedSearchMode]} mode..."
            );

            // Direct engine call: JamlConfig → plan (tally metadata) + settings (search).
            var engineCutoff = EngineCutoff;
            var plan = MotelySearchBuilder.CreatePlan(config, engineCutoff);
            _tallyLabels = plan.TallyLabels.ToArray();

            var settings = MotelySearchBuilder.CreateSettings(config, engineCutoff);

            var (deck, stake) = DeckAndStakeOf(config);
            settings = settings.WithDeck(deck).WithStake(stake);
            _searchedWith = (deck, stake);
            _searchedMinScore = MinScore;
            _searchSignature = SignatureOf(config);

            settings = settings.WithThreadCount(ThreadsUsed);
            AddConsoleMessage($"Thread count: {ThreadsUsed}");

            if (seedList is not null)
            {
                settings = settings.WithSeedList(seedList);
            }
            else
            {
                settings = settings.WithSequentialSearch().WithBatchCharacterCount(3);

                if (!ContinueFromLast)
                {
                    AddConsoleMessage("Starting search from the beginning (batch 0).");
                }
                else if (FindSavedProgress(_searchSignature) is { } saved)
                {
                    resumes = true;
                    savedLake = saved.LakeId;
                    settings = settings.WithStartBatchIndex((long)saved.LastCompletedBatch);
                    AddConsoleMessage($"Resuming from batch {saved.LastCompletedBatch:N0}.");
                }
                else
                {
                    AddConsoleMessage("No saved progress for this filter, deck, stake and score. Starting fresh.");
                }
            }

            // Callbacks fire on worker threads — marshal to the UI thread.
            settings = settings.WithProgressCallback(p =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => OnProgressUpdated(p))
            );

            if (plan.ScoreTallyColumnCount > 0)
            {
                settings = settings.WithScoredResultCallback(tally =>
                {
                    // Disk first, always. This is on a worker thread.
                    _resultSink?.OnScored(in tally);

                    // Feed the UI only when the modal is on screen. Minimized =
                    // disk-only, no UI-thread post, no flood, no freeze.
                    if (IsMinimized)
                        return;

                    if (!_liveResults.TryEnter(tally.Score))
                        return;

                    var seed = tally.Seed;
                    var score = tally.Score;
                    var scores = tally.TallyValuesSpan.ToArray();
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        _liveResults.Leave();
                        AddSearchResult(seed, score, scores);
                    });
                });
            }
            else
            {
                settings = settings.WithSeedMatchCallback(seed =>
                {
                    _resultSink?.OnSeed(seed);

                    if (IsMinimized)
                        return;

                    if (!_liveResults.TryEnter())
                        return;

                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        _liveResults.Leave();
                        AddSearchResult(seed, 0, null);
                    });
                });
            }

            // The YAML owns the search identity. A search IS its filter — same filter,
            // same id, same lake, same desktop icon, same resume state, across restarts.
            // (This used to be a fresh Guid per Start, which forked the lake and left
            // orphan desktop icons for what was really one search.)
            _currentSearchId = SanitizeFilterId(
                config.Name
                    ?? (string.IsNullOrWhiteSpace(CurrentFilterPath)
                        ? null
                        : Path.GetFileNameWithoutExtension(CurrentFilterPath))
                    ?? "search"
            );

            // Open the search's seed lake. This is the source of truth: every
            // match hits disk (deduped) regardless of whether the UI is visible.
            // An edited filter, or another deck, stake or cutoff, has a lake of its own.
            _lakeId = string.IsNullOrWhiteSpace(savedLake) ? $"{_currentSearchId}-{_searchSignature}" : savedLake;
            _resultSink?.Dispose();
            _resultSink = new Services.SeedLakeSink(null, _lakeId);
            _saysSeedsAreNotSaved = false;
            WarnWhenSeedsAreNotSaved();
            _isContinued = resumes;
            CountSavedInAll();
            if (resumes && FillLiveGridFromLake() is > 0 and var before)
            {
                AddConsoleMessage($"{before:N0} seeds were found before; they are in Results.");
                LastKnownResultCount = 0; // counts what this run finds
            }

            _searchCts = new CancellationTokenSource();
            _search = settings.Start(_searchCts.Token);

            MinimizeToDesktopCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(CanMinimizeToDesktopVisible));

            AddConsoleMessage($"Search started with ID: {_currentSearchId}");
            BsoLogger.Log("SearchModalViewModel", $"Search started with ID: {_currentSearchId}");

            // Configure search transition (if enabled by user)
            ConfigureSearchTransition();

            _searchCompletionTask = TrackSearchCompletionAsync(_search, _searchCts.Token);
        }

        /// <summary>The seeds of the chosen word list, or null with the reason in the console.</summary>
        private string[]? SeedsOfChosenWordList()
        {
            RefreshWordLists();
            if (AvailableWordLists.ElementAtOrDefault(SelectedWordListIndex) is not { } name)
            {
                AddConsoleMessage("There are no word lists yet. Make one in Settings > Word Lists.");
                return null;
            }

            try
            {
                var seeds = Services.WordLists.ReadSeeds(Path.Combine(Services.WordLists.Dir, name), out var skipped);
                if (skipped > 0)
                    AddConsoleMessage($"{skipped:N0} lines of {name} aren't seeds (up to 8 letters and numbers); skipped.");
                if (seeds.Length == 0)
                {
                    AddConsoleMessage($"{name} has no seeds in it.");
                    return null;
                }
                AddConsoleMessage($"Word list: {name}, {seeds.Length:N0} seeds");
                return seeds;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AddConsoleMessage($"Couldn't read {name}: {ex.Message}");
                return null;
            }
        }

        private async Task TrackSearchCompletionAsync(
            Motely.IMotelySearch search,
            CancellationToken token
        )
        {
            bool stopped = false;
            Exception? error = null;
            try
            {
                await search.WaitForCompletionAsync(token);
            }
            catch (OperationCanceledException)
            {
                // User stop — treat as completion.
                stopped = true;
            }
            catch (Exception ex)
            {
                error = ex;
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OnSearchFinished(search, stopped, error));
        }

        /// <summary>The search couldn't start, or broke off. What it found and saved so far stays.</summary>
        private void SearchFailed(Exception error)
        {
            BsoLogger.LogError("SearchModalViewModel", $"Search failed: {error}");
            AddConsoleMessage($"The search failed: {error.Message}");
            CountSavedInAll();

            _searchCts?.Cancel();
            _search?.Dispose();
            _search = null;
            _resultSink?.Dispose();
            _resultSink = null;
            WasStopped = true;
            IsSearching = false;

            MinimizeToDesktopCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(CanMinimizeToDesktopVisible));
            ActiveSearchTransition = null;
            RefreshSavedProgress();
        }

        private void OnSearchFinished(Motely.IMotelySearch search, bool stopped, Exception? error)
        {
            // Stopped and started again before this arrived: the new search is still running.
            if (_search is not null && _search != search)
                return;

            if (error is not null)
            {
                // Null: it was stopped before this arrived.
                if (_search is not null)
                    SearchFailed(error);
                return;
            }

            CountSavedInAll();
            IsSearching = false;

            // Rows the live grid skipped while the UI was behind are in the seed lake: show them now.
            if (_liveResults.TakeSkipped() && !IsMinimized)
                FillLiveGridFromLake();

            if (stopped)
            {
                AddConsoleMessage($"Search stopped. Found {FoundCount:N0} results.");
            }
            else
            {
                // A finished search has nothing to resume — drop the saved state so
                // the desktop icon doesn't reappear on next launch.
                // Only a sweep of all seeds has such a state; a seed or word list leaves it be.
                if (_runningMode == SearchMode.AllSeeds)
                    _userProfileService.ClearSearchState();
                AddConsoleMessage($"Search completed. Found {FoundCount:N0} results.");
            }

            ActiveSearchTransition = null;
            RefreshSavedProgress();
            OnPropertyChanged(nameof(ResultsCount));
            OnPropertyChanged(nameof(FoundCount));
            BsoLogger.Log(
                "SearchModalViewModel",
                $"Search {(stopped ? "stopped" : "completed")} with {SearchResults.Count} results"
            );
        }

        private bool _saysSeedsAreNotSaved;

        /// <summary>Say so once when the file for this search's seeds can't be written.</summary>
        private void WarnWhenSeedsAreNotSaved()
        {
            if (_saysSeedsAreNotSaved || _resultSink?.Error is not { } error)
                return;
            _saysSeedsAreNotSaved = true;
            AddConsoleMessage($"WARNING: the seeds found are NOT being saved: {error}");
        }

        private bool CanStartSearch()
        {
            return !IsSearching && LoadedConfig is not null;
        }

        [RelayCommand(CanExecute = nameof(CanStopSearch))]
        private void StopSearch()
        {
            CountSavedInAll();
            AddConsoleMessage(SaveProgress() ? "Stopping search. Its progress is saved." : "Stopping search...");

            _searchCts?.Cancel();
            _search?.Dispose();
            _search = null;
            _resultSink?.Dispose();
            _resultSink = null;
            WasStopped = true;
            IsSearching = false;

            MinimizeToDesktopCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(CanMinimizeToDesktopVisible));

            // Clear search transition when search stops
            ActiveSearchTransition = null;
            RefreshSavedProgress();
        }

        private bool CanStopSearch()
        {
            return IsSearching;
        }

        [RelayCommand(CanExecute = nameof(CanMinimizeToDesktop))]
        private void MinimizeToDesktop()
        {
            if (_search is null)
            {
                BsoLogger.LogError(
                    "SearchModalViewModel",
                    "Cannot minimize - no active search"
                );
                return;
            }

            var filterName = LoadedConfig?.Name ?? "Unknown Filter";

            // Search goes off-screen: stop feeding the UI, keep filling the seed lake.
            IsMinimized = true;

            BsoLogger.Log(
                "SearchModalViewModel",
                $"Minimizing search to desktop: SearchID={_currentSearchId}, Filter={filterName}, ConfigPath={CurrentFilterPath}"
            );

            // Raise event for View to handle (creates SearchDesktopIcon and closes modal)
            MinimizeToDesktopRequested?.Invoke(
                this,
                (_currentSearchId, CurrentFilterPath, filterName)
            );

            AddConsoleMessage($"Search '{filterName}' minimized to desktop widget");
        }

        private bool CanMinimizeToDesktop()
        {
            // Can minimize if a search is running
            return _search is not null;
        }

        [RelayCommand]
        private void ClearResults()
        {
            SearchResults.Clear();
            LastKnownResultCount = 0;
            LatestProgress = null;
            _savedInAll = 0;
            OnPropertyChanged(nameof(ResultsCount));
            OnPropertyChanged(nameof(FoundCount));
            BsoLogger.Log("SearchModalViewModel", "Results cleared");
        }

        /// <summary>
        /// Called when the modal returns from a minimized state. Resumes live UI
        /// feeding and backfills the grid with the most recent seeds from the seed
        /// lake (found while the modal was off screen).
        /// </summary>
        public void ReconnectFromLake()
        {
            IsMinimized = false;

            if (FillLiveGridFromLake() is not { } total)
                return;

            AddConsoleMessage($"Reconnected to search. {total:N0} seeds saved to lake.");
        }

        /// <summary>
        /// Replaces the live grid with the best <see cref="MaxLiveResults"/> seeds in the seed lake.
        /// Returns how many seeds the lake holds, or null when there is no lake to read.
        /// </summary>
        private int? FillLiveGridFromLake()
        {
            if (string.IsNullOrWhiteSpace(_lakeId))
                return null;

            // Make sure everything found so far is on disk, then read it back.
            _resultSink?.Flush();
            var lakePath = Services.SeedLakeSink.SeedFilePath(null, _lakeId);
            if (!File.Exists(lakePath))
                return null;

            try
            {
                var total = 0;
                var best = Helpers.LiveResults.Best(Read(), MaxLiveResults);
                LastKnownResultCount = total;

                SearchResults.Clear();
                foreach (var result in best)
                    SearchResults.Add(result);

                IEnumerable<Models.SearchResult> Read()
                {
                    foreach (var line in Services.SeedLakeSink.ReadLines(lakePath))
                    {
                        total++;
                        if (Services.SeedLakeSink.TryParseLine(line, out var seed, out var score, out var scores))
                            yield return new Models.SearchResult
                            {
                                Seed = seed,
                                TotalScore = score,
                                Scores = scores,
                                Labels = _tallyLabels.Length > 0 ? _tallyLabels : null,
                            };
                    }
                }

                OnPropertyChanged(nameof(ResultsCount));
                OnPropertyChanged(nameof(FoundCount));
                return total;
            }
            catch (Exception ex)
            {
                BsoLogger.LogError(
                    "SearchModalViewModel",
                    $"Failed to read the seed lake '{lakePath}': {ex.Message}"
                );
                return null;
            }
        }

        partial void OnSelectedDeckIndexChanged(int value)
        {
            if (value >= 0 && value < DeckDisplayValues.Length)
            {
                DeckSelection = DeckDisplayValues[value];
                OnPropertyChanged(nameof(DeckImage));
                OnPropertyChanged(nameof(DeckDescription));
            }
        }

        partial void OnSelectedStakeIndexChanged(int value)
        {
            if (value >= 0 && value < StakeDisplayValues.Length)
            {
                StakeSelection = StakeDisplayValues[value];
                OnPropertyChanged(nameof(StakeOverlayImage));
            }
        }

        partial void OnSelectedSearchModeChanged(SearchMode value)
        {
            OnPropertyChanged(nameof(IsContinueVisible));
            OnPropertyChanged(nameof(CookButtonText));
            OnPropertyChanged(nameof(IsThreadsVisible));
            OnPropertyChanged(nameof(IsSmartAutoVisible));
            OnPropertyChanged(nameof(ThreadsUsed));
            UpdateControlVisibility();
            if (value == SearchMode.WordList)
                RefreshWordLists();
        }

        /// <summary>Read the word lists there are now, keeping the chosen one chosen.</summary>
        public void RefreshWordLists()
        {
            var chosen = AvailableWordLists.ElementAtOrDefault(SelectedWordListIndex);
            var names = Services.WordLists.Names();
            if (!names.SequenceEqual(AvailableWordLists))
            {
                AvailableWordLists.Clear();
                foreach (var name in names)
                    AvailableWordLists.Add(name);
            }
            SelectedWordListIndex = AvailableWordLists.Count == 0
                ? -1
                : Math.Max(0, chosen is null ? 0 : AvailableWordLists.IndexOf(chosen));
        }

        private void UpdateControlVisibility()
        {
            switch (SelectedSearchMode)
            {
                case SearchMode.AllSeeds:
                    IsSeedInputVisible = false;
                    IsWordListVisible = false;
                    break;

                case SearchMode.SingleSeed:
                    IsSeedInputVisible = true;
                    IsWordListVisible = false;
                    break;

                case SearchMode.WordList:
                    IsSeedInputVisible = false;
                    IsWordListVisible = true;
                    break;
            }
        }

        [RelayCommand]
        private void EditFilter()
        {
            _editFilterRequestedAction?.Invoke(CurrentFilterPath);
        }

        [RelayCommand]
        private void Close()
        {
            BsoLogger.Log("SearchModalViewModel", "Closing modal");
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Set callback for EDIT FILTER button (called from View)
        /// </summary>
        public void SetEditFilterRequestedCallback(Action<string?> callback)
        {
            _editFilterRequestedAction = callback;
        }

        /// <summary>
        /// Implements in-modal back navigation for progressive/tabbed flow.
        /// Returns true if navigation occurred; false to signal modal should close.
        /// </summary>
        public bool TryGoBack()
        {
            if (SelectedTabIndex > 0)
            {
                var newIndex = SelectedTabIndex - 1;
                SelectedTabIndex = newIndex;
                return true;
            }
            return false;
        }

        [RelayCommand]
        private async Task ToggleSearchAsync()
        {
            if (IsSearching)
            {
                StopSearch();
            }
            else
            {
                await StartSearchAsync();
            }
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Add a found seed to the results collection. Always called on the UI thread
        /// (engine callbacks are marshalled via Dispatcher before landing here).
        /// </summary>
        private void AddSearchResult(string seed, int score, int[]? scores)
        {
            if (string.IsNullOrWhiteSpace(seed))
                return;

            var result = new Models.SearchResult
            {
                Seed = seed,
                TotalScore = score,
                Scores = scores,
            };

            // Set labels on every result so sorting or trimming never loses grid column headers
            if (_tallyLabels.Length > 0)
            {
                result.Labels = _tallyLabels;
            }

            // The seed lake has every seed. The grid is a window on it, capped so that a loose
            // filter can't choke the UI thread.
            Helpers.LiveResults.Add(SearchResults, result, MaxLiveResults);

            AddSeedFoundMessage(seed, score);
            OnPropertyChanged(nameof(ResultsCount));
            OnPropertyChanged(nameof(FoundCount));
        }

        /// <summary>
        /// Adds a line to the console text, keeping only the newest lines, and pushes the text
        /// to the binding at most ten times a second (a search can find thousands of seeds a
        /// second; each push re-lays-out the TextBox).
        /// </summary>
        private void AppendConsoleLine(string line)
        {
            _consoleLines.Enqueue(line);
            while (_consoleLines.Count > MaxConsoleLines)
                _consoleLines.Dequeue();

            var sinceFlush = DateTime.UtcNow - _lastConsoleFlush;
            if (sinceFlush >= ConsoleFlushInterval)
            {
                FlushConsole();
            }
            else if (!_consoleFlushScheduled)
            {
                _consoleFlushScheduled = true;
                Avalonia.Threading.DispatcherTimer.RunOnce(FlushConsole, ConsoleFlushInterval - sinceFlush);
            }
        }

        private static readonly TimeSpan ConsoleFlushInterval = TimeSpan.FromMilliseconds(100);

        private void FlushConsole()
        {
            _consoleFlushScheduled = false;
            _lastConsoleFlush = DateTime.UtcNow;
            ConsoleText = ConsoleHeader + string.Join("\n", _consoleLines) + "\n";
        }

        private void AddConsoleMessage(string message)
        {
            var timestamp = DateTime.Now.ToString("HH:mm:ss");
            var formattedMessage = $"[{timestamp}] {message}";

            AppendConsoleLine(formattedMessage);
        }

        /// <summary>
        /// Adds a seed found message to the console 
        /// </summary>
        private void AddSeedFoundMessage(string seed, int score)
        {
            var timestamp = DateTime.Now.ToString("HH:mm:ss");
            var formattedMessage = $"[{timestamp}] Found seed: {seed} (Score: {score})";

            AppendConsoleLine(formattedMessage);
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            if (IsSearching)
                StopSearch();
            _resultSink?.Dispose();
            _resultSink = null;
        }

        /// <summary>The file's text when it was loaded, to notice that it was edited since.</summary>
        private string _loadedText = string.Empty;

        /// <summary>
        /// True while a search runs with this filter as it is saved now: another name or comment
        /// doesn't make it another search, and a filter deleted since can only be this one.
        /// </summary>
        public bool IsSearchingWith(string configPath) =>
            IsSearching
            && (IsWhatIsLeftOf(configPath) || IsLoadedFrom(configPath) && SearchesFor(File.ReadAllText(configPath)));

        /// <summary>True when this filter's file is gone and its search, running or done, is still here.</summary>
        public bool IsWhatIsLeftOf(string configPath) => IsLoadedFrom(configPath) && !File.Exists(configPath);

        private bool IsLoadedFrom(string configPath) =>
            LoadedConfig is not null
            && string.Equals(configPath, CurrentFilterPath, StringComparison.OrdinalIgnoreCase);

        private bool SearchesFor(string text)
        {
            static string Signature(Motely.Filters.JamlConfig config) =>
                SearchSignature.Of(config, config.Deck, config.Stake, null);

            return text == _loadedText
                || Motely.Filters.JamlConfigLoader.TryLoad(text, out var now, out _)
                    && now is not null
                    && Motely.Filters.JamlConfigLoader.TryLoad(_loadedText, out var loaded, out _)
                    && loaded is not null
                    && Signature(now) == Signature(loaded);
        }

        /// <summary>
        /// Load the filter to search with; a search that is running is stopped. Throws when the
        /// filter doesn't load, and leaves the one before alone: this view model outlives the
        /// screen, so whoever shows it must not go on.
        /// </summary>
        public async Task LoadFilterAsync(string configPath)
        {
            var content = await File.ReadAllTextAsync(configPath);
            if (!Motely.Filters.JamlConfigLoader.TryLoad(content, out var config, out var error) || config is null)
                throw new InvalidDataException($"{Path.GetFileName(configPath)} doesn't load: {error ?? "unknown error"}\n\nOpen it in the designer to fix it.");

            if (IsSearching)
                StopSearch();
            if (!string.Equals(configPath, CurrentFilterPath, StringComparison.OrdinalIgnoreCase))
            {
                // What the filter before found is in its own lake; it isn't this one's.
                _lakeId = string.Empty;
                _searchedWith = null;
                IsMinimized = false;
                ClearResults();
            }

            _loadedText = content;
            LoadedConfig = config;
            CurrentFilterPath = configPath; // CRITICAL: Store the path for the search!
            BsoLogger.LogImportant(
                "SearchModalViewModel",
                $"CurrentFilterPath SET TO: {CurrentFilterPath}"
            );

            // Update deck and stake from the loaded config
            var deckString = config.Deck.ToString();
            if (!string.IsNullOrEmpty(deckString))
            {
                DeckSelection = deckString;
                SelectedDeckIndex = Array.FindIndex(
                    DeckDisplayValues,
                    d => string.Equals(d, deckString, StringComparison.OrdinalIgnoreCase)
                );
            }

            var stakeString = config.Stake.ToString();
            if (!string.IsNullOrEmpty(stakeString))
            {
                StakeSelection = stakeString;
                SelectedStakeIndex = Array.FindIndex(
                    StakeDisplayValues,
                    s => s == stakeString
                );
            }

            BsoLogger.Log(
                "SearchModalViewModel",
                $"Successfully loaded filter: {config.Name} (Deck: {config.Deck}, Stake: {config.Stake})"
            );

            RestoreSavedSearch();

            // Switch to the Search tab so user can start searching
            SelectedTabIndex = 0;
        }

        // Track last console log time to avoid spamming
        private DateTime _lastProgressLog = DateTime.MinValue;
        private DateTime _lastProgressSave = DateTime.MinValue;
        private static readonly TimeSpan ProgressSaveInterval = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Handle engine progress. Always called on the UI thread — the engine's progress
        /// callback marshals here via Dispatcher.UIThread.Post.
        /// </summary>
        private void OnProgressUpdated(MotelyProgress e)
        {
            LatestProgress = e;
            CountSavedInAll();
            WarnWhenSeedsAreNotSaved();

            // Log progress to console every 2 seconds so user knows search is working
            var now = DateTime.Now;
            if ((now - _lastProgressLog).TotalSeconds >= 2.0)
            {
                _lastProgressLog = now;
                AddConsoleMessage(
                    $"{e.SeedsSearched:N0} seeds, {FormatSeedSpeed(e.SeedsPerMillisecond * 1000)}, {e.MatchingSeeds:N0} found"
                );
            }

            // OPTIONAL: Apply search transition if configured (progress-driven shader effects)
            if (ActiveSearchTransition is not null && MainMenu is not null)
            {
                // Update transition progress (0-100% → 0.0-1.0)
                ActiveSearchTransition.CurrentProgress = (float)(e.PercentComplete / 100.0);
                var interpolatedParams = ActiveSearchTransition.GetInterpolatedParameters();
                ApplyShaderParametersToMainMenu(MainMenu, interpolatedParams);
            }

            // Every few seconds, so a crash or a power cut loses little.
            if (now - _lastProgressSave >= ProgressSaveInterval && SaveProgress())
                _lastProgressSave = now;

            UpdateUIFromProgress(e);
        }

        /// <param name="resumeBatch">The batch to start from on resume (<see cref="Motely.IMotelySearch.ResumeBatchIndex"/>).</param>
        /// <summary>
        /// Save where the running search of all seeds has got to: the lowest batch no thread has
        /// run yet, so continuing there goes over a few batches again and skips none. False when
        /// there is nothing to continue (a seed or word list, or no batch done).
        /// </summary>
        private bool SaveProgress()
        {
            if (_runningMode != SearchMode.AllSeeds || _search is not { ResumeBatchIndex: > 0 } running)
                return false;
            SaveResumeState(running.ResumeBatchIndex, running.TotalBatchCount);
            return true;
        }

        private int _searchedMinScore = -1;

        private void SaveResumeState(long resumeBatch, long totalBatchCount)
        {
            if (string.IsNullOrEmpty(CurrentFilterPath))
                return;

            _userProfileService.SaveSearchState(
                new Models.SearchResumeState
                {
                    ConfigPath = CurrentFilterPath,
                    Signature = _searchSignature,
                    LakeId = _lakeId,
                    LastCompletedBatch = (ulong)Math.Max(0, resumeBatch),
                    EndBatch = ulong.MaxValue,
                    BatchSize = 3,
                    ThreadCount = ThreadCount,
                    // What it searches with, not what is chosen by now: a search is found again by these.
                    MinScore = _searchedMinScore,
                    Deck = SearchedWith.Deck.ToString(),
                    Stake = SearchedWith.Stake.ToString(),
                    LastActiveTime = DateTime.UtcNow,
                    TotalBatches = (ulong)Math.Max(0, totalBatchCount),
                }
            );
        }

        // Update UI stats from engine progress (already on the UI thread)
        private void UpdateUIFromProgress(MotelyProgress e)
        {
            // Calculate seeds per second once for use in multiple places
            double seedsPerSecond = e.SeedsPerMillisecond * 1000.0;

            // Log first result found as immediate feedback
            if (e.MatchingSeeds == 1 && LastKnownResultCount == 0)
            {
                AddConsoleMessage($"First result found!");
            }

            // Update all stats properties
            ProgressPercent = e.PercentComplete;
            SearchSpeed = FormatSeedSpeed(seedsPerSecond);
            SeedsProcessed = FormatSeedsCount(e.SeedsSearched);
            TimeElapsed = FormatDuration(TimeSpan.FromMilliseconds(e.ElapsedMilliseconds));
            EstimatedTimeRemaining = e.EstimatedTimeRemainingMilliseconds.HasValue
                ? FormatDuration(TimeSpan.FromMilliseconds(e.EstimatedTimeRemainingMilliseconds.Value))
                : "--:--:--";

            // Smart Rate Formatting - Adaptive precision based on rarity tier
            if (e.SeedsSearched > 0 && e.MatchingSeeds > 0)
            {
                double rate = (double)e.MatchingSeeds / e.SeedsSearched * 100.0;
                if (rate >= 1.0)
                    FindRate = $"{rate:0.00}%"; // Common: 5.67%
                else if (rate >= 0.01)
                    FindRate = $"{rate:0.000}%"; // Uncommon: 0.234%
                else if (rate >= 0.0001)
                    FindRate = $"{rate:0.0000}%"; // Rare: 0.0123%
                else if (rate > 0)
                    FindRate = $"{rate:0.00000}%"; // Mythical: 0.00023%
                else
                    FindRate = "0.00%";
            }
            else
            {
                FindRate = "0.00%";
            }

            // Smart Rarity Formatting with K/M/B/T suffixes (NO SPM!)
            if (e.MatchingSeeds > 0 && e.SeedsSearched > 0)
            {
                long rarity = e.SeedsSearched / e.MatchingSeeds;
                if (rarity >= 1_000_000_000_000)
                    Rarity = $"1 in {rarity / 1_000_000_000_000.0:0.00}T"; // 1 in 2.67T
                else if (rarity >= 1_000_000_000)
                    Rarity = $"1 in {rarity / 1_000_000_000.0:0.00}B"; // 1 in 42.67B
                else if (rarity >= 1_000_000)
                    Rarity = $"1 in {rarity / 1_000_000.0:0.00}M"; // 1 in 42.67M
                else if (rarity >= 10_000)
                    Rarity = $"1 in {rarity / 1_000.0:0.0}K"; // 1 in 42.7K
                else
                    Rarity = $"1 in {rarity:N0}"; // 1 in 427
            }
            else
            {
                Rarity = "--"; // Show placeholder until first result
            }

            OnPropertyChanged(nameof(SearchProgress));
            OnPropertyChanged(nameof(ProgressText));
            OnPropertyChanged(nameof(ResultsCount));
            OnPropertyChanged(nameof(FoundCount));

            // If results increased since last update, log the new seeds found
            if (e.MatchingSeeds > LastKnownResultCount)
            {
                var newSeedsCount = e.MatchingSeeds - LastKnownResultCount;
                if (newSeedsCount == 1)
                {
                    AddConsoleMessage($"Found new seed! Total: {FoundCount:N0}");
                }
                else
                {
                    AddConsoleMessage($"Found {newSeedsCount:N0} new seeds! Total: {FoundCount:N0}");
                }
                LastKnownResultCount = (int)Math.Min(e.MatchingSeeds, int.MaxValue);
            }
        }

        /// <summary>
        /// Initialize dynamic tabs for consistent Balatro styling
        /// </summary>
        private void InitializeSearchTabs()
        {
            // Headers only; CurrentTabContent constructs the tab views lazily.
            TabItems.Clear();
            TabItems.Add(new TabItemViewModel("Search"));
            TabItems.Add(new TabItemViewModel("Results"));
        }

        /// <summary>"05:12:30", or "3d 05:12" from a day up.</summary>
        public static string FormatDuration(TimeSpan time) =>
            time.TotalDays >= 1 ? $"{(int)time.TotalDays:N0}d {time:hh\\:mm}" : time.ToString(@"hh\:mm\:ss");

        private static string FormatSeedSpeed(double seedsPerSecond)
        {
            if (seedsPerSecond >= 1_000_000)
            {
                return $"{seedsPerSecond / 1_000_000:0}M/s";
            }
            else if (seedsPerSecond >= 1_000)
            {
                return $"{seedsPerSecond / 1_000:0}K/s";
            }
            else
            {
                return $"{seedsPerSecond:0}/s";
            }
        }

        public static string FormatSeedsCount(long count)
        {
            if (count >= 1_000_000_000_000)
            {
                return $"{count / 1e12:0.##}T";
            }
            else if (count >= 1_000_000_000)
            {
                return $"{count / 1e9:0.##}B";
            }
            else if (count >= 1_000_000)
            {
                return $"{count / 1_000_000.0:0}M";
            }
            else if (count >= 1_000)
            {
                return $"{count / 1_000.0:0}K";
            }
            else
            {
                return $"{count:N0}";
            }
        }

        #endregion

        #region Shader Transition Helpers

        /// <summary>
        /// Configures the search transition based on user profile settings.
        /// Called when a search starts. If enabled, creates a transition from configured start/end presets.
        /// </summary>
        private void ConfigureSearchTransition()
        {
            var settings = _userProfileService.GetProfile().VisualizerSettings;

            if (!settings.EnableSearchTransition)
            {
                ActiveSearchTransition = null;
                BsoLogger.Log("SearchModalViewModel", "Search transitions disabled by user");
                return;
            }

            // Load start and end presets (or use defaults)
            var startParams = LoadPresetParameters(
                settings.SearchTransitionStartPresetName ?? "Default Balatro",
                true
            );
            var endParams = LoadPresetParameters(
                settings.SearchTransitionEndPresetName ?? "Default Balatro",
                false
            );

            // Create transition
            ActiveSearchTransition = new Models.VisualizerPresetTransition
            {
                StartParameters = startParams,
                EndParameters = endParams,
                CurrentProgress = 0f,
            };

            BsoLogger.Log(
                "SearchModalViewModel",
                $"Search transition configured: Start='{settings.SearchTransitionStartPresetName ?? "Default Balatro"}', End='{settings.SearchTransitionEndPresetName ?? "Default Balatro"}'"
            );
        }

        /// <summary>
        /// Loads shader parameters from a preset name, or returns defaults if not found.
        /// </summary>
        private Models.ShaderParameters LoadPresetParameters(string? presetName, bool isDarkPreset)
        {
            // If no preset name specified or it's a default preset, use built-in defaults
            if (string.IsNullOrWhiteSpace(presetName) || presetName == "Default Balatro")
            {
                return isDarkPreset
                    ? VisualizerPresetExtensions.CreateDefaultIntroParameters()
                    : VisualizerPresetExtensions.CreateDefaultNormalParameters();
            }

            // Try to load custom preset from disk
            var presets = PresetHelper.LoadAllPresets();
            var preset = presets.FirstOrDefault(p => p.Name == presetName);

            if (preset is not null)
            {
                return preset.ToShaderParameters();
            }

            BsoLogger.Log(
                "SearchModalViewModel",
                $"Preset '{presetName}' not found, using defaults"
            );
            return isDarkPreset
                ? VisualizerPresetExtensions.CreateDefaultIntroParameters()
                : VisualizerPresetExtensions.CreateDefaultNormalParameters();
        }

        /// <summary>
        /// Applies shader parameters to BalatroMainMenu's shader background.
        /// Called when ActiveSearchTransition is set and search progress updates.
        /// </summary>
        private void ApplyShaderParametersToMainMenu(
            Views.BalatroMainMenu mainMenu,
            Models.ShaderParameters parameters
        )
        {
            if (
                mainMenu.ShaderBackground
                is BalatroSeedOracle.Controls.BalatroShaderBackground shaderBackground
            )
            {
                // Apply all shader parameters
                shaderBackground.SetTime(parameters.TimeSpeed);
                shaderBackground.SetSpinTime(parameters.SpinTimeSpeed);
                shaderBackground.SetMainColor(parameters.MainColor);
                shaderBackground.SetAccentColor(parameters.AccentColor);
                shaderBackground.SetBackgroundColor(parameters.BackgroundColor);
                shaderBackground.SetContrast(parameters.Contrast);
                shaderBackground.SetSpinAmount(parameters.SpinAmount);
                shaderBackground.SetParallax(parameters.ParallaxX, parameters.ParallaxY);
                shaderBackground.SetZoomScale(parameters.ZoomScale);
                shaderBackground.SetSaturationAmount(parameters.SaturationAmount);
                shaderBackground.SetSaturationAmount2(parameters.SaturationAmount2);
                shaderBackground.SetPixelSize(parameters.PixelSize);
                shaderBackground.SetSpinEase(parameters.SpinEase);
                shaderBackground.SetLoopCount(parameters.LoopCount);
            }
        }

        #endregion
    }
}
