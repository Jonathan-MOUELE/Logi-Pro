using System.Text.Json;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Timeline;
using OpenCraft.Engine.Commands;

namespace OpenCraft.Engine.Handlers;

internal static class ColorAndEffectHandlers
{
    public static void Register(CommandRegistry registry)
    {
        registry.Register(
            "color.set_primary",
            "color",
            "Règle les paramètres colorimétriques primaires (exposition, contraste, pivot, température, teinte, saturation, vibrance, hautes lumières, ombres, blancs, noirs, vignette, grain, halation).",
            """{"type":"object","properties":{"target":{"type":"string","enum":["clip","master","photo"]},"clipId":{"type":"string"},"exposure":{"type":"number"},"contrast":{"type":"number"},"pivot":{"type":"number"},"temperature":{"type":"number"},"tint":{"type":"number"},"highlights":{"type":"number"},"shadows":{"type":"number"},"whites":{"type":"number"},"blacks":{"type":"number"},"saturation":{"type":"number"},"vibrance":{"type":"number"},"vignetteAmount":{"type":"number"},"vignetteFeather":{"type":"number"},"filmGrainAmount":{"type":"number"},"sharpenAmount":{"type":"number"},"halationAmount":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");

                if (args.GetFloat("exposure") is { } exp) grade.Exposure = Math.Clamp(exp, -5f, 5f);
                if (args.GetFloat("contrast") is { } con) grade.Contrast = Math.Clamp(con, -1f, 1f);
                if (args.GetFloat("pivot") is { } piv) grade.Pivot = Math.Clamp(piv, 0.05f, 0.95f);
                if (args.GetFloat("temperature") is { } tmp) grade.Temperature = Math.Clamp(tmp, -100f, 100f);
                if (args.GetFloat("tint") is { } tnt) grade.Tint = Math.Clamp(tnt, -100f, 100f);
                if (args.GetFloat("highlights") is { } hi) grade.Highlights = Math.Clamp(hi, -1f, 1f);
                if (args.GetFloat("shadows") is { } sh) grade.Shadows = Math.Clamp(sh, -1f, 1f);
                if (args.GetFloat("whites") is { } wh) grade.Whites = Math.Clamp(wh, -1f, 1f);
                if (args.GetFloat("blacks") is { } bl) grade.Blacks = Math.Clamp(bl, -1f, 1f);
                if (args.GetFloat("saturation") is { } sat) grade.Saturation = Math.Clamp(sat, 0f, 2.5f);
                if (args.GetFloat("vibrance") is { } vib) grade.Vibrance = Math.Clamp(vib, -1f, 1f);
                if (args.GetFloat("vignetteAmount") is { } vig) grade.VignetteAmount = Math.Clamp(vig, -1f, 1f);
                if (args.GetFloat("vignetteFeather") is { } vigF) grade.VignetteFeather = Math.Clamp(vigF, 0.05f, 1f);
                if (args.GetFloat("filmGrainAmount") is { } gr) grade.FilmGrainAmount = Math.Clamp(gr, 0f, 1f);
                if (args.GetFloat("sharpenAmount") is { } shp) grade.SharpenAmount = Math.Clamp(shp, 0f, 2f);
                if (args.GetFloat("halationAmount") is { } hal) grade.HalationAmount = Math.Clamp(hal, 0f, 2f);

                return CommandResult.Ok($"Réglages primaires appliqués sur {label}.");
            });

        registry.Register(
            "color.set_wheel",
            "color",
            "Règle une roue chromatique DaVinci (lift, gamma, gain ou offset).",
            """{"type":"object","required":["wheel"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"wheel":{"type":"string","enum":["lift","gamma","gain","offset"]},"r":{"type":"number"},"g":{"type":"number"},"b":{"type":"number"},"master":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");

                string wheelName = (args.GetString("wheel") ?? "lift").ToLowerInvariant();
                var wheel = wheelName switch
                {
                    "lift" => grade.Lift,
                    "gamma" => grade.Gamma,
                    "gain" => grade.Gain,
                    "offset" => grade.Offset,
                    _ => null
                };
                if (wheel == null) return CommandResult.Fail($"Roue inconnue '{wheelName}'.");

                if (args.GetFloat("r") is { } r) wheel.R = r;
                if (args.GetFloat("g") is { } g) wheel.G = g;
                if (args.GetFloat("b") is { } b) wheel.B = b;
                if (args.GetFloat("master") is { } m) wheel.Master = m;

                return CommandResult.Ok($"Roue '{wheelName}' mise à jour sur {label}.");
            });

        registry.Register(
            "color.set_curve",
            "color",
            "Définit les points d'une courbe tonale (luma, red, green, blue).",
            """{"type":"object","required":["channel","points"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"channel":{"type":"string","enum":["luma","red","green","blue"]},"points":{"type":"array","items":{"type":"object","properties":{"x":{"type":"number"},"y":{"type":"number"}}}}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");

                string ch = (args.GetString("channel") ?? "luma").ToLowerInvariant();
                var channel = ch switch
                {
                    "luma" => grade.ToneCurves.Luma,
                    "red" => grade.ToneCurves.Red,
                    "green" => grade.ToneCurves.Green,
                    "blue" => grade.ToneCurves.Blue,
                    _ => null
                };
                if (channel == null) return CommandResult.Fail($"Canal courbe inconnu '{ch}'.");

                if (args is { ValueKind: JsonValueKind.Object } obj &&
                    obj.TryGetProperty("points", out var ptsEl) &&
                    ptsEl.ValueKind == JsonValueKind.Array)
                {
                    var list = new List<CurvePoint>();
                    foreach (var p in ptsEl.EnumerateArray())
                    {
                        float x = p.TryGetProperty("x", out var xp) ? (float)xp.GetDouble() : 0f;
                        float y = p.TryGetProperty("y", out var yp) ? (float)yp.GetDouble() : 0f;
                        list.Add(new CurvePoint(x, y));
                    }
                    if (list.Count >= 2)
                        channel.Points = list.OrderBy(pt => pt.X).ToList();
                }

                return CommandResult.Ok($"Courbe '{ch}' mise à jour sur {label}.");
            });

        registry.Register(
            "color.set_hsl",
            "color",
            "Ajuste teinte, saturation et luminance sur une des 6 bandes HSL (Reds, Yellows, Greens, Cyans, Blues, Magentas).",
            """{"type":"object","required":["band"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"band":{"type":"string"},"hueShiftDeg":{"type":"number"},"saturation":{"type":"number"},"luminance":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");

                if (!Enum.TryParse<HslColorBand>(args.GetString("band"), true, out var band))
                    return CommandResult.Fail("Bande HSL invalide.");

                var adj = grade.HslBands[(int)band];
                if (args.GetFloat("hueShiftDeg") is { } h) adj.HueShiftDeg = Math.Clamp(h, -180f, 180f);
                if (args.GetFloat("saturation") is { } s) adj.Saturation = Math.Clamp(s, -1f, 1f);
                if (args.GetFloat("luminance") is { } l) adj.Luminance = Math.Clamp(l, -1f, 1f);

                return CommandResult.Ok($"Bande HSL '{band}' ajustée sur {label}.");
            });

        registry.Register(
            "color.set_lut",
            "color",
            "Applique une LUT 3D intégrée (ex: builtin:kodak_2383) ou un fichier .cube.",
            """{"type":"object","properties":{"target":{"type":"string"},"clipId":{"type":"string"},"lutId":{"type":"string"},"intensity":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");

                string? lutId = args.GetString("lutId");
                if (!string.IsNullOrWhiteSpace(lutId))
                {
                    // Validate LUT exists / parses cleanly
                    BuiltInLuts.Resolve(lutId);
                    if (!lutId.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) &&
                        !session.Project.CustomLutPaths.Contains(lutId, StringComparer.OrdinalIgnoreCase))
                    {
                        session.Project.CustomLutPaths.Add(lutId);
                    }
                    grade.LutId = lutId;
                }
                else if (args is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("lutId", out var lp) && lp.ValueKind == JsonValueKind.Null)
                {
                    grade.LutId = null;
                }
                else if (string.IsNullOrEmpty(lutId))
                {
                    grade.LutId = null;
                }

                if (args.GetFloat("intensity") is { } intensity)
                    grade.LutIntensity = Math.Clamp(intensity, 0f, 1f);

                return CommandResult.Ok($"LUT '{grade.LutId ?? "Aucune"}' appliquée sur {label}.");
            });

        registry.Register(
            "color.toggle_bypass",
            "color",
            "Active ou désactive (bypass A/B) l'étalonnage sur la cible.",
            """{"type":"object","properties":{"target":{"type":"string"},"clipId":{"type":"string"},"enabled":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");

                grade.Enabled = args.GetBool("enabled") ?? !grade.Enabled;
                return CommandResult.Ok($"Étalonnage {(grade.Enabled ? "activé" : "bypassé")} sur {label}.");
            });

        registry.Register(
            "color.reset",
            "color",
            "Réinitialise entièrement la colorimétrie de la cible.",
            """{"type":"object","properties":{"target":{"type":"string"},"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible colorimétrique introuvable.");
                grade.Reset();
                return CommandResult.Ok($"Colorimétrie réinitialisée sur {label}.");
            });

        registry.Register(
            "color.copy_grade",
            "color",
            "Copie l'étalonnage d'un clip source vers un clip destination.",
            """{"type":"object","required":["sourceClipId","targetClipId"],"properties":{"sourceClipId":{"type":"string"},"targetClipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var src = session.Project.Timeline.FindClip(args.GetString("sourceClipId"), out _);
                var dst = session.Project.Timeline.FindClip(args.GetString("targetClipId"), out _);
                if (src == null || dst == null) return CommandResult.Fail("Clip source ou destination introuvable.");
                dst.ColorGrade = src.ColorGrade.Clone();
                return CommandResult.Ok($"Étalonnage copié de '{src.Name}' vers '{dst.Name}'.");
            });

        // Effects commands
        registry.Register(
            "effect.add",
            "effect",
            "Ajoute un effet GPU (GaussianBlur, ChromaticAberration, HalationGlow, FilmGrain, Vignette, UnsharpMask, GlitchRgbSplit, LensDistortion, TiltShift, Pixelate, ColorInvert, Duotone).",
            """{"type":"object","required":["effectType"],"properties":{"target":{"type":"string","enum":["clip","photo"]},"clipId":{"type":"string"},"effectType":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out string label);
                if (list == null) return CommandResult.Fail("Cible d'effets introuvable.");

                if (!Enum.TryParse<EffectType>(args.GetString("effectType"), true, out var fxType))
                    return CommandResult.Fail("Type d'effet inconnu.");

                var node = EffectNode.CreateDefault(fxType);
                list.Add(node);
                return CommandResult.Ok($"Effet '{node.Name}' ajouté à {label}.", new { node.Id, node.Type, node.Name });
            });

        registry.Register(
            "effect.remove",
            "effect",
            "Supprime un effet de la pile par ID.",
            """{"type":"object","required":["effectId"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"effectId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out _);
                if (list == null) return CommandResult.Fail("Cible d'effets introuvable.");
                string? id = args.GetString("effectId");
                int removed = list.RemoveAll(e => e.Id == id);
                return removed > 0 ? CommandResult.Ok("Effet supprimé.") : CommandResult.Fail("Effet introuvable.");
            });

        registry.Register(
            "effect.set_param",
            "effect",
            "Modifie un paramètre d'effet.",
            """{"type":"object","required":["effectId","param","value"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"effectId":{"type":"string"},"param":{"type":"string"},"value":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out _);
                var fx = list?.FirstOrDefault(e => e.Id == args.GetString("effectId"));
                if (fx == null) return CommandResult.Fail("Effet introuvable.");
                string? param = args.GetString("param");
                float? val = args.GetFloat("value");
                if (string.IsNullOrWhiteSpace(param) || !val.HasValue)
                    return CommandResult.Fail("Paramètre ou valeur manquant.");
                fx.Parameters[param] = val.Value;
                return CommandResult.Ok($"Effet '{fx.Name}' : {param} = {val.Value:F3}.");
            });

        registry.Register(
            "effect.toggle",
            "effect",
            "Active ou désactive un effet.",
            """{"type":"object","required":["effectId"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"effectId":{"type":"string"},"enabled":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out _);
                var fx = list?.FirstOrDefault(e => e.Id == args.GetString("effectId"));
                if (fx == null) return CommandResult.Fail("Effet introuvable.");
                fx.Enabled = args.GetBool("enabled") ?? !fx.Enabled;
                return CommandResult.Ok($"Effet '{fx.Name}' {(fx.Enabled ? "activé" : "désactivé")}.");
            });

        registry.Register(
            "effect.reorder",
            "effect",
            "Déplace un effet dans la pile (delta -1 pour monter, +1 pour descendre).",
            """{"type":"object","required":["effectId","delta"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"effectId":{"type":"string"},"delta":{"type":"integer"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out _);
                if (list == null) return CommandResult.Fail("Cible introuvable.");
                string? id = args.GetString("effectId");
                int idx = list.FindIndex(e => e.Id == id);
                if (idx < 0) return CommandResult.Fail("Effet introuvable.");
                int delta = args.GetInt("delta") ?? 0;
                int newIdx = Math.Clamp(idx + delta, 0, list.Count - 1);
                if (newIdx != idx)
                {
                    var item = list[idx];
                    list.RemoveAt(idx);
                    list.Insert(newIdx, item);
                }
                return CommandResult.Ok("Ordre des effets mis à jour.");
            });

        registry.Register(
            "effect.set_keyframe",
            "effect",
            "Ajoute une image-clé sur un paramètre d'effet.",
            """{"type":"object","required":["effectId","param","timeSeconds","value"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"effectId":{"type":"string"},"param":{"type":"string"},"timeSeconds":{"type":"number"},"value":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out _);
                var fx = list?.FirstOrDefault(e => e.Id == args.GetString("effectId"));
                if (fx == null) return CommandResult.Fail("Effet introuvable.");
                string param = args.GetString("param") ?? "amount";
                double time = Math.Max(0, args.GetDouble("timeSeconds") ?? session.Project.Timeline.PlayheadSeconds);
                float val = args.GetFloat("value") ?? 1f;

                if (!fx.Keyframes.TryGetValue(param, out var track))
                {
                    track = new KeyframeTrack();
                    fx.Keyframes[param] = track;
                }
                track.Keyframes.RemoveAll(k => Math.Abs(k.TimeSeconds - time) < 0.01);
                track.Keyframes.Add(new Keyframe(time, val, KeyframeEasing.EaseInOut));
                return CommandResult.Ok($"Keyframe effet ajoutée ({param} @ {time:F2}s = {val:F2}).");
            });

        registry.Register(
            "effect.reset_node",
            "effect",
            "Réinitialise les paramètres d'un effet à leurs valeurs par défaut.",
            """{"type":"object","required":["effectId"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"effectId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out _);
                var fx = list?.FirstOrDefault(e => e.Id == args.GetString("effectId"));
                if (fx == null) return CommandResult.Fail("Effet introuvable.");
                var fresh = EffectNode.CreateDefault(fx.Type);
                fx.Parameters = fresh.Parameters;
                fx.Keyframes.Clear();
                return CommandResult.Ok($"Effet '{fx.Name}' réinitialisé.");
            });

        registry.Register(
            "effect.clear_all",
            "effect",
            "Supprime et réinitialise tous les effets sur la cible.",
            """{"type":"object","properties":{"target":{"type":"string"},"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var list = ResolveEffectsTarget(session, args, out string label);
                if (list == null) return CommandResult.Fail("Cible introuvable.");
                list.Clear();
                return CommandResult.Ok($"Tous les effets supprimés sur {label}.");
            });

        // --- V9 Stackable Pro Filters (multiple filters per clip / track / adjustment) ---
        registry.Register(
            "filter.add",
            "color",
            "Ajoute un filtre pro empilable sur le clip (ou active/désactive s'il est déjà présent sauf allowDuplicate=true).",
            """{"type":"object","required":["filterId"],"properties":{"clipId":{"type":"string"},"filterId":{"type":"string"},"intensity":{"type":"number"},"allowDuplicate":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = ResolveClipOrFallback(session, args.GetString("clipId"));
                if (clip == null) return CommandResult.Fail("Ajoutez d'abord un clip sur la timeline.");
                string fid = args.GetString("filterId") ?? "";
                var preset = ProFilterCatalog.FindById(fid);
                if (preset == null) return CommandResult.Fail($"Filtre '{fid}' introuvable.");
                bool allowDup = args.GetBool("allowDuplicate") ?? false;
                var existing = clip.Filters.FirstOrDefault(f => f.FilterId.Equals(preset.Id, StringComparison.OrdinalIgnoreCase));
                if (existing != null && !allowDup)
                {
                    existing.Enabled = !existing.Enabled;
                    return CommandResult.Ok($"Filtre '{preset.Name}' {(existing.Enabled ? "activé" : "désactivé")}.");
                }
                var node = new ClipFilterNode
                {
                    FilterId = preset.Id,
                    DisplayName = preset.Name,
                    Enabled = true,
                    Intensity = Math.Clamp(args.GetFloat("intensity") ?? 0.85f, 0f, 1f)
                };
                clip.Filters.Add(node);
                return CommandResult.Ok($"Filtre '{preset.Name}' ajouté sur '{clip.Name}'.", new { node.Id });
            });

        registry.Register(
            "filter.toggle",
            "color",
            "Active ou désactive un filtre dans la pile d'un clip.",
            """{"type":"object","required":["nodeId"],"properties":{"clipId":{"type":"string"},"nodeId":{"type":"string"},"enabled":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = ResolveClipOrFallback(session, args.GetString("clipId"));
                var f = clip?.Filters.FirstOrDefault(x => x.Id == args.GetString("nodeId"));
                if (f == null) return CommandResult.Fail("Filtre introuvable.");
                f.Enabled = args.GetBool("enabled") ?? !f.Enabled;
                return CommandResult.Ok($"Filtre '{f.DisplayName}' {(f.Enabled ? "activé" : "désactivé")}.");
            });

        registry.Register(
            "filter.set_intensity",
            "color",
            "Règle l'intensité (0..1) d'un filtre empilé.",
            """{"type":"object","required":["nodeId","intensity"],"properties":{"clipId":{"type":"string"},"nodeId":{"type":"string"},"intensity":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = ResolveClipOrFallback(session, args.GetString("clipId"));
                var f = clip?.Filters.FirstOrDefault(x => x.Id == args.GetString("nodeId"));
                if (f == null) return CommandResult.Fail("Filtre introuvable.");
                f.Intensity = Math.Clamp(args.GetFloat("intensity") ?? 0.85f, 0f, 1f);
                return CommandResult.Ok($"Intensité '{f.DisplayName}' : {f.Intensity:P0}.");
            });

        registry.Register(
            "filter.remove",
            "color",
            "Supprime un filtre de la pile d'un clip.",
            """{"type":"object","required":["nodeId"],"properties":{"clipId":{"type":"string"},"nodeId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = ResolveClipOrFallback(session, args.GetString("clipId"));
                if (clip == null) return CommandResult.Fail("Clip introuvable.");
                clip.Filters.RemoveAll(x => x.Id == args.GetString("nodeId"));
                return CommandResult.Ok("Filtre supprimé.");
            });

        registry.Register(
            "filter.clear_all",
            "color",
            "Réinitialise tous les filtres empilés sur le clip.",
            """{"type":"object","properties":{"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var clip = ResolveClipOrFallback(session, args.GetString("clipId"));
                if (clip == null) return CommandResult.Fail("Clip introuvable.");
                clip.Filters.Clear();
                return CommandResult.Ok($"Tous les filtres effacés sur '{clip.Name}'.");
            });

        registry.Register(
            "filter.apply_to_track",
            "color",
            "Applique un filtre pro à tous les clips vidéo de la timeline (multi-endroits).",
            """{"type":"object","required":["filterId"],"properties":{"filterId":{"type":"string"},"intensity":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string fid = args.GetString("filterId") ?? "";
                var preset = ProFilterCatalog.FindById(fid);
                if (preset == null) return CommandResult.Fail($"Filtre '{fid}' introuvable.");
                float intensity = Math.Clamp(args.GetFloat("intensity") ?? 0.85f, 0f, 1f);
                int count = 0;
                foreach (var tr in session.Project.Timeline.Tracks.Where(t => t.Kind is TrackKind.Video or TrackKind.Adjustment))
                {
                    foreach (var c in tr.Clips)
                    {
                        var existing = c.Filters.FirstOrDefault(x => x.FilterId == preset.Id);
                        if (existing != null) { existing.Enabled = true; existing.Intensity = intensity; }
                        else c.Filters.Add(new ClipFilterNode { FilterId = preset.Id, DisplayName = preset.Name, Enabled = true, Intensity = intensity });
                        count++;
                    }
                }
                return count > 0
                    ? CommandResult.Ok($"Filtre '{preset.Name}' appliqué sur {count} clip(s).")
                    : CommandResult.Fail("Aucun clip vidéo sur la timeline.");
            });

        // --- V9 Pro Film Grain & Optics Finishing ---
        registry.Register(
            "color.set_pro_finishing",
            "color",
            "Règle les paramètres avancés de grain pellicule, halation, bloom, clarté, split toning et mixeur RVB.",
            """{"type":"object","properties":{"target":{"type":"string"},"clipId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible introuvable.");
                if (args.GetFloat("grainAmount") is { } ga) grade.FilmGrainAmount = Math.Clamp(ga, 0f, 1f);
                if (args.GetFloat("grainSize") is { } gs) grade.FilmGrainSize = Math.Clamp(gs, 0.5f, 4f);
                if (args.GetFloat("grainRoughness") is { } gr) grade.FilmGrainRoughness = Math.Clamp(gr, 0f, 1f);
                if (args.GetFloat("grainShadow") is { } gsh) grade.FilmGrainShadowWeight = Math.Clamp(gsh, 0f, 2f);
                if (args.GetFloat("grainMid") is { } gm) grade.FilmGrainMidtoneWeight = Math.Clamp(gm, 0f, 2f);
                if (args.GetFloat("grainHigh") is { } gh) grade.FilmGrainHighlightWeight = Math.Clamp(gh, 0f, 2f);
                if (args.GetFloat("grainChroma") is { } gc) grade.FilmGrainChroma = Math.Clamp(gc, 0f, 1f);
                if (args.GetBool("grainAnimated") is { } ganim) grade.FilmGrainAnimated = ganim;

                if (args.GetFloat("halationAmount") is { } ha) grade.HalationAmount = Math.Clamp(ha, 0f, 1f);
                if (args.GetFloat("halationThreshold") is { } ht) grade.HalationThreshold = Math.Clamp(ht, 0.3f, 0.98f);
                if (args.GetString("halationTintHex") is { } hhex) grade.HalationTintHex = hhex;
                if (args.GetFloat("bloomAmount") is { } ba) grade.BloomAmount = Math.Clamp(ba, 0f, 1f);
                if (args.GetFloat("bloomThreshold") is { } bt) grade.BloomThreshold = Math.Clamp(bt, 0.3f, 0.98f);
                if (args.GetFloat("chromaticAberration") is { } ca) grade.ChromaticAberration = Math.Clamp(ca, 0f, 1f);
                if (args.GetFloat("clarity") is { } cl) grade.ClarityAmount = Math.Clamp(cl, -1f, 1f);
                if (args.GetFloat("dehaze") is { } dh) grade.DehazeAmount = Math.Clamp(dh, -1f, 1f);
                if (args.GetFloat("sharpen") is { } sh) grade.SharpenAmount = Math.Clamp(sh, 0f, 1f);
                if (args.GetFloat("blackFade") is { } bf) grade.BlackFade = Math.Clamp(bf, 0f, 0.45f);
                if (args.GetFloat("vignetteRoundness") is { } vr) grade.VignetteRoundness = Math.Clamp(vr, 0f, 1f);
                if (args.GetString("vignetteColorHex") is { } vhex) grade.VignetteColorHex = vhex;

                if (args.GetString("splitShadowHex") is { } ssh) grade.SplitShadowColorHex = ssh;
                if (args.GetString("splitHighlightHex") is { } shh) grade.SplitHighlightColorHex = shh;
                if (args.GetFloat("splitShadowStrength") is { } sss) grade.SplitShadowStrength = Math.Clamp(sss, 0f, 1f);
                if (args.GetFloat("splitHighlightStrength") is { } shs) grade.SplitHighlightStrength = Math.Clamp(shs, 0f, 1f);
                if (args.GetFloat("splitBalance") is { } sb) grade.SplitBalance = Math.Clamp(sb, -1f, 1f);

                if (args.GetFloat("channelRR") is { } rr) grade.ChannelRR = Math.Clamp(rr, -1f, 2f);
                if (args.GetFloat("channelGG") is { } gg) grade.ChannelGG = Math.Clamp(gg, -1f, 2f);
                if (args.GetFloat("channelBB") is { } bb) grade.ChannelBB = Math.Clamp(bb, -1f, 2f);
                return CommandResult.Ok($"Finition pro mise à jour sur {label}.");
            });

        registry.Register(
            "color.apply_grain_preset",
            "color",
            "Applique un préréglage d'émulsion de grain cinéma (8mm/16mm/35mm/65mm/Kodak/Tri-X/HP5).",
            """{"type":"object","required":["presetId"],"properties":{"target":{"type":"string"},"clipId":{"type":"string"},"presetId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var grade = ResolveGradeTarget(session, args, out string label);
                if (grade == null) return CommandResult.Fail("Cible introuvable.");
                string pid = args.GetString("presetId") ?? "35mm_cinema";
                var gp = ProFilterCatalog.GrainPresets.FirstOrDefault(p => p.Id.Equals(pid, StringComparison.OrdinalIgnoreCase));
                if (gp == null) return CommandResult.Fail("Preset grain introuvable.");
                grade.FilmGrainPreset = gp.Id;
                grade.FilmGrainAmount = gp.Amount;
                grade.FilmGrainSize = gp.Size;
                grade.FilmGrainRoughness = gp.Roughness;
                grade.FilmGrainShadowWeight = gp.ShadowWeight;
                grade.FilmGrainMidtoneWeight = gp.MidtoneWeight;
                grade.FilmGrainHighlightWeight = gp.HighlightWeight;
                grade.FilmGrainChroma = gp.Chroma;
                return CommandResult.Ok($"Grain « {gp.Name} » appliqué sur {label}.");
            });
    }

    private static TimelineClip? ResolveClipOrFallback(StudioSession session, string? clipId)
    {
        var clip = session.Project.Timeline.FindClip(clipId ?? session.Project.Timeline.SelectedClipId, out _);
        if (clip != null) return clip;
        double t = session.Project.Timeline.PlayheadSeconds;
        foreach (var tr in session.Project.Timeline.Tracks.Where(x => x.Kind is TrackKind.Video or TrackKind.Adjustment))
        {
            var under = tr.Clips.FirstOrDefault(c => t >= c.StartSeconds && t <= c.EndSeconds);
            if (under != null) return under;
        }
        return session.Project.Timeline.Tracks
            .Where(x => x.Kind is TrackKind.Video or TrackKind.Adjustment)
            .SelectMany(x => x.Clips)
            .FirstOrDefault();
    }

    public static ColorGradeSettings? ResolveGradeTarget(StudioSession session, JsonElement? args, out string label)
    {
        string target = (args.GetString("target") ?? "clip").ToLowerInvariant();
        if (target == "photo")
        {
            var doc = session.Project.GetActivePhotoDocument();
            label = doc != null ? $"Photo '{doc.Name}'" : "Photo";
            return doc?.MasterGrade;
        }
        if (target == "master")
        {
            label = "Timeline Master";
            return session.Project.Timeline.MasterGrade;
        }

        string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
        var clip = session.Project.Timeline.FindClip(clipId, out _);
        if (clip != null)
        {
            label = $"Clip '{clip.Name}'";
            return clip.ColorGrade;
        }

        label = "Timeline Master";
        return session.Project.Timeline.MasterGrade;
    }

    public static List<EffectNode>? ResolveEffectsTarget(StudioSession session, JsonElement? args, out string label)
    {
        string target = (args.GetString("target") ?? "clip").ToLowerInvariant();
        if (target == "photo")
        {
            var doc = session.Project.GetActivePhotoDocument();
            label = doc != null ? $"Photo '{doc.Name}'" : "Photo";
            return doc?.Effects;
        }

        string? clipId = args.GetString("clipId") ?? session.Project.Timeline.SelectedClipId;
        var clip = ResolveClipOrFallback(session, clipId);
        if (clip != null)
        {
            label = $"Clip '{clip.Name}'";
            return clip.Effects;
        }

        label = "Aucun clip sélectionné";
        return null;
    }
}
