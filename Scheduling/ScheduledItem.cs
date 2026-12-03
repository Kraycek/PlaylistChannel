namespace Jellyfin.Plugin.PlaylistChannels.Scheduling;

/// <summary>
/// One media item in the ordered playlist schedule.
/// </summary>
public sealed record ScheduledItem(
    Guid Id,
    string Name,
    string Path,
    TimeSpan Duration,
    int? SeasonNumber = null,
    int? EpisodeNumber = null,
    DateTime? PremiereDate = null)
{
    /// <summary>Gets the title with the season and episode marker when available.</summary>
    public string GuideTitle => SeasonNumber is not null && EpisodeNumber is not null
        ? $"{Name} (S{SeasonNumber.Value:00}E{EpisodeNumber.Value:00})"
        : Name;
}
