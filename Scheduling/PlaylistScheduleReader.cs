using Jellyfin.Plugin.PlaylistChannels.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Playlists;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.PlaylistChannels.Scheduling;

/// <summary>
/// Reads the ordered media entries from a configured Jellyfin playlist.
/// </summary>
public sealed class PlaylistScheduleReader
{
    private readonly IPlaylistManager _playlistManager;
    private readonly IUserManager _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaylistScheduleReader"/> class.
    /// </summary>
    public PlaylistScheduleReader(IPlaylistManager playlistManager, IUserManager userManager)
    {
        _playlistManager = playlistManager;
        _userManager = userManager;
    }

    /// <summary>
    /// Gets the supported ordered entries for a configured schedule.
    /// </summary>
    public IReadOnlyList<ScheduledItem> GetItems(PlaylistScheduleConfiguration schedule)
    {
        var user = _userManager.GetUserById(schedule.OwnerUserId);
        var playlist = _playlistManager.GetPlaylistForUser(schedule.PlaylistId, schedule.OwnerUserId);
        if (user is null || playlist is null)
        {
            return [];
        }

        var children = playlist.GetChildren(user, false, new InternalItemsQuery());
        var result = new List<ScheduledItem>(children.Count);
        foreach (var item in children)
        {
            var supported = string.Equals(schedule.MediaKind, "Series", StringComparison.OrdinalIgnoreCase)
                ? item is Episode
                : item is Movie;
            if (!supported || string.IsNullOrWhiteSpace(item.Path) || item.RunTimeTicks is null or <= 0)
            {
                continue;
            }

            result.Add(new ScheduledItem(
                item.Id,
                item.Name,
                item.Path,
                TimeSpan.FromTicks(item.RunTimeTicks.Value),
                item is Episode episode ? episode.ParentIndexNumber : null,
                item is Episode episodeItem ? episodeItem.IndexNumber : null,
                item.PremiereDate));
        }

        return string.Equals(schedule.MediaKind, "Series", StringComparison.OrdinalIgnoreCase)
            ? result
            : result.OrderBy(item => item.PremiereDate is null)
                .ThenBy(item => item.PremiereDate)
                .ToList();
    }

    /// <summary>Gets the local primary image path for a configured playlist, if one exists.</summary>
    public string? GetPrimaryImagePath(PlaylistScheduleConfiguration schedule)
    {
        if (_userManager.GetUserById(schedule.OwnerUserId) is null)
        {
            return null;
        }

        var playlist = _playlistManager.GetPlaylistForUser(schedule.PlaylistId, schedule.OwnerUserId);
        var path = playlist?.GetImageInfo(ImageType.Primary, 0)?.Path;
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
    }
}
