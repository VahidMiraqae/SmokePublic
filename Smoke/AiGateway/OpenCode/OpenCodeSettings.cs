using System.Text.RegularExpressions;

namespace Smoke.AiGateway.OpenCode;

/// <summary>
/// What opencode is told about the local model: which provider and model to offer, how large its
/// limits are, and where its key comes from. The AI Console's OpenCode tab fills Host and Port in
/// from the gateway settings; everything else has a default that matches the server's deployment.
/// </summary>
public sealed record OpenCodeSettings
{
    public string Host { get; init; } = "192.168.1.31";
    public int Port { get; init; } = 4000;
    public string ProviderId { get; init; } = "local-qwen";
    public string ProviderName { get; init; } = "Local Qwen4 (vLLM/LiteLLM)";
    public string ModelId { get; init; } = "local-coder";
    public string ModelName { get; init; } = "Qwen4-35B-A3B (local-coder)";
    public int ContextLimit { get; init; } = 131072;
    public int OutputLimit { get; init; } = 32768;
    public string ApiKeyVariable { get; init; } = "LOCAL_CODEX_API_KEY";
    public string ImageModelId { get; init; } = "local-image";
    public bool ImageInput { get; init; } = true;
    public bool SetAsDefault { get; init; } = true;
    public bool RemoveLegacyProvider { get; init; } = true;
    public string LegacyProviderId { get; init; } = "local-devstral";

    public string BaseUrl => $"http://{Host}:{Port}/v1";
    public string RootUrl => $"http://{Host}:{Port}";
    public string DefaultModelRef => $"{ProviderId}/{ModelId}";

    private static readonly Regex Identifier = new("^[A-Za-z0-9._-]+$", RegexOptions.Compiled);
    private static readonly Regex VariableName = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Host) || Host.Any(char.IsWhiteSpace) || Host.Contains('/')) problems.Add("Host must be a host name or IP address.");
        if (Port is < 1 or > 65535) problems.Add("Port must be 1 - 65535.");
        if (!Identifier.IsMatch(ProviderId)) problems.Add("Provider id may only contain letters, digits, . _ -");
        if (!Identifier.IsMatch(ModelId)) problems.Add("Model id may only contain letters, digits, . _ -");
        if (string.IsNullOrWhiteSpace(ProviderName)) problems.Add("Provider name is required.");
        if (string.IsNullOrWhiteSpace(ModelName)) problems.Add("Model name is required.");
        if (!VariableName.IsMatch(ApiKeyVariable)) problems.Add("Key variable must be a valid environment variable name.");
        if (ContextLimit < 1) problems.Add("Context limit must be a positive whole number.");
        if (OutputLimit < 1) problems.Add("Output limit must be a positive whole number.");
        if (ContextLimit >= 1 && OutputLimit > ContextLimit) problems.Add("Output limit cannot be larger than the context limit.");
        if (RemoveLegacyProvider && !Identifier.IsMatch(LegacyProviderId)) problems.Add("Legacy provider id may only contain letters, digits, . _ -");
        return problems;
    }
}
