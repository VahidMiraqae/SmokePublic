namespace Smoke.AiGateway.OpenCode;

/// <summary>Reads and writes environment variables, so the key handling can be tested without touching the real ones.</summary>
public interface IEnvironmentStore
{
    string? GetUser(string name);
    string? GetProcess(string name);
    void SetUser(string name, string value);
}

public sealed class WindowsEnvironmentStore : IEnvironmentStore
{
    public string? GetUser(string name) => Normalize(Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User));

    public string? GetProcess(string name) => Normalize(Environment.GetEnvironmentVariable(name));

    public void SetUser(string name, string value)
    {
        Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
        Environment.SetEnvironmentVariable(name, value);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

public static class EnvironmentStoreExtensions
{
    public static string? Get(this IEnvironmentStore store, string name) => store.GetUser(name) ?? store.GetProcess(name);
}
