using System.IO;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace Smoke.Downloads;

/// <summary>
/// The name a downloaded file gets. A server chooses the text of its address and headers, so only the last part of a
/// name is ever used: it can never point outside the chosen folder.
/// </summary>
public static partial class DownloadNames
{
    private const int MaxLength = 150;

    public static string From(Uri url, ContentDispositionHeaderValue? disposition = null)
    {
        var given = Clean(disposition?.FileNameStar) ?? Clean(disposition?.FileName?.Trim('"'));
        return given ?? Clean(Uri.UnescapeDataString(url.AbsolutePath)) ?? "download";
    }

    /// <summary>The usable file name in a text, or null when nothing usable is left.</summary>
    public static string? Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        name = name.Split('/', '\\')[^1];
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.', ' ');
        if (name.Length == 0) return null;
        if (Device().IsMatch(name)) name = "_" + name;
        if (name.Length <= MaxLength) return name;
        var extension = Path.GetExtension(name);
        if (extension.Length > 20) extension = string.Empty;
        return name[..(MaxLength - extension.Length)] + extension;
    }

    /// <summary>The path for a name in a folder, with " (1)" and so on when it is taken. Nothing is ever written over.</summary>
    public static string Free(string folder, string name, Func<string, bool> taken)
    {
        var path = Path.Combine(folder, name);
        for (var i = 1; taken(path); i++)
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return path;
    }

    // Names Windows keeps for devices, with or without an extension.
    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Device();
}
