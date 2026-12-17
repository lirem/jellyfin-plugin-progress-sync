namespace Jellyfin.Plugin.ProgressSync.Models;

/// <summary>
/// Admin changes for the SeerrNG connection.
/// </summary>
/// <param name="ServerUrl">Optional replacement SeerrNG base URL.</param>
/// <param name="ApiKey">Optional replacement API key.</param>
/// <param name="ClearCredentials">Whether to remove the saved URL and API key.</param>
/// <param name="Enabled">Whether the SeerrNG beta integration is enabled.</param>
public sealed record SeerrMusicSettingsUpdate(
    string? ServerUrl,
    string? ApiKey,
    bool ClearCredentials,
    bool Enabled = false);
