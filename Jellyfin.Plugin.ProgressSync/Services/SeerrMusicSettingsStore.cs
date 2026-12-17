using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using Jellyfin.Plugin.ProgressSync.Models;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ProgressSync.Services;

/// <summary>
/// Persists the SeerrNG URL and API key outside the plugin installation directory.
/// </summary>
public sealed class SeerrMusicSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly Lock _writeLock = new();
    private readonly string _path;
    private readonly ILogger<SeerrMusicSettingsStore> _logger;
    private volatile SeerrMusicSettings _current;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeerrMusicSettingsStore"/> class.
    /// </summary>
    /// <param name="applicationPaths">The server application paths.</param>
    /// <param name="logger">The logger.</param>
    public SeerrMusicSettingsStore(IApplicationPaths applicationPaths, ILogger<SeerrMusicSettingsStore> logger)
        : this(Path.Combine(applicationPaths.PluginConfigurationsPath, "Jellyfin.Plugin.ProgressSync", "seerr-music.json"), logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SeerrMusicSettingsStore"/> class with an explicit path.
    /// </summary>
    /// <param name="path">The settings file path.</param>
    /// <param name="logger">The logger.</param>
    internal SeerrMusicSettingsStore(string path, ILogger<SeerrMusicSettingsStore> logger)
    {
        _path = path;
        _logger = logger;
        _current = Load();
    }

    /// <summary>Gets the current settings snapshot.</summary>
    public SeerrMusicSettings Current => _current;

    /// <summary>Saves connection settings without returning or replacing a blank API key.</summary>
    /// <param name="update">The requested changes.</param>
    public void Save(SeerrMusicSettingsUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        lock (_writeLock)
        {
            var current = _current;
            var requestedServerUrl = NormalizeServerUrl(update.ServerUrl);
            var serverUrlChanged = requestedServerUrl is not null
                && !string.Equals(requestedServerUrl, current.ServerUrl, StringComparison.Ordinal);
            var serverUrl = update.ClearCredentials
                ? null
                : requestedServerUrl ?? current.ServerUrl;
            var apiKey = update.ClearCredentials
                ? null
                : NormalizeApiKey(update.ApiKey) ?? (serverUrlChanged ? null : current.ApiKey);

            if ((serverUrl is null) != (apiKey is null))
            {
                throw new ArgumentException("Enter both a SeerrNG URL and API key, or clear the connection.");
            }

            var settings = new SeerrMusicSettings
            {
                Enabled = update.ClearCredentials ? false : update.Enabled,
                ServerUrl = serverUrl,
                ApiKey = apiKey
            };
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tempPath = _path + ".tmp";
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                stream.Flush(true);
            }

            if (File.Exists(_path))
            {
                File.Replace(tempPath, _path, null);
            }
            else
            {
                File.Move(tempPath, _path);
            }

            _current = settings;
        }
    }

    private static string? NormalizeServerUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.Length > 2048
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("Enter a valid HTTP or HTTPS SeerrNG base URL without credentials, query, or fragment.");
        }

        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    private static string? NormalizeApiKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var key = value.Trim();
        if (key.Length > 512 || key.IndexOfAny(['\r', '\n']) >= 0)
        {
            throw new ArgumentException("The SeerrNG API key is invalid.");
        }

        return key;
    }

    private SeerrMusicSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new SeerrMusicSettings();
        }

        try
        {
            using var stream = File.OpenRead(_path);
            var settings = JsonSerializer.Deserialize<SeerrMusicSettings>(stream, JsonOptions);
            return settings is { IsConfigured: true } ? settings : new SeerrMusicSettings();
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Progress Sync: could not read SeerrNG music settings from {Path}", _path);
            return new SeerrMusicSettings();
        }
    }
}
