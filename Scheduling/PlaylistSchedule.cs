namespace Jellyfin.Plugin.PlaylistChannels.Scheduling;

/// <summary>
/// Resolves a repeating, ordered playlist against an absolute start time.
/// </summary>
public static class PlaylistSchedule
{
    /// <summary>
    /// Finds the media item and in-item seek position active at <paramref name="now"/>.
    /// </summary>
    /// <param name="items">Playlist entries in playback order.</param>
    /// <param name="anchor">The instant at which the first playlist item began.</param>
    /// <param name="now">The instant to resolve.</param>
    /// <returns>The active program, or <see langword="null"/> for an empty or invalid playlist.</returns>
    public static CurrentProgram? Resolve(IReadOnlyList<ScheduledItem> items, DateTimeOffset anchor, DateTimeOffset now)
    {
        if (items.Count == 0 || now < anchor || items.Any(item => item.Duration <= TimeSpan.Zero))
        {
            return null;
        }

        var totalTicks = items.Aggregate(0L, (sum, item) => checked(sum + item.Duration.Ticks));
        var elapsedTicks = (now - anchor).Ticks % totalTicks;
        for (var index = 0; index < items.Count; index++)
        {
            var durationTicks = items[index].Duration.Ticks;
            if (elapsedTicks < durationTicks)
            {
                var position = TimeSpan.FromTicks(elapsedTicks);
                var remaining = items[index].Duration - position;
                var programStartedAt = now - position;
                return new CurrentProgram(
                    items[index],
                    index,
                    position,
                    remaining,
                    programStartedAt,
                    programStartedAt + items[index].Duration);
            }

            elapsedTicks -= durationTicks;
        }

        // The modulo operation guarantees a match; this guards against arithmetic or input changes.
        return null;
    }
}
