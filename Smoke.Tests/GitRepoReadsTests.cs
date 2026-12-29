using System.Diagnostics;
using Smoke.Common.GitInCSharp;
using Smoke.Git.Core;
using Xunit;

namespace Smoke.Tests;

/// <summary>The reads one refresh merges - tags with "is there a stash" - say what git says, on a real repository.</summary>
public sealed class GitRepoReadsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-git-" + Guid.NewGuid().ToString("N"));

    public GitRepoReadsTests()
    {
        Directory.CreateDirectory(_root);
        Git("init", "-q");
        File.WriteAllText(Path.Combine(_root, "a.txt"), "one");
        Git("add", ".");
        Git("commit", "-q", "-m", "first");
    }

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    private string Git(params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = _root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "tag.gpgsign=false", "-c", "commit.gpgsign=false" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error.Result);
        return output.Trim();
    }

    [Fact]
    public void Tags_point_at_their_commit_and_no_stash_is_reported_when_there_is_none()
    {
        var commit = Git("rev-parse", "HEAD");
        Git("tag", "light");
        Git("tag", "-a", "v1", "-m", "the first release");

        var (text, hasStashes) = new GitRepo(_root).GetTagsAndStashPresence();
        var tags = GitTag.Parse(text);

        Assert.False(hasStashes);
        Assert.Equal(["light", "v1"], tags.Select(t => t.Name).Order());
        Assert.All(tags, t => Assert.Equal(commit, t.Id));
        Assert.Equal("the first release", tags.Single(t => t.Name == "v1").Subject);
    }

    [Fact]
    public void A_stash_is_reported_and_is_never_listed_as_a_tag()
    {
        Git("tag", "stash"); // a tag may carry the same short name
        File.WriteAllText(Path.Combine(_root, "a.txt"), "two");
        Git("stash", "push", "-q", "-m", "half done");

        var repo = new GitRepo(_root);
        var (text, hasStashes) = repo.GetTagsAndStashPresence();

        Assert.True(hasStashes);
        Assert.Single(GitTag.Parse(text));
        Assert.Contains("half done", Assert.Single(GitStash.Parse(repo.GetStashList())).Message);
    }

    [Fact]
    public void A_folder_stops_being_a_repository_when_its_git_folder_goes()
    {
        Assert.True(new GitRepo(_root).IsValid);
        Assert.True(new GitRepo(_root).IsValid);

        var git = Path.Combine(_root, ".git");
        Directory.Move(git, Path.Combine(_root, "was-git"));

        Assert.False(new GitRepo(_root).IsValid);
    }
}
