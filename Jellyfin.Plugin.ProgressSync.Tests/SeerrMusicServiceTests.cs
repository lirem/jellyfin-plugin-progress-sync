using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.ProgressSync.Models;
using Jellyfin.Plugin.ProgressSync.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.ProgressSync.Tests;

public sealed class SeerrMusicServiceTests
{
    [Fact]
    public async Task SearchAsync_UsesMusicSearchEndpointAndServerSideApiKey()
    {
        var path = TempSettingsPath();
        try
        {
            var settings = CreateSettings(path);
            using var client = new HttpClient(new StubHandler((request, _) =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal("https://seerr.example/api/v1/music/search?q=artist%20name&limit=8", request.RequestUri!.AbsoluteUri);
                Assert.Equal("test-api-key", request.Headers.GetValues("X-Api-Key").Single());
                return Task.FromResult(JsonResponse("{\"artists\":[],\"albums\":[],\"tracks\":[]}"));
            }));
            var service = new SeerrMusicService(client, settings);

            var result = await service.SearchAsync("artist name", CancellationToken.None);

            Assert.Equal(JsonValueKind.Array, result.GetProperty("albums").ValueKind);
        }
        finally
        {
            DeleteSettings(path);
        }
    }

    [Fact]
    public async Task RequestAlbumAsync_MapsCallerAndUsesManagerRequestAsThatSeerrUser()
    {
        var path = TempSettingsPath();
        var jellyfinUserId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var calls = 0;
        try
        {
            var settings = CreateSettings(path);
            using var client = new HttpClient(new StubHandler(async (request, cancellationToken) =>
            {
                Assert.Equal("test-api-key", request.Headers.GetValues("X-Api-Key").Single());
                if (calls++ == 0)
                {
                    Assert.Equal(
                        $"https://seerr.example/api/v1/user/jellyfin/{jellyfinUserId:D}",
                        request.RequestUri!.AbsoluteUri);
                    return JsonResponse("{\"id\":42}");
                }

                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("https://seerr.example/api/v1/request", request.RequestUri!.AbsoluteUri);
                using var body = await JsonDocument.ParseAsync(
                    await request.Content!.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);
                Assert.Equal("music", body.RootElement.GetProperty("mediaType").GetString());
                Assert.Equal(requestId.ToString("D"), body.RootElement.GetProperty("mediaId").GetString());
                Assert.Equal(42, body.RootElement.GetProperty("userId").GetInt32());
                return JsonResponse("{\"id\":9}");
            }));
            var service = new SeerrMusicService(client, settings);

            var result = await service.RequestAlbumAsync(requestId.ToString("D"), jellyfinUserId, CancellationToken.None);

            Assert.Equal(9, result.GetProperty("id").GetInt32());
            Assert.Equal(2, calls);
        }
        finally
        {
            DeleteSettings(path);
        }
    }

    [Fact]
    public async Task RequestAlbumAsync_RejectsJellyfinUserWithoutSeerrLink()
    {
        var path = TempSettingsPath();
        try
        {
            var settings = CreateSettings(path);
            using var client = new HttpClient(new StubHandler((_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));
            var service = new SeerrMusicService(client, settings);

            await Assert.ThrowsAsync<SeerrMusicUserNotLinkedException>(
                () => service.RequestAlbumAsync(Guid.NewGuid().ToString("D"), Guid.NewGuid(), CancellationToken.None));
        }
        finally
        {
            DeleteSettings(path);
        }
    }

    [Fact]
    public void SettingsStore_RequiresNewApiKeyWhenChangingServer()
    {
        var path = TempSettingsPath();
        try
        {
            var settings = CreateSettings(path);

            Assert.Throws<ArgumentException>(() =>
                settings.Save(new SeerrMusicSettingsUpdate("https://other.example", null, false)));

            Assert.Equal("https://seerr.example", settings.Current.ServerUrl);
            Assert.Equal("test-api-key", settings.Current.ApiKey);
        }
        finally
        {
            DeleteSettings(path);
        }
    }

    private static SeerrMusicSettingsStore CreateSettings(string path)
    {
        var settings = new SeerrMusicSettingsStore(path, NullLogger<SeerrMusicSettingsStore>.Instance);
        settings.Save(new SeerrMusicSettingsUpdate("https://seerr.example", "test-api-key", false, true));
        return settings;
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };
    }

    private static string TempSettingsPath()
    {
        return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "progress-sync-seerr-" + Guid.NewGuid().ToString("N") + ".json");
    }

    private static void DeleteSettings(string path)
    {
        if (System.IO.File.Exists(path))
        {
            System.IO.File.Delete(path);
        }

        if (System.IO.File.Exists(path + ".tmp"))
        {
            System.IO.File.Delete(path + ".tmp");
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        {
            _send = send;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _send(request, cancellationToken);
        }
    }
}
