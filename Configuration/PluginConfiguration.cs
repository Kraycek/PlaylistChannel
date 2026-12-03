using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.PlaylistChannels.Configuration;

/// <summary>
/// Persistent plugin configuration.
/// </summary>
public sealed class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets configured playlist schedules.
    /// </summary>
    public List<PlaylistScheduleConfiguration> Schedules { get; set; } = [];

    /// <summary>
    /// Gets or sets the time zone used to anchor the schedule.
    /// </summary>
    public string TimeZoneId { get; set; } = "Europe/Berlin";

    /// <summary>
    /// Gets or sets the bearer-like secret protecting anonymous tuner feeds.
    /// </summary>
    public string StreamToken { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Gets or sets the registered tuner ID.</summary>
    public string TunerHostId { get; set; } = string.Empty;

    /// <summary>Gets or sets the registered listings provider ID.</summary>
    public string ListingsProviderId { get; set; } = string.Empty;
}

/// <summary>
/// One playlist-backed channel configuration.
/// </summary>
public sealed class PlaylistScheduleConfiguration
{
    /// <summary>
    /// Gets or sets the Jellyfin playlist identifier.
    /// </summary>
    public Guid PlaylistId { get; set; }

    /// <summary>
    /// Gets or sets the playlist owner's Jellyfin user identifier.
    /// </summary>
    public Guid OwnerUserId { get; set; }

    /// <summary>
    /// Gets or sets the channel name shown in Jellyfin.
    /// </summary>
    public string ChannelName { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional channel number shown by Jellyfin Live TV.</summary>
    public int? ChannelNumber { get; set; }

    /// <summary>
    /// Gets or sets whether this playlist is intended for movie or episode playback.
    /// </summary>
    public string MediaKind { get; set; } = "Movies";

    /// <summary>
    /// Gets or sets the UTC instant at which the first item started.
    /// </summary>
    public DateTimeOffset AnchorUtc { get; set; }
}
