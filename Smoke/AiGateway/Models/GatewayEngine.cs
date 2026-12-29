using Smoke.AiGateway.Services;

namespace Smoke.AiGateway.Models;

/// <summary>
/// The strata engine's launch flags, as the server's wrapper script reports them: the context
/// window, the parallel slot count, the KV cache quantisation, vision, thinking, the resident KV
/// size and the GPU list. Every field is a string exactly as the wrapper writes it, so the page can
/// show and edit what is there without inventing a type for each.
/// </summary>
public sealed record StrataFlags(string Context, string Parallel, string Kv, string Vision, string Thinking, string KvResident, string Gpu);

/// <summary>One strata read: the service state and the flags it launches with.</summary>
public sealed record StrataInfo(string Service, StrataFlags Flags);

/// <summary>
/// One strata health read: the service state plus what the engine's own status endpoint reports
/// about the loaded model, so the page can poll until a restart is done.
/// </summary>
public sealed record StrataStatus(string Service, bool Loaded, int Running, string State, int BusySlots);

/// <summary>
/// One imagegen read: the service state, the settings parsed out of its unit, and the model files
/// on the server. <see cref="Settings"/> is null when the unit text carries no ExecStart line to
/// read from, so the page can still show the service and the models.
/// </summary>
public sealed record ImageGenInfo(string Service, ImageGenSettings? Settings, IReadOnlyList<string> Models);

/// <summary>
/// One imagegen apply answer: the service state after the new unit was written, whether its port
/// came up, and the server's own note (for example that the old unit was put back).
/// </summary>
public sealed record ImageGenApply(string Service, bool PortUp, string? Note);
