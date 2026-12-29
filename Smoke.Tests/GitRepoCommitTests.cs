using System.Diagnostics;
using Smoke.Common.GitInCSharp;
using Xunit;

namespace Smoke.Tests;

/// <summary>A commit holds the message as it was typed and exactly the files that were picked, on a real repository.</summary>
public sealed class GitRepoCommitTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-git-" + Guid.NewGuid().ToString("N"));
    private readonly GitRepo _repo;

    public GitRepoCommitTests()
    {
        Directory.CreateDirectory(_root);
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "Test");
        Git("config", "user.email", "test@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Git("config", "core.autocrlf", "false");
        Write("a.txt", "one");
        Write("b.txt", "one");
        Git("add", ".");
        Git("commit", "-q", "-m", "first");
        _repo = new GitRepo(_root);
    }

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    private void Write(string name, string text)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Git(params string[] args) => Run(true, args);

    private string Run(bool mustSucceed, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = _root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (mustSucceed) Assert.True(process.ExitCode == 0, error.Result);
        return output.Trim();
    }

    private string[] FilesOfLastCommit() => Git("show", "--name-only", "--no-renames", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Theory]
    [InlineData("say \"hello\" twice")]
    [InlineData("a folder C:\\temp\\")]
    [InlineData("a \\\"mix\\\\\" of both")]
    [InlineData("subject\n\nbody --amend -- a.txt")]
    public void The_message_arrives_as_typed(string message)
    {
        Write("a.txt", "two");
        var result = _repo.CommitFiles(message, ["a.txt"]);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(message, Git("log", "-1", "--format=%B").Replace("\r", ""));
        Assert.Equal("2", Git("rev-list", "--count", "HEAD"));
    }

    [Fact]
    public void Only_the_picked_files_are_committed_and_a_staged_one_stays_staged()
    {
        Write("a.txt", "two");
        Write("b.txt", "two");
        Write("new folder/[x].txt", "new");
        Git("add", "b.txt");
        var result = _repo.CommitFiles("pick", ["a.txt", "new folder/[x].txt"]);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(["a.txt", "new folder/[x].txt"], FilesOfLastCommit().Order());
        Assert.Equal("b.txt", Git("diff", "--cached", "--name-only"));
    }

    [Fact]
    public void Deleted_files_are_committed_whether_or_not_the_deletion_was_staged()
    {
        Git("rm", "-q", "a.txt");
        File.Delete(Path.Combine(_root, "b.txt"));
        Write("c.txt", "new");
        var result = _repo.CommitFiles("remove", ["a.txt", "b.txt", "c.txt"]);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(["a.txt", "b.txt", "c.txt"], FilesOfLastCommit().Order());
        Assert.Equal("", Git("status", "--porcelain"));
    }

    [Fact]
    public void More_files_than_a_command_line_can_hold_are_committed()
    {
        var names = Enumerable.Range(0, 400).Select(i => $"many/{new string('n', 90)}-{i}.txt").ToArray();
        foreach (var name in names) Write(name, "x");
        var result = _repo.CommitFiles("many", names);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(400, FilesOfLastCommit().Length);
    }

    [Fact]
    public void An_amend_without_files_changes_the_message_only()
    {
        Write("b.txt", "two");
        Git("add", "b.txt");
        var result = _repo.CommitFiles("better", [], amend: true);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("better", Git("log", "-1", "--format=%s"));
        Assert.Equal("1", Git("rev-list", "--count", "HEAD"));
        Assert.Equal("b.txt", Git("diff", "--cached", "--name-only"));
    }

    [Fact]
    public void A_merge_is_committed_as_a_merge_but_not_while_a_conflict_is_open()
    {
        Git("checkout", "-q", "-b", "side");
        Write("a.txt", "side");
        Git("commit", "-q", "-am", "side");
        Git("checkout", "-q", "main");
        Write("a.txt", "main");
        Git("commit", "-q", "-am", "main");
        Run(false, "merge", "side");

        Assert.False(_repo.CommitFiles("merge", ["a.txt"]).Succeeded);
        Assert.NotEqual("", Git("ls-files", "--unmerged"));

        Write("a.txt", "both");
        Git("add", "a.txt");
        var result = _repo.CommitFiles("merge", ["a.txt"]);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(2, Git("log", "-1", "--format=%P").Split(' ').Length);
    }
}
