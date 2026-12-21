using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Smoke.Handover.Core
{
    /// <summary>
    /// The pure rules behind running the developer's configured Receive-Handover.ps1: which of its five
    /// variable assignments still hold placeholders, which output ends with a "[y/N]" question, which line
    /// reports the copy/delete counts, and the stream pump that feeds both to the interactive runner.
    /// Free of process and settings state so it can be tested directly.
    /// </summary>
    public static class ReceiveScriptRules
    {
        /// <summary>The five variables the developer fills in; the branch copy leaves each at its own name.</summary>
        public static readonly string[] ScriptVariables =
        {
            "MAIN_BACKEND_REPO", "BACKEND_WORKTREES", "MAIN_FRONTEND_REPO", "FRONTEND_WORKTREES", "TRUNK_MIRROR",
        };

        private static readonly Regex PromptTailRegex = new(@"\[y/N\]\s*$", RegexOptions.Compiled);
        private static readonly Regex CopiedLineRegex = new(@"^\s*copied (\d+) file\(s\) into .*, deleted (\d+)\s*$", RegexOptions.Compiled);
        private static readonly Regex ReadHostPromptRegex =
            new(@"Read-Host[ \t]+(?:""[^""\r\n]*""|'[^'\r\n]*')", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>True when the text ends with the script's Read-Host prompt marker.</summary>
        public static bool IsPromptTail(string text) => PromptTailRegex.IsMatch(text ?? string.Empty);

        /// <summary>The script's per-run count line ("copied N file(s) into ..., deleted M"), kept verbatim.</summary>
        public static bool TryGetCopiedLine(string line, out string? copied)
        {
            copied = null;
            if (string.IsNullOrEmpty(line)) return false;
            Match match = CopiedLineRegex.Match(line);
            if (!match.Success) return false;
            copied = line.Trim();
            return true;
        }

        /// <summary>
        /// True when the script asks with a Read-Host prompt argument. Windows PowerShell writes that
        /// prompt to the console screen, never to the redirected output Smoke captures, so the question
        /// would be invisible and the run would block forever. The working form writes the question
        /// with Write-Host and calls Read-Host with no prompt argument.
        /// </summary>
        public static bool HasReadHostPrompts(string scriptText) =>
            !string.IsNullOrEmpty(scriptText) && ReadHostPromptRegex.IsMatch(scriptText);

        /// <summary>
        /// The variables whose assignment still holds a placeholder: the value is empty or equal to the
        /// variable's own name — the branch copy's "$TRUNK_MIRROR = 'TRUNK_MIRROR'" form. Offenders are named.
        /// </summary>
        public static List<string> FindPlaceholderSettings(string scriptText)
        {
            var offenders = new List<string>();
            if (string.IsNullOrWhiteSpace(scriptText)) return offenders;

            foreach (string name in ScriptVariables)
            {
                Match match = Regex.Match(scriptText,
                    @"\$" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\r\n]*))",
                    RegexOptions.IgnoreCase);
                if (!match.Success) continue;

                string value = match.Groups[1].Success ? match.Groups[1].Value
                    : match.Groups[2].Success ? match.Groups[2].Value
                    : match.Groups[3].Value;
                value = value.Trim();
                if (value.Length == 0 || string.Equals(value, name, StringComparison.OrdinalIgnoreCase))
                    offenders.Add(name);
            }
            return offenders;
        }

        /// <summary>
        /// Reads a stream line by line, handing complete lines to onLine and the incomplete tail after them
        /// to onTail on every chunk. The tail matters: Read-Host writes its "[y/N]" prompt without a newline,
        /// so a line-based reader would never see the question until the developer had already answered.
        /// </summary>
        public static async Task PumpAsync(StreamReader reader, Action<string> onLine, Action<string> onTail)
        {
            var buffer = new char[4096];
            var pending = new StringBuilder();

            while (true)
            {
                int read;
                try { read = await reader.ReadAsync(buffer, 0, buffer.Length); }
                catch { break; }
                if (read <= 0) break;

                pending.Append(buffer, 0, read);
                string content = pending.ToString();
                int start = 0;
                for (int i = 0; i < content.Length; i++)
                {
                    if (content[i] == '\n')
                    {
                        onLine(content.Substring(start, i - start).TrimEnd('\r'));
                        start = i + 1;
                    }
                }
                pending.Clear();
                pending.Append(content, start, content.Length - start);
                onTail(pending.ToString());
            }

            if (pending.Length > 0) onLine(pending.ToString());
        }
    }
}