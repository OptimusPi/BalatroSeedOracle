using BalatroSeedOracle.Services;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>A new or imported filter gets its own file and never replaces one with the same name.</summary>
public sealed class FilterImportTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("bso-import").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Mine = "name: Goop\nmust:\n  - joker: Blueprint\n";
    private const string Theirs = "# from a friend\nname: Goop\nmust:\n  - joker: Brainstorm # the good one\n";

    [Fact]
    public void Importing_a_filter_with_a_taken_name_keeps_both()
    {
        var mine = Path.Combine(_dir, "Goop.yaml");
        File.WriteAllText(mine, Mine);

        var path = FilterFiles.Import(Theirs, "shared.jaml", out var error, _dir);

        Assert.Null(error);
        Assert.Equal("Goop (2).yaml", Path.GetFileName(path));
        Assert.Equal(Mine, File.ReadAllText(mine));
        Assert.Equal(Theirs, File.ReadAllText(path!));

        // The same file again is the same filter, not a third copy.
        Assert.Equal(path, FilterFiles.Import(Theirs, "shared.jaml", out _, _dir));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void A_file_that_does_not_load_is_refused_with_the_reason()
    {
        Assert.Null(FilterFiles.Import("name: Bad\nmust:\n  - jokerr: Blueprint\n", "bad.yaml", out var error, _dir));
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void A_new_filter_loads_and_carries_its_authors_name()
    {
        var first = FilterFiles.CreateNew("My \"best\" filter: v2", "Jimbo", _dir);
        var second = FilterFiles.CreateNew("My \"best\" filter: v2", "Jimbo", _dir);

        Assert.NotEqual(first, second);
        var config = FilterFiles.Load(first!, out var error);
        Assert.Null(error);
        Assert.Equal("My \"best\" filter: v2", config!.Name);
        Assert.Equal("Jimbo", config.Author);
    }
}
