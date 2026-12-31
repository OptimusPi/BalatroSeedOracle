using Xunit;
using BalatroSeedOracle.Services;

namespace BalatroSeedOracle.Tests;

/// <summary>
/// AppHome.Resolve only: these tests never change the process's current directory, which every
/// other test in the run shares.
/// </summary>
public sealed class AppHomeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bso-apphome-" + Guid.NewGuid().ToString("N"));

    private string _user => Path.Combine(_root, "user");

    public AppHomeTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Dir(params string[] parts)
    {
        var path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A YAMLFilters/ with one filter in it under <paramref name="parts"/>.</summary>
    private void Filters(params string[] parts) =>
        File.WriteAllText(Path.Combine(Dir([.. parts, AppHome.MarkerFolder]), "f.yaml"), "name: f\n");

    [Fact]
    public void A_launch_directory_that_holds_the_filters_is_kept()
    {
        var repo = Dir("repo");
        Filters("repo");
        var exe = Dir("repo", "src", "app", "bin", "Debug");

        Assert.Equal(repo, AppHome.Resolve(null, repo, exe, _user));
    }

    [Fact]
    public void A_double_clicked_exe_finds_the_filters_above_it()
    {
        // The shortcut case: the current directory is the exe's own folder, with no filters.
        var repo = Dir("repo");
        Filters("repo");
        var exe = Dir("repo", "src", "app", "bin", "Debug");

        Assert.Equal(repo, AppHome.Resolve(null, exe, exe, _user));
    }

    [Fact]
    public void The_nearest_folder_with_filters_wins()
    {
        Filters("outer");
        var inner = Dir("outer", "inner");
        Filters("outer", "inner");
        var exe = Dir("outer", "inner", "bin");

        Assert.Equal(inner, AppHome.Resolve(null, exe, exe, _user));
    }

    [Fact]
    public void An_empty_filters_folder_is_no_home()
    {
        // App creates YAMLFilters/ wherever it starts, so an empty one marks nothing.
        var repo = Dir("repo");
        Filters("repo");
        Dir("repo", "src", "app", AppHome.MarkerFolder);
        var exe = Dir("repo", "src", "app", "bin");

        Assert.Equal(repo, AppHome.Resolve(null, exe, exe, _user));
    }

    [Fact]
    public void With_no_filters_anywhere_the_launch_directory_stays()
    {
        var launch = Dir("somewhere");
        var exe = Dir("elsewhere", "bin");

        Assert.Equal(launch, AppHome.Resolve(null, launch, exe, _user));
    }

    [Fact]
    public void The_override_wins_when_it_exists_and_is_ignored_when_it_does_not()
    {
        var chosen = Dir("chosen");
        var repo = Dir("repo");
        Filters("repo");

        Assert.Equal(chosen, AppHome.Resolve(chosen, repo, repo, _user));
        Assert.Equal(repo, AppHome.Resolve(Path.Combine(_root, "missing"), repo, repo, _user));
    }

    [Fact]
    public void An_installed_copy_uses_the_users_folder()
    {
        var exe = Dir("Program Files", "app");
        Dir("Program Files", "app", AppHome.StarterFolder);

        Assert.Equal(_user, AppHome.Resolve(null, exe, exe, _user));
    }

    [Fact]
    public void A_launch_directory_that_cannot_be_written_falls_back_to_the_users_folder()
    {
        var exe = Dir("app");

        Assert.Equal(_user, AppHome.Resolve(null, Path.Combine(_root, "missing"), exe, _user));
    }

    [Fact]
    public void Starter_filters_are_copied_once_and_never_overwrite_or_return()
    {
        var exe = Dir("app");
        var starters = Dir("app", AppHome.StarterFolder);
        File.WriteAllText(Path.Combine(starters, "a.yaml"), "name: a\n");
        File.WriteAllText(Path.Combine(starters, "b.yaml"), "name: b\n");

        AppHome.PrepareUserHome(_user, exe);
        var filters = Path.Combine(_user, AppHome.MarkerFolder);
        Assert.Equal(2, Directory.GetFiles(filters).Length);

        File.WriteAllText(Path.Combine(filters, "a.yaml"), "name: mine\n");
        File.Delete(Path.Combine(filters, "b.yaml"));
        AppHome.PrepareUserHome(_user, exe);

        Assert.Equal("name: mine\n", File.ReadAllText(Assert.Single(Directory.GetFiles(filters))));
    }
}
