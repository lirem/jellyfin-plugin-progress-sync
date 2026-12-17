using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.ProgressSync.Models;
using Jellyfin.Plugin.ProgressSync.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ProgressSync.Api;

/// <summary>Administrator settings and connection test for SeerrNG music requests.</summary>
[ApiController]
[Route("ProgressSync/Admin/SeerrMusic")]
[Authorize(Policy = Policies.RequiresElevation)]
public sealed class SeerrMusicAdminController : ControllerBase
{
    private readonly SeerrMusicSettingsStore _settings;
    private readonly SeerrMusicService _seerr;
    private readonly ILogger<SeerrMusicAdminController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeerrMusicAdminController"/> class.
    /// </summary>
    /// <param name="settings">The SeerrNG settings store.</param>
    /// <param name="seerr">The SeerrNG client.</param>
    /// <param name="logger">The logger.</param>
    public SeerrMusicAdminController(
        SeerrMusicSettingsStore settings,
        SeerrMusicService seerr,
        ILogger<SeerrMusicAdminController> logger)
    {
        _settings = settings;
        _seerr = seerr;
        _logger = logger;
    }

    /// <summary>Gets connection settings without exposing the API key.</summary>
    /// <returns>The configured state and URL.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(SeerrMusicSettingsResponse), StatusCodes.Status200OK)]
    public ActionResult<SeerrMusicSettingsResponse> Get()
    {
        var settings = _settings.Current;
        return new SeerrMusicSettingsResponse(settings.IsConfigured, settings.ServerUrl, settings.Enabled);
    }

    /// <summary>Saves the SeerrNG URL and API key.</summary>
    /// <param name="update">The connection values.</param>
    /// <returns>No content after saving.</returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult Save([FromBody] SeerrMusicSettingsUpdate? update)
    {
        if (update is null)
        {
            return BadRequest("Connection settings are required.");
        }

        try
        {
            _settings.Save(update);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }

        return NoContent();
    }

    /// <summary>Verifies the saved API key against SeerrNG.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Connection result without returning credentials.</returns>
    [HttpPost("Test")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult> Test(CancellationToken cancellationToken)
    {
        if (!_settings.Current.IsConfigured)
        {
            return BadRequest("Configure the SeerrNG URL and API key first.");
        }

        try
        {
            await _seerr.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
            return Ok(new { Message = "Connected to SeerrNG." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Progress Sync: SeerrNG connection test failed");
            if (ex.StatusCode == HttpStatusCode.Unauthorized
                || ex.StatusCode == HttpStatusCode.Forbidden)
            {
                return StatusCode(StatusCodes.Status401Unauthorized, "SeerrNG rejected the API key.");
            }

            if (ex.StatusCode is not null)
            {
                return StatusCode(
                    StatusCodes.Status502BadGateway,
                    $"SeerrNG returned HTTP {(int)ex.StatusCode} ({ex.StatusCode}). {ex.Message}");
            }

            return StatusCode(StatusCodes.Status502BadGateway, ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status408RequestTimeout, "The SeerrNG connection test was cancelled.");
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogWarning(ex, "Progress Sync: SeerrNG connection test timed out");
            return StatusCode(StatusCodes.Status504GatewayTimeout, "SeerrNG did not respond before the timeout.");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Progress Sync: SeerrNG returned invalid JSON during connection test");
            return StatusCode(StatusCodes.Status502BadGateway, "SeerrNG returned an invalid response.");
        }
    }
}
