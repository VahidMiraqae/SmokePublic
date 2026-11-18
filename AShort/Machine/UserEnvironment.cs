using System.Collections;
using System.Text.RegularExpressions;

namespace AShort.Machine;

public sealed record EnvVar(string Name, string Value);

/// <summary>Environment variables. The API changes only user variables; system variables are read-only.</summary>
public static class UserEnvironment
{
    private static readonly Regex NamePattern = new(@"^[A-Za-z_][A-Za-z0-9_().\-]{0,254}\z", RegexOptions.CultureInvariant);

    public static List<EnvVar> Get(EnvironmentVariableTarget target)
    {
        var items = new List<EnvVar>();
        foreach (DictionaryEntry e in Environment.GetEnvironmentVariables(target))
            items.Add(new EnvVar((string)e.Key, (string?)e.Value ?? string.Empty));
        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void Set(string name, string value, EnvironmentVariableTarget target = EnvironmentVariableTarget.User)
    {
        ValidateName(name);
        if (value.Length == 0) throw new ArgumentException("Value is required. To remove a variable, delete it.");
        if (value.Length > 32767 || value.Contains('\0')) throw new ArgumentException("Value is too long or contains a character that is not allowed.");
        Environment.SetEnvironmentVariable(name, value, target);
    }

    public static void Remove(string name, EnvironmentVariableTarget target = EnvironmentVariableTarget.User)
    {
        ValidateName(name);
        Environment.SetEnvironmentVariable(name, null, target);
    }

    private static void ValidateName(string name)
    {
        if (!NamePattern.IsMatch(name))
            throw new ArgumentException("A name may use letters, digits, _, ., - and parentheses, and cannot start with a digit.");
    }
}
