using System.Text.Json;
using Jellyfin.Plugin.ProgressSync.Api;
using Xunit;

namespace Jellyfin.Plugin.ProgressSync.Tests;

public sealed class SeerrMusicControllerTests
{
    [Fact]
    public void SearchProjection_ExcludesAccountSpecificState()
    {
        using var document = JsonDocument.Parse(
            """{"albums":[{"mbid":"release-id","title":"Album","inLibrary":true,"mediaInfo":{"id":17}}]}""");

        var albums = SeerrMusicController.ProjectItems(
            document.RootElement,
            "albums",
            ["mbid", "title"]);

        var album = Assert.Single(albums);
        Assert.Equal("release-id", album["mbid"].GetString());
        Assert.False(album.ContainsKey("inLibrary"));
        Assert.False(album.ContainsKey("mediaInfo"));
    }

    [Fact]
    public void SearchProjection_RejectsMissingResultGroups()
    {
        using var document = JsonDocument.Parse("""{"message":"upstream changed"}""");

        Assert.Throws<JsonException>(() => SeerrMusicController.ProjectItems(
            document.RootElement,
            "albums",
            ["mbid", "title"]));
    }
}
