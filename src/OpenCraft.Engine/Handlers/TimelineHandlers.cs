using OpenCraft.Core.Effects;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Engine.Commands;

namespace OpenCraft.Engine.Handlers;

internal static class TimelineHandlers
{
    public static void Register(CommandRegistry registry)
    {
        registry.Register(
            "timeline.add_track",
            "timeline",
            "Ajoute une piste Vidéo, Texte, Audio ou Ajustement à la timeline.",
            """{"type":"object","properties":{"name":{"type":"string"},"kind":{"type":"string","enum":["Video","Text","Audio","Adjustment"]}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var kind = Enum.TryParse<TrackKind>(args.GetString("kind"), true, out var k) ? k : TrackKind.Video;
                int sameKindCount = session.Project.Timeline.Tracks.Count(t => t.Kind == kind) + 1;
                string defaultName = kind switch
                {
                    TrackKind.Text => $"T{sameKindCount} Titres",
                    TrackKind.Audio => $"A{sameKindCount} Audio",
                    TrackKind.Adjustment => $"ADJ{sameKindCount} Réglage",
                    _ => $"V{sameKindCount} Vidéo"
                };
                string name = args.GetString("name") ?? defaultName;
                var track = new TimelineTrack { Name = name, Kind = kind };
                session.Project.Timeline.Tracks.Add(track);
                return CommandResult.Ok($"Piste '{name}' ajoutée ({session.Project.Timeline.Tracks.Count} pistes).", new { track.Id, track.Name, track.Kind });
            });

        registry.Register(
            "timeline.delete_track",
            "timeline",
            "Supprime une piste de la timeline par identifiant.",
            """{"type":"object","required":["trackId"],"properties":{"trackId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                if (session.Project.Timeline.Tracks.Count <= 1)
                    return CommandResult.Fail("Impossible de supprimer la dernière piste.");
                string? trackId = args.GetString("trackId");
                var track = session.Project.Timeline.Tracks.FirstOrDefault(t => t.Id == trackId);
                if (track == null) return CommandResult.Fail("Piste introuvable.");
                session.Project.Timeline.Tracks.Remove(track);
                if (track.Clips.Any(c => c.Id == session.Project.Timeline.SelectedClipId))
                    session.Project.Timeline.SelectedClipId = null;
                return CommandResult.Ok($"Piste '{track.Name}' supprimée.");
            });

        registry.Register(
            "timeline.add_sticker",
            "timeline",
            "Ajoute un sticker ou overlay vectoriel animé sur la timeline.",
            """{"type":"object","properties":{"kind":{"type":"string"},"imageStickerId":{"type":"string"},"imageFilePath":{"type":"string"},"trackId":{"type":"string"},"startSeconds":{"type":"number"},"durationSeconds":{"type":"number"},"label":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? imageId = args.GetString("imageStickerId");
                string? imagePath = args.GetString("imageFilePath");
                string? customLabel = args.GetString("label");
                StickerSettings settings;
                string displayName;

                if (!string.IsNullOrWhiteSpace(imageId) || !string.IsNullOrWhiteSpace(imagePath))
                {
                    displayName = !string.IsNullOrWhiteSpace(customLabel) ? customLabel : (imageId ?? "Sticker");
                    settings = StickerCatalog.CreateImageSticker(imageId ?? displayName, imagePath ?? string.Empty, displayName);
                }
                else
                {
                    if (!Enum.TryParse<StickerKind>(args.GetString("kind"), true, out var kind))
                        kind = StickerKind.SubscribeButton;
                    var item = StickerCatalog.Items.FirstOrDefault(i => i.Kind == kind) ?? StickerCatalog.Items[0];
                    settings = StickerCatalog.CreateDefault(kind);
                    if (!string.IsNullOrWhiteSpace(customLabel)) settings.Label = customLabel;
                    displayName = item.DisplayName;
                }

                string? trackId = args.GetString("trackId");
                var track = (!string.IsNullOrWhiteSpace(trackId)
                    ? session.Project.Timeline.Tracks.FirstOrDefault(t => t.Id == trackId)
                    : null)
                    ?? session.Project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Text)
                    ?? session.Project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Video);
                if (track == null)
                {
                    track = new TimelineTrack { Name = "T1 Titres", Kind = TrackKind.Text };
                    session.Project.Timeline.Tracks.Insert(0, track);
                }

                double start = args.GetDouble("startSeconds") ?? session.Project.Timeline.PlayheadSeconds;
                double dur = Math.Max(0.5, args.GetDouble("durationSeconds") ?? 3.5);
                var clip = new TimelineClip
                {
                    Name = $"Sticker : {displayName}",
                    TrackId = track.Id,
                    StartSeconds = Math.Max(0, start),
                    DurationSeconds = dur,
                    ColorHex = "#E11D48",
                    Sticker = settings
                };
                track.Clips.Add(clip);
                session.Project.Timeline.SelectedClipId = clip.Id;
                return CommandResult.Ok($"Sticker '{displayName}' placé à {start:F2}s.", new { clip.Id, kind = settings.Kind.ToString() });
            });

        registry.Register(
            "timeline.add_clip",
            "timeline",
            "Place un média sur une piste de la timeline.",
            """{"type":"object","required":["assetId"],"properties":{"assetId":{"type":"string"},"trackId":{"type":"string"},"startSeconds":{"type":"number"},"durationSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? assetId = args.GetString("assetId");
                var asset = session.Project.MediaBin.FirstOrDefault(m => m.Id == assetId);
                if (asset == null)
                    return CommandResult.Fail($"Média '{assetId}' introuvable.");

                string? trackId = args.GetString("trackId");
                var track = !string.IsNullOrWhiteSpace(trackId)
                    ? session.Project.Timeline.Tracks.FirstOrDefault(t => t.Id == trackId)
                    : session.Project.Timeline.Tracks.FirstOrDefault(t => t.Kind == (asset.Kind == MediaKind.Audio ? TrackKind.Audio : TrackKind.Video));

                if (track == null)
                    return CommandResult.Fail("Aucune piste cible compatible.");

                double start = args.GetDouble("startSeconds") ?? (track.Clips.Count > 0 ? track.Clips.Max(c => c.EndSeconds) : 0.0);
                double dur = Math.Max(0.1, args.GetDouble("durationSeconds") ?? asset.DurationSeconds);

                var clip = new TimelineClip
                {
                    AssetId = asset.Id,
                    Name = asset.Name,
                    TrackId = track.Id,
                    StartSeconds = Math.Max(0, start),
                    DurationSeconds = dur,
                    ColorHex = asset.Kind == MediaKind.Audio ? "#059669" : "#2F6FED"
                };

                track.Clips.Add(clip);
                session.Project.Timeline.SelectedClipId = clip.Id;
                return CommandResult.Ok($"Clip '{clip.Name}' ajouté à '{track.Name}'.", new { clip.Id, clip.StartSeconds, clip.DurationSeconds });
            });

        registry.Register(
            "timeline.split_clip",
            "timeline",
            "Coupe un clip en deux au temps spécifié (ou à la tête de lecture).",
            """{"type":"object","properties":{"clipId":{"type":"string"},"splitTimeSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out var track);
                if (clip == null || track == null)
                    return CommandResult.Fail("Clip introuvable pour la découpe.");

                double splitAt = args.GetDouble("splitTimeSeconds") ?? session.Project.Timeline.PlayheadSeconds;
                if (splitAt <= clip.StartSeconds + 0.05 || splitAt >= clip.EndSeconds - 0.05)
                    return CommandResult.Fail($"Le point de coupe ({splitAt:F2}s) doit être à l'intérieur du clip [{clip.StartSeconds:F2}s..{clip.EndSeconds:F2}s].");

                double leftDur = splitAt - clip.StartSeconds;
                double rightDur = clip.EndSeconds - splitAt;

                var rightClip = clip.Clone();
                rightClip.Id = Guid.NewGuid().ToString("N")[..8];
                rightClip.Name = $"{clip.Name} (2)";
                rightClip.StartSeconds = splitAt;
                rightClip.DurationSeconds = rightDur;
                rightClip.SourceInSeconds = clip.SourceInSeconds + leftDur * clip.Speed;
                rightClip.TransitionIn = new ClipTransition();

                clip.DurationSeconds = leftDur;
                clip.TransitionOut = new ClipTransition();

                track.Clips.Add(rightClip);
                session.Project.Timeline.SelectedClipId = rightClip.Id;
                return CommandResult.Ok($"Clip découpé à {splitAt:F2}s.", new { LeftClipId = clip.Id, RightClipId = rightClip.Id });
            });

        registry.Register(
            "timeline.trim_clip",
            "timeline",
            "Rogne le début ou la durée d'un clip.",
            """{"type":"object","required":["clipId"],"properties":{"clipId":{"type":"string"},"startSeconds":{"type":"number"},"durationSeconds":{"type":"number"},"sourceInSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = session.Project.Timeline.FindClip(args.GetString("clipId"), out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");

                double? newStart = args.GetDouble("startSeconds");
                double? newDur = args.GetDouble("durationSeconds");
                double? newSrcIn = args.GetDouble("sourceInSeconds");

                if (newStart.HasValue) clip.StartSeconds = Math.Max(0, newStart.Value);
                if (newDur.HasValue) clip.DurationSeconds = Math.Max(0.1, newDur.Value);
                if (newSrcIn.HasValue) clip.SourceInSeconds = Math.Max(0, newSrcIn.Value);

                return CommandResult.Ok($"Clip '{clip.Name}' rogné.", new { clip.Id, clip.StartSeconds, clip.DurationSeconds });
            });

        registry.Register(
            "timeline.move_clip",
            "timeline",
            "Déplace un clip dans le temps ou vers une autre piste.",
            """{"type":"object","required":["clipId","startSeconds"],"properties":{"clipId":{"type":"string"},"startSeconds":{"type":"number"},"targetTrackId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = session.Project.Timeline.FindClip(args.GetString("clipId"), out var oldTrack);
                if (clip == null || oldTrack == null) return CommandResult.Fail("Clip introuvable.");

                double start = Math.Max(0, args.GetDouble("startSeconds") ?? clip.StartSeconds);
                string? targetTrackId = args.GetString("targetTrackId");
                if (!string.IsNullOrWhiteSpace(targetTrackId) && targetTrackId != oldTrack.Id)
                {
                    var newTrack = session.Project.Timeline.Tracks.FirstOrDefault(t => t.Id == targetTrackId);
                    if (newTrack == null) return CommandResult.Fail($"Piste cible '{targetTrackId}' introuvable.");
                    oldTrack.Clips.Remove(clip);
                    clip.TrackId = newTrack.Id;
                    newTrack.Clips.Add(clip);
                }
                clip.StartSeconds = start;
                return CommandResult.Ok($"Clip déplacé à {start:F2}s.", new { clip.Id, clip.StartSeconds, clip.TrackId });
            });

        registry.Register(
            "timeline.delete_clip",
            "timeline",
            "Supprime un clip de la timeline.",
            """{"type":"object","required":["clipId"],"properties":{"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId");
                var clip = session.Project.Timeline.FindClip(clipId, out var track);
                if (clip == null || track == null) return CommandResult.Fail("Clip introuvable.");
                track.Clips.Remove(clip);
                if (session.Project.Timeline.SelectedClipId == clipId)
                    session.Project.Timeline.SelectedClipId = null;
                return CommandResult.Ok($"Clip '{clip.Name}' supprimé.");
            });

        registry.Register(
            "timeline.duplicate_clip",
            "timeline",
            "Duplique un clip immédiatement après sa fin sur la même piste.",
            """{"type":"object","properties":{"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out var track);
                if (clip == null || track == null) return CommandResult.Fail("Clip introuvable.");
                var dup = clip.Clone();
                dup.Id = Guid.NewGuid().ToString("N")[..8];
                dup.Name = $"{clip.Name} (copie)";
                dup.StartSeconds = clip.EndSeconds;
                track.Clips.Add(dup);
                session.Project.Timeline.SelectedClipId = dup.Id;
                return CommandResult.Ok($"Clip '{clip.Name}' dupliqué.", new { dup.Id, dup.StartSeconds });
            });

        registry.Register(
            "timeline.select_clip",
            "timeline",
            "Sélectionne un clip de la timeline.",
            """{"type":"object","properties":{"clipId":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                session.Project.Timeline.SelectedClipId = args.GetString("clipId");
                return CommandResult.Ok("Sélection mise à jour.", new { session.Project.Timeline.SelectedClipId });
            });

        registry.Register(
            "timeline.set_clip_transform",
            "timeline",
            "Modifie position, échelle, rotation, opacité, mode de fusion et vitesse d'un clip.",
            """{"type":"object","properties":{"clipId":{"type":"string"},"positionX":{"type":"number"},"positionY":{"type":"number"},"scaleX":{"type":"number"},"scaleY":{"type":"number"},"rotationDeg":{"type":"number"},"opacity":{"type":"number"},"blendMode":{"type":"string"},"speed":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");

                if (args.GetFloat("positionX") is { } px) clip.Transform.PositionX = px;
                if (args.GetFloat("positionY") is { } py) clip.Transform.PositionY = py;
                if (args.GetFloat("scaleX") is { } sx) clip.Transform.ScaleX = Math.Clamp(sx, 0.05f, 10f);
                if (args.GetFloat("scaleY") is { } sy) clip.Transform.ScaleY = Math.Clamp(sy, 0.05f, 10f);
                if (args.GetFloat("rotationDeg") is { } rot) clip.Transform.RotationDeg = rot;
                if (args.GetFloat("opacity") is { } op) clip.Transform.Opacity = Math.Clamp(op, 0f, 1f);
                if (args.GetDouble("speed") is { } sp) clip.Speed = Math.Clamp(sp, 0.1, 8.0);
                if (Enum.TryParse<BlendModeKind>(args.GetString("blendMode"), true, out var bm))
                    clip.Transform.BlendMode = bm;

                return CommandResult.Ok($"Transformation du clip '{clip.Name}' mise à jour.");
            });

        registry.Register(
            "timeline.set_transition",
            "timeline",
            "Applique une transition d'entrée ou de sortie sur un clip.",
            """{"type":"object","properties":{"clipId":{"type":"string"},"edge":{"type":"string","enum":["in","out"]},"type":{"type":"string"},"durationSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");

                var tType = Enum.TryParse<TransitionType>(args.GetString("type"), true, out var tt) ? tt : TransitionType.CrossDissolve;
                double dur = Math.Clamp(args.GetDouble("durationSeconds") ?? 0.5, 0.05, 10.0);
                string edge = (args.GetString("edge") ?? "in").ToLowerInvariant();

                if (edge == "out")
                    clip.TransitionOut = new ClipTransition(tType, dur);
                else
                    clip.TransitionIn = new ClipTransition(tType, dur);

                return CommandResult.Ok($"Transition {edge} définie ({tType}, {dur:F2}s).");
            });

        registry.Register(
            "timeline.seek",
            "timeline",
            "Déplace la tête de lecture à une position en secondes.",
            """{"type":"object","required":["timeSeconds"],"properties":{"timeSeconds":{"type":"number"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                double t = Math.Max(0, args.GetDouble("timeSeconds") ?? 0);
                session.Project.Timeline.PlayheadSeconds = t;
                return CommandResult.Ok($"Tête de lecture à {t:F3}s.", new { PlayheadSeconds = t });
            });

        registry.Register(
            "timeline.set_keyframe",
            "timeline",
            "Ajoute ou met à jour une image-clé de transformation sur un clip.",
            """{"type":"object","required":["property","timeSeconds","value"],"properties":{"clipId":{"type":"string"},"property":{"type":"string"},"timeSeconds":{"type":"number"},"value":{"type":"number"},"easing":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");

                string prop = args.GetString("property") ?? "opacity";
                double time = Math.Max(0, args.GetDouble("timeSeconds") ?? 0);
                float val = args.GetFloat("value") ?? 1f;
                var easing = Enum.TryParse<KeyframeEasing>(args.GetString("easing"), true, out var e) ? e : KeyframeEasing.EaseInOut;

                if (!clip.TransformKeyframes.TryGetValue(prop, out var track))
                {
                    track = new KeyframeTrack();
                    clip.TransformKeyframes[prop] = track;
                }
                track.Keyframes.RemoveAll(k => Math.Abs(k.TimeSeconds - time) < 0.01);
                track.Keyframes.Add(new Keyframe(time, val, easing));
                return CommandResult.Ok($"Keyframe '{prop}' ajoutée à {time:F2}s = {val:F2}.");
            });

        registry.Register(
            "timeline.add_text_clip",
            "timeline",
            "Ajoute un titre ou sous-titre animé sur la piste Texte.",
            """{"type":"object","properties":{"preset":{"type":"string"},"text":{"type":"string"},"trackId":{"type":"string"},"startSeconds":{"type":"number"},"durationSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? reqTrackId = args.GetString("trackId");
                var track = !string.IsNullOrWhiteSpace(reqTrackId)
                    ? session.Project.Timeline.Tracks.FirstOrDefault(t => t.Id == reqTrackId && t.Kind == TrackKind.Text)
                    : null;
                track ??= session.Project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Text);
                if (track == null)
                {
                    track = new TimelineTrack { Id = "track_t1", Name = "T1 Titres", Kind = TrackKind.Text };
                    session.Project.Timeline.Tracks.Add(track);
                }

                string preset = args.GetString("preset") ?? "cinema";
                var style = TextStyleSettings.CreatePreset(preset);
                if (args.GetString("text") is { } txt) style.Text = txt;

                double start = args.GetDouble("startSeconds") ?? session.Project.Timeline.PlayheadSeconds;
                double dur = Math.Clamp(args.GetDouble("durationSeconds") ?? 3.5, 0.3, 60.0);

                var clip = new TimelineClip
                {
                    Name = style.Text.Split('\n')[0],
                    TrackId = track.Id,
                    StartSeconds = Math.Max(0, start),
                    DurationSeconds = dur,
                    ColorHex = "#E89B3C",
                    TextStyle = style
                };
                track.Clips.Add(clip);
                session.Project.Timeline.SelectedClipId = clip.Id;
                return CommandResult.Ok($"Titre '{clip.Name}' ajouté.", new { clip.Id });
            });

        registry.Register(
            "timeline.set_text_style",
            "timeline",
            "Modifie police, taille, couleurs, contour, ombre, fond et animation d'un clip Texte.",
            """{"type":"object","properties":{"clipId":{"type":"string"},"text":{"type":"string"},"fontFamily":{"type":"string"},"fontSize":{"type":"number"},"bold":{"type":"boolean"},"italic":{"type":"boolean"},"fillColorHex":{"type":"string"},"gradientEndHex":{"type":"string"},"strokeColorHex":{"type":"string"},"strokeWidth":{"type":"number"},"shadowEnabled":{"type":"boolean"},"boxEnabled":{"type":"boolean"},"boxColorHex":{"type":"string"},"animation":{"type":"string"},"alignment":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");

                clip.TextStyle ??= new TextStyleSettings();
                var s = clip.TextStyle;
                if (args.GetString("text") is { } txt) { s.Text = txt; clip.Name = txt.Split('\n')[0]; }
                if (args.GetString("fontFamily") is { } ff) s.FontFamily = ff;
                if (args.GetFloat("fontSize") is { } fs) s.FontSize = Math.Clamp(fs, 10f, 320f);
                if (args.GetBool("bold") is { } b) s.Bold = b;
                if (args.GetBool("italic") is { } it) s.Italic = it;
                if (args.GetString("fillColorHex") is { } fc) s.FillColorHex = fc;
                if (args.GetString("gradientEndHex") is { } ge) s.GradientEndHex = string.IsNullOrWhiteSpace(ge) ? null : ge;
                if (args.GetString("strokeColorHex") is { } sc) s.StrokeColorHex = sc;
                if (args.GetFloat("strokeWidth") is { } sw) s.StrokeWidth = Math.Clamp(sw, 0f, 30f);
                if (args.GetBool("shadowEnabled") is { } sh) s.ShadowEnabled = sh;
                if (args.GetBool("boxEnabled") is { } bx) s.BoxEnabled = bx;
                if (args.GetString("boxColorHex") is { } bc) s.BoxColorHex = bc;
                if (Enum.TryParse<TextAnimationKind>(args.GetString("animation"), true, out var anim)) s.Animation = anim;
                if (Enum.TryParse<TextAlignKind>(args.GetString("alignment"), true, out var align)) s.Alignment = align;

                return CommandResult.Ok($"Style texte mis à jour sur '{clip.Name}'.");
            });

        registry.Register(
            "timeline.set_motion_preset",
            "timeline",
            "Applique une animation automatique (KenBurns, Pan, Shake, Pulse) sur un clip.",
            """{"type":"object","required":["preset"],"properties":{"clipId":{"type":"string"},"preset":{"type":"string"},"intensity":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");
                if (Enum.TryParse<MotionPreset>(args.GetString("preset"), true, out var mp))
                    clip.MotionPreset = mp;
                if (args.GetFloat("intensity") is { } inten)
                    clip.MotionIntensity = Math.Clamp(inten, 0f, 2f);
                return CommandResult.Ok($"Animation '{clip.MotionPreset}' appliquée.");
            });

        registry.Register(
            "timeline.set_aspect_ratio",
            "timeline",
            "Change le format d'image du projet (16:9, 9:16, 1:1, 4:5, 21:9, 4K UHD).",
            """{"type":"object","required":["preset"],"properties":{"preset":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                if (!Enum.TryParse<AspectRatioPreset>(args.GetString("preset"), true, out var preset))
                    return CommandResult.Fail("Format invalide.");
                var (w, h, label) = MediaFormats.GetResolution(preset);
                session.Project.Timeline.AspectRatio = preset;
                session.Project.Timeline.Width = w;
                session.Project.Timeline.Height = h;
                session.Project.ExportSettings.Width = w;
                session.Project.ExportSettings.Height = h;
                return CommandResult.Ok($"Format défini : {label} ({w}×{h}).");
            });

        registry.Register(
            "timeline.set_preview_quality",
            "timeline",
            "Change la qualité d'aperçu temps réel (Quarter, Half, Full) pour fluidifier les montages 4K.",
            """{"type":"object","required":["quality"],"properties":{"quality":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                if (!Enum.TryParse<PreviewQuality>(args.GetString("quality"), true, out var q))
                    return CommandResult.Fail("Qualité invalide.");
                session.Project.Timeline.PreviewQuality = q;
                return CommandResult.Ok($"Qualité aperçu : {q}.");
            });

        registry.Register(
            "timeline.set_audio_props",
            "timeline",
            "Règle le volume, le fondu d'entrée/sortie et le mode muet d'un clip.",
            """{"type":"object","properties":{"clipId":{"type":"string"},"volume":{"type":"number"},"fadeInSec":{"type":"number"},"fadeOutSec":{"type":"number"},"muted":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");

                if (args.GetFloat("volume") is { } vol) clip.Volume = Math.Clamp(vol, 0f, 2f);
                if (args.GetFloat("pan") is { } pan) clip.AudioPan = Math.Clamp(pan, -1f, 1f);
                if (args.GetDouble("fadeInSec") is { } fi) clip.AudioFadeInSec = Math.Clamp(fi, 0, 10);
                if (args.GetDouble("fadeOutSec") is { } fo) clip.AudioFadeOutSec = Math.Clamp(fo, 0, 10);
                if (args.GetBool("muted") is { } m) clip.Muted = m;
                return CommandResult.Ok($"Audio du clip '{clip.Name}' mis à jour.");
            });

        registry.Register(
            "timeline.add_marker",
            "timeline",
            "Ajoute un marqueur coloré DaVinci à la position de la tête de lecture.",
            """{"type":"object","properties":{"timeSeconds":{"type":"number"},"label":{"type":"string"},"colorHex":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                double t = Math.Max(0, args.GetDouble("timeSeconds") ?? session.Project.Timeline.PlayheadSeconds);
                string label = args.GetString("label") ?? $"M{session.Project.Timeline.Markers.Count + 1}";
                string color = args.GetString("colorHex") ?? "#00D1E0";
                var marker = new TimelineMarker { TimeSeconds = t, Label = label, ColorHex = color };
                session.Project.Timeline.Markers.Add(marker);
                session.Project.Timeline.Markers.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
                return CommandResult.Ok($"Marqueur '{label}' posé à {t:F2}s.", new { marker.Id, marker.TimeSeconds, marker.Label });
            });

        registry.Register(
            "timeline.delete_marker",
            "timeline",
            "Supprime un marqueur de la timeline par ID (ou le marqueur le plus proche de la tête de lecture).",
            """{"type":"object","properties":{"markerId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? id = args.GetString("markerId");
                var markers = session.Project.Timeline.Markers;
                if (markers.Count == 0) return CommandResult.Fail("Aucun marqueur.");
                TimelineMarker? target = !string.IsNullOrWhiteSpace(id)
                    ? markers.FirstOrDefault(m => m.Id == id)
                    : markers.OrderBy(m => Math.Abs(m.TimeSeconds - session.Project.Timeline.PlayheadSeconds)).FirstOrDefault();
                if (target == null) return CommandResult.Fail("Marqueur introuvable.");
                markers.Remove(target);
                return CommandResult.Ok($"Marqueur '{target.Label}' supprimé.");
            });

        registry.Register(
            "timeline.ripple_delete_clip",
            "timeline",
            "Suppression propagée (Ripple Delete) : efface le clip et comble automatiquement l'espace sur la piste.",
            """{"type":"object","properties":{"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out var track);
                if (clip == null || track == null) return CommandResult.Fail("Clip introuvable.");
                double shift = clip.DurationSeconds;
                double removedStart = clip.StartSeconds;
                track.Clips.Remove(clip);
                foreach (var downstream in track.Clips.Where(c => c.StartSeconds >= removedStart))
                    downstream.StartSeconds = Math.Max(0, downstream.StartSeconds - shift);
                if (session.Project.Timeline.SelectedClipId == clip.Id)
                    session.Project.Timeline.SelectedClipId = null;
                return CommandResult.Ok($"Suppression propagée effectuée (-{shift:F2}s).");
            });

        registry.Register(
            "timeline.freeze_frame",
            "timeline",
            "Crée un arrêt sur image (Freeze Frame) à la tête de lecture sur le clip sélectionné.",
            """{"type":"object","properties":{"clipId":{"type":"string"},"freezeDurationSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out var track);
                if (clip == null || track == null) return CommandResult.Fail("Clip introuvable.");
                double freezeDur = Math.Clamp(args.GetDouble("freezeDurationSeconds") ?? 2.0, 0.2, 30.0);
                double at = Math.Clamp(session.Project.Timeline.PlayheadSeconds, clip.StartSeconds, clip.EndSeconds);
                double localT = at - clip.StartSeconds;
                double frozenSrcTime = clip.EvaluateSourceTime(localT, 0);

                // Shift downstream clips to make room for freeze frame
                foreach (var c in track.Clips.Where(c => c.Id != clip.Id && c.StartSeconds >= at))
                    c.StartSeconds += freezeDur;

                var freezeClip = clip.Clone();
                freezeClip.Id = Guid.NewGuid().ToString("N")[..8];
                freezeClip.Name = $"{clip.Name} [Arrêt]";
                freezeClip.StartSeconds = at;
                freezeClip.DurationSeconds = freezeDur;
                freezeClip.SourceInSeconds = frozenSrcTime;
                freezeClip.IsFrozen = true;
                freezeClip.Speed = 1.0;
                freezeClip.ColorHex = "#0EA5E9";
                freezeClip.TransitionIn = new ClipTransition();
                freezeClip.TransitionOut = new ClipTransition();

                if (at > clip.StartSeconds + 0.05 && at < clip.EndSeconds - 0.05)
                {
                    double rightDur = clip.EndSeconds - at;
                    var rightClip = clip.Clone();
                    rightClip.Id = Guid.NewGuid().ToString("N")[..8];
                    rightClip.StartSeconds = at + freezeDur;
                    rightClip.DurationSeconds = rightDur;
                    rightClip.SourceInSeconds = frozenSrcTime;
                    clip.DurationSeconds = at - clip.StartSeconds;
                    track.Clips.Add(rightClip);
                }
                else
                {
                    freezeClip.StartSeconds = clip.EndSeconds;
                }

                track.Clips.Add(freezeClip);
                session.Project.Timeline.SelectedClipId = freezeClip.Id;
                return CommandResult.Ok($"Arrêt sur image ({freezeDur:F1}s) inséré.", new { freezeClip.Id });
            });

        registry.Register(
            "timeline.toggle_reverse",
            "timeline",
            "Inverse le sens de lecture d'un clip (lecture arrière).",
            """{"type":"object","properties":{"clipId":{"type":"string"},"reversed":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");
                clip.Reversed = args.GetBool("reversed") ?? !clip.Reversed;
                return CommandResult.Ok(clip.Reversed ? $"Lecture inversée activée sur '{clip.Name}'." : $"Lecture normale rétablie sur '{clip.Name}'.");
            });

        registry.Register(
            "timeline.set_speed_ramp",
            "timeline",
            "Applique une courbe de variation de vitesse (Speed Ramp : Constant, Montage, HeroMoment, BulletTime, FlashIn, FlashOut, JumpCut).",
            """{"type":"object","required":["preset"],"properties":{"clipId":{"type":"string"},"preset":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
                var clip = session.Project.Timeline.FindClip(clipId, out _);
                if (clip == null) return CommandResult.Fail("Clip introuvable.");
                if (!Enum.TryParse<SpeedRampPreset>(args.GetString("preset"), true, out var sr))
                    return CommandResult.Fail("Courbe de vitesse invalide.");
                clip.SpeedRamp = sr;
                return CommandResult.Ok($"Speed Ramp '{sr}' appliqué sur '{clip.Name}'.");
            });

        registry.Register(
            "timeline.set_track_mixer",
            "timeline",
            "Règle le volume, le panoramique, le muet et le solo d'une piste ou du Master.",
            """{"type":"object","properties":{"trackId":{"type":"string"},"volume":{"type":"number"},"pan":{"type":"number"},"muted":{"type":"boolean"},"solo":{"type":"boolean"},"masterVolume":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                if (args.GetFloat("masterVolume") is { } mv)
                    session.Project.Timeline.MasterVolume = Math.Clamp(mv, 0f, 2f);

                string? trackId = args.GetString("trackId");
                if (!string.IsNullOrWhiteSpace(trackId))
                {
                    var track = session.Project.Timeline.Tracks.FirstOrDefault(t => t.Id == trackId);
                    if (track == null) return CommandResult.Fail("Piste introuvable.");
                    if (args.GetFloat("volume") is { } tv) track.Volume = Math.Clamp(tv, 0f, 2f);
                    if (args.GetFloat("pan") is { } tp) track.Pan = Math.Clamp(tp, -1f, 1f);
                    if (args.GetBool("muted") is { } tm) track.Muted = tm;
                    if (args.GetBool("solo") is { } ts) track.Solo = ts;
                    return CommandResult.Ok($"Mixeur piste '{track.Name}' mis à jour.");
                }
                return CommandResult.Ok("Mixeur Master mis à jour.");
            });
    }
}
