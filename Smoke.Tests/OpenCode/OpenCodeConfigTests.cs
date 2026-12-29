using System.IO;
using System.Text.Json.Nodes;
using Smoke.AiGateway.OpenCode;
using Xunit;

namespace Smoke.Tests.OpenCode;

public class OpenCodeConfigTests
{
    private static readonly OpenCodeSettings Defaults = new();

    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void Merge_IntoNothing_CreatesProviderModelAndDefaults()
    {
        var result = OpenCodeConfig.Merge(null, Defaults);
        var root = Parse(result.Json);

        var provider = (JsonObject)root["provider"]!["local-qwen"]!;
        Assert.Equal("@ai-sdk/openai-compatible", (string)provider["npm"]!);
        Assert.Equal("http://192.168.1.31:4000/v1", (string)provider["options"]!["baseURL"]!);
        Assert.Equal("{env:LOCAL_CODEX_API_KEY}", (string)provider["options"]!["apiKey"]!);
        var model = provider["models"]!["local-coder"]!;
        Assert.True((bool)model["tool_call"]!);
        Assert.Equal(131072, (int)model["limit"]!["context"]!);
        Assert.Equal(32768, (int)model["limit"]!["output"]!);
        Assert.Equal("local-qwen/local-coder", (string)root["model"]!);
        Assert.Equal("local-qwen/local-coder", (string)root["small_model"]!);
        Assert.EndsWith(Environment.NewLine, result.Json);
    }

    [Fact]
    public void Merge_NeverWritesTheKeyItself()
    {
        var result = OpenCodeConfig.Merge(null, Defaults with { ApiKeyVariable = "MY_KEY" });
        Assert.Contains("{env:MY_KEY}", result.Json);
    }

    [Fact]
    public void Merge_ImageInput_AddsModalities_AndCanBeSwitchedOff()
    {
        var on = Parse(OpenCodeConfig.Merge(null, Defaults).Json);
        var modalities = on["provider"]!["local-qwen"]!["models"]!["local-coder"]!["modalities"]!;
        Assert.Equal(new[] { "text", "image" }, modalities["input"]!.AsArray().Select(n => (string)n!).ToArray());
        Assert.Equal(new[] { "text" }, modalities["output"]!.AsArray().Select(n => (string)n!).ToArray());

        var off = Parse(OpenCodeConfig.Merge(null, Defaults with { ImageInput = false }).Json);
        Assert.Null(off["provider"]!["local-qwen"]!["models"]!["local-coder"]!["modalities"]);
    }

    [Fact]
    public void Merge_KeepsOtherProvidersAndUnrelatedSettings()
    {
        const string existing = """
            {
              "$schema": "https://opencode.ai/config.json",
              "theme": "dark",
              "provider": { "other": { "name": "Other", "models": { "x": { "name": "X" } } } },
              "model": "other/x"
            }
            """;
        var root = Parse(OpenCodeConfig.Merge(existing, Defaults with { SetAsDefault = false }).Json);
        Assert.Equal("dark", (string)root["theme"]!);
        Assert.Equal("https://opencode.ai/config.json", (string)root["$schema"]!);
        Assert.Equal("Other", (string)root["provider"]!["other"]!["name"]!);
        Assert.NotNull(root["provider"]!["local-qwen"]);
        Assert.Equal("other/x", (string)root["model"]!);
        Assert.Null(root["small_model"]);
    }

    [Fact]
    public void Merge_RemovesTheLegacyProvider_AndWarnsWhenTheDefaultStillPointsAtIt()
    {
        const string existing = """{ "provider": { "local-devstral": { "name": "old" } }, "model": "local-devstral/local-coder" }""";

        var replaced = OpenCodeConfig.Merge(existing, Defaults);
        Assert.Null(Parse(replaced.Json)["provider"]!["local-devstral"]);
        Assert.Contains(replaced.Notes, n => n.Contains("local-devstral removed"));
        Assert.Equal("local-qwen/local-coder", (string)Parse(replaced.Json)["model"]!);

        var kept = OpenCodeConfig.Merge(existing, Defaults with { SetAsDefault = false });
        Assert.Contains(kept.Notes, n => n.StartsWith("warning:") && n.Contains("local-devstral"));

        var untouched = OpenCodeConfig.Merge(existing, Defaults with { RemoveLegacyProvider = false });
        Assert.NotNull(Parse(untouched.Json)["provider"]!["local-devstral"]);
    }

    [Fact]
    public void Merge_ReplacesAnExistingProviderWithTheSameId()
    {
        const string existing = """{ "provider": { "local-qwen": { "name": "stale", "options": { "baseURL": "http://old/v1" } } } }""";
        var root = Parse(OpenCodeConfig.Merge(existing, Defaults).Json);
        Assert.Equal("http://192.168.1.31:4000/v1", (string)root["provider"]!["local-qwen"]!["options"]!["baseURL"]!);
    }

    [Fact]
    public void Merge_AcceptsCommentsAndTrailingCommas_AndSaysTheyAreDropped()
    {
        const string existing = "{\n  // my comment\n  \"theme\": \"dark\",\n}";
        var result = OpenCodeConfig.Merge(existing, Defaults);
        Assert.Equal("dark", (string)Parse(result.Json)["theme"]!);
        Assert.Contains(result.Notes, n => n.Contains("comments"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    public void Merge_RefusesAnUnreadableConfig(string existing)
    {
        Assert.Throws<OpenCodeConfigException>(() => OpenCodeConfig.Merge(existing, Defaults));
    }

    [Fact]
    public void WriteWithBackup_BacksUpTheOldFile_AndKeepsOnlyTheNewestThree()
    {
        var dir = Directory.CreateTempSubdirectory("occfg-").FullName;
        try
        {
            var path = Path.Combine(dir, "opencode.json");
            Assert.Null(OpenCodeConfig.WriteWithBackup(path, "v0"));
            for (var i = 1; i <= 5; i++)
            {
                var stamp = new DateTime(2026, 10, 3, 12, 0, i);
                var backup = OpenCodeConfig.WriteWithBackup(path, "v" + i, 3, () => stamp);
                Assert.Equal(path + ".bak-" + stamp.ToString("yyyyMMdd-HHmmss"), backup);
                Assert.Equal("v" + (i - 1), File.ReadAllText(backup!));
            }

            Assert.Equal("v5", File.ReadAllText(path));
            var backups = Directory.GetFiles(dir, "opencode.json.bak-*").Select(Path.GetFileName).OrderBy(n => n).ToArray();
            Assert.Equal(3, backups.Length);
            Assert.EndsWith("120003", backups[0]);
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void WriteWithBackup_WritesUtf8WithoutBom()
    {
        var dir = Directory.CreateTempSubdirectory("occfg-").FullName;
        try
        {
            var path = Path.Combine(dir, "sub", "opencode.json");
            OpenCodeConfig.WriteWithBackup(path, "{}");
            var bytes = File.ReadAllBytes(path);
            Assert.Equal((byte)'{', bytes[0]);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ReadStatus_ReportsWhatTheFileHolds()
    {
        var dir = Directory.CreateTempSubdirectory("occfg-").FullName;
        try
        {
            var path = Path.Combine(dir, "opencode.json");
            Assert.False(OpenCodeConfig.ReadStatus(path, Defaults).FileExists);

            File.WriteAllText(path, OpenCodeConfig.Merge(null, Defaults).Json);
            var status = OpenCodeConfig.ReadStatus(path, Defaults);
            Assert.True(status.ProviderPresent && status.IsDefaultModel && status.ImageInputEnabled);
            Assert.Equal("http://192.168.1.31:4000/v1", status.BaseUrl);
            Assert.Equal("{env:LOCAL_CODEX_API_KEY}", status.ApiKeyReference);

            File.WriteAllText(path, OpenCodeConfig.Merge(null, Defaults with { ImageInput = false, SetAsDefault = false }).Json);
            status = OpenCodeConfig.ReadStatus(path, Defaults);
            Assert.True(status.ProviderPresent);
            Assert.False(status.ImageInputEnabled);
            Assert.False(status.IsDefaultModel);

            File.WriteAllText(path, "{ broken");
            Assert.NotNull(OpenCodeConfig.ReadStatus(path, Defaults).Error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}

public class OpenCodeSettingsTests
{
    [Fact]
    public void Defaults_MatchTheConnectBat()
    {
        var s = new OpenCodeSettings();
        Assert.Empty(s.Validate());
        Assert.Equal("http://192.168.1.31:4000/v1", s.BaseUrl);
        Assert.Equal("http://192.168.1.31:4000", s.RootUrl);
        Assert.Equal("local-qwen/local-coder", s.DefaultModelRef);
        Assert.Equal("LOCAL_CODEX_API_KEY", s.ApiKeyVariable);
    }

    [Theory]
    [InlineData("Host", "")]
    [InlineData("Host", "a b")]
    [InlineData("Host", "http://x")]
    [InlineData("Port", "0")]
    [InlineData("Port", "70000")]
    [InlineData("ProviderId", "bad id")]
    [InlineData("ModelId", "a/b")]
    [InlineData("ApiKeyVariable", "1BAD")]
    [InlineData("ContextLimit", "0")]
    [InlineData("OutputLimit", "999999999")]
    public void Validate_RejectsBadValues(string property, string value)
    {
        var s = new OpenCodeSettings();
        s = property switch
        {
            "Host" => s with { Host = value },
            "Port" => s with { Port = int.Parse(value) },
            "ProviderId" => s with { ProviderId = value },
            "ModelId" => s with { ModelId = value },
            "ApiKeyVariable" => s with { ApiKeyVariable = value },
            "ContextLimit" => s with { ContextLimit = int.Parse(value) },
            "OutputLimit" => s with { OutputLimit = int.Parse(value) },
            _ => s,
        };
        Assert.NotEmpty(s.Validate());
    }
}
