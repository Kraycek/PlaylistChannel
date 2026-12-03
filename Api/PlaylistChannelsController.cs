using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Xml;
using Jellyfin.Plugin.PlaylistChannels.Configuration;
using Jellyfin.Plugin.PlaylistChannels.Scheduling;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.LiveTv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PlaylistChannels.Api;

/// <summary>
/// M3U, XMLTV, and on-demand stream endpoints consumed by Jellyfin Live TV.
/// </summary>
[ApiController]
[Route("PlaylistChannels")]
public sealed class PlaylistChannelsController : ControllerBase
{
    private const int RepeatedPlaylistCycles = 1000;
    private readonly PlaylistScheduleReader _scheduleReader;
    private readonly IConfigurationManager _configurationManager;
    private readonly ITunerHostManager _tunerHostManager;
    private readonly IListingsManager _listingsManager;
    private readonly ILogger<PlaylistChannelsController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaylistChannelsController"/> class.
    /// </summary>
    public PlaylistChannelsController(
        PlaylistScheduleReader scheduleReader,
        IConfigurationManager configurationManager,
        ITunerHostManager tunerHostManager,
        IListingsManager listingsManager,
        ILogger<PlaylistChannelsController> logger)
    {
        _scheduleReader = scheduleReader;
        _configurationManager = configurationManager;
        _tunerHostManager = tunerHostManager;
        _listingsManager = listingsManager;
        _logger = logger;
    }

    /// <summary>
    /// Returns configured playlists as an M3U tuner lineup.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("channels.m3u")]
    [Produces("audio/x-mpegurl")]
    public ContentResult GetChannels()
    {
        var config = GetConfiguration();
        if (!TokenMatches(config.StreamToken, Request.Query["token"].ToString()))
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Content(string.Empty, "audio/x-mpegurl", Encoding.UTF8);
        }

        var builder = new StringBuilder("#EXTM3U\n");
        foreach (var schedule in config.Schedules)
        {
            if (_scheduleReader.GetItems(schedule).Count == 0)
            {
                continue;
            }

            var channelId = schedule.PlaylistId.ToString("N", CultureInfo.InvariantCulture);
            builder.Append("#EXTINF:-1 tvg-id=\"").Append(channelId)
                .Append("\" tvg-name=\"").Append(EscapeM3u(schedule.ChannelName)).Append('"');
            if (schedule.ChannelNumber is > 0)
            {
                builder.Append(" tvg-chno=\"").Append(schedule.ChannelNumber.Value.ToString(CultureInfo.InvariantCulture)).Append('"');
            }

            if (_scheduleReader.GetPrimaryImagePath(schedule) is not null)
            {
                builder.Append(" tvg-logo=\"http://127.0.0.1:8096/PlaylistChannels/logo/")
                    .Append(channelId).Append("?token=")
                    .Append(Uri.EscapeDataString(config.StreamToken)).Append('"');
            }

            builder.Append(" group-title=\"Playlist Channels\",")
                .AppendLine(EscapeM3u(schedule.ChannelName));
            builder.Append("http://127.0.0.1:8096/PlaylistChannels/stream/")
                .Append(channelId).Append("?token=")
                .Append(Uri.EscapeDataString(config.StreamToken)).AppendLine();
        }

        return Content(builder.ToString(), "audio/x-mpegurl", Encoding.UTF8);
    }

    /// <summary>Serves the primary image of a configured playlist as the channel logo.</summary>
    [AllowAnonymous]
    [HttpGet("logo/{playlistId:guid}")]
    public IActionResult GetLogo(Guid playlistId)
    {
        var config = GetConfiguration();
        if (!TokenMatches(config.StreamToken, Request.Query["token"].ToString()))
        {
            return Unauthorized();
        }

        var schedule = config.Schedules.FirstOrDefault(item => item.PlaylistId == playlistId);
        var path = schedule is null ? null : _scheduleReader.GetPrimaryImagePath(schedule);
        if (path is null)
        {
            return NotFound();
        }

        var contentType = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".avif" => "image/avif",
            _ => "image/jpeg"
        };
        return PhysicalFile(path, contentType);
    }

    /// <summary>
    /// Returns the rolling playlist schedule in XMLTV format.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("guide.xml")]
    [Produces("application/xml")]
    public ContentResult GetGuide()
    {
        var config = GetConfiguration();
        if (!TokenMatches(config.StreamToken, Request.Query["token"].ToString()))
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Content(string.Empty, "application/xml", Encoding.UTF8);
        }

        var timeZone = ResolveTimeZone(config.TimeZoneId);
        var now = DateTimeOffset.UtcNow;
        var horizon = now.AddDays(3);
        var builder = new StringBuilder();
        using (var writer = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true }))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("tv");
            foreach (var schedule in config.Schedules)
            {
                var items = _scheduleReader.GetItems(schedule);
                if (items.Count == 0)
                {
                    continue;
                }

                var channelId = schedule.PlaylistId.ToString("N", CultureInfo.InvariantCulture);
                writer.WriteStartElement("channel");
                writer.WriteAttributeString("id", channelId);
                writer.WriteElementString("display-name", schedule.ChannelName);
                writer.WriteEndElement();

                var cursor = PlaylistSchedule.Resolve(items, schedule.AnchorUtc, now)?.ProgramStartedAt ?? now;
                var stopAfter = Math.Max(1, items.Count * 5);
                for (var index = 0; index < stopAfter && cursor < horizon; index++)
                {
                    var current = PlaylistSchedule.Resolve(items, schedule.AnchorUtc, cursor);
                    if (current is null)
                    {
                        break;
                    }

                    writer.WriteStartElement("programme");
                    writer.WriteAttributeString("start", FormatXmlTv(current.ProgramStartedAt, timeZone));
                    writer.WriteAttributeString("stop", FormatXmlTv(current.ProgramEndsAt, timeZone));
                    writer.WriteAttributeString("channel", channelId);
                    writer.WriteElementString("title", current.Item.GuideTitle);
                    writer.WriteEndElement();
                    cursor = current.ProgramEndsAt;
                }
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return Content(builder.ToString(), "application/xml", Encoding.UTF8);
    }

    /// <summary>
    /// Registers or updates this plugin's M3U tuner and XMLTV guide in Jellyfin Live TV.
    /// </summary>
    [HttpPost("activate")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<IActionResult> Activate()
    {
        var config = GetConfiguration();
        if (config.Schedules.Count == 0)
        {
            return BadRequest("Wähle zuerst mindestens eine Playlist aus.");
        }

        var m3uUrl = "http://127.0.0.1:8096/PlaylistChannels/channels.m3u?token=" + Uri.EscapeDataString(config.StreamToken);
        var guideUrl = "http://127.0.0.1:8096/PlaylistChannels/guide.xml?token=" + Uri.EscapeDataString(config.StreamToken);
        var tuner = await _tunerHostManager.SaveTunerHost(new TunerHostInfo
        {
            Id = config.TunerHostId,
            Type = "m3u",
            Url = m3uUrl,
            FriendlyName = "Playlist Channels",
            TunerCount = 0,
            AllowStreamSharing = true,
            AllowHWTranscoding = false
        }).ConfigureAwait(false);
        config.TunerHostId = tuner.Id;

        var listingsProvider = new ListingsProviderInfo
        {
            Id = config.ListingsProviderId,
            Type = "xmltv",
            Path = guideUrl,
            EnabledTuners = [tuner.Id],
            EnableAllTuners = false
        };
        await _listingsManager.SaveListingProvider(listingsProvider, true, true).ConfigureAwait(false);
        config.ListingsProviderId = listingsProvider.Id;
        Plugin.Instance?.UpdateConfiguration(config);

        return Ok(new { tunerId = tuner.Id });
    }

    /// <summary>
    /// Starts a stream-copy FFmpeg process at the playlist position active when the channel is tuned.
    /// </summary>
    [AllowAnonymous]
    [AcceptVerbs("GET", "HEAD")]
    [Route("stream/{playlistId:guid}")]
    public async Task Stream(Guid playlistId, CancellationToken cancellationToken)
    {
        var config = GetConfiguration();
        if (!TokenMatches(config.StreamToken, Request.Query["token"].ToString()))
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var schedule = config.Schedules.FirstOrDefault(item => item.PlaylistId == playlistId);
        if (schedule is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        Response.ContentType = "video/MP2T";
        Response.Headers.CacheControl = "no-store";
        if (HttpMethods.IsHead(Request.Method))
        {
            return;
        }

        var items = _scheduleReader.GetItems(schedule);
        var current = PlaylistSchedule.Resolve(items, schedule.AnchorUtc, DateTimeOffset.UtcNow);
        if (current is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var transcodePath = _configurationManager.GetTranscodePath();
        Directory.CreateDirectory(transcodePath);
        var ffmpegPath = ResolveFfmpegPath();
        var manifestPath = Path.Combine(transcodePath, "playlist-channels-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".ffconcat");
        await System.IO.File.WriteAllTextAsync(manifestPath, CreateConcatManifest(items, current), new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        using var process = new Process
        {
            StartInfo = CreateFfmpegStartInfo(ffmpegPath, manifestPath, transcodePath)
        };

        var started = false;
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("FFmpeg did not start.");
            }
            started = true;

            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.StandardOutput.BaseStream.CopyToAsync(Response.Body, cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                _logger.LogWarning("Playlist Channels FFmpeg exited with code {ExitCode}: {Details}", process.ExitCode, stderr);
            }
        }
        catch (OperationCanceledException)
        {
            if (started && !process.HasExited)
            {
                process.Kill(true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not stream playlist channel {PlaylistId}", playlistId);
            if (!Response.HasStarted)
            {
                Response.StatusCode = StatusCodes.Status500InternalServerError;
            }
        }
        finally
        {
            if (started && !process.HasExited)
            {
                process.Kill(true);
            }

            System.IO.File.Delete(manifestPath);
        }
    }

    private static PluginConfiguration GetConfiguration()
        => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    private static string EscapeM3u(string value)
        => value.Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ');

    private static string FormatXmlTv(DateTimeOffset value, TimeZoneInfo timeZone)
        => TimeZoneInfo.ConvertTime(value, timeZone).ToString("yyyyMMddHHmmss zzz", CultureInfo.InvariantCulture).Replace(":", string.Empty, StringComparison.Ordinal);

    private static TimeZoneInfo ResolveTimeZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static bool TokenMatches(string expected, string supplied)
        => !string.IsNullOrWhiteSpace(expected) && string.Equals(expected, supplied, StringComparison.Ordinal);

    private string ResolveFfmpegPath()
    {
        var environmentPath = Environment.GetEnvironmentVariable("JELLYFIN_FFMPEG");
        if (!string.IsNullOrWhiteSpace(environmentPath) && System.IO.File.Exists(environmentPath))
        {
            return environmentPath;
        }

        var configuredPath = _configurationManager.GetEncodingOptions().EncoderAppPath;
        if (!string.IsNullOrWhiteSpace(configuredPath) && System.IO.File.Exists(configuredPath))
        {
            return configuredPath;
        }

        foreach (var candidate in new[]
        {
            "/usr/lib/jellyfin-ffmpeg/ffmpeg",
            "/usr/bin/ffmpeg"
        })
        {
            if (System.IO.File.Exists(candidate))
            {
                return candidate;
            }
        }

        return string.IsNullOrWhiteSpace(configuredPath) ? "ffmpeg" : configuredPath;
    }

    private static string CreateConcatManifest(IReadOnlyList<ScheduledItem> items, CurrentProgram current)
    {
        var builder = new StringBuilder("ffconcat version 1.0\n");
        AppendFile(builder, current.Item.Path, current.Position);

        for (var index = 1; index < items.Count; index++)
        {
            AppendFile(builder, items[(current.PlaylistIndex + index) % items.Count].Path, null);
        }

        for (var cycle = 0; cycle < RepeatedPlaylistCycles; cycle++)
        {
            for (var index = 0; index < items.Count; index++)
            {
                AppendFile(builder, items[(current.PlaylistIndex + index) % items.Count].Path, null);
            }
        }

        return builder.ToString();
    }

    private static void AppendFile(StringBuilder builder, string path, TimeSpan? inPoint)
    {
        var escapedPath = path.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "'\\''", StringComparison.Ordinal);
        builder.Append("file '").Append(escapedPath).AppendLine("'");
        if (inPoint is not null)
        {
            builder.Append("inpoint ").AppendLine(inPoint.Value.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture));
        }
    }

    private static ProcessStartInfo CreateFfmpegStartInfo(string ffmpegPath, string manifestPath, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
        {
            "-hide_banner", "-loglevel", "warning", "-nostdin", "-re", "-fflags", "+genpts",
            "-f", "concat", "-safe", "0", "-i", manifestPath,
            "-map", "0:v:0?", "-map", "0:a:0?", "-c", "copy", "-mpegts_flags", "+resend_headers", "-f", "mpegts", "pipe:1"
        })
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }
}
