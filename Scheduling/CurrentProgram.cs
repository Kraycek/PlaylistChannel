namespace Jellyfin.Plugin.PlaylistChannels.Scheduling;

/// <summary>
/// The item and seek position that are active at a given instant.
/// </summary>
public sealed record CurrentProgram(
    ScheduledItem Item,
    int PlaylistIndex,
    TimeSpan Position,
    TimeSpan Remaining,
    DateTimeOffset ProgramStartedAt,
    DateTimeOffset ProgramEndsAt);
