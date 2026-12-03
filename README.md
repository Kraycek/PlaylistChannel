# Jellyfin Playlist Channels

An in-progress Jellyfin 12.4 plugin prototype that turns ordered Jellyfin playlists into repeating, clock-addressable channel schedules.

## First behavior

- One schedule per selected Jellyfin playlist.
- Movie playlists and episode playlists are presented as separate channel types.
- Movie channels sort by Jellyfin's premiere date (undated films follow, keeping their playlist order); episode channels keep playlist order.
- Optional channel numbers are set per playlist and exported through M3U; a playlist's primary image is used as the channel logo when available.
- Joining a channel resolves the active entry and the offset into its runtime.
- A persistent schedule anchor makes the timeline stable across server restarts.

## Current state

The project now has a Jellyfin dashboard page for selecting playlists and marking each as a movie or episode schedule. The server-side playlist reader and deterministic schedule resolver are in place and the plugin builds against the Jellyfin 12.4 packages.

The plugin now exposes an M3U lineup, an XMLTV guide, and an on-demand MPEG-TS stream endpoint. Saving the plugin configuration registers the M3U tuner and XMLTV guide with Jellyfin Live TV. The stream endpoint uses FFmpeg in stream-copy mode and starts from the active item and position. Client playback and mixed-codec playlist behavior still need validation on Android TV, Android, and Web.

## Target deployment

- Image: `lscr.io/linuxserver/jellyfin:latest` (server reports 12.4)
- Jellyfin config mount: `/volume1/docker/entertain/jellyfin:/config`
- Media mount: `/volume3/medien:/media`
- Time zone: `Europe/Berlin`
- Playback: start processing on tune and use stream copy; Jellyfin may transcode if the client requires it

## Build

Requires the .NET 10 SDK. From this folder, run `dotnet build`.

## Install from Jellyfin's plugin catalog

The repository manifest URL is:

`https://raw.githubusercontent.com/Kraycek/PlaylistChannel/main/manifest.json`

Add it in **Dashboard → Plugins → Repositories**. A catalog entry appears after the first tagged release is published. The GitHub Actions release workflow builds the plugin ZIP, publishes a GitHub Release, and adds its checksum and download URL to `manifest.json`.

To publish a release, push the source changes to `main`, then create and push a four-part version tag such as `v0.1.0.0`. Jellyfin 12.4 is the current target ABI.
