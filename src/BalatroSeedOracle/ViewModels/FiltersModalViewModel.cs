using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BalatroSeedOracle.Controls;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels.FilterTabs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Motely;
using Motely.Filters;
using BsoLogger = BalatroSeedOracle.Helpers.DebugLogger;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>
    /// Main ViewModel for FiltersModal - proper MVVM pattern
    /// Replaces 8,583-line god class in FiltersModal.axaml.cs
    /// </summary>
    public partial class FiltersModalViewModel
        : ObservableObject,
            BalatroSeedOracle.Helpers.IModalBackNavigable
    {
        private readonly UserProfileService? _userProfileService;
        private readonly Func<ValidateFilterTabViewModel>? _validateTabFactory;
        private ValidateFilterTabViewModel? _validateTab;

        [ObservableProperty]
        private string _searchFilter = "";

        [ObservableProperty]
        private int _selectedTabIndex = 0;

        // Track previous tab index to properly save data when switching tabs
        private int _previousTabIndex = 0;

        [ObservableProperty]
        private string? _currentFilterPath;

        [ObservableProperty]
        private JamlConfig? _loadedConfig;

        // Track original metadata to preserve on save (prevent overwriting author)
        private string? _originalAuthor;

        [ObservableProperty]
        private string _filterName = "";

        [ObservableProperty]
        private string _filterDescription = "";

        [ObservableProperty]
        private string _filterAuthor = "";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedDeckIndex))]
        private Motely.Enums.MotelyDeck _selectedDeck = MotelyDeck.Red;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedStakeIndex))]
        private Motely.Enums.MotelyStake _selectedStake = MotelyStake.White;

        public ObservableCollection<string> SelectedMust { get; } = new();
        public ObservableCollection<string> SelectedShould { get; } = new();
        public ObservableCollection<string> SelectedMustNot { get; } = new();
        public Dictionary<string, ItemConfig> ItemConfigs { get; } = new();

        // Counters
        private int _itemKeyCounter = 0;

        // Callbacks for child view models
        /// <summary>Opens the search on the filter file it is given.</summary>
        public Action<string>? RequestNavigateToSearch { get; set; }
        public Action? RequestClose { get; set; }

        /// <summary>
        /// The code editor's text while it doesn't load, else null. It is kept as typed: not
        /// regenerated from the cards, and nothing is saved until it loads or is cleared.
        /// </summary>
        public string? UnreadableCode { get; private set; }

        private string? _unreadableCodeError;

        /// <summary>The file this designer session's auto-save created, so it may write it again.</summary>
        private string? _autoSavedPath;

        /// <summary>
        /// Where Save writes: the file the filter was opened from, else the one auto-save made for
        /// it, else a new file, never one that belongs to another filter of the same name.
        /// </summary>
        public string SaveTarget()
        {
            if (
                !string.IsNullOrWhiteSpace(CurrentFilterPath)
                && !Path.GetFileName(CurrentFilterPath).StartsWith("_UNSAVED_", StringComparison.OrdinalIgnoreCase)
            )
                return CurrentFilterPath;
            if (_autoSavedPath is not null && File.Exists(_autoSavedPath))
                return Path.Combine(FilterFiles.Dir, Path.GetFileName(_autoSavedPath));
            return string.IsNullOrWhiteSpace(FilterName)
                ? FilterFiles.Resolve("_UNSAVED_CREATION")
                : FilterFiles.ResolveNew(FilterName.Trim());
        }

        /// <summary>
        /// Where an auto-save may write, or null with the reason it may not. Auto-save used to write
        /// to a path built from the filter's name, from the builder's state, which drops each
        /// clause's antes, sources and score: opening a filter whose file name differed from its
        /// name (waterbear.yaml, "The Waterbear") left a lossy duplicate that sorted first and got
        /// searched, and one whose name matched was overwritten. So a new one is written only to a
        /// file that doesn't exist yet
        /// or that this session's auto-save made.
        /// A filter opened from a file is saved to that file, and the file as it was first is kept
        /// beside it as <c>.history/&lt;file&gt;.opened</c>.
        /// </summary>
        public string? AutoSaveTarget(out string reason)
        {
            reason = "";
            if (
                !string.IsNullOrWhiteSpace(CurrentFilterPath)
                && !Path.GetFileName(CurrentFilterPath).StartsWith("_UNSAVED_", StringComparison.OrdinalIgnoreCase)
            )
            {
                if (!CardsChanged)
                    return null;
                KeepAsOpened(CurrentFilterPath);
                return CurrentFilterPath;
            }
            if (string.IsNullOrWhiteSpace(FilterName))
                return null;

            var candidate = FilterFiles.Resolve(FilterName.Replace(" ", "_"));
            if (
                File.Exists(candidate)
                && !string.Equals(Path.GetFullPath(candidate), _autoSavedPath, StringComparison.OrdinalIgnoreCase)
            )
            {
                reason = $"Not auto-saved: {Path.GetFileName(candidate)} already exists.";
                return null;
            }
            _autoSavedPath = Path.GetFullPath(candidate);
            return candidate;
        }

        private string? _keptAsOpened;

        /// <summary>Once for each file this designer opens, before it is first saved over.</summary>
        private void KeepAsOpened(string path)
        {
            if (_keptAsOpened == path || !File.Exists(path))
                return;
            try
            {
                var history = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, ".history");
                Directory.CreateDirectory(history);
                // Not a timestamp, so the ten newest never push it out.
                File.Copy(path, Path.Combine(history, Path.GetFileName(path) + ".opened"), overwrite: true);
                _keptAsOpened = path;
            }
            catch (Exception ex)
            {
                BsoLogger.LogError("FiltersModalViewModel", $"Couldn't keep {path} as it was: {ex.Message}");
            }
        }

        private string? _lastSeen;

        /// <summary>
        /// Called every so often: saves once what is in the designer has stopped changing. Code
        /// that doesn't load yet is left alone, and said nothing about.
        /// </summary>
        public void SaveWhenSettled()
        {
            var now = SelectedTabIndex == 2 && YAMLEditorTab is FilterTabs.JamlEditorTabViewModel code
                ? code.YamlContent
                : CurrentText();
            if (now != _lastSeen)
            {
                _lastSeen = now;
                return;
            }
            if (HasUnsavedChanges() && UnreadableCode is null)
                SaveCurrentFilterCommand.Execute(null);
        }

        public FiltersModalViewModel(
            UserProfileService? userProfileService = null,
            Func<ValidateFilterTabViewModel>? validateTabFactory = null
        )
        {
            _userProfileService = userProfileService;
            _validateTabFactory = validateTabFactory;

        }

        // Deck/Stake display values from Motely enums (single source of truth)
        public string[] DeckDisplayValues { get; } = Enum.GetNames(typeof(MotelyDeck));
        public string[] StakeDisplayValues { get; } = Enum.GetNames(typeof(MotelyStake));

        // Deck/Stake index helpers
        public int SelectedDeckIndex
        {
            get => (int)SelectedDeck;
            set
            {
                if (value >= 0 && value <= 14) // 0-14 for 15 decks
                {
                    SelectedDeck = (Motely.Enums.MotelyDeck)value;
                }
            }
        }

        public int SelectedStakeIndex
        {
            get
            {
                // Map enum to UI index (0-7)
                return SelectedStake switch
                {
                    MotelyStake.White => 0,
                    MotelyStake.Red => 1,
                    MotelyStake.Green => 2,
                    MotelyStake.Black => 3,
                    MotelyStake.Blue => 4,
                    MotelyStake.Purple => 5,
                    MotelyStake.Orange => 6,
                    MotelyStake.Gold => 7,
                    _ => 0,
                };
            }
            set
            {
                // Map UI index (0-7) to enum
                SelectedStake = value switch
                {
                    0 => MotelyStake.White,
                    1 => MotelyStake.Red,
                    2 => MotelyStake.Green,
                    3 => MotelyStake.Black,
                    4 => MotelyStake.Blue,
                    5 => MotelyStake.Purple,
                    6 => MotelyStake.Orange,
                    7 => MotelyStake.Gold,
                    _ => MotelyStake.White,
                };
            }
        }

        public ObservableCollection<TabItemViewModel> TabItems { get; } = new();

        // Tab ViewModels for cross-tab communication
        public object? VisualBuilderTab { get; set; }
        public object? DeckStakeTab { get; set; }
        public object? YAMLEditorTab { get; set; }

        [ObservableProperty]
        private object? _currentPopup;

        [ObservableProperty]
        private object? _currentTabContent;

        // ===== COMMANDS (using [RelayCommand] source generator) =====

        /// <summary>
        /// Why the last <see cref="SaveCurrentFilterCommand"/> did not save (the engine's message
        /// when the filter doesn't build), or null when it saved.
        /// </summary>
        [ObservableProperty]
        private string? _saveError;

        [RelayCommand]
        private void SaveCurrentFilter()
        {
            // Build before anything is touched: a filter the engine refuses is reported, and the
            // current path, loaded config and files are left as they were.
            JamlConfig config;
            try
            {
                config = BuildConfigFromCurrentState();
            }
            catch (Exception ex)
            {
                SaveError = ex.Message;
                BsoLogger.LogError("FiltersModalViewModel", $"Filter not saved: {ex.Message}");
                return;
            }

            var originalPath = CurrentFilterPath;
            CurrentFilterPath = SaveTarget();
            KeepAsOpened(CurrentFilterPath);

            if (!FilterFiles.SaveText(() => TextOf(config), CurrentFilterPath))
            {
                SaveError = $"Couldn't write {Path.GetFileName(CurrentFilterPath)}";
                BsoLogger.LogError("FiltersModalViewModel", $"Filter not saved: {SaveError}");
                CurrentFilterPath = originalPath;
                return;
            }
            SaveError = null;
            LoadedConfig = config;
            MarkSaved();
            BsoLogger.Log("FiltersModalViewModel", $"✅ Filter saved: {CurrentFilterPath}");

            // If we saved to a new non-_UNSAVED_ path, clean up the old temp file.
            if (
                !string.IsNullOrWhiteSpace(originalPath)
                && !string.Equals(
                    originalPath,
                    CurrentFilterPath,
                    StringComparison.OrdinalIgnoreCase
                )
                && Path.GetFileName(originalPath)
                    .StartsWith("_UNSAVED_", StringComparison.OrdinalIgnoreCase)
            )
            {
                FilterFiles.Delete(originalPath);
            }
        }

        /// <summary>The filter's text when it was opened or last saved; null when nothing is open.</summary>
        private string? _savedText;

        /// <summary>What is in the designer now is what is in the file.</summary>
        public void MarkSaved() => _savedText = CurrentText();

        /// <summary>Whether leaving the designer now would lose something.</summary>
        public bool HasUnsavedChanges()
        {
            // Text typed in the code editor joins the rest when that tab is left; it counts now.
            if (SelectedTabIndex == 2 && YAMLEditorTab is FilterTabs.JamlEditorTabViewModel yamlVm)
                SaveYAMLEditorToState(yamlVm);
            return CardsChanged;
        }

        private bool CardsChanged => _savedText is not null && _savedText != CurrentText();

        /// <summary>The filter's text as its author wrote it, comments and all, and the filter it stands for.</summary>
        private (string Text, string Filter, string Name)? _written;

        private static string Canonical(JamlConfig config) => JamlConfigText.ToJaml(config with { Id = "" });

        /// <summary>The designer has just been filled from this text.</summary>
        public void KeepAsWritten(string text)
        {
            _written = null;
            if (UnreadableCode is null)
                _written = (text, Canonical(BuildConfigFromCurrentState()), FilterName);
        }

        /// <summary>
        /// The text to show and save for a filter built here: what its author wrote while that still
        /// says the same (another name aside), else the filter written anew.
        /// </summary>
        public string TextOf(JamlConfig config)
        {
            if (_written is not { } written)
                return JamlConfigText.ToJaml(config);
            if (Canonical(config) == written.Filter)
                return written.Text;
            if (
                Canonical(config with { Name = written.Name }) == written.Filter
                && JamlConfigLoader.TryLoad(written.Text, out var loaded, out _)
                && loaded is not null
            )
                return FilterFiles.WithName(written.Text, loaded, config.Name ?? "");
            return JamlConfigText.ToJaml(config);
        }

        private string CurrentText()
        {
            if (UnreadableCode is not null)
                return UnreadableCode;
            try
            {
                // A filter with no id gets a new one every time it is built.
                return TextOf(BuildConfigFromCurrentState() with { Id = "" });
            }
            catch (Exception ex)
            {
                return ex.Message; // cards the engine refuses can't be what was saved
            }
        }

        [RelayCommand]
        public async Task ReloadVisualFromSavedFile()
        {
            if (string.IsNullOrEmpty(CurrentFilterPath) || !File.Exists(CurrentFilterPath))
            {
                BsoLogger.Log("FiltersModalViewModel", "No saved file to reload visual from");
                return;
            }

            BsoLogger.Log(
                "FiltersModalViewModel",
                $"Reloading visual from file: {CurrentFilterPath}"
            );

            var text = File.ReadAllText(CurrentFilterPath);
            if (!JamlConfigLoader.TryLoad(text, out var config, out var loadError) || config is null)
            {
                BsoLogger.LogError("FiltersModalViewModel", $"Filter does not load: {loadError}");
                OpenUnreadable(text, loadError);
                MarkSaved();
                return;
            }

            LoadConfigIntoState(config);

            // Update Visual Builder with FilterItem objects
            await UpdateVisualBuilderFromItemConfigs();
            KeepAsWritten(text);

            // Update YAML editor with loaded content
            if (YAMLEditorTab is FilterTabs.JamlEditorTabViewModel yamlVm)
            {
                yamlVm.AutoGenerateFromVisual();
            }
            MarkSaved();

            BsoLogger.Log("FiltersModalViewModel", "Visual reloaded from saved file");
        }

        /// <summary>
        /// Open a file that doesn't load on its own text and error, in the code editor. The
        /// designer is shared, so the last filter's cards are cleared: Save would write them here.
        /// </summary>
        private void OpenUnreadable(string text, string? error)
        {
            UnreadableCode = text;
            _written = null;
            _unreadableCodeError = error;
            ClearAllSelections();
            LoadedConfig = null;
            FilterName = Path.GetFileNameWithoutExtension(CurrentFilterPath) ?? "";
            FilterDescription = "";
            SelectedDeck = MotelyDeck.Red;
            SelectedStake = MotelyStake.White;
            (VisualBuilderTab as FilterTabs.VisualBuilderTabViewModel)?.LoadFromParentCollections();
            SelectedTabIndex = 2;
            (YAMLEditorTab as FilterTabs.JamlEditorTabViewModel)?.AutoGenerateFromVisual();
        }

        // ===== TAB VISIBILITY MANAGEMENT (MVVM) =====

        /// <summary>
        /// Check the filter again when the last tab is entered
        /// </summary>
        private void CheckFilter()
        {
            _validateTab?.Validate();
        }

        /// <summary>
        /// Implements in-modal back navigation for tabbed filters workflow.
        /// Returns true if navigation occurred; false indicates caller should close modal.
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

        // Capture the OLD tab index BEFORE the property changes
        partial void OnSelectedTabIndexChanging(int value)
        {
            _previousTabIndex = SelectedTabIndex;

            // Tab order: 0=Build Filter, 1=Deck/Stake, 2=YAML Editor, 3=Validate Filter
            switch (_previousTabIndex)
            {
                case 2: // Leaving YAML Editor - parse YAML and update state
                    if (YAMLEditorTab is FilterTabs.JamlEditorTabViewModel yamlVm)
                    {
                        SaveYAMLEditorToState(yamlVm);
                    }
                    break;
            }
        }

        partial void OnSelectedTabIndexChanged(int value)
        {
            BsoLogger.Log("FiltersModalViewModel", $"Tab switch to {value}");

            CurrentTabContent = null;
            DetachTabViews();
            CurrentTabContent = (value >= 0 && value < TabItems.Count) ? TabItems[value].Content : null;

            // Tab order: 0=Build Filter, 1=Deck/Stake, 2=YAML Editor, 3=Validate Filter
            switch (value)
            {
                // The builder (0) keeps its own cards, and loading code refills it. Refilling it
                // here would bring back older copies, without what was set on the cards since.
                case 2: // Entering YAML Editor - regenerate from state
                    if (YAMLEditorTab is FilterTabs.JamlEditorTabViewModel yamlVm)
                    {
                        yamlVm.AutoGenerateFromVisual();
                    }
                    break;
                case 3: // Entering Validate Filter
                    CheckFilter();
                    break;
            }
        }

        /// <summary>
        /// Parse YAML from YAML Editor and update parent ViewModel's state
        /// YAML (Joker Ante Markup Language) is a YAML-based format
        /// </summary>
        private void SaveYAMLEditorToState(FilterTabs.JamlEditorTabViewModel yamlVm)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(yamlVm.YamlContent))
                {
                    BsoLogger.Log(
                        "FiltersModalViewModel",
                        "⚠️ YAML Editor is empty - skipping save"
                    );
                    UnreadableCode = null;
                    return;
                }

                if (
                    !JamlConfigLoader.TryLoad(yamlVm.YamlContent, out var config, out var loadError)
                    || config is null
                )
                {
                    BsoLogger.LogError(
                        "FiltersModalViewModel",
                        $"❌ Failed to parse YAML - skipping save: {loadError}"
                    );
                    UnreadableCode = yamlVm.YamlContent;
                    _unreadableCodeError = loadError;
                    return;
                }

                // Load config into parent state (updates SelectedMust/Should/MustNot, deck, stake, etc.)
                LoadConfigIntoState(config);
                KeepAsWritten(yamlVm.YamlContent);

                BsoLogger.Log(
                    "FiltersModalViewModel",
                    $"✅ YAML Editor saved to state: {config.Must?.Count ?? 0} must, {config.Should?.Count ?? 0} should, Deck={config.Deck}, Stake={config.Stake}"
                );
            }
            catch (Exception ex)
            {
                BsoLogger.LogError("FiltersModalViewModel", $"Error parsing YAML: {ex.Message}");
            }
        }

        /// <summary>
        /// Builds JamlConfig from current ViewModel state
        /// Called by code-behind and ViewModel methods
        /// </summary>
        /// <exception cref="InvalidOperationException">The code editor holds text that doesn't load.</exception>
        public JamlConfig BuildConfigFromCurrentState()
        {
            if (UnreadableCode is not null)
                throw new InvalidOperationException(
                    $"The code in the JAML Editor doesn't load: {_unreadableCodeError} Fix it there, or clear it to go back to the cards."
                );

            var author = _userProfileService?.GetAuthorName() ?? "Unknown";

            // A loaded filter keeps what the designer has no control for: its id, date, seed
            // list and cutoff. A new filter gets a fresh id.
            var loaded = LoadedConfig;
            var config = new JamlConfig
            {
                Id = string.IsNullOrEmpty(loaded?.Id) ? Guid.NewGuid().ToString("N") : loaded.Id,
                Name = string.IsNullOrWhiteSpace(FilterName) ? "Untitled Filter" : FilterName,
                // An empty box means no description, not `description: ""` written into the file.
                Description = string.IsNullOrWhiteSpace(FilterDescription) ? null : FilterDescription,
                Author = _originalAuthor ?? author,
                DateCreated = loaded?.DateCreated,
                Deck = SelectedDeck,
                Stake = SelectedStake,
                Seeds = loaded?.Seeds is { } loadedSeeds ? new List<string>(loadedSeeds) : new List<string>(),
                Cutoff = loaded?.Cutoff,
                Must = new List<MotelyClause>(),
                Should = new List<MotelyClause>(),
                MustNot = new List<MotelyClause>(),
            };

            var visualBuilder = VisualBuilderTab as FilterTabs.VisualBuilderTabViewModel;

            BsoLogger.LogImportant(
                "FiltersModalViewModel",
                $"🔍 BuildConfig: VisualBuilderTab={visualBuilder?.GetType().Name ?? "NULL"}"
            );

            if (visualBuilder is not null)
            {
                BsoLogger.LogImportant(
                    "FiltersModalViewModel",
                    $"✅ USING VisualBuilder PATH: {visualBuilder.SelectedMust.Count} must, {visualBuilder.SelectedShould.Count} should"
                );

                AppendVisualClauses(visualBuilder.SelectedMust, config.Must);
                AppendVisualClauses(visualBuilder.SelectedShould, config.Should);
                AppendBannedItemsAsMustNot(visualBuilder.SelectedMust, config.MustNot);
            }

            return config;
        }

        // ClauseFor returns null for BannedItems operators by design,
        // so they're skipped here and surfaced via AppendBannedItemsAsMustNot.
        private void AppendVisualClauses(
            IEnumerable<Models.FilterItem> source,
            List<MotelyClause> target
        )
        {
            foreach (var filterItem in source)
            {
                BsoLogger.LogImportant(
                    "FiltersModalViewModel",
                    $"Processing item: Name={filterItem.Name}, Type={filterItem.Type}, ActualType={filterItem.GetType().Name}"
                );

                var clause = ClauseFor(filterItem);
                if (clause is null)
                {
                    BsoLogger.LogError(
                        "FiltersModalViewModel",
                        $"Failed to convert {filterItem.Name} to clause!"
                    );
                    continue;
                }

                target.Add(clause);
                var childClauses = clause.GetClauses();
                BsoLogger.Log(
                    "FiltersModalViewModel",
                    $"Added clause: Type={clause.GetTypeName()}, HasClauses={childClauses is not null}, ClausesCount={childClauses?.Length ?? 0}"
                );
            }
        }

        // BannedItems live inside the Must collection as a FilterOperatorItem wrapper;
        // unwrap their children into MustNot to match the JSON config schema.
        private void AppendBannedItemsAsMustNot(
            IEnumerable<Models.FilterItem> source,
            List<MotelyClause> mustNot
        )
        {
            foreach (var item in source)
            {
                if (item is not Models.FilterOperatorItem op || op.OperatorType != "BannedItems")
                    continue;

                foreach (var child in op.Children)
                {
                    var clause = ClauseFor(child);
                    if (clause is not null)
                        mustNot.Add(clause);
                }
            }
        }

        /// <summary>
        /// The engine clause a builder card saves as; null for an and/or with nothing in it and
        /// for the Banned Items tray, whose cards go to mustNot.
        /// </summary>
        public static MotelyClause? ClauseFor(Models.FilterItem filterItem)
        {
            // An item loaded from a filter emits the clause it was loaded from, so everything the
            // builder doesn't show (antes, sources, score, min/max, label, …) survives; only what
            // the builder changed on the item is applied. An and/or takes its children as they
            // now stand in the builder (each emitting its own clause the same way).
            if (filterItem.Clause is { } loadedClause)
            {
                var copy = loadedClause.ShallowCopy();
                if (copy is LogicClause loadedLogic && filterItem is Models.FilterOperatorItem loadedOperator)
                {
                    loadedLogic.Clauses = loadedOperator
                        .Children.Select(ClauseFor)
                        .OfType<MotelyClause>()
                        .ToArray();
                }
                else
                {
                    ApplyBuilderEdits(copy, filterItem);
                }
                // A group emptied in the builder is left out (see below).
                return copy is LogicClause { Clauses.Length: 0 } ? null : copy;
            }

            // Handle FilterOperatorItem (OR/AND clauses)
            if (filterItem is Models.FilterOperatorItem operatorItem)
            {
                if (operatorItem.OperatorType == "BannedItems")
                    return null;

                var isOr = operatorItem.OperatorType.Equals("Or", StringComparison.OrdinalIgnoreCase);
                var logic = isOr ? (LogicClause)new OrClause() : new AndClause();
                var children = new List<MotelyClause>();
                foreach (var child in operatorItem.Children)
                {
                    var childClause = ClauseFor(child);
                    if (childClause is not null)
                        children.Add(childClause);
                }
                // The engine refuses an and/or with no clauses ("needs at least one clause"), so
                // a group with nothing in it is left out of the config. Children are converted
                // first, so a group holding only empty groups goes too, at any depth.
                if (children.Count == 0)
                    return null;
                logic.Clauses = children.ToArray();
                return logic;
            }

            // An "Any …" card is its category's clause naming `any`. Which clause comes from the
            // card's name: the rarity cards are typed plain "Joker" in the palette, and
            // Wildcard_JokerRare must save as `rareJoker: any`, not `joker: anyrare`.
            string clauseType = filterItem.Type;
            string clauseValue = filterItem.Name;
            if (filterItem.Name.StartsWith("Wildcard_", StringComparison.OrdinalIgnoreCase))
            {
                clauseType = JamlClauseExtensions.WildcardClauseType(filterItem.Name) ?? filterItem.Type;
                clauseValue = "any";
            }
            // The shelf's playing cards ("Mult_10_Hearts") are named by their parts, set below.
            var isPlayingCard =
                filterItem.Type is "StandardCard" or "PlayingCard"
                && (filterItem.Rank ?? filterItem.Suit ?? filterItem.Enhancement) is not null;
            if (isPlayingCard)
                clauseValue = "any";

            var clause = JamlClauseExtensions.CreateClauseForDiscriminator(clauseType, clauseValue);

            if (filterItem.Antes?.Any() == true)
                clause.SetAntes(filterItem.Antes.ToArray());

            if (
                !string.IsNullOrEmpty(filterItem.Edition)
                && filterItem.Edition != "none"
                && filterItem.Edition != "None"
            )
            {
                clause.SetEditionString(filterItem.Edition);
            }

            if (filterItem.Stickers?.Any() == true)
                clause.SetStickerStrings(filterItem.Stickers.ToArray());

            if (isPlayingCard && clause is StandardCardClause card)
            {
                card.Rank = PlayingCardNames.ParseRank(filterItem.Rank);
                card.Suit = PlayingCardNames.ParseSuit(filterItem.Suit);
            }
            if (!string.IsNullOrEmpty(filterItem.Seal) && filterItem.Seal != "None")
                clause.SetSealString(filterItem.Seal);
            if (!string.IsNullOrEmpty(filterItem.Enhancement) && filterItem.Enhancement != "None")
                clause.SetEnhancementString(filterItem.Enhancement);

            return clause;
        }

        /// <summary>
        /// Apply to a loaded clause what the builder set on its item: an edition, stickers, seal,
        /// enhancement or antes the item holds that differ from the clause's. An item value that is
        /// empty leaves the clause's own value alone (as for new items, the builder only adds
        /// decorations; and the ante checkboxes can't show ante 0, so "none ticked" isn't "none").
        /// </summary>
        private static void ApplyBuilderEdits(MotelyClause clause, Models.FilterItem item)
        {
            static bool IsSet(string? value) =>
                !string.IsNullOrEmpty(value) && !value.Equals("none", StringComparison.OrdinalIgnoreCase);

            // A loaded item starts with its clause's edition, stickers, seal and enhancement (and
            // none when the clause has none), so an item with none whose clause has one was
            // cleared in the builder: clear it on the clause too, not just add.
            if (IsSet(item.Edition) && !string.Equals(item.Edition, clause.GetEditionString(), StringComparison.OrdinalIgnoreCase))
                clause.SetEditionString(item.Edition!);
            else if (!IsSet(item.Edition) && clause.GetEditionString() is not null)
                clause.ClearDecoration("Edition");

            if (item.Stickers is not { Count: > 0 } && clause.GetStickerStrings() is { Length: > 0 })
                clause.SetStickerStrings([]);
            else if (item.Stickers is { Count: > 0 } stickers)
            {
                var current = clause.GetStickerStrings() ?? [];
                if (
                    !stickers
                        .Order(StringComparer.OrdinalIgnoreCase)
                        .SequenceEqual(current.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)
                )
                    clause.SetStickerStrings(stickers.ToArray());
            }

            if (IsSet(item.Seal) && !string.Equals(item.Seal, clause.GetSealString(), StringComparison.OrdinalIgnoreCase))
                clause.SetSealString(item.Seal!);
            else if (!IsSet(item.Seal) && clause.GetSealString() is not null)
                clause.ClearDecoration("Seal");

            if (
                IsSet(item.Enhancement)
                && !string.Equals(item.Enhancement, clause.GetEnhancementString(), StringComparison.OrdinalIgnoreCase)
            )
                clause.SetEnhancementString(item.Enhancement!);
            else if (!IsSet(item.Enhancement) && clause.GetEnhancementString() is not null)
                clause.ClearDecoration("Enhancement");

            if (item.Antes is { Length: > 0 } antes && !antes.SequenceEqual(clause.GetAntes()))
                clause.SetAntes(antes.ToArray());
        }

        public void LoadConfigIntoState(JamlConfig config)
        {
            UnreadableCode = null;

            // Clear current state
            ClearAllSelections();

            // Load basic properties
            FilterName =
                !string.IsNullOrWhiteSpace(config.Name) ? config.Name
                : Path.GetFileNameWithoutExtension(CurrentFilterPath) is { Length: > 0 } fileName ? fileName
                : "Untitled";
            FilterDescription = config.Description ?? "";

            // Store original metadata to preserve on save
            _originalAuthor = config.Author;

            // Deck and stake are enum values
            SelectedDeck = config.Deck;
            SelectedStake = config.Stake;

            LoadClausesIntoSelection(config.Must, SelectedMust);
            LoadClausesIntoSelection(config.Should, SelectedShould);
            LoadClausesIntoSelection(config.MustNot, SelectedMustNot);

            LoadedConfig = config;

            // CRITICAL FIX: Sync Visual Builder tab collections from loaded data!
            // This populates the SelectedMust/Should/MustNot FilterItem collections
            if (VisualBuilderTab is FilterTabs.VisualBuilderTabViewModel visualVm)
            {
                visualVm.LoadFromParentCollections();
                BsoLogger.Log(
                    "FiltersModalViewModel",
                    "Synced Visual Builder tab from loaded config"
                );
            }
        }

        // Each clause is registered in ItemConfigs under a freshly generated key,
        // and the key is appended to the appropriate selection collection.
        private void LoadClausesIntoSelection(
            IEnumerable<MotelyClause>? clauses,
            ObservableCollection<string> selection
        )
        {
            if (clauses is null)
                return;

            foreach (var clause in clauses)
            {
                var itemKey = GenerateNextItemKey();
                ItemConfigs[itemKey] = ConvertClauseToItemConfig(clause, itemKey);
                selection.Add(itemKey);
            }
        }

        private ItemConfig ConvertClauseToItemConfig(
            MotelyClause clause,
            string itemKey
        )
        {
            var normalizedType = NormalizeItemType(clause.GetTypeName());
            var childClauses = clause.GetClauses();

            if (
                (
                    normalizedType.Equals("and", StringComparison.OrdinalIgnoreCase)
                    || normalizedType.Equals("or", StringComparison.OrdinalIgnoreCase)
                )
                && childClauses?.Length > 0
            )
            {
                var operatorConfig = new ItemConfig
                {
                    ItemKey = itemKey,
                    ItemType = "Operator",
                    ItemName = $"{normalizedType.ToUpper()} ({childClauses.Length} items)",
                    OperatorType =
                        normalizedType.Substring(0, 1).ToUpper()
                        + normalizedType.Substring(1).ToLower(),
                    Score = clause.Score > 0 ? clause.Score : 1,
                    Label = clause.Label,
                    Antes = clause.GetAntes().ToList(),
                    Children = new List<ItemConfig>(),
                    Clause = clause,
                };

                int childIndex = 0;
                foreach (var childClause in childClauses)
                {
                    var childKey = $"{itemKey}_child_{++childIndex}";
                    var childConfig = ConvertClauseToItemConfig(childClause, childKey);
                    operatorConfig.Children.Add(childConfig);
                }

                return operatorConfig;
            }

            // A category `any` the palette has a card for loads back as that card, name and
            // type (`rareJoker: any` is the "Joker"-typed Wildcard_JokerRare card); the item keeps
            // its clause, and the name says which clause it is when it is built again.
            string itemName = clause.GetValueName() ?? "";
            if (
                itemName.Equals("Any", StringComparison.OrdinalIgnoreCase)
                && JamlClauseExtensions.WildcardCardFor(normalizedType) is { } wildcard
            )
            {
                itemName = wildcard.Name;
                normalizedType = wildcard.Type;
            }

            var itemConfig = new ItemConfig
            {
                ItemKey = itemKey,
                ItemType = normalizedType,
                ItemName = itemName,
                Score = clause.Score > 0 ? clause.Score : 1,
                Label = clause.Label,
                Min = clause.Min,
                Edition = clause.GetEditionString() ?? "none",
                Antes = clause.GetAntes().ToList(),
                Stickers = clause.GetStickerStrings()?.ToList(),
                Seal = clause.GetSealString(),
                Enhancement = clause.GetEnhancementString(),
                Clause = clause,
            };

            if (clause is StandardCardClause playingCard)
            {
                itemConfig.Rank = playingCard.Rank is { } rank ? PlayingCardNames.Label(rank) : null;
                itemConfig.Suit = playingCard.Suit?.ToString();
            }

            if (normalizedType == "SoulJoker")
            {
                itemConfig.ItemType = "Joker";
                itemConfig.IsSoulJoker = true;
            }

            return itemConfig;
        }

        private void ClearAllSelections()
        {
            SelectedMust.Clear();
            SelectedShould.Clear();
            SelectedMustNot.Clear();
            ItemConfigs.Clear();
            _itemKeyCounter = 0;

            // Clear original metadata when starting a new filter
            _originalAuthor = null;
        }

        public string GenerateNextItemKey()
        {
            return $"item_{++_itemKeyCounter}";
        }

        public void DetachTabViews()
        {
            foreach (var tabItem in TabItems)
            {
                if (tabItem.Content is Control control)
                {
                    SearchModalViewModel.DetachControlFromParent(control);
                }
            }
            if (CurrentPopup is Control popupControl)
            {
                SearchModalViewModel.DetachControlFromParent(popupControl);
            }
        }

        public void InitializeTabs()
        {
            CurrentTabContent = null;
            CurrentPopup = null;
            DetachTabViews();

            (VisualBuilderTab as FilterTabs.VisualBuilderTabViewModel)?.Dispose();
            (DeckStakeTab as FilterTabs.DeckStakeTabViewModel)?.Dispose();
            (YAMLEditorTab as FilterTabs.JamlEditorTabViewModel)?.Dispose();
            _validateTab?.Dispose();
            _validateTab = null;
            VisualBuilderTab = DeckStakeTab = YAMLEditorTab = null;
            UnreadableCode = null;
            _written = null;

            TabItems.Clear();

            // Every filter opens on its cards, not on the tab the last one was left on.
            SelectedTabIndex = 0;

            // Create the proper VisualBuilderTabViewModel for the visual builder
            var visualBuilderViewModel = new FilterTabs.VisualBuilderTabViewModel(this);
            VisualBuilderTab = visualBuilderViewModel; // Store reference for other components

            // Create the VISUAL BUILDER tab with the actual visual item shelf!
            var visualBuilderTab = new Components.FilterTabs.VisualBuilderTab
            {
                DataContext = visualBuilderViewModel,
            };

            // Wire up filter name edit activation event
            // Filter name focus is handled by the view; no view lookups from the ViewModel.

            TabItems.Add(new TabItemViewModel("BUILD FILTER", visualBuilderTab));

            // Deck/Stake tab (NEW - between Build Filter and JSON Editor)
            var deckStakeViewModel = new FilterTabs.DeckStakeTabViewModel(this);
            var deckStakeTab = new Components.FilterTabs.DeckStakeTab
            {
                DataContext = deckStakeViewModel,
            };
            DeckStakeTab = deckStakeViewModel;
            TabItems.Add(new TabItemViewModel("DECK/STAKE", deckStakeTab));

            // YAML Editor tab (YAML = Joker Ante Markup Language, a YAML-based format)
            var yamlEditorViewModel = new FilterTabs.JamlEditorTabViewModel(this);
            var yamlEditorTab = new Components.FilterTabs.YAMLEditorTab
            {
                DataContext = yamlEditorViewModel,
            };
            YAMLEditorTab = yamlEditorViewModel; // Store reference
            TabItems.Add(new TabItemViewModel("JAML EDITOR", yamlEditorTab));

            // Validate Filter tab
            _validateTab = _validateTabFactory?.Invoke() ?? new ValidateFilterTabViewModel(this);
            var validateFilterTab = new Components.FilterTabs.ValidateFilterTab { DataContext = _validateTab };
            TabItems.Add(new TabItemViewModel("VALIDATE FILTER", validateFilterTab));

            // Ensure initial tab content and visibility are set
            // Order: 0=Build Filter, 1=Deck/Stake, 2=YAML Editor, 3=Validate Filter
            CurrentTabContent = (SelectedTabIndex >= 0 && SelectedTabIndex < TabItems.Count)
                ? TabItems[SelectedTabIndex].Content : null;
        }

        /// <summary>
        /// Update Visual Builder FilterItem collections from ItemConfigs
        /// </summary>
        public Task UpdateVisualBuilderFromItemConfigs()
        {
            if (VisualBuilderTab is FilterTabs.VisualBuilderTabViewModel visualVm)
            {
                // A failure goes to whoever opens the filter: part of it, shown as if it were
                // all, would be saved over the rest.
                FillVisualBuilder(visualVm);
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// Rebuild the builder's MUST/SHOULD zones from <see cref="SelectedMust"/>,
        /// <see cref="SelectedShould"/> and <see cref="SelectedMustNot"/> (the last as a Banned
        /// Items tray in MUST). Each item carries the clause it was loaded from, if any.
        /// </summary>
        public void FillVisualBuilder(FilterTabs.VisualBuilderTabViewModel visualVm)
        {
            visualVm.SelectedMust.Clear();
            visualVm.SelectedShould.Clear();

            foreach (var itemKey in SelectedMust)
                if (ItemConfigs.TryGetValue(itemKey, out var itemConfig))
                    visualVm.SelectedMust.Add(CreateBuilderItem(itemConfig));

            foreach (var itemKey in SelectedShould)
                if (ItemConfigs.TryGetValue(itemKey, out var itemConfig))
                    visualVm.SelectedShould.Add(CreateBuilderItem(itemConfig));

            // MustNot items → BannedItems tray in the MUST zone
            if (SelectedMustNot.Count > 0)
            {
                var bannedItemsTray = new Models.FilterOperatorItem("BannedItems");
                foreach (var itemKey in SelectedMustNot)
                {
                    if (ItemConfigs.TryGetValue(itemKey, out var itemConfig))
                    {
                        var filterItem = CreateBuilderItem(itemConfig);
                        // Set IsInBannedItemsTray flag for debuffed overlay
                        filterItem.IsInBannedItemsTray = true;
                        bannedItemsTray.Children.Add(filterItem);
                    }
                }
                visualVm.SelectedMust.Add(bannedItemsTray);
            }

            BsoLogger.Log(
                "FiltersModalViewModel",
                $"Updated Visual Builder: {visualVm.SelectedMust.Count} must, {visualVm.SelectedShould.Count} should"
            );
        }

        /// <summary>
        /// The builder item for an ItemConfig: an and/or becomes an operator tray holding its
        /// children, anything else a card. The item keeps the config's loaded clause. Never null:
        /// an item whose art can't be found still shows (and saves) without it.
        /// </summary>
        private Models.FilterItem CreateBuilderItem(ItemConfig itemConfig)
        {
            if (itemConfig.ItemType == "Operator" && itemConfig.Children is { } children)
            {
                // "Or"/"And" (loaded) read as the palette's "OR"/"AND"; "BannedItems" stays as is.
                var operatorType = itemConfig.OperatorType ?? "OR";
                if (operatorType.Equals("or", StringComparison.OrdinalIgnoreCase)
                    || operatorType.Equals("and", StringComparison.OrdinalIgnoreCase))
                    operatorType = operatorType.ToUpperInvariant();
                var operatorItem = new Models.FilterOperatorItem(operatorType)
                {
                    ItemKey = itemConfig.ItemKey,
                    Label = itemConfig.Label,
                    Score = itemConfig.Score,
                    Clause = itemConfig.Clause,
                };
                foreach (var child in children)
                    operatorItem.Children.Add(CreateBuilderItem(child));
                return operatorItem;
            }

            var normalizedType = NormalizeItemType(itemConfig.ItemType);
            var effectiveType = itemConfig.IsSoulJoker ? "SoulJoker" : normalizedType;
            var edition =
                string.IsNullOrEmpty(itemConfig.Edition)
                || itemConfig.Edition.Equals("none", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : itemConfig.Edition;

            var filterItem = new Models.FilterItem
            {
                Name = itemConfig.ItemName,
                Type = effectiveType,
                // Determine category for layout behavior
                Category = DetermineCategoryFromType(effectiveType),
                ItemKey = itemConfig.ItemKey,
                Edition = edition,
                Stickers = itemConfig.Stickers is { Count: > 0 } ? new List<string>(itemConfig.Stickers) : null,
                Seal = itemConfig.Seal,
                Enhancement = itemConfig.Enhancement,
                Rank = itemConfig.Rank,
                Suit = itemConfig.Suit,
                Antes = itemConfig.Antes is { Count: > 0 } ? itemConfig.Antes.ToArray() : null,
                Label = itemConfig.Label,
                Score = itemConfig.Score,
                Clause = itemConfig.Clause,
            };

            try
            {
                if (itemConfig.Clause is { } clause)
                {
                    filterItem.DisplayName = CardFace.Name(clause);
                    filterItem.ItemImage = CardFace.Art(clause);
                    return filterItem;
                }

                filterItem.DisplayName = BalatroData.GetDisplayNameFromSprite(itemConfig.ItemName);
                var spriteService = SpriteService.Instance;
                // Get appropriate sprite image based on type
                filterItem.ItemImage = effectiveType switch
                {
                    "Joker" or "SoulJoker" or "CommonJoker" or "UncommonJoker" or "RareJoker" =>
                        spriteService.GetJokerImage(itemConfig.ItemName, itemConfig.Edition),
                    "SmallBlindTag" or "BigBlindTag" => spriteService.GetTagImage(itemConfig.ItemName),
                    "Voucher" => spriteService.GetVoucherImage(itemConfig.ItemName),
                    "Tarot" => spriteService.GetTarotImage(itemConfig.ItemName),
                    "Planet" => spriteService.GetPlanetCardImage(itemConfig.ItemName),
                    "Spectral" => spriteService.GetSpectralImage(itemConfig.ItemName),
                    "Boss" => spriteService.GetBossImage(itemConfig.ItemName),
                    "PlayingCard" or "StandardCard" => spriteService.GetPlayingCardImage(
                        string.IsNullOrWhiteSpace(itemConfig.Suit) ? "Spades" : itemConfig.Suit,
                        string.IsNullOrWhiteSpace(itemConfig.Rank) ? "10" : itemConfig.Rank,
                        itemConfig.Enhancement,
                        itemConfig.Seal,
                        edition
                    ),
                    _ => null,
                };
            }
            catch (Exception ex)
            {
                BsoLogger.LogError(
                    "FiltersModalViewModel",
                    $"No art for {itemConfig.ItemType} '{itemConfig.ItemName}': {ex.Message}"
                );
            }

            return filterItem;
        }

        /// <summary>
        /// Maps item type to category
        /// </summary>
        internal static string DetermineCategoryFromType(string itemType)
        {
            var normalizedType = NormalizeItemType(itemType);

            return normalizedType switch
            {
                "Joker" or "SoulJoker" or "CommonJoker" or "UncommonJoker" or "RareJoker" => "Jokers",
                "SmallBlindTag" or "BigBlindTag" => "Tags",
                "Boss" => "Bosses",
                "Voucher" => "Vouchers",
                "Tarot" or "Planet" or "Spectral" => "Consumables",
                "StandardCard" or "PlayingCard" => "PlayingCards",
                _ => "Other",
            };
        }

        private static string NormalizeItemType(string? type)
        {
            if (string.IsNullOrWhiteSpace(type))
            {
                return "Unknown";
            }

            var cleaned = new string(type.Where(char.IsLetterOrDigit).ToArray());
            if (string.IsNullOrEmpty(cleaned))
            {
                return "Unknown";
            }

            var lower = cleaned.ToLowerInvariant();

            return lower switch
            {
                "joker" => "Joker",
                "souljoker" => "SoulJoker",
                // The rarity keys keep their rarity (so a save writes `rareJoker:` back), but
                // title-casing made "Rarejoker", which had no sprite and no category.
                "commonjoker" => "CommonJoker",
                "uncommonjoker" => "UncommonJoker",
                "rarejoker" => "RareJoker",
                "legendaryjoker" => "SoulJoker",
                "smallblindtag" => "SmallBlindTag",
                "bigblindtag" => "BigBlindTag",
                "tag" => "SmallBlindTag",
                "boss" => "Boss",
                "voucher" => "Voucher",
                "tarot" => "Tarot",
                "planet" => "Planet",
                "spectral" => "Spectral",
                "operator" => "Operator",
                "playingcard" => "PlayingCard",
                "standardcard" => "StandardCard",
                // Event keys and the like: "luckyMoney" is the "LuckyMoney" type.
                _ => char.ToUpperInvariant(cleaned[0]) + cleaned[1..],
            };
        }
    }
}
