using System.Text.Json;
using OpenCraft.Core.Color;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Engine.Commands;

namespace OpenCraft.Engine.Handlers;

internal static class PhotoHandlers
{
    public static void Register(CommandRegistry registry)
    {
        registry.Register(
            "photo.new_document",
            "photo",
            "Crée un nouveau document Photo multi-calques.",
            """{"type":"object","properties":{"name":{"type":"string"},"width":{"type":"integer"},"height":{"type":"integer"},"backgroundHex":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                int w = Math.Clamp(args.GetInt("width") ?? 1920, 64, 8192);
                int h = Math.Clamp(args.GetInt("height") ?? 1080, 64, 8192);
                string name = args.GetString("name") ?? $"Canevas {w}x{h}";
                var baseLayer = new PhotoLayer { Name = "Arrière-plan", Kind = PhotoLayerKind.Raster };
                var doc = new PhotoDocument
                {
                    Name = name,
                    Width = w,
                    Height = h,
                    BackgroundHex = args.GetString("backgroundHex") ?? "#181B22",
                    Layers = [baseLayer],
                    ActiveLayerId = baseLayer.Id
                };
                session.Project.PhotoDocuments.Add(doc);
                session.Project.ActivePhotoDocumentId = doc.Id;
                return CommandResult.Ok($"Document photo '{name}' créé.", new { doc.Id, w, h });
            });

        registry.Register(
            "photo.open_image",
            "photo",
            "Ouvre une image disque en tant que calque dans le document photo actif (ou un nouveau document).",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"},"newDocument":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path))
                    return CommandResult.Fail("Paramètre 'filePath' requis.");

                bool newDoc = args.GetBool("newDocument") ?? false;
                var doc = session.Project.GetActivePhotoDocument();
                if (newDoc || doc == null)
                {
                    doc = new PhotoDocument { Name = Path.GetFileNameWithoutExtension(path), Width = 1920, Height = 1080 };
                    session.Project.PhotoDocuments.Add(doc);
                    session.Project.ActivePhotoDocumentId = doc.Id;
                }

                var layer = new PhotoLayer
                {
                    Name = Path.GetFileName(path),
                    Kind = PhotoLayerKind.Image,
                    SourceFilePath = path
                };
                doc.Layers.Add(layer);
                doc.ActiveLayerId = layer.Id;
                return CommandResult.Ok($"Image '{layer.Name}' ajoutée au document '{doc.Name}'.", new { doc.Id, LayerId = layer.Id });
            });

        registry.Register(
            "photo.add_layer",
            "photo",
            "Ajoute un calque (Raster, Text, Adjustment, Shape, Image) au document photo actif.",
            """{"type":"object","properties":{"name":{"type":"string"},"kind":{"type":"string","enum":["Raster","Text","Adjustment","Shape","Image"]},"textContent":{"type":"string"},"proceduralPreset":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                if (doc == null) return CommandResult.Fail("Aucun document photo actif.");

                var kind = Enum.TryParse<PhotoLayerKind>(args.GetString("kind"), true, out var k) ? k : PhotoLayerKind.Raster;
                var layer = new PhotoLayer
                {
                    Name = args.GetString("name") ?? $"{kind} {doc.Layers.Count + 1}",
                    Kind = kind,
                    TextContent = args.GetString("textContent") ?? "OpenCraft Text",
                    ProceduralPreset = args.GetString("proceduralPreset")
                };
                doc.Layers.Add(layer);
                doc.ActiveLayerId = layer.Id;
                return CommandResult.Ok($"Calque '{layer.Name}' ajouté.", new { layer.Id, layer.Name, layer.Kind });
            });

        registry.Register(
            "photo.delete_layer",
            "photo",
            "Supprime un calque du document photo actif.",
            """{"type":"object","properties":{"layerId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                if (doc == null) return CommandResult.Fail("Aucun document photo actif.");
                string? id = args.GetString("layerId") ?? doc.ActiveLayerId;
                int removed = doc.Layers.RemoveAll(l => l.Id == id);
                if (removed == 0) return CommandResult.Fail("Calque introuvable.");
                doc.ActiveLayerId = doc.Layers.LastOrDefault()?.Id;
                return CommandResult.Ok("Calque supprimé.");
            });

        registry.Register(
            "photo.reorder_layer",
            "photo",
            "Monte ou descend un calque dans la pile (delta +1 = monter au-dessus, -1 = descendre, ou targetIndex absolu).",
            """{"type":"object","properties":{"layerId":{"type":"string"},"delta":{"type":"integer"},"targetIndex":{"type":"integer"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                if (doc == null) return CommandResult.Fail("Aucun document photo actif.");
                string? id = args.GetString("layerId") ?? doc.ActiveLayerId;
                int idx = doc.Layers.FindIndex(l => l.Id == id);
                if (idx < 0) return CommandResult.Fail("Calque introuvable.");
                int newIdx = args.GetInt("targetIndex") is { } absIdx
                    ? Math.Clamp(absIdx, 0, doc.Layers.Count - 1)
                    : Math.Clamp(idx + (args.GetInt("delta") ?? 0), 0, doc.Layers.Count - 1);
                if (newIdx != idx)
                {
                    var item = doc.Layers[idx];
                    doc.Layers.RemoveAt(idx);
                    doc.Layers.Insert(newIdx, item);
                }
                return CommandResult.Ok("Ordre des calques mis à jour.");
            });

        registry.Register(
            "photo.set_layer_props",
            "photo",
            "Modifie visibilité, opacité, mode de fusion, nom ou transformation d'un calque.",
            """{"type":"object","properties":{"layerId":{"type":"string"},"name":{"type":"string"},"visible":{"type":"boolean"},"locked":{"type":"boolean"},"opacity":{"type":"number"},"blendMode":{"type":"string"},"offsetX":{"type":"number"},"offsetY":{"type":"number"},"scaleX":{"type":"number"},"scaleY":{"type":"number"},"rotationDeg":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                var layer = doc?.Layers.FirstOrDefault(l => l.Id == (args.GetString("layerId") ?? doc.ActiveLayerId));
                if (layer == null) return CommandResult.Fail("Calque introuvable.");

                if (args.GetString("name") is { } n) layer.Name = n;
                if (args.GetBool("visible") is { } vis) layer.Visible = vis;
                if (args.GetBool("locked") is { } lck) layer.Locked = lck;
                if (args.GetFloat("opacity") is { } op) layer.Opacity = Math.Clamp(op, 0f, 1f);
                if (args.GetFloat("offsetX") is { } ox) layer.OffsetX = ox;
                if (args.GetFloat("offsetY") is { } oy) layer.OffsetY = oy;
                if (args.GetFloat("scaleX") is { } sx) layer.ScaleX = Math.Clamp(sx, 0.05f, 10f);
                if (args.GetFloat("scaleY") is { } sy) layer.ScaleY = Math.Clamp(sy, 0.05f, 10f);
                if (args.GetFloat("rotationDeg") is { } rot) layer.RotationDeg = rot;
                if (Enum.TryParse<BlendModeKind>(args.GetString("blendMode"), true, out var bm))
                    layer.BlendMode = bm;

                return CommandResult.Ok($"Calque '{layer.Name}' mis à jour.");
            });

        registry.Register(
            "photo.paint_stroke",
            "photo",
            "Ajoute un coup de pinceau ou de gomme sur un calque ou son masque.",
            """{"type":"object","required":["points"],"properties":{"layerId":{"type":"string"},"colorHex":{"type":"string"},"size":{"type":"number"},"hardness":{"type":"number"},"opacity":{"type":"number"},"isEraser":{"type":"boolean"},"onMask":{"type":"boolean"},"points":{"type":"array"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                var layer = doc?.Layers.FirstOrDefault(l => l.Id == (args.GetString("layerId") ?? doc.ActiveLayerId));
                if (layer == null) return CommandResult.Fail("Calque introuvable.");
                if (layer.Locked) return CommandResult.Fail("Calque verrouillé.");

                var stroke = new BrushStroke
                {
                    ColorHex = args.GetString("colorHex") ?? "#FFFFFF",
                    Size = Math.Clamp(args.GetFloat("size") ?? 24f, 1f, 400f),
                    Hardness = Math.Clamp(args.GetFloat("hardness") ?? 0.8f, 0.05f, 1f),
                    Opacity = Math.Clamp(args.GetFloat("opacity") ?? 1f, 0.01f, 1f),
                    IsEraser = args.GetBool("isEraser") ?? false,
                    OnMask = args.GetBool("onMask") ?? false
                };

                if (args is { ValueKind: JsonValueKind.Object } obj &&
                    obj.TryGetProperty("points", out var pts) &&
                    pts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var pt in pts.EnumerateArray())
                    {
                        float x = pt.TryGetProperty("x", out var xp) ? (float)xp.GetDouble() : 0f;
                        float y = pt.TryGetProperty("y", out var yp) ? (float)yp.GetDouble() : 0f;
                        float pr = pt.TryGetProperty("pressure", out var pp) ? (float)pp.GetDouble() : 1f;
                        stroke.Points.Add(new StrokePoint(x, y, pr));
                    }
                }

                if (stroke.Points.Count == 0)
                    return CommandResult.Fail("Le coup de pinceau doit contenir au moins 1 point.");

                if (stroke.OnMask)
                {
                    layer.HasMask = true;
                    layer.MaskEnabled = true;
                }
                layer.Strokes.Add(stroke);
                return CommandResult.Ok($"Tracé ajouté ({stroke.Points.Count} points) sur '{layer.Name}'.");
            });

        registry.Register(
            "photo.set_text",
            "photo",
            "Modifie le contenu, la taille et la couleur d'un calque texte.",
            """{"type":"object","properties":{"layerId":{"type":"string"},"textContent":{"type":"string"},"fontSize":{"type":"number"},"textColorHex":{"type":"string"},"fontFamily":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                var layer = doc?.Layers.FirstOrDefault(l => l.Id == (args.GetString("layerId") ?? doc.ActiveLayerId));
                if (layer == null) return CommandResult.Fail("Calque introuvable.");

                layer.Kind = PhotoLayerKind.Text;
                if (args.GetString("textContent") is { } txt) layer.TextContent = txt;
                if (args.GetFloat("fontSize") is { } fs) layer.FontSize = Math.Clamp(fs, 8f, 600f);
                if (args.GetString("textColorHex") is { } col) layer.TextColorHex = col;
                if (args.GetString("fontFamily") is { } ff) layer.FontFamily = ff;

                return CommandResult.Ok($"Calque texte '{layer.Name}' mis à jour.");
            });

        registry.Register(
            "photo.toggle_mask",
            "photo",
            "Active/désactive ou ajoute un masque de fusion sur un calque.",
            """{"type":"object","properties":{"layerId":{"type":"string"},"hasMask":{"type":"boolean"},"maskEnabled":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                var layer = doc?.Layers.FirstOrDefault(l => l.Id == (args.GetString("layerId") ?? doc.ActiveLayerId));
                if (layer == null) return CommandResult.Fail("Calque introuvable.");

                layer.HasMask = args.GetBool("hasMask") ?? !layer.HasMask;
                layer.MaskEnabled = args.GetBool("maskEnabled") ?? true;
                return CommandResult.Ok($"Masque sur '{layer.Name}' : {(layer.HasMask && layer.MaskEnabled ? "actif" : "inactif")}.");
            });

        registry.Register(
            "photo.set_crop",
            "photo",
            "Définit un recadrage non destructif sur le document photo actif.",
            """{"type":"object","required":["x","y","width","height"],"properties":{"x":{"type":"number"},"y":{"type":"number"},"width":{"type":"number"},"height":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                if (doc == null) return CommandResult.Fail("Aucun document photo actif.");
                float x = args.GetFloat("x") ?? 0f;
                float y = args.GetFloat("y") ?? 0f;
                float w = Math.Max(8f, args.GetFloat("width") ?? doc.Width);
                float h = Math.Max(8f, args.GetFloat("height") ?? doc.Height);
                doc.Crop = new CropRect(x, y, w, h);
                return CommandResult.Ok($"Recadrage défini ({w:F0}x{h:F0}).");
            });

        registry.Register(
            "photo.clear_crop",
            "photo",
            "Supprime le recadrage du document photo actif.",
            """{"type":"object","properties":{}}""",
            mutatesState: true,
            (session, _) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                if (doc == null) return CommandResult.Fail("Aucun document photo actif.");
                doc.Crop = null;
                return CommandResult.Ok("Recadrage annulé.");
            });

        registry.Register(
            "photo.apply_filter_preset",
            "photo",
            "Applique un filtre photo complet (Naturel, StudioPortrait, GoldenHour, CinemaTeal, EditorialBw, UrbanNeon).",
            """{"type":"object","required":["preset"],"properties":{"preset":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                if (doc == null) return CommandResult.Fail("Aucun document photo actif.");
                if (!Enum.TryParse<PhotoFilterPreset>(args.GetString("preset"), true, out var preset))
                    return CommandResult.Fail("Filtre inconnu.");

                PhotoFilterPresets.Apply(doc.MasterGrade, preset);
                return CommandResult.Ok($"Filtre '{preset}' appliqué sur '{doc.Name}'.");
            });

        registry.Register(
            "photo.set_rich_text",
            "photo",
            "Met à jour la typographie complète d'un calque texte photo.",
            """{"type":"object","properties":{"layerId":{"type":"string"},"text":{"type":"string"},"fontFamily":{"type":"string"},"fontSize":{"type":"number"},"bold":{"type":"boolean"},"italic":{"type":"boolean"},"fillColorHex":{"type":"string"},"strokeColorHex":{"type":"string"},"strokeWidth":{"type":"number"},"boxEnabled":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                var doc = session.Project.GetActivePhotoDocument();
                var layer = doc?.Layers.FirstOrDefault(l => l.Id == (args.GetString("layerId") ?? doc.ActiveLayerId));
                if (layer == null) return CommandResult.Fail("Calque introuvable.");

                layer.Kind = PhotoLayerKind.Text;
                layer.TextStyle ??= new TextStyleSettings { Text = layer.TextContent, FontFamily = layer.FontFamily, FontSize = layer.FontSize, FillColorHex = layer.TextColorHex, Animation = TextAnimationKind.None };
                var s = layer.TextStyle;
                if (args.GetString("text") is { } txt) { s.Text = txt; layer.TextContent = txt; }
                if (args.GetString("fontFamily") is { } ff) { s.FontFamily = ff; layer.FontFamily = ff; }
                if (args.GetFloat("fontSize") is { } fs) { s.FontSize = Math.Clamp(fs, 10f, 320f); layer.FontSize = s.FontSize; }
                if (args.GetBool("bold") is { } b) s.Bold = b;
                if (args.GetBool("italic") is { } it) s.Italic = it;
                if (args.GetString("fillColorHex") is { } fc) { s.FillColorHex = fc; layer.TextColorHex = fc; }
                if (args.GetString("strokeColorHex") is { } sc) s.StrokeColorHex = sc;
                if (args.GetFloat("strokeWidth") is { } sw) s.StrokeWidth = Math.Clamp(sw, 0f, 25f);
                if (args.GetBool("boxEnabled") is { } bx) s.BoxEnabled = bx;
                s.Animation = TextAnimationKind.None;

                return CommandResult.Ok($"Typographie mise à jour sur '{layer.Name}'.");
            });
    }
}
