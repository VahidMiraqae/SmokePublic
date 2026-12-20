using System;
using Smoke.Shortcuts;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// A shortcut that asks a question before running puts the typed text where {input} sits in its command.
/// The command is built apart from the launch, so these check the text without starting anything.
/// </summary>
public sealed class ShortcutPromptTests
{
    private static Shortcut Shortcut(string kind, string target, string args = "", string prompt = "Which service?") =>
        new() { Id = "1", Name = "n", Kind = kind, Target = target, Args = args, Prompt = prompt };

    /// <summary>A shortcut saved before prompts existed: it asks nothing, so nothing is substituted.</summary>
    private static Shortcut WithoutPrompt(string kind, string target, string args = "") =>
        Shortcut(kind, target, args, prompt: string.Empty);

    private static string CommandOf(System.Diagnostics.ProcessStartInfo psi) =>
        psi.ArgumentList.Count > 0 ? psi.ArgumentList[psi.ArgumentList.Count - 1] : psi.Arguments;

    [Fact]
    public void PowerShellGetsTheTextExactlyAsTyped()
    {
        var psi = ShortcutStore.Build(Shortcut("powershell", "Get-Service -Name {input}"), "Spooler");
        Assert.Equal("Get-Service -Name Spooler", CommandOf(psi));
    }

    [Fact]
    public void PowerShellIsNotQuotedSoItsOwnStringsSurvive()
    {
        // Quoting here would land quotes inside the command's own strings and change what it prints.
        var psi = ShortcutStore.Build(Shortcut("powershell", "Write-Host \"value: {input}\""), "it's fine");
        Assert.Equal("Write-Host \"value: it's fine\"", CommandOf(psi));
    }

    [Fact]
    public void EveryPlaceholderIsFilled()
    {
        var psi = ShortcutStore.Build(Shortcut("powershell", "Copy-Item {input} {input}"), "a.txt");
        Assert.Equal("Copy-Item a.txt a.txt", CommandOf(psi));
    }

    [Fact]
    public void AProgramArgumentIsQuotedSoASpaceStaysOneArgument()
    {
        var psi = ShortcutStore.Build(Shortcut("command", "C:\\tools\\run.exe", "-Name {input}"), "my file.txt");
        Assert.Equal("-Name \"my file.txt\"", CommandOf(psi));
    }

    [Fact]
    public void AQuoteInsideAProgramArgumentIsEscaped()
    {
        var psi = ShortcutStore.Build(Shortcut("command", "C:\\tools\\run.exe", "-Name {input}"), "a\"b");
        Assert.Equal("-Name \"a\\\"b\"", CommandOf(psi));
    }

    [Fact]
    public void ABackslashBeforeAQuoteIsDoubledSoTheQuoteStaysLiteral()
    {
        // One backslash before a quote makes the parser read the quote as escaped, which ends the argument early.
        var psi = ShortcutStore.Build(Shortcut("command", "C:\\tools\\run.exe", "-Name {input}"), "a\\\"b");
        Assert.Equal("-Name \"a\\\\\\\"b\"", CommandOf(psi));
    }

    [Fact]
    public void BackslashesStayBackslashesUnlessTheyComeBeforeAQuote()
    {
        var psi = ShortcutStore.Build(Shortcut("command", "C:\\tools\\run.exe", "-Path {input}"), @"C:\dir");
        Assert.Equal("-Path \"C:\\dir\"", CommandOf(psi));
    }

    [Fact]
    public void APathEndingInABackslashDoesNotSwallowTheRestOfTheCommand()
    {
        // Doubled, or the parser reads one of them as escaping the closing quote and never ends the argument.
        var psi = ShortcutStore.Build(Shortcut("command", "C:\\tools\\run.exe", "-Path {input}"), @"C:\dir\");
        Assert.Equal("-Path \"C:\\dir\\\\\"", CommandOf(psi));
    }

    [Fact]
    public void ATemplateThatAlreadyQuotesTheValueIsNotQuotedTwice()
    {
        var psi = ShortcutStore.Build(Shortcut("command", "C:\\tools\\run.exe", "-Name \"{input}\""), "my file.txt");
        Assert.Equal("-Name \"my file.txt\"", CommandOf(psi));
    }

    [Fact]
    public void AShortcutWithNoPromptRunsExactlyAsItWasWritten()
    {
        // Everything saved before prompts existed has none, and must keep running untouched.
        var script = ShortcutStore.Build(WithoutPrompt("powershell", "Get-Service -Name Spooler"), string.Empty);
        Assert.Equal("Get-Service -Name Spooler", CommandOf(script));

        var program = ShortcutStore.Build(WithoutPrompt("command", "C:\\tools\\run.exe", "-All"), string.Empty);
        Assert.Equal("-All", CommandOf(program));
    }

    [Fact]
    public void AQuestionWithNowhereToPutTheAnswerIsRefused()
    {
        // Running it would look as if the shortcut did nothing, so it fails instead.
        var ex = Assert.Throws<InvalidOperationException>(
            () => ShortcutStore.Build(Shortcut("powershell", "Get-Service"), "Spooler"));
        Assert.Contains("{input}", ex.Message);
    }

    [Fact]
    public void AnEmptyAnswerIsPutInTheCommandLikeAnyOther()
    {
        var psi = ShortcutStore.Build(Shortcut("powershell", "Get-Service -Name {input}"), string.Empty);
        Assert.Equal("Get-Service -Name ", CommandOf(psi));
    }
}