using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.ProgressSync.Models;
using Jellyfin.Plugin.ProgressSync.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ProgressSync.Api;

/// <summary>Authenticated user endpoints for SeerrNG music discovery and requests.</summary>
[ApiController]
[Route("ProgressSync/SeerrMusic")]
[Authorize]
public sealed class SeerrMusicController : ControllerBase
{
    private const int MaximumQueryLength = 256;

    private static readonly string[] ArtistSearchFields =
        ["mbid", "name", "area", "disambiguation"];

    private static readonly string[] AlbumSearchFields =
        ["mbid", "id", "title", "name", "artistName", "artist-credit", "artistCredit"];

    private static readonly string[] TrackSearchFields =
        ["title", "name", "artistName", "artist-credit", "artistCredit", "albumName", "albumTitle", "albumMbid", "albumId"];

    private static readonly string[] ArtistReleaseFields =
        ["id", "mbid", "title", "name", "artist-credit", "artistCredit"];

    private readonly IUserManager _users;
    private readonly SeerrMusicSettingsStore _settings;
    private readonly SeerrMusicService _seerr;
    private readonly ILogger<SeerrMusicController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeerrMusicController"/> class.
    /// </summary>
    /// <param name="users">The Jellyfin users.</param>
    /// <param name="settings">The SeerrNG settings store.</param>
    /// <param name="seerr">The SeerrNG client.</param>
    /// <param name="logger">The logger.</param>
    public SeerrMusicController(
        IUserManager users,
        SeerrMusicSettingsStore settings,
        SeerrMusicService seerr,
        ILogger<SeerrMusicController> logger)
    {
        _users = users;
        _settings = settings;
        _seerr = seerr;
        _logger = logger;
    }

    /// <summary>Gets whether music search is configured for the current Jellyfin session.</summary>
    /// <returns>The public configured state.</returns>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public ActionResult GetStatus()
    {
        return CurrentUser() is null
            ? StatusCode(StatusCodes.Status403Forbidden)
            : Ok(new { IsConfigured = _settings.Current.IsConfigured && _settings.Current.Enabled });
    }

    /// <summary>Searches SeerrNG's music catalog for artists, albums, and tracks.</summary>
    /// <param name="query">The text to search.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>SeerrNG music search results.</returns>
    [HttpGet("Search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<JsonElement>> Search([FromQuery] string? query, CancellationToken cancellationToken)
    {
        if (CurrentUser() is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length > MaximumQueryLength)
        {
            return BadRequest("Enter a search term of 1 to 256 characters.");
        }

        try
        {
            var results = await _seerr.SearchAsync(query.Trim(), cancellationToken).ConfigureAwait(false);
            return Ok(new
            {
                artists = ProjectItems(results, "artists", ArtistSearchFields),
                albums = ProjectItems(results, "albums", AlbumSearchFields),
                tracks = ProjectItems(results, "tracks", TrackSearchFields)
            });
        }
        catch (HttpRequestException ex)
        {
            return UpstreamError(ex, "music search");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Progress Sync: SeerrNG returned invalid JSON for music search");
            return StatusCode(StatusCodes.Status502BadGateway, "SeerrNG returned an invalid search response.");
        }
    }

    /// <summary>Gets an artist's albums so the user can request releases through Lidarr.</summary>
    /// <param name="musicBrainzId">The MusicBrainz artist ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The artist's release groups.</returns>
    [HttpGet("Artist/{musicBrainzId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<JsonElement>> GetArtist(string musicBrainzId, CancellationToken cancellationToken)
    {
        if (CurrentUser() is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!Guid.TryParse(musicBrainzId, out var parsedId) || parsedId == Guid.Empty)
        {
            return BadRequest("The artist MusicBrainz ID is invalid.");
        }

        try
        {
            var result = await _seerr.GetArtistAsync(parsedId.ToString("D"), cancellationToken).ConfigureAwait(false);
            return Ok(new { releaseGroups = ProjectItems(result, "releaseGroups", ArtistReleaseFields) });
        }
        catch (HttpRequestException ex)
        {
            return UpstreamError(ex, "artist lookup");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Progress Sync: SeerrNG returned invalid JSON for artist {MusicBrainzId}", musicBrainzId);
            return StatusCode(StatusCodes.Status502BadGateway, "SeerrNG returned an invalid artist response.");
        }
    }

    /// <summary>Requests the album as the SeerrNG user linked to the current Jellyfin user.</summary>
    /// <param name="request">The MusicBrainz release-group ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created SeerrNG request.</returns>
    [HttpPost("Request")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult> RequestAlbum(
        [FromBody] SeerrMusicRequest? request,
        CancellationToken cancellationToken)
    {
        var user = CurrentUser();
        if (user is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (request is null
            || !Guid.TryParse(request.MusicBrainzId, out var parsedId)
            || parsedId == Guid.Empty)
        {
            return BadRequest("A valid album MusicBrainz ID is required.");
        }

        try
        {
            await _seerr.RequestAlbumAsync(
                parsedId.ToString("D"),
                user.Id,
                cancellationToken).ConfigureAwait(false);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (SeerrMusicUserNotLinkedException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return UpstreamError(ex, "music request");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Progress Sync: SeerrNG returned invalid JSON for an album request");
            return StatusCode(StatusCodes.Status502BadGateway, "SeerrNG returned an invalid request response.");
        }
    }

    private User? CurrentUser()
    {
        var claim = User.FindFirst("Jellyfin-UserId")?.Value;
        if (!Guid.TryParse(claim, out var id) || id == Guid.Empty)
        {
            return null;
        }

        var user = _users.GetUserById(id);
        return user is null || user.HasPermission(PermissionKind.IsDisabled) ? null : user;
    }

    internal static List<Dictionary<string, JsonElement>> ProjectItems(
        JsonElement source,
        string collectionName,
        IReadOnlyList<string> allowedFields)
    {
        if (source.ValueKind != JsonValueKind.Object
            || !source.TryGetProperty(collectionName, out var collection)
            || collection.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException($"SeerrNG returned an invalid {collectionName} response.");
        }

        var projectedItems = new List<Dictionary<string, JsonElement>>();
        foreach (var item in collection.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException($"SeerrNG returned an invalid item in {collectionName}.");
            }

            var projected = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in allowedFields)
            {
                if (item.TryGetProperty(field, out var value))
                {
                    projected.Add(field, value.Clone());
                }
            }

            projectedItems.Add(projected);
        }

        return projectedItems;
    }

    private ObjectResult UpstreamError(HttpRequestException exception, string operation)
    {
        _logger.LogWarning(exception, "Progress Sync: SeerrNG {Operation} failed", operation);
        var statusCode = exception.StatusCode switch
        {
            System.Net.HttpStatusCode.BadRequest => StatusCodes.Status400BadRequest,
            System.Net.HttpStatusCode.Forbidden => StatusCodes.Status403Forbidden,
            System.Net.HttpStatusCode.NotFound => StatusCodes.Status404NotFound,
            System.Net.HttpStatusCode.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status502BadGateway
        };
        return StatusCode(statusCode, exception.Message);
    }
}
