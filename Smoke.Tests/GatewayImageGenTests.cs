using System.Text.Json;
using Smoke.AiGateway.Core;
using Smoke.AiGateway.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The image service (ai-imagegen): the settings the tab can choose, the unit they render into, and
/// what each imagegen command's answer means. The unit travels whole - rendered here, hashed there -
/// so the round trip Render -> Parse is what proves the settings survive the trip.
/// </summary>
public sealed class GatewayImageGenTests
{
    // --- the presets ---

    [Fact]
    public void The_presets_name_their_files_and_defaults_exactly()
    {
        Assert.Equal("flux1-schnell-Q4_K_S.gguf", ImageModels.Schnell.DiffusionFile);
        Assert.Equal(4, ImageModels.Schnell.DefaultSteps);
        Assert.Equal(1.0, ImageModels.Schnell.DefaultCfg);
        Assert.False(ImageModels.Schnell.NonCommercial); // Apache-2.0: the only commercial-safe one
        Assert.Null(ImageModels.Schnell.Guidance);

        Assert.Equal("flux1-dev-Q4_K_S.gguf", ImageModels.Dev.DiffusionFile);
        Assert.Equal(20, ImageModels.Dev.DefaultSteps);
        Assert.Equal(1.0, ImageModels.Dev.DefaultCfg);
        Assert.Equal(3.5, ImageModels.Dev.Guidance);
        Assert.True(ImageModels.Dev.NonCommercial);

        Assert.Equal("qwen_image_2.1-Q4_K.gguf", ImageModels.Qwen.DiffusionFile);
        Assert.Equal(40, ImageModels.Qwen.DefaultSteps);
        Assert.Equal(6.0, ImageModels.Qwen.DefaultCfg);
        Assert.True(ImageModels.Qwen.NonCommercial);

        // The FLUX presets share their companions; Qwen brings its own VAE and text model.
        Assert.Equal(new[] { "--vae", "--clip_l", "--t5xxl" }, ImageModels.Schnell.Companions.Select(c => c.Flag));
        Assert.Equal(new[] { "ae.safetensors", "clip_l.safetensors", "t5-v1_1-xxl-encoder-Q8_0.gguf" },
            ImageModels.Schnell.Companions.Select(c => c.File));
        Assert.Equal(new[] { ("--vae", "qwen_image_2.1_vae_bf16.safetensors"), ("--llm", "Qwen3VL-8B-Instruct-Q4_K_M.gguf") },
            ImageModels.Qwen.Companions);

        Assert.Equal(ImageModels.Qwen, ImageModels.ById("qwen-image-2.1"));
        Assert.Null(ImageModels.ById("no-such-model"));
        Assert.Equal(ImageModels.Dev, ImageModels.ByDiffusionFile("flux1-dev-Q4_K_S.gguf"));
        Assert.Null(ImageModels.ByDiffusionFile("some-other.gguf"));
    }

    [Fact]
    public void Validate_lists_every_problem_it_finds_at_once()
    {
        var problems = new ImageGenSettings
        {
            ModelId = "no-such-model",
            Steps = 0,
            Cfg = 50,
            Width = 255,
            Height = 2049,
            Threads = 0,
            MemoryMaxGiB = 7,
        }.Validate();

        Assert.Equal(7, problems.Count);
        Assert.Contains("Unknown image model.", problems);
        Assert.Contains("Steps must be 1-100.", problems);
        Assert.Contains("CFG scale must be 0-30.", problems);
        Assert.Contains("Width must be 256-2048 and divisible by 32.", problems);
        Assert.Contains("Height must be 256-2048 and divisible by 32.", problems);
        Assert.Contains("Threads must be 1-48.", problems);
        Assert.Contains("Memory limit must be 8-64 GiB.", problems);
    }

    [Fact]
    public void The_GPU_limits_only_apply_to_the_GPU_backend()
    {
        var gpu = new ImageGenSettings { Backend = ImageBackend.Gpu, GpuIndex = 2, MaxVramGiB = 0.1 }.Validate();
        Assert.Contains("GPU index must be 0 or 1.", gpu);
        Assert.Contains("VRAM budget must be 0.3-20 GiB.", gpu);

        // The same out-of-range numbers on the CPU backend are not GPU problems.
        var cpu = new ImageGenSettings { Backend = ImageBackend.Cpu, GpuIndex = 2, MaxVramGiB = 0.1 }.Validate();
        Assert.DoesNotContain("GPU index must be 0 or 1.", cpu);
        Assert.DoesNotContain("VRAM budget must be 0.3-20 GiB.", cpu);
    }

    // --- the unit round trip ---

    [Fact]
    public void Render_then_Parse_returns_the_settings_it_was_given()
    {
        foreach (var model in ImageModels.All)
        foreach (var backend in new[] { ImageBackend.Cpu, ImageBackend.Gpu })
        {
            var settings = ImageGenSettings.ForModel(model, backend) with
            {
                Width = 768,
                Height = 512,
                Threads = 12,
                GpuIndex = 0,
                MaxVramGiB = 1.25,
                MemoryMaxGiB = 32,
            };

            var parsed = ImageGenUnit.Parse(ImageGenUnit.Render(settings));

            Assert.NotNull(parsed);
            Assert.Equal(settings.ModelId, parsed!.ModelId);
            Assert.Equal(settings.Backend, parsed.Backend);
            Assert.Equal(settings.Steps, parsed.Steps);
            Assert.Equal(settings.Cfg, parsed.Cfg);
            Assert.Equal(settings.Width, parsed.Width);
            Assert.Equal(settings.Height, parsed.Height);
            Assert.Equal(settings.MemoryMaxGiB, parsed.MemoryMaxGiB);
            // Threads travel only with the CPU backend; the GPU unit pins its own sampler threads.
            if (backend == ImageBackend.Cpu) Assert.Equal(settings.Threads, parsed.Threads);
            else
            {
                Assert.Equal(settings.GpuIndex, parsed.GpuIndex);
                Assert.Equal(settings.MaxVramGiB, parsed.MaxVramGiB);
            }
        }
    }

    [Fact]
    public void The_rendered_unit_says_it_was_written_by_Smoke_and_never_by_AiVllmTuner()
    {
        var unit = ImageGenUnit.Render(new ImageGenSettings());

        Assert.Contains("[Unit]", unit);
        Assert.Contains("ExecStart=", unit);
        Assert.Contains("--diffusion-model /opt/ai/imagegen/models/flux1-schnell-Q4_K_S.gguf", unit);
        Assert.Contains("Written by Smoke's AI Console", unit);
        Assert.DoesNotContain("AiVllmTuner", unit);
    }

    [Fact]
    public void Parse_of_a_unit_without_an_ExecStart_line_is_null_not_a_guess()
    {
        Assert.Null(ImageGenUnit.Parse("[Unit]\nDescription=AI image generation\n"));
    }

    // --- what the imagegen answers mean ---

    [Fact]
    public void An_imagegen_show_answer_carries_the_service_models_and_the_parsed_unit()
    {
        var unit = ImageGenUnit.Render(ImageGenSettings.ForModel(ImageModels.Qwen, ImageBackend.Cpu));
        var answer = JsonSerializer.Serialize(new
        {
            service = "active",
            unit,
            models = new[] { "qwen_image_2.1-Q4_K.gguf", "qwen_image_2.1_vae_bf16.safetensors" },
            ok = true,
        });

        var (error, info) = GatewayManager.ParseImageGenAnswer(answer);

        Assert.Null(error);
        Assert.Equal("active", info!.Service);
        Assert.Equal("qwen-image-2.1", info.Settings!.ModelId);
        Assert.Equal(ImageBackend.Cpu, info.Settings.Backend);
        Assert.Equal(new[] { "qwen_image_2.1-Q4_K.gguf", "qwen_image_2.1_vae_bf16.safetensors" }, info.Models);
    }

    [Fact]
    public void An_imagegen_show_answer_whose_unit_cannot_be_read_still_shows_service_and_models()
    {
        var answer = JsonSerializer.Serialize(new { service = "active", unit = "no ExecStart here", models = Array.Empty<string>(), ok = true });

        var (error, info) = GatewayManager.ParseImageGenAnswer(answer);

        Assert.Null(error);
        Assert.Null(info!.Settings); // nothing to parse is not a crash: the page shows what it can
        Assert.Empty(info.Models);
    }

    [Fact]
    public void An_imagegen_apply_answer_reports_the_service_and_the_port_check()
    {
        var (error, result) = GatewayManager.ParseImageGenApplyAnswer(
            """{"service":"active","portUp":true,"note":"the new unit is in place","ok":true}""");

        Assert.Null(error);
        Assert.Equal("active", result!.Service);
        Assert.True(result.PortUp);
        Assert.Equal("the new unit is in place", result.Note);
    }

    [Fact]
    public void An_apply_answer_that_came_back_with_the_port_down_says_so()
    {
        var (error, result) = GatewayManager.ParseImageGenApplyAnswer(
            """{"service":"failed","portUp":false,"note":"the old unit was restored","ok":true}""");

        Assert.Null(error); // the command itself ran: the answer is what the page shows
        Assert.False(result!.PortUp);
        Assert.Equal("the old unit was restored", result.Note);
    }

    [Fact]
    public void A_refused_imagegen_change_says_why()
    {
        var (error, result) = GatewayManager.ParseImageGenApplyAnswer(
            """{"ok":false,"error":"the unit hash does not match"}""");

        Assert.Equal("the unit hash does not match", error);
        Assert.Null(result);
    }

    [Theory]
    [InlineData("Traceback (most recent call last):\n  KeyError: imagegen")]
    [InlineData("[1, 2]")]
    public void Every_imagegen_parser_says_so_with_the_first_line(string answer)
    {
        Assert.StartsWith("the gateway command answered something that is not its expected JSON:",
            GatewayManager.ParseImageGenAnswer(answer).Error);
        Assert.StartsWith("the gateway command answered something that is not its expected JSON:",
            GatewayManager.ParseImageGenApplyAnswer(answer).Error);
    }
}
