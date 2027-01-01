using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Json;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Services;

/// <summary>
/// Owns the <see cref="UserProfile"/>: author name, saved search widgets, resume state,
/// and visualizer/music settings. Persisted as camelCase JSON at
/// %APPDATA%\BalatroSeedOracle\User\userprofile.json (<see cref="AppDataPaths.UserProfileFile"/>).
/// <para>
/// The profile is read synchronously in the constructor so the view models built right
/// after it (the main menu loads volume/author in its constructor and saves back) see the
/// user's real settings instead of overwriting them with defaults.
/// </para>
/// <para>
/// Saves are immediate and atomic. Top-level keys this build does not model (for example
/// <c>featureToggles</c> written by other versions) are carried over on every save, and a
/// file that cannot be parsed is backed up before it is replaced.
/// </para>
/// <para>
/// The app can be open twice. A save writes only what changed here since the last one, over the
/// file as it is by then, so neither copy puts back what the other has changed.
/// </para>
/// </summary>
public class UserProfileService
{
    private readonly object _sync = new();
    private readonly string _profilePath;

    private UserProfile _profile = new();
    private JsonObject? _document;

    /// <summary>The profile as this copy of the app last read or saved it.</summary>
    private JsonObject _saved = new();
    private bool _fileWasUnreadable;

    /// <summary>The app's profile at <see cref="AppDataPaths.UserProfileFile"/>.</summary>
    public UserProfileService()
        : this(AppDataPaths.UserProfileFile) { }

    /// <summary>A profile stored at an explicit path (tests, alternate data dirs).</summary>
    public UserProfileService(string profilePath)
    {
        _profilePath = profilePath ?? throw new ArgumentNullException(nameof(profilePath));
        Load();
    }

    public UserProfile GetProfile() => _profile;

    /// <summary>Parameterless save of the live profile (settings screens call this).</summary>
    public void SaveProfile() => Save();

    /// <summary>Replace the live profile and persist it.</summary>
    public void SaveProfile(UserProfile profile)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        Save();
    }

    public string GetAuthorName() => _profile.AuthorName;

    public void SetAuthorName(string authorName)
    {
        _profile.AuthorName = authorName;
        Save();
    }

    /// <summary>How many stopped searches are remembered.</summary>
    private const int MaxSearchStates = 100;

    /// <summary>The search that ran last, if it was stopped part way.</summary>
    public SearchResumeState? GetSearchState() => _profile.LastSearchState;

    /// <summary>Every search with this filter that was stopped part way, newest first.</summary>
    public IReadOnlyList<SearchResumeState> GetSearchStates(string? configPath)
    {
        TakeSearchStatesFromFile();
        return
        [
            .. (_profile.LastSearchState is { } last ? [last] : Array.Empty<SearchResumeState>())
                .Concat(_profile.EarlierSearchStates)
                .Where(s => string.Equals(s.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase)),
        ];
    }

    /// <summary>The newest stopped search of each filter, newest filter first.</summary>
    public IReadOnlyList<SearchResumeState> GetStoppedSearches()
    {
        TakeSearchStatesFromFile();
        return
        [
            .. (_profile.LastSearchState is { } last ? [last] : Array.Empty<SearchResumeState>())
                .Concat(_profile.EarlierSearchStates)
                .DistinctBy(s => s.ConfigPath, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>Know of the searches another copy of the app stopped or finished since.</summary>
    private void TakeSearchStatesFromFile()
    {
        lock (_sync)
        {
            if (_fileWasUnreadable || ReadFile() is not { } file)
                return;
            string[] keys = [Key(nameof(UserProfile.LastSearchState)), Key(nameof(UserProfile.EarlierSearchStates))];
            var mine = Serialize(_profile);
            if (keys.Any(k => !JsonNode.DeepEquals(mine[k], _saved[k])))
                return; // the last save failed: what is here is newer

            try
            {
                if (file.Deserialize(BsoJsonSerializerContext.Default.UserProfile) is not { } read)
                    return;
                Normalize(read);
                _profile.LastSearchState = read.LastSearchState;
                _profile.EarlierSearchStates = read.EarlierSearchStates;
            }
            catch (JsonException ex)
            {
                DebugLogger.LogWarning(nameof(UserProfileService), $"Can't read the stopped searches: {ex.Message}");
                return;
            }

            mine = Serialize(_profile);
            foreach (var key in keys)
                _saved[key] = mine[key]?.DeepClone();
        }
    }

    private static string Key(string property) => JsonNamingPolicy.CamelCase.ConvertName(property);

    private static JsonObject Serialize(UserProfile profile) =>
        JsonSerializer.SerializeToNode(profile, BsoJsonSerializerContext.Default.UserProfile) as JsonObject ?? new JsonObject();

    /// <summary>The file as it is now, or null when there is none that can be read.</summary>
    private JsonObject? ReadFile()
    {
        try
        {
            return JsonFileStore.ReadObject(_profilePath);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsOf(SearchResumeState state, string? configPath, string? signature) =>
        string.Equals(state.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase)
        && state.Signature == signature;

    public void SaveSearchState(SearchResumeState state)
    {
        // Another search's progress isn't this one's to replace.
        TakeSearchStatesFromFile();
        var earlier = _profile.EarlierSearchStates;
        if (_profile.LastSearchState is { } last)
            earlier.Insert(0, last);
        earlier.RemoveAll(s => IsOf(s, state.ConfigPath, state.Signature));
        if (earlier.Count >= MaxSearchStates)
            earlier.RemoveRange(MaxSearchStates - 1, earlier.Count - MaxSearchStates + 1);
        _profile.LastSearchState = state;
        Save();
    }

    /// <summary>Forget one search's progress: it finished.</summary>
    public void ClearSearchState(string? configPath, string? signature)
    {
        TakeSearchStatesFromFile();
        if (_profile.LastSearchState is { } last && IsOf(last, configPath, signature))
            _profile.LastSearchState = null;
        _profile.EarlierSearchStates.RemoveAll(s => IsOf(s, configPath, signature));
        Save();
    }

    /// <summary>Forget the progress of the search that ran last.</summary>

    public void ClearSearchState()
    {
        _profile.LastSearchState = null;
        Save();
    }

    /// <summary>Force the profile to disk (call before shutdown / widget updates).</summary>
    public void FlushProfile() => Save();

    /// <summary>
    /// Kept for callers that load during window initialization. The profile is already
    /// loaded by the constructor, and reloading here would swap the instance out from under
    /// view models holding it, so this is intentionally a no-op.
    /// </summary>
    public Task LoadUserProfileAsync() => Task.CompletedTask;

    private void Load()
    {
        lock (_sync)
        {
            ReadProfile();
            _saved = Serialize(_profile);
        }
    }

    private void ReadProfile()
    {
        try
        {
            _document = JsonFileStore.ReadObject(_profilePath);
            if (_document is null)
            {
                DebugLogger.Log(nameof(UserProfileService), $"No profile at {_profilePath}; using defaults");
                return;
            }

            var loaded = _document.Deserialize(BsoJsonSerializerContext.Default.UserProfile);
            if (loaded is not null)
                _profile = Normalize(loaded);
            DebugLogger.Log(
                nameof(UserProfileService),
                $"Loaded profile from {_profilePath} (author '{_profile.AuthorName}')"
            );
        }
        catch (Exception ex)
        {
            _document = null;
            _fileWasUnreadable = true;
            DebugLogger.LogError(
                nameof(UserProfileService),
                $"Failed to load user profile {_profilePath}: {ex.Message}"
            );
        }
    }

    /// <summary>Older or hand-edited files can carry explicit nulls for nested settings.</summary>
    private static UserProfile Normalize(UserProfile profile)
    {
        profile.AuthorName ??= "Jimbo";
        profile.SavedSearchWidgets ??= new List<SavedSearchWidget>();
        profile.EarlierSearchStates ??= new List<SearchResumeState>();
        profile.EarlierSearchStates.RemoveAll(s => s is null);
        profile.VisualizerSettings ??= new VisualizerSettings();
        profile.AdvancedMusicSettings ??= new AdvancedMusicSettings();
        profile.HostApiSettings ??= new HostApiSettings();
        profile.DungmotLakePath ??= @"D:\dungmot";
        profile.PartyCoordinatorUrl ??= "https://seedfinder.app";
        return profile;
    }

    private void Save()
    {
        lock (_sync)
        {
            try
            {
                if (_fileWasUnreadable)
                {
                    var backup = JsonFileStore.PreserveUnreadableFile(_profilePath);
                    if (backup is null && File.Exists(_profilePath))
                    {
                        DebugLogger.LogError(
                            nameof(UserProfileService),
                            $"Not saving: {_profilePath} is unreadable and could not be backed up"
                        );
                        return;
                    }
                    DebugLogger.LogWarning(
                        nameof(UserProfileService),
                        $"Replacing unreadable {_profilePath}; previous contents kept at {backup}"
                    );
                }

                var mine = Serialize(_profile);
                var file = _fileWasUnreadable ? null : ReadFile();
                // No file to go by (none yet, or one just backed up): all of it is written.
                var merged = (file ?? _document)?.DeepClone().AsObject() ?? new JsonObject();
                foreach (var property in BsoJsonSerializerContext.Default.UserProfile.Properties)
                {
                    var value = mine[property.Name]; // null isn't written
                    if (file is not null && JsonNode.DeepEquals(value, _saved[property.Name]))
                        continue;

                    // A PascalCase file stays PascalCase.
                    var key =
                        merged.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, property.Name, StringComparison.OrdinalIgnoreCase))
                        ?? property.Name;
                    if (value is null)
                        merged.Remove(key);
                    else
                        merged[key] = value.DeepClone();
                }

                JsonFileStore.WriteAllTextAtomic(_profilePath, JsonFileStore.ToIndentedJson(merged));
                _document = merged;
                _saved = mine;
                _fileWasUnreadable = false;
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    nameof(UserProfileService),
                    $"Failed to save user profile {_profilePath}: {ex.Message}"
                );
            }
        }
    }
}
