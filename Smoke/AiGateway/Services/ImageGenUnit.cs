using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace Smoke.AiGateway.Services;

public enum ImageBackend { Cpu, Gpu }

/// <summary>One selectable image model: which weight files it needs on the server and how sd-server is told to load them.</summary>
public sealed record ImageModelPreset
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string DiffusionFile { get; init; }
    /// <summary>(flag, file) pairs for the VAE and text encoders; every file lives in ImageGenUnit.ModelsDir.</summary>
    public required IReadOnlyList<(string Flag, string File)> Companions { get; init; }
    public required int DefaultSteps { get; init; }
    public required double DefaultCfg { get; init; }
    public double? Guidance { get; init; }
    public bool NonCommercial { get; init; }
    public required string Note { get; init; }

    public IEnumerable<string> RequiredFiles => new[] { DiffusionFile }.Concat(Companions.Select(c => c.File));
}

public static class ImageModels
{
    private static readonly (string, string)[] FluxCompanions =
    {
        ("--vae", "ae.safetensors"),
        ("--clip_l", "clip_l.safetensors"),
        ("--t5xxl", "t5-v1_1-xxl-encoder-Q8_0.gguf"),
    };

    public static readonly ImageModelPreset Schnell = new()
    {
        Id = "flux1-schnell",
        Title = "FLUX.1-schnell Q4_K_S",
        DiffusionFile = "flux1-schnell-Q4_K_S.gguf",
        Companions = FluxCompanions,
        DefaultSteps = 4,
        DefaultCfg = 1.0,
        Note = "Apache-2.0, safe for commercial use. 4 steps, fast, good enough for illustrations; weak on small text and hands.",
    };

    public static readonly ImageModelPreset Dev = new()
    {
        Id = "flux1-dev",
        Title = "FLUX.1-dev Q4_K_S",
        DiffusionFile = "flux1-dev-Q4_K_S.gguf",
        Companions = FluxCompanions,
        DefaultSteps = 20,
        DefaultCfg = 1.0,
        Guidance = 3.5,
        NonCommercial = true,
        Note = "NON-COMMERCIAL license (testing only). Better detail and prompt following than schnell, 20 steps by default.",
    };

    public static readonly ImageModelPreset Qwen = new()
    {
        Id = "qwen-image-2.1",
        Title = "Qwen-Image 2.1 Q4_K",
        DiffusionFile = "qwen_image_2.1-Q4_K.gguf",
        Companions = new[]
        {
            ("--vae", "qwen_image_2.1_vae_bf16.safetensors"),
            ("--llm", "Qwen3VL-8B-Instruct-Q4_K_M.gguf"),
        },
        DefaultSteps = 40,
        DefaultCfg = 6.0,
        NonCommercial = true,
        Note = "NON-COMMERCIAL qwen-research license (testing only). 7B, strong text rendering, transparent PNG; 40 steps by default, so slow on the CPU.",
    };

    public static IReadOnlyList<ImageModelPreset> All { get; } = new[] { Schnell, Dev, Qwen };

    public static ImageModelPreset? ById(string? id) => All.FirstOrDefault(m => m.Id == id);

    public static ImageModelPreset? ByDiffusionFile(string file) => All.FirstOrDefault(m => m.DiffusionFile == file);
}

public sealed record ImageGenSettings
{
    public string ModelId { get; init; } = ImageModels.Schnell.Id;
    // The page shows "cpu"/"gpu", not 0/1, so the enum travels as its name.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ImageBackend Backend { get; init; } = ImageBackend.Cpu;
    public int Steps { get; init; } = ImageModels.Schnell.DefaultSteps;
    public double Cfg { get; init; } = ImageModels.Schnell.DefaultCfg;
    public int Width { get; init; } = 512;
    public int Height { get; init; } = 512;
    /// <summary>CPU backend only: sampler threads (the server has its vCPUs shared with the text model).</summary>
    public int Threads { get; init; } = 40;
    /// <summary>
    /// GPU backend only: which card (CUDA_VISIBLE_DEVICES) and how much VRAM sd.cpp may use for
    /// streamed weights and buffers. Measured on the server: 0.5 GiB is enough for 512 px
    /// FLUX.1-schnell, 0.7 GiB for 768 px, FLUX.1-dev and Qwen-Image 2.1; the CUDA context adds
    /// about 0.5 GiB on top, so the whole job peaks near 1.2 GiB.
    /// </summary>
    public int GpuIndex { get; init; } = 1;
    public double MaxVramGiB { get; init; } = 0.7;
    public int MemoryMaxGiB { get; init; } = 24;

    /// <summary>Computed from ModelId. Never sent over HTTP: the page reads modelId, and the whole
    /// preset would otherwise ride along in every imagegen answer.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ImageModelPreset? Model => ImageModels.ById(ModelId);

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Model == null) problems.Add("Unknown image model.");
        if (Steps is < 1 or > 100) problems.Add("Steps must be 1-100.");
        if (Cfg is < 0 or > 30) problems.Add("CFG scale must be 0-30.");
        if (Width is < 256 or > 2048 || Width % 32 != 0) problems.Add("Width must be 256-2048 and divisible by 32.");
        if (Height is < 256 or > 2048 || Height % 32 != 0) problems.Add("Height must be 256-2048 and divisible by 32.");
        if (Backend == ImageBackend.Cpu && Threads is < 1 or > 48) problems.Add("Threads must be 1-48.");
        if (Backend == ImageBackend.Gpu)
        {
            if (GpuIndex is < 0 or > 1) problems.Add("GPU index must be 0 or 1.");
            if (MaxVramGiB is < 0.3 or > 20) problems.Add("VRAM budget must be 0.3-20 GiB.");
        }
        if (MemoryMaxGiB is < 8 or > 64) problems.Add("Memory limit must be 8-64 GiB.");
        return problems;
    }

    public static ImageGenSettings ForModel(ImageModelPreset model, ImageBackend backend) => new()
    {
        ModelId = model.Id,
        Backend = backend,
        Steps = model.DefaultSteps,
        Cfg = model.DefaultCfg,
    };
}

/// <summary>
/// Renders and reads the ai-imagegen.service unit. The unit is owned by the AI Console's Image tab:
/// Render writes the whole file, Parse reads the settings back out of whatever is on the server
/// (null for fields it cannot recognise).
/// </summary>
public static class ImageGenUnit
{
    public const string UnitPath = "/etc/systemd/system/ai-imagegen.service";
    public const string Svc = "ai-imagegen";
    public const string Root = "/opt/ai/imagegen";
    public const string ModelsDir = Root + "/models";
    public const string CpuBinary = Root + "/src/stable-diffusion.cpp/build/bin/sd-server";
    public const string GpuBinary = Root + "/src/stable-diffusion.cpp/build-cuda/bin/sd-server";
    public const string CudaLibDir = Root + "/cuda13/lib";
    public const int Port = 1234;

    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static IReadOnlyList<string> ExecArguments(ImageGenSettings s)
    {
        var model = s.Model ?? throw new InvalidOperationException("unknown image model");
        var args = new List<string>
        {
            "--diffusion-model", $"{ModelsDir}/{model.DiffusionFile}",
        };
        foreach (var (flag, file) in model.Companions) { args.Add(flag); args.Add($"{ModelsDir}/{file}"); }
        args.AddRange(new[] { "--cfg-scale", Num(s.Cfg) });
        if (model.Guidance is { } guidance) args.AddRange(new[] { "--guidance", Num(guidance) });
        args.AddRange(new[] { "--sampling-method", "euler", "--steps", s.Steps.ToString(CultureInfo.InvariantCulture) });
        args.AddRange(new[] { "-W", s.Width.ToString(CultureInfo.InvariantCulture), "-H", s.Height.ToString(CultureInfo.InvariantCulture) });
        if (s.Backend == ImageBackend.Cpu) args.AddRange(new[] { "-t", s.Threads.ToString(CultureInfo.InvariantCulture) });
        args.Add("--diffusion-fa");
        if (s.Backend == ImageBackend.Gpu) args.AddRange(GpuArguments(s));
        args.AddRange(new[] { "--listen-ip", "127.0.0.1", "--listen-port", Port.ToString(CultureInfo.InvariantCulture) });
        return args;
    }

    /// <summary>Compute on the GPU, weights parked in system RAM and streamed in per graph segment; --max-vram caps what sd.cpp may take.</summary>
    private static IReadOnlyList<string> GpuArguments(ImageGenSettings s) => new[]
    {
        "--backend", "cuda0",
        "--params-backend", "cpu",
        "--max-vram", Num(s.MaxVramGiB),
        "--vae-tiling",
        "-t", "8",
    };

    public static string Render(ImageGenSettings s)
    {
        var model = s.Model ?? throw new InvalidOperationException("unknown image model");
        var gpu = s.Backend == ImageBackend.Gpu;
        var sb = new StringBuilder();
        void Line(string text = "") => sb.Append(text).Append('\n');

        Line("[Unit]");
        Line($"Description=AI image generation (stable-diffusion.cpp sd-server, {model.Title}, {(gpu ? $"GPU {s.GpuIndex} compute with weights in RAM" : "CPU only")})");
        Line("After=network-online.target");
        Line("Wants=network-online.target");
        Line();
        Line("[Service]");
        Line("Type=simple");
        Line("User=aiadmin");
        Line("Group=aiadmin");
        Line("WorkingDirectory=" + Root);
        Line();
        Line("# Written by Smoke's AI Console (Image tab). Low priority so the text model always wins under contention.");
        Line("Nice=10");
        Line("CPUWeight=20");
        Line($"MemoryMax={s.MemoryMaxGiB}G");
        if (gpu)
        {
            Line($"Environment=CUDA_VISIBLE_DEVICES={s.GpuIndex}");
            Line($"Environment=LD_LIBRARY_PATH={CudaLibDir}");
        }
        Line();
        Line("# Bound to 127.0.0.1 on purpose: only Open WebUI and LiteLLM talk to it. Never expose it to the LAN.");
        var binary = gpu ? GpuBinary : CpuBinary;
        var args = ExecArguments(s);
        // Group flag and value on one line, like the hand-written unit.
        var lines = new List<string>();
        for (var i = 0; i < args.Count;)
        {
            var next = i + 1 < args.Count && !args[i + 1].StartsWith('-') ? 2 : 1;
            lines.Add(string.Join(' ', args.Skip(i).Take(next)));
            i += next;
        }
        Line($"ExecStart={binary} \\");
        for (var i = 0; i < lines.Count; i++) Line("  " + lines[i] + (i < lines.Count - 1 ? " \\" : ""));
        Line();
        Line("Restart=on-failure");
        Line("RestartSec=10");
        Line("TimeoutStartSec=300");
        Line("TimeoutStopSec=30");
        Line();
        Line("[Install]");
        Line("WantedBy=multi-user.target");
        return sb.ToString();
    }

    /// <summary>Reads the settings back from a unit file; unknown parts keep the defaults. Returns null when there is no ExecStart.</summary>
    public static ImageGenSettings? Parse(string unitText)
    {
        var joined = unitText.Replace("\r\n", "\n").Replace("\\\n", " ");
        var exec = joined.Split('\n').FirstOrDefault(l => l.StartsWith("ExecStart=", StringComparison.Ordinal));
        if (exec == null) return null;
        var tokens = exec["ExecStart=".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;

        string? Value(string flag)
        {
            var i = Array.IndexOf(tokens, flag);
            return i >= 0 && i + 1 < tokens.Length ? tokens[i + 1] : null;
        }

        var settings = new ImageGenSettings { Backend = tokens[0].Contains("/build-cuda/", StringComparison.Ordinal) ? ImageBackend.Gpu : ImageBackend.Cpu };
        var file = Value("--diffusion-model");
        var preset = file == null ? null : ImageModels.ByDiffusionFile(file[(file.LastIndexOf('/') + 1)..]);
        if (preset != null) settings = settings with { ModelId = preset.Id };
        if (int.TryParse(Value("--steps"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var steps)) settings = settings with { Steps = steps };
        if (double.TryParse(Value("--cfg-scale"), NumberStyles.Float, CultureInfo.InvariantCulture, out var cfg)) settings = settings with { Cfg = cfg };
        if (int.TryParse(Value("-W"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var width)) settings = settings with { Width = width };
        if (int.TryParse(Value("-H"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var height)) settings = settings with { Height = height };
        if (settings.Backend == ImageBackend.Cpu && int.TryParse(Value("-t"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var threads)) settings = settings with { Threads = threads };
        if (double.TryParse(Value("--max-vram"), NumberStyles.Float, CultureInfo.InvariantCulture, out var vram)) settings = settings with { MaxVramGiB = vram };
        foreach (var line in joined.Split('\n'))
        {
            if (line.StartsWith("Environment=CUDA_VISIBLE_DEVICES=", StringComparison.Ordinal)
                && int.TryParse(line["Environment=CUDA_VISIBLE_DEVICES=".Length..].Trim(), out var gpu))
                settings = settings with { GpuIndex = gpu };
            if (line.StartsWith("MemoryMax=", StringComparison.Ordinal)
                && int.TryParse(line["MemoryMax=".Length..].TrimEnd('G', ' '), out var limit))
                settings = settings with { MemoryMaxGiB = limit };
        }
        return settings;
    }
}
