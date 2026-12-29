using System.Text.Json.Serialization;

namespace Smoke.Downloads;

[JsonConverter(typeof(JsonStringEnumConverter<DownloadState>))]
public enum DownloadState { Queued, Downloading, Paused, Completed, Failed }

/// <summary>One stretch of the file, fetched over its own connection. <see cref="Done"/> counts bytes that are on the disk.</summary>
public sealed class DownloadSegment
{
    public long Start { get; set; }

    /// <summary>How long the stretch is; null when the server did not say how large the file is.</summary>
    public long? Length { get; set; }

    public long Done { get; set; }
}

/// <summary>One file on the downloads list, as it is stored. The part file sits beside the finished one until the last byte is in.</summary>
public sealed class Download
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = string.Empty;
    public string Folder { get; set; } = string.Empty;

    /// <summary>The name on the disk. A name the user did not choose is replaced by the server's once it is known.</summary>
    public string FileName { get; set; } = string.Empty;
    public bool NameChosen { get; set; }

    public DownloadState State { get; set; }
    public string Error { get; set; } = string.Empty;

    /// <summary>The size the server gave, or null while it is unknown.</summary>
    public long? Total { get; set; }

    /// <summary>False when the server cannot continue a file part-way: pausing then means starting over.</summary>
    public bool Resumable { get; set; }

    /// <summary>The server's mark of this exact version of the file. Parts of two versions are never joined.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>The file being filled, empty until the download first started.</summary>
    public string PartPath { get; set; } = string.Empty;

    public List<DownloadSegment> Segments { get; set; } = [];
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedUtc { get; set; }

    [JsonIgnore] public long Received => Segments.Sum(s => s.Done);
}
