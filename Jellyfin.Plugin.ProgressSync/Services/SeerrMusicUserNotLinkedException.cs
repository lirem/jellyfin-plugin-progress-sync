namespace Jellyfin.Plugin.ProgressSync.Services;

/// <summary>Raised when the authenticated Jellyfin user is not linked in SeerrNG.</summary>
public sealed class SeerrMusicUserNotLinkedException : System.Exception
{
    /// <summary>Initializes a new instance of the <see cref="SeerrMusicUserNotLinkedException"/> class.</summary>
    public SeerrMusicUserNotLinkedException()
        : base("Link this Jellyfin account to SeerrNG before requesting music.")
    {
    }
}
