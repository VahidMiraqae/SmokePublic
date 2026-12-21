using System.Text;
using Smoke.Handover.Core;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The pure rules behind the interactive Receive-Handover.ps1 runner: placeholder detection on the
/// developer's configured copy, the "[y/N]" question marker, the copy/delete count line, and the
/// partial-line stream pump that sees a Read-Host prompt before any newline arrives.
/// </summary>
public sealed class HandoverReceiveRulesTests
{
    [Fact]
    public void Placeholder_detection_names_each_unfilled_variable()
    {
        string script = """
            $MAIN_BACKEND_REPO  = 'MAIN_BACKEND_REPO'
            $BACKEND_WORKTREES  = 'BACKEND_WORKTREES'
            $MAIN_FRONTEND_REPO = 'C:\repos\frontend'
            $FRONTEND_WORKTREES = 'C:\worktrees\frontend'
            $TRUNK_MIRROR = 'TRUNK_MIRROR'
            """;

        Assert.Equal(
            new[] { "MAIN_BACKEND_REPO", "BACKEND_WORKTREES", "TRUNK_MIRROR" },
            ReceiveScriptRules.FindPlaceholderSettings(script));
    }

    [Fact]
    public void Placeholder_detection_accepts_a_configured_copy()
    {
        string script = """
            $MAIN_BACKEND_REPO  = 'C:\repos\backend'
            $BACKEND_WORKTREES  = 'C:\worktrees\backend'
            $MAIN_FRONTEND_REPO = 'C:\repos\frontend'
            $FRONTEND_WORKTREES = 'C:\worktrees\frontend'
            $TRUNK_MIRROR = 'C:\svn\mirror'
            """;

        Assert.Empty(ReceiveScriptRules.FindPlaceholderSettings(script));
    }

    [Fact]
    public void Placeholder_detection_treats_an_empty_value_as_unfilled()
    {
        Assert.Equal(new[] { "TRUNK_MIRROR" }, ReceiveScriptRules.FindPlaceholderSettings("$TRUNK_MIRROR = ''\n"));
    }

    [Fact]
    public void Placeholder_detection_ignores_uses_of_a_variable()
    {
        // The branch copy passes the variables to Assert-Setting and Invoke-Git; those uses are not assignments.
        string script = """
            Assert-Setting 'MAIN_BACKEND_REPO' $MAIN_BACKEND_REPO
            Invoke-Git -Repo $MAIN_BACKEND_REPO -Arguments 'fetch origin'
            """;

        Assert.Empty(ReceiveScriptRules.FindPlaceholderSettings(script));
    }

    [Fact]
    public void Prompt_marker_matches_the_read_host_question()
    {
        Assert.True(ReceiveScriptRules.IsPromptTail("Overwrite anyway? [y/N]"));
        Assert.True(ReceiveScriptRules.IsPromptTail("Continue and copy the handover files? [y/N] "));
        Assert.False(ReceiveScriptRules.IsPromptTail("copied 3 file(s) into C:\\svn\\mirror\\Trunk, deleted 0"));
        Assert.False(ReceiveScriptRules.IsPromptTail("WARNING: a newer Receive-Handover.ps1 was published"));
    }

    [Fact]
    public void ReadHost_prompt_detection_flags_invisible_questions()
    {
        // The old form hides the question: the prompt goes to the console screen, not to the captured output.
        Assert.True(ReceiveScriptRules.HasReadHostPrompts("$answer = Read-Host \"$Question [y/N]\""));
        Assert.True(ReceiveScriptRules.HasReadHostPrompts("Read-Host 'Overwrite anyway? [y/N]'"));

        // The working form: Write-Host the question, then a bare Read-Host.
        Assert.False(ReceiveScriptRules.HasReadHostPrompts("Write-Host \"Proceed anyway? [y/N]\"`n$answer = Read-Host"));
        Assert.False(ReceiveScriptRules.HasReadHostPrompts("Write-Host \"  copied 2 file(s) into mirror\""));
    }

    [Fact]
    public void Copied_line_is_kept_verbatim()
    {
        Assert.True(ReceiveScriptRules.TryGetCopiedLine(
            "  copied 3 file(s) into C:\\svn\\mirror\\Trunk, deleted 2", out string? copied));
        Assert.Equal("copied 3 file(s) into C:\\svn\\mirror\\Trunk, deleted 2", copied);

        Assert.False(ReceiveScriptRules.TryGetCopiedLine("Done: SLWEB-13111", out _));
    }

    [Fact]
    public async Task Pump_hands_over_complete_lines_and_the_partial_prompt_tail()
    {
        // The prompt arrives split across chunks and without a trailing newline, exactly as Read-Host writes it.
        var stream = new ChunkedStream("Some line\nWARNING: newer script published\nOverwrite anyway? [y/");
        var lines = new List<string>();
        string? tail = null;
        await ReceiveScriptRules.PumpAsync(new StreamReader(stream), lines.Add, (t) => tail = t);

        Assert.Equal(
            new[] { "Some line", "WARNING: newer script published", "Overwrite anyway? [y/" },
            lines);
        Assert.Equal("Overwrite anyway? [y/", tail);
        Assert.True(ReceiveScriptRules.IsPromptTail(tail + "N]"));
    }

    /// <summary>A stream that delivers its bytes in small pieces, so a prompt can arrive split across chunks.</summary>
    private sealed class ChunkedStream : Stream
    {
        private readonly Queue<byte[]> _chunks;

        public ChunkedStream(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            _chunks = new Queue<byte[]>();
            for (int i = 0; i < bytes.Length; i += 7)
                _chunks.Enqueue(bytes.Skip(i).Take(7).ToArray());
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_chunks.Count == 0) return ValueTask.FromResult(0);
            byte[] chunk = _chunks.Dequeue();
            int take = Math.Min(chunk.Length, buffer.Length);
            chunk.AsMemory(0, take).CopyTo(buffer);
            if (take < chunk.Length) _chunks.Enqueue(chunk[take..]);
            return ValueTask.FromResult(take);
        }
    }
}