using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.ProgressSync.Models;

/// <summary>
/// Server-side SeerrNG connection settings.
/// </summary>
public sealed record SeerrMusicSettings
{
    /// <summary>Gets a value indicating whether the SeerrNG beta integration is enabled.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets the SeerrNG base URL.</summary>
    public string? ServerUrl { get; init; }

    /// <summary>Gets the SeerrNG API key.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Gets a value indicating whether both connection values are configured.</summary>
    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServerUrl) && !string.IsNullOrWhiteSpace(ApiKey);
}
