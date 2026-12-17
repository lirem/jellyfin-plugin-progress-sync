namespace Jellyfin.Plugin.ProgressSync.Models;

/// <summary>
/// Request for an album identified by its MusicBrainz release-group ID.
/// </summary>
/// <param name="MusicBrainzId">The release-group ID to request.</param>
public sealed record SeerrMusicRequest(string? MusicBrainzId);
