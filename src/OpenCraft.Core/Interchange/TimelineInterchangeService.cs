using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using OpenCraft.Core.Text;
using OpenCraft.Core.Time;
using OpenCraft.Core.Timeline;

namespace OpenCraft.Core.Interchange;

/// <summary>
/// Industry-standard editorial interchange for DaVinci Resolve, Premiere Pro, Final Cut Pro, Kdenlive, and Pixar OpenTimelineIO:
/// CMX 3600 EDL (.edl), Final Cut Pro XML 1.10 (.fcpxml), OpenTimelineIO (.otio), and SubRip Subtitles (.srt).
/// </summary>
public static class TimelineInterchangeService
{
    public static string ExportEdl(ProjectDocument project)
    {
        var sb = new StringBuilder();
        double fps = Math.Max(1.0, project.Timeline.Fps);
        sb.Append("TITLE: ").AppendLine(project.Name);
        sb.AppendLine("FCM: NON-DROP FRAME");
        sb.AppendLine();

        var mediaMap = project.MediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var videoClips = project.Timeline.Tracks
            .Where(t => t.Kind == TrackKind.Video)
            .SelectMany(t => t.Clips)
            .OrderBy(c => c.StartSeconds)
            .ToList();

        int idx = 1;
        foreach (var c in videoClips)
        {
            string reel = SanitizeReel(c.Name);
            string srcIn = RationalTime.FormatSecondsAsTimecode(c.SourceInSeconds, fps);
            string srcOut = RationalTime.FormatSecondsAsTimecode(c.SourceInSeconds + c.DurationSeconds * c.Speed, fps);
            string recIn = RationalTime.FormatSecondsAsTimecode(c.StartSeconds, fps);
            string recOut = RationalTime.FormatSecondsAsTimecode(c.EndSeconds, fps);

            sb.AppendFormat(CultureInfo.InvariantCulture, "{0:000}  {1,-8} V     C        {2} {3} {4} {5}\n",
                idx++, reel, srcIn, srcOut, recIn, recOut);
            sb.Append("* FROM CLIP NAME: ").AppendLine(c.Name);
            if (mediaMap.TryGetValue(c.AssetId, out var asset) && !string.IsNullOrWhiteSpace(asset.FilePath))
                sb.Append("* SOURCE FILE: ").AppendLine(asset.FilePath);
        }

        return sb.ToString();
    }

    public static int ImportEdl(ProjectDocument project, string edlContent)
    {
        var track = project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Video)
            ?? new TimelineTrack { Id = "track_v1", Name = "V1 EDL", Kind = TrackKind.Video };
        if (!project.Timeline.Tracks.Contains(track))
            project.Timeline.Tracks.Add(track);

        double fps = Math.Max(1.0, project.Timeline.Fps);
        var rx = new Regex(@"^(\d{3})\s+(\S+)\s+\S+\s+\S+\s+(\d{2}:\d{2}:\d{2}[:;]\d{2})\s+(\d{2}:\d{2}:\d{2}[:;]\d{2})\s+(\d{2}:\d{2}:\d{2}[:;]\d{2})\s+(\d{2}:\d{2}:\d{2}[:;]\d{2})");
        string[] lines = edlContent.Replace("\r\n", "\n").Split('\n');
        int imported = 0;

        TimelineClip? lastClip = null;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            var m = rx.Match(line);
            if (m.Success)
            {
                double srcIn = RationalTime.ParseTimecodeToSeconds(m.Groups[3].Value, fps);
                double recIn = RationalTime.ParseTimecodeToSeconds(m.Groups[5].Value, fps);
                double recOut = RationalTime.ParseTimecodeToSeconds(m.Groups[6].Value, fps);
                double dur = Math.Max(0.1, recOut - recIn);

                string assetId = project.MediaBin.FirstOrDefault()?.Id ?? "";
                lastClip = new TimelineClip
                {
                    Name = m.Groups[2].Value,
                    AssetId = assetId,
                    TrackId = track.Id,
                    StartSeconds = recIn,
                    SourceInSeconds = srcIn,
                    DurationSeconds = dur
                };
                track.Clips.Add(lastClip);
                imported++;
            }
            else if (lastClip != null && line.StartsWith("* FROM CLIP NAME:", StringComparison.OrdinalIgnoreCase))
            {
                lastClip.Name = line[17..].Trim();
            }
            else if (lastClip != null && line.StartsWith("* SOURCE FILE:", StringComparison.OrdinalIgnoreCase))
            {
                string srcPath = SanitizeImportedMediaPath(line[14..].Trim());
                var existing = project.MediaBin.FirstOrDefault(a => string.Equals(a.FilePath, srcPath, StringComparison.OrdinalIgnoreCase));
                if (existing == null && !string.IsNullOrWhiteSpace(srcPath))
                {
                    existing = new MediaAsset
                    {
                        Name = Path.GetFileName(srcPath),
                        FilePath = srcPath,
                        Kind = MediaFormats.InferMediaKind(srcPath),
                        Width = project.Timeline.Width,
                        Height = project.Timeline.Height,
                        Fps = fps,
                        DurationSeconds = Math.Max(10.0, lastClip.DurationSeconds)
                    };
                    project.MediaBin.Add(existing);
                }
                if (existing != null) lastClip.AssetId = existing.Id;
            }
        }
        return imported;
    }

    public static string ExportFcpxml(ProjectDocument project)
    {
        double fps = Math.Max(1.0, project.Timeline.Fps);
        int fpsInt = (int)Math.Round(fps);
        string frameDur = $"1/{fpsInt}s";
        double totalDur = Math.Max(1.0, project.Timeline.TotalDurationSeconds);

        var resources = new XElement("resources",
            new XElement("format",
                new XAttribute("id", "r1"),
                new XAttribute("name", $"FFVideoFormat{project.Timeline.Height}p{fpsInt}"),
                new XAttribute("frameDuration", frameDur),
                new XAttribute("width", project.Timeline.Width),
                new XAttribute("height", project.Timeline.Height)));

        var assetIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int rCounter = 2;
        foreach (var m in project.MediaBin)
        {
            string rId = $"r{rCounter++}";
            assetIds[m.Id] = rId;
            string srcUri = !string.IsNullOrWhiteSpace(m.FilePath)
                ? new Uri(Path.GetFullPath(m.FilePath)).AbsoluteUri
                : $"file:///opencraft/sample/{Uri.EscapeDataString(m.ProceduralPreset ?? m.Name)}";

            resources.Add(new XElement("asset",
                new XAttribute("id", rId),
                new XAttribute("name", m.Name),
                new XAttribute("src", srcUri),
                new XAttribute("start", "0s"),
                new XAttribute("duration", $"{Math.Max(1, m.DurationSeconds).ToString("0.###", CultureInfo.InvariantCulture)}s"),
                new XAttribute("hasVideo", m.Kind == MediaKind.Audio ? "0" : "1"),
                new XAttribute("hasAudio", m.HasAudio ? "1" : "0"),
                new XAttribute("format", "r1")));
        }

        var spine = new XElement("spine");
        var vClips = project.Timeline.Tracks
            .Where(t => t.Kind == TrackKind.Video)
            .SelectMany(t => t.Clips)
            .OrderBy(c => c.StartSeconds);

        foreach (var c in vClips)
        {
            if (!assetIds.TryGetValue(c.AssetId, out string? refId)) refId = "r1";
            spine.Add(new XElement("asset-clip",
                new XAttribute("name", c.Name),
                new XAttribute("ref", refId),
                new XAttribute("offset", $"{c.StartSeconds.ToString("0.###", CultureInfo.InvariantCulture)}s"),
                new XAttribute("start", $"{c.SourceInSeconds.ToString("0.###", CultureInfo.InvariantCulture)}s"),
                new XAttribute("duration", $"{c.DurationSeconds.ToString("0.###", CultureInfo.InvariantCulture)}s"),
                new XAttribute("format", "r1")));
        }

        var doc = new XDocument(
            new XDocumentType("fcpxml", null, null, null),
            new XElement("fcpxml",
                new XAttribute("version", "1.10"),
                resources,
                new XElement("library",
                    new XElement("event", new XAttribute("name", project.Name),
                        new XElement("project", new XAttribute("name", project.Name),
                            new XElement("sequence",
                                new XAttribute("format", "r1"),
                                new XAttribute("duration", $"{totalDur.ToString("0.###", CultureInfo.InvariantCulture)}s"),
                                spine))))));

        return doc.ToString();
    }

    public static int ImportFcpxml(ProjectDocument project, string xmlContent)
    {
        if (string.IsNullOrWhiteSpace(xmlContent) || xmlContent.Length > 20_000_000)
            throw new InvalidDataException("Contenu FCPXML vide ou trop volumineux (>20 Mo).");

        // Security: prohibit external DTD / XXE entity resolution
        string safeXml = Regex.Replace(xmlContent, @"<!DOCTYPE\s+fcpxml\s*>", "", RegexOptions.IgnoreCase);
        var xmlSettings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 20_000_000
        };
        XDocument doc;
        using (var sr = new StringReader(safeXml))
        using (var xr = XmlReader.Create(sr, xmlSettings))
        {
            doc = XDocument.Load(xr);
        }
        var assetMap = new Dictionary<string, (string Name, string Src)>(StringComparer.OrdinalIgnoreCase);

        foreach (var assetEl in doc.Descendants("asset"))
        {
            string? id = assetEl.Attribute("id")?.Value;
            if (string.IsNullOrEmpty(id)) continue;
            string name = assetEl.Attribute("name")?.Value ?? id;
            string src = assetEl.Attribute("src")?.Value ?? "";
            if (src.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(src, UriKind.Absolute, out var uri))
                src = uri.IsUnc ? "" : uri.LocalPath;
            src = SanitizeImportedMediaPath(src);
            assetMap[id] = (name, src);
        }

        var track = project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Video)
            ?? new TimelineTrack { Id = "track_v1", Name = "V1 FCPXML", Kind = TrackKind.Video };
        if (!project.Timeline.Tracks.Contains(track)) project.Timeline.Tracks.Add(track);

        int count = 0;
        double cursor = 0.0;
        foreach (var clipEl in doc.Descendants("asset-clip"))
        {
            string name = clipEl.Attribute("name")?.Value ?? "Clip";
            string refId = clipEl.Attribute("ref")?.Value ?? "";
            double offset = ParseFcpSeconds(clipEl.Attribute("offset")?.Value, cursor);
            double start = ParseFcpSeconds(clipEl.Attribute("start")?.Value, 0.0);
            double dur = Math.Max(0.1, ParseFcpSeconds(clipEl.Attribute("duration")?.Value, 5.0));

            string mediaId = project.MediaBin.FirstOrDefault()?.Id ?? "";
            if (assetMap.TryGetValue(refId, out var aInfo))
            {
                var found = project.MediaBin.FirstOrDefault(m => string.Equals(m.FilePath, aInfo.Src, StringComparison.OrdinalIgnoreCase) || string.Equals(m.Name, aInfo.Name, StringComparison.OrdinalIgnoreCase));
                if (found == null)
                {
                    found = new MediaAsset
                    {
                        Name = aInfo.Name,
                        FilePath = string.IsNullOrWhiteSpace(aInfo.Src) ? null : aInfo.Src,
                        Kind = string.IsNullOrWhiteSpace(aInfo.Src) ? MediaKind.Video : MediaFormats.InferMediaKind(aInfo.Src),
                        Width = project.Timeline.Width,
                        Height = project.Timeline.Height,
                        Fps = project.Timeline.Fps,
                        DurationSeconds = dur
                    };
                    project.MediaBin.Add(found);
                }
                mediaId = found.Id;
            }

            track.Clips.Add(new TimelineClip
            {
                Name = name,
                AssetId = mediaId,
                TrackId = track.Id,
                StartSeconds = offset,
                SourceInSeconds = start,
                DurationSeconds = dur
            });
            cursor = Math.Max(cursor, offset + dur);
            count++;
        }
        return count;
    }

    public static string ExportOtio(ProjectDocument project)
    {
        double fps = Math.Max(1.0, project.Timeline.Fps);
        var mediaMap = project.MediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

        var otioTracks = new List<object>();
        foreach (var tr in project.Timeline.Tracks)
        {
            var children = new List<object>();
            double cursor = 0.0;
            foreach (var c in tr.Clips.OrderBy(x => x.StartSeconds))
            {
                if (c.StartSeconds > cursor + 0.001)
                {
                    children.Add(new
                    {
                        OTIO_SCHEMA = "Gap.1",
                        source_range = new
                        {
                            OTIO_SCHEMA = "TimeRange.1",
                            start_time = new { OTIO_SCHEMA = "RationalTime.1", value = 0.0, rate = fps },
                            duration = new { OTIO_SCHEMA = "RationalTime.1", value = (c.StartSeconds - cursor) * fps, rate = fps }
                        }
                    });
                }

                string targetUrl = mediaMap.TryGetValue(c.AssetId, out var a) && !string.IsNullOrWhiteSpace(a.FilePath)
                    ? a.FilePath
                    : c.AssetId;

                children.Add(new
                {
                    OTIO_SCHEMA = "Clip.2",
                    name = c.Name,
                    source_range = new
                    {
                        OTIO_SCHEMA = "TimeRange.1",
                        start_time = new { OTIO_SCHEMA = "RationalTime.1", value = c.SourceInSeconds * fps, rate = fps },
                        duration = new { OTIO_SCHEMA = "RationalTime.1", value = c.DurationSeconds * fps, rate = fps }
                    },
                    media_reference = new
                    {
                        OTIO_SCHEMA = "ExternalReference.1",
                        target_url = targetUrl
                    }
                });
                cursor = c.EndSeconds;
            }

            otioTracks.Add(new
            {
                OTIO_SCHEMA = "Track.1",
                name = tr.Name,
                kind = tr.Kind == TrackKind.Audio ? "Audio" : "Video",
                children
            });
        }

        var root = new
        {
            OTIO_SCHEMA = "Timeline.1",
            name = project.Name,
            global_start_time = new { OTIO_SCHEMA = "RationalTime.1", value = 0.0, rate = fps },
            tracks = new
            {
                OTIO_SCHEMA = "Stack.1",
                name = "tracks",
                children = otioTracks
            }
        };

        return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
    }

    public static int ImportOtio(ProjectDocument project, string otioJson)
    {
        using var doc = JsonDocument.Parse(otioJson);
        if (!doc.RootElement.TryGetProperty("tracks", out var stackEl) ||
            !stackEl.TryGetProperty("children", out var tracksEl))
            return 0;

        int count = 0;
        var vTrack = project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Video)
            ?? new TimelineTrack { Id = "track_v1", Name = "V1 OTIO", Kind = TrackKind.Video };
        if (!project.Timeline.Tracks.Contains(vTrack)) project.Timeline.Tracks.Add(vTrack);

        foreach (var trEl in tracksEl.EnumerateArray())
        {
            if (!trEl.TryGetProperty("children", out var childrenEl)) continue;
            string trKind = trEl.TryGetProperty("kind", out var kEl) ? kEl.GetString() ?? "Video" : "Video";
            var targetTrack = trKind.Equals("Audio", StringComparison.OrdinalIgnoreCase)
                ? (project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Audio) ?? vTrack)
                : vTrack;

            double cursor = 0.0;
            foreach (var item in childrenEl.EnumerateArray())
            {
                string schema = item.TryGetProperty("OTIO_SCHEMA", out var sc) ? sc.GetString() ?? "" : "";
                double dur = ReadOtioDurationSeconds(item, project.Timeline.Fps);
                double srcIn = ReadOtioStartSeconds(item, project.Timeline.Fps);

                if (schema.StartsWith("Gap", StringComparison.OrdinalIgnoreCase))
                {
                    cursor += dur;
                    continue;
                }

                if (schema.StartsWith("Clip", StringComparison.OrdinalIgnoreCase))
                {
                    string name = item.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "OTIO Clip" : "OTIO Clip";
                    string assetId = project.MediaBin.FirstOrDefault()?.Id ?? "";
                    if (item.TryGetProperty("media_reference", out var mr) &&
                        mr.TryGetProperty("target_url", out var urlEl) &&
                        urlEl.GetString() is { } targetUrl &&
                        !string.IsNullOrWhiteSpace(targetUrl))
                    {
                        var found = project.MediaBin.FirstOrDefault(m => string.Equals(m.FilePath, targetUrl, StringComparison.OrdinalIgnoreCase) || string.Equals(m.Id, targetUrl, StringComparison.OrdinalIgnoreCase));
                        if (found == null)
                        {
                            found = new MediaAsset
                            {
                                Name = Path.GetFileName(targetUrl),
                                FilePath = targetUrl,
                                Kind = MediaFormats.InferMediaKind(targetUrl),
                                Width = project.Timeline.Width,
                                Height = project.Timeline.Height,
                                Fps = project.Timeline.Fps,
                                DurationSeconds = Math.Max(dur, 5.0)
                            };
                            project.MediaBin.Add(found);
                        }
                        assetId = found.Id;
                    }

                    targetTrack.Clips.Add(new TimelineClip
                    {
                        Name = name,
                        AssetId = assetId,
                        TrackId = targetTrack.Id,
                        StartSeconds = cursor,
                        SourceInSeconds = srcIn,
                        DurationSeconds = Math.Max(0.1, dur)
                    });
                    cursor += Math.Max(0.1, dur);
                    count++;
                }
            }
        }
        return count;
    }

    public static string ExportSrt(ProjectDocument project)
    {
        var textClips = project.Timeline.Tracks
            .SelectMany(t => t.Clips)
            .Where(c => c.TextStyle != null && !string.IsNullOrWhiteSpace(c.TextStyle.Text))
            .OrderBy(c => c.StartSeconds)
            .ToList();

        var sb = new StringBuilder();
        for (int i = 0; i < textClips.Count; i++)
        {
            var c = textClips[i];
            sb.AppendLine((i + 1).ToString(CultureInfo.InvariantCulture));
            sb.Append(FormatSrtTime(c.StartSeconds)).Append(" --> ").AppendLine(FormatSrtTime(c.EndSeconds));
            sb.AppendLine(c.TextStyle!.Text);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static int ImportSrt(ProjectDocument project, string srtContent)
    {
        var textTrack = project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Text);
        if (textTrack == null)
        {
            textTrack = new TimelineTrack { Id = "track_t1", Name = "T1 Titres", Kind = TrackKind.Text };
            project.Timeline.Tracks.Insert(0, textTrack);
        }

        string[] blocks = Regex.Split(srtContent.Replace("\r\n", "\n").Trim(), @"\n\s*\n");
        var timeRx = new Regex(@"(\d{2}:\d{2}:\d{2}[,\.]\d{3})\s*-->\s*(\d{2}:\d{2}:\d{2}[,\.]\d{3})");
        int imported = 0;

        foreach (string block in blocks)
        {
            string[] lines = block.Split('\n');
            int timeLineIdx = -1;
            Match? match = null;
            for (int i = 0; i < lines.Length; i++)
            {
                var m = timeRx.Match(lines[i]);
                if (m.Success) { timeLineIdx = i; match = m; break; }
            }
            if (match == null || timeLineIdx + 1 >= lines.Length) continue;

            double start = ParseSrtTime(match.Groups[1].Value);
            double end = ParseSrtTime(match.Groups[2].Value);
            if (end <= start) continue;

            string text = string.Join("\n", lines.Skip(timeLineIdx + 1)).Trim();
            if (string.IsNullOrEmpty(text)) continue;

            var style = TextStyleSettings.CreatePreset("subtitle_clean");
            style.Text = text;
            var clip = new TimelineClip
            {
                Name = text.Length > 22 ? text[..22] + "..." : text,
                TrackId = textTrack.Id,
                StartSeconds = start,
                DurationSeconds = end - start,
                ColorHex = "#E89B3C",
                TextStyle = style
            };
            clip.Transform.PositionY = 340f;
            textTrack.Clips.Add(clip);
            imported++;
        }

        return imported;
    }

    private static string SanitizeReel(string? name)
    {
        string raw = new string((name ?? "CLIP001").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (raw.Length == 0) return "CLIP001";
        return raw.Length > 8 ? raw[..8] : raw;
    }

    private static double ParseFcpSeconds(string? expr, double fallback)
    {
        if (string.IsNullOrWhiteSpace(expr)) return fallback;
        string s = expr.Trim().TrimEnd('s');
        int slash = s.IndexOf('/');
        if (slash > 0 &&
            double.TryParse(s[..slash], NumberStyles.Float, CultureInfo.InvariantCulture, out double num) &&
            double.TryParse(s[(slash + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out double den) &&
            den > 0)
            return num / den;

        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;
    }

    private static double ReadOtioStartSeconds(JsonElement item, double fallbackFps)
    {
        if (!item.TryGetProperty("source_range", out var sr) || !sr.TryGetProperty("start_time", out var st))
            return 0.0;
        double val = st.TryGetProperty("value", out var v) ? v.GetDouble() : 0.0;
        double rate = st.TryGetProperty("rate", out var r) ? Math.Max(1.0, r.GetDouble()) : fallbackFps;
        return val / rate;
    }

    private static double ReadOtioDurationSeconds(JsonElement item, double fallbackFps)
    {
        if (!item.TryGetProperty("source_range", out var sr) || !sr.TryGetProperty("duration", out var d))
            return 5.0;
        double val = d.TryGetProperty("value", out var v) ? v.GetDouble() : 5.0 * fallbackFps;
        double rate = d.TryGetProperty("rate", out var r) ? Math.Max(1.0, r.GetDouble()) : fallbackFps;
        return val / rate;
    }

    private static string FormatSrtTime(double sec)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, sec));
        return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00},{ts.Milliseconds:000}";
    }

    private static double ParseSrtTime(string token)
    {
        string norm = token.Replace(',', '.');
        return TimeSpan.TryParse(norm, CultureInfo.InvariantCulture, out var ts) ? ts.TotalSeconds : 0.0;
    }

    public static string SanitizeImportedMediaPath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
        if (rawPath.Contains('\0')) return string.Empty;
        string trimmed = rawPath.Trim();
        // Block UNC / SMB remote share paths and HTTP(S) schemes to prevent SSRF / NTLM credential leaks
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }
        return trimmed;
    }
}
