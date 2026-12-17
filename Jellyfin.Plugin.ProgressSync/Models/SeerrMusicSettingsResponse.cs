namespace Jellyfin.Plugin.ProgressSync.Models;

/// <summary>
/// SeerrNG settings returned to the admin UI without exposing the API key.
/// </summary>
/// <param name="IsConfigured">Whether both connection values are configured.</param>
/// <param name="ServerUrl">The configured SeerrNG URL.</param>
/// <param name="Enabled">Whether the SeerrNG beta integration is enabled.</param>
public sealed record SeerrMusicSettingsResponse(bool IsConfigured, string? ServerUrl, bool Enabled);
