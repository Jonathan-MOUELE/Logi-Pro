using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCraft.Core.Audio;

public enum SynthVoiceKind
{
    Kick808,
    Kick909,
    KickAcoustic,
    SnareCrisp,
    SnareTrap,
    SnareAcoustic,
    Clap,
    HiHatClosed,
    HiHatOpen,
    Tom,
    Rimshot,
    Cowbell,
    Crash,
    Shaker,
    Conga,
    SubBass,
    Bass808Glide,
    BassFmAcid,
    LeadSuperSaw,
    LeadFmBell,
    PluckGuitar,
    KeysRhodes,
    OrganWarm,
    PadCinema,
    StringsLush,
    FxRiser,
    FxImpact,
    FxWhoosh,
    FxSweep,
    FxVinylCrackle,
    ChordStab,
    PercMetallic
}

public sealed record SoundCubePreset(
    string Id,
    string Name,
    string KitId,
    string KitName,
    string ColorHex,
    SynthVoiceKind Voice,
    float BaseFreqHz,
    float DecaySec,
    float Tone,
    float Drive);

/// <summary>
/// Musical synthesizer & 160-sound GarageBand/FL-style Kit catalog.
/// Every sound is synthesized deterministically with proper pitch envelopes, filtered noise, FM harmonics & ADSR.
/// </summary>
public static class ProAudioSynth
{
    public static IReadOnlyList<(string Id, string Name, string Style)> Kits { get; } =
    [
        ("trap_808", "Trap 808 Pro", "808 profonds, claps secs, hi-hats trap, leads sombres"),
        ("hiphop_boombap", "Hip-Hop BoomBap", "Kicks punchy, snares vinyle, rhodes chauds, basses rondes"),
        ("house_club", "House & Techno", "Kicks 909, claps club, basses acides, accords house"),
        ("lofi_chill", "Lo-Fi & Chill", "Drums feutrés, piano électrique, textures vinyle, pads doux"),
        ("rock_live", "Rock & Live Drums", "Batterie acoustique, toms, cymbales, guitare pluck, orgue"),
        ("edm_future", "Electro & EDM", "Supersaw leads, risers, impacts, sub drops, plucks"),
        ("cinema_fx", "Cinéma & Trailers", "Impacts sub, risers épiques, cordes, pads atmosphériques"),
        ("afro_world", "Afrobeat & Percs", "Congas, shakers, rimshots, marimba FM, basses groovy"),
        ("synthwave_80s", "Synthwave 80s", "Toms rétro, snares gated, basses analogiques, cloches FM"),
        ("foley_studio", "Foley & Transitions", "Whooshes, impacts montage, bruits organiques, stabs")
    ];

    public static IReadOnlyList<SoundCubePreset> Catalog { get; } = BuildCatalog();

    private static IReadOnlyList<SoundCubePreset> BuildCatalog()
    {
        var list = new List<SoundCubePreset>(160);
        void AddKit(string kitId, string kitName, (string suffix, string name, string color, SynthVoiceKind voice, float hz, float decay, float tone, float drive)[] items)
        {
            foreach (var it in items)
                list.Add(new SoundCubePreset($"{kitId}_{it.suffix}", it.name, kitId, kitName, it.color, it.voice, it.hz, it.decay, it.tone, it.drive));
        }

        AddKit("trap_808", "Trap 808 Pro",
        [
            ("k1", "Kick 808 Sub", "#FF2D46", SynthVoiceKind.Kick808, 48f, 0.55f, 0.45f, 0.35f),
            ("k2", "Kick Punchy", "#FF4D63", SynthVoiceKind.Kick909, 55f, 0.28f, 0.7f, 0.4f),
            ("s1", "Snare Trap", "#F59E0B", SynthVoiceKind.SnareTrap, 210f, 0.20f, 0.8f, 0.25f),
            ("c1", "Clap Sec", "#FB923C", SynthVoiceKind.Clap, 1100f, 0.24f, 0.85f, 0.15f),
            ("hhc", "Hi-Hat Fermé", "#38BDF8", SynthVoiceKind.HiHatClosed, 8800f, 0.06f, 0.9f, 0.1f),
            ("hho", "Hi-Hat Ouvert", "#0EA5E9", SynthVoiceKind.HiHatOpen, 8200f, 0.38f, 0.85f, 0.1f),
            ("rim", "Rimshot Sec", "#FBBF24", SynthVoiceKind.Rimshot, 480f, 0.09f, 0.8f, 0.2f),
            ("cow", "Cowbell Phonk", "#EAB308", SynthVoiceKind.Cowbell, 560f, 0.26f, 0.75f, 0.45f),
            ("b1", "808 Do (C1)", "#EF4444", SynthVoiceKind.Bass808Glide, 65.4f, 0.85f, 0.5f, 0.45f),
            ("b2", "808 Ré# (D#1)", "#DC2626", SynthVoiceKind.Bass808Glide, 77.8f, 0.85f, 0.5f, 0.45f),
            ("b3", "808 Fa (F1)", "#B91C1C", SynthVoiceKind.Bass808Glide, 87.3f, 0.85f, 0.5f, 0.45f),
            ("b4", "808 Sol (G1)", "#991B1B", SynthVoiceKind.Bass808Glide, 98.0f, 0.85f, 0.5f, 0.45f),
            ("bell", "Cloche Dark", "#8B5CF6", SynthVoiceKind.LeadFmBell, 523.2f, 0.75f, 0.65f, 0.15f),
            ("plk", "Pluck Sombre", "#A855F7", SynthVoiceKind.PluckGuitar, 311.1f, 0.45f, 0.55f, 0.2f),
            ("pad", "Pad Nuit", "#6366F1", SynthVoiceKind.PadCinema, 261.6f, 1.35f, 0.4f, 0.1f),
            ("fx", "Impact Sub", "#EC4899", SynthVoiceKind.FxImpact, 62f, 1.0f, 0.5f, 0.5f)
        ]);

        AddKit("hiphop_boombap", "Hip-Hop BoomBap",
        [
            ("k1", "Kick Dusty", "#F97316", SynthVoiceKind.KickAcoustic, 58f, 0.26f, 0.45f, 0.3f),
            ("k2", "Kick Heavy", "#EA580C", SynthVoiceKind.Kick808, 52f, 0.36f, 0.55f, 0.35f),
            ("s1", "Snare Vinyle", "#F59E0B", SynthVoiceKind.SnareAcoustic, 185f, 0.22f, 0.6f, 0.3f),
            ("s2", "Snare Snap", "#D97706", SynthVoiceKind.SnareCrisp, 230f, 0.18f, 0.75f, 0.2f),
            ("c1", "Clap Soul", "#FB923C", SynthVoiceKind.Clap, 950f, 0.22f, 0.65f, 0.15f),
            ("hhc", "Hat Swing", "#38BDF8", SynthVoiceKind.HiHatClosed, 7600f, 0.07f, 0.7f, 0.1f),
            ("hho", "Hat Ouvert", "#0284C7", SynthVoiceKind.HiHatOpen, 7400f, 0.32f, 0.7f, 0.1f),
            ("shk", "Shaker Groovy", "#22D3EE", SynthVoiceKind.Shaker, 6500f, 0.14f, 0.75f, 0.05f),
            ("b1", "Basse Jazz C", "#10B981", SynthVoiceKind.SubBass, 65.4f, 0.65f, 0.35f, 0.15f),
            ("b2", "Basse Jazz F", "#059669", SynthVoiceKind.SubBass, 87.3f, 0.65f, 0.35f, 0.15f),
            ("rh1", "Rhodes Cm7", "#8B5CF6", SynthVoiceKind.KeysRhodes, 261.6f, 0.95f, 0.55f, 0.1f),
            ("rh2", "Rhodes Fm7", "#7C3AED", SynthVoiceKind.KeysRhodes, 349.2f, 0.95f, 0.55f, 0.1f),
            ("rh3", "Rhodes Gm7", "#6D28D9", SynthVoiceKind.KeysRhodes, 392.0f, 0.95f, 0.55f, 0.1f),
            ("chd", "Stab Brass", "#EC4899", SynthVoiceKind.ChordStab, 311.1f, 0.45f, 0.7f, 0.2f),
            ("org", "Orgue Soul", "#A855F7", SynthVoiceKind.OrganWarm, 293.7f, 0.9f, 0.6f, 0.15f),
            ("vin", "Craquement Vinyle", "#64748B", SynthVoiceKind.FxVinylCrackle, 1000f, 1.2f, 0.5f, 0.1f)
        ]);

        AddKit("house_club", "House & Techno",
        [
            ("k1", "Kick 909 Club", "#FF2D46", SynthVoiceKind.Kick909, 54f, 0.32f, 0.75f, 0.35f),
            ("k2", "Kick Deep", "#E11D48", SynthVoiceKind.Kick808, 49f, 0.42f, 0.5f, 0.3f),
            ("c1", "Clap 909", "#F97316", SynthVoiceKind.Clap, 1250f, 0.26f, 0.9f, 0.2f),
            ("s1", "Snare 909", "#FB923C", SynthVoiceKind.SnareCrisp, 220f, 0.20f, 0.85f, 0.2f),
            ("hhc", "Hat Offbeat", "#06B6D4", SynthVoiceKind.HiHatClosed, 9200f, 0.05f, 0.9f, 0.1f),
            ("hho", "Hat 909 Open", "#0891B2", SynthVoiceKind.HiHatOpen, 8600f, 0.42f, 0.9f, 0.1f),
            ("cr", "Crash Club", "#38BDF8", SynthVoiceKind.Crash, 6200f, 0.95f, 0.85f, 0.1f),
            ("tm", "Tom Techno", "#F59E0B", SynthVoiceKind.Tom, 115f, 0.30f, 0.6f, 0.25f),
            ("ac1", "Basse Acid A", "#10E88A", SynthVoiceKind.BassFmAcid, 110.0f, 0.42f, 0.8f, 0.5f),
            ("ac2", "Basse Acid C", "#22C55E", SynthVoiceKind.BassFmAcid, 130.8f, 0.42f, 0.85f, 0.5f),
            ("ac3", "Basse Acid D", "#16A34A", SynthVoiceKind.BassFmAcid, 146.8f, 0.42f, 0.85f, 0.5f),
            ("st1", "Accord House Am", "#2D8CFF", SynthVoiceKind.ChordStab, 220.0f, 0.52f, 0.75f, 0.15f),
            ("st2", "Accord House F", "#3B82F6", SynthVoiceKind.ChordStab, 174.6f, 0.52f, 0.75f, 0.15f),
            ("ld", "Lead Rave", "#8B5CF6", SynthVoiceKind.LeadSuperSaw, 440.0f, 0.65f, 0.85f, 0.25f),
            ("rs", "Riser Build", "#EC4899", SynthVoiceKind.FxRiser, 220f, 1.3f, 0.8f, 0.2f),
            ("sw", "Sweep Filtre", "#D946EF", SynthVoiceKind.FxSweep, 400f, 0.85f, 0.7f, 0.15f)
        ]);

        AddKit("lofi_chill", "Lo-Fi & Chill",
        [
            ("k1", "Kick Soft", "#F472B6", SynthVoiceKind.KickAcoustic, 56f, 0.28f, 0.3f, 0.15f),
            ("s1", "Snare Feutré", "#FB7185", SynthVoiceKind.SnareAcoustic, 175f, 0.18f, 0.35f, 0.15f),
            ("rim", "Rim Bois", "#FBBF24", SynthVoiceKind.Rimshot, 420f, 0.08f, 0.45f, 0.1f),
            ("hhc", "Hat Doux", "#38BDF8", SynthVoiceKind.HiHatClosed, 5500f, 0.06f, 0.45f, 0.05f),
            ("shk", "Shaker Pluie", "#7DD3FC", SynthVoiceKind.Shaker, 4800f, 0.16f, 0.4f, 0.05f),
            ("b1", "Sub Chaud C", "#34D399", SynthVoiceKind.SubBass, 65.4f, 0.8f, 0.25f, 0.1f),
            ("b2", "Sub Chaud A", "#10B981", SynthVoiceKind.SubBass, 55.0f, 0.8f, 0.25f, 0.1f),
            ("rh1", "Piano Lo-Fi C", "#A78BFA", SynthVoiceKind.KeysRhodes, 261.6f, 1.1f, 0.35f, 0.12f),
            ("rh2", "Piano Lo-Fi D", "#8B5CF6", SynthVoiceKind.KeysRhodes, 293.7f, 1.1f, 0.35f, 0.12f),
            ("rh3", "Piano Lo-Fi E", "#7C3AED", SynthVoiceKind.KeysRhodes, 329.6f, 1.1f, 0.35f, 0.12f),
            ("rh4", "Piano Lo-Fi G", "#6D28D9", SynthVoiceKind.KeysRhodes, 392.0f, 1.1f, 0.35f, 0.12f),
            ("plk", "Guitare Douce", "#F59E0B", SynthVoiceKind.PluckGuitar, 293.7f, 0.7f, 0.4f, 0.08f),
            ("bell", "Kalimba", "#2DD4BF", SynthVoiceKind.LeadFmBell, 587.3f, 0.65f, 0.45f, 0.05f),
            ("pad", "Pad Nuage", "#60A5FA", SynthVoiceKind.PadCinema, 220.0f, 1.4f, 0.3f, 0.05f),
            ("str", "Cordes Douces", "#818CF8", SynthVoiceKind.StringsLush, 329.6f, 1.3f, 0.35f, 0.05f),
            ("vin", "Vinyle Lo-Fi", "#94A3B8", SynthVoiceKind.FxVinylCrackle, 800f, 1.4f, 0.4f, 0.1f)
        ]);

        AddKit("rock_live", "Rock & Live Drums",
        [
            ("k1", "Grosse Caisse", "#EF4444", SynthVoiceKind.KickAcoustic, 60f, 0.24f, 0.65f, 0.35f),
            ("s1", "Caisse Claire", "#F97316", SynthVoiceKind.SnareAcoustic, 200f, 0.24f, 0.8f, 0.3f),
            ("s2", "Rim Rock", "#FB923C", SynthVoiceKind.Rimshot, 510f, 0.10f, 0.85f, 0.25f),
            ("hhc", "Charley Fermé", "#38BDF8", SynthVoiceKind.HiHatClosed, 8400f, 0.07f, 0.8f, 0.1f),
            ("hho", "Charley Ouvert", "#0EA5E9", SynthVoiceKind.HiHatOpen, 7900f, 0.45f, 0.8f, 0.1f),
            ("cr", "Cymbale Crash", "#0284C7", SynthVoiceKind.Crash, 5800f, 1.15f, 0.85f, 0.15f),
            ("t1", "Tom Aigu", "#F59E0B", SynthVoiceKind.Tom, 175f, 0.32f, 0.65f, 0.2f),
            ("t2", "Tom Basse", "#D97706", SynthVoiceKind.Tom, 96f, 0.42f, 0.55f, 0.25f),
            ("b1", "Basse Rock E", "#10B981", SynthVoiceKind.BassFmAcid, 82.4f, 0.55f, 0.55f, 0.35f),
            ("b2", "Basse Rock A", "#059669", SynthVoiceKind.BassFmAcid, 110.0f, 0.55f, 0.55f, 0.35f),
            ("g1", "Guitare E", "#A855F7", SynthVoiceKind.PluckGuitar, 164.8f, 0.65f, 0.75f, 0.55f),
            ("g2", "Guitare G", "#9333EA", SynthVoiceKind.PluckGuitar, 196.0f, 0.65f, 0.75f, 0.55f),
            ("g3", "Guitare A", "#7E22CE", SynthVoiceKind.PluckGuitar, 220.0f, 0.65f, 0.75f, 0.55f),
            ("g4", "Guitare D", "#6B21A8", SynthVoiceKind.PluckGuitar, 293.7f, 0.65f, 0.75f, 0.55f),
            ("org", "Orgue Hammond", "#EC4899", SynthVoiceKind.OrganWarm, 261.6f, 0.95f, 0.75f, 0.35f),
            ("chd", "Power Chord", "#F43F5E", SynthVoiceKind.ChordStab, 164.8f, 0.65f, 0.85f, 0.6f)
        ]);

        AddKit("edm_future", "Electro & EDM",
        [
            ("k1", "Kick BigRoom", "#FF2D46", SynthVoiceKind.Kick909, 52f, 0.36f, 0.8f, 0.45f),
            ("s1", "Snare Future", "#F59E0B", SynthVoiceKind.SnareTrap, 225f, 0.22f, 0.85f, 0.3f),
            ("c1", "Clap Wide", "#FB923C", SynthVoiceKind.Clap, 1300f, 0.28f, 0.9f, 0.2f),
            ("hhc", "Hat Crisp", "#06B6D4", SynthVoiceKind.HiHatClosed, 9600f, 0.05f, 0.95f, 0.1f),
            ("hho", "Hat Bright", "#0891B2", SynthVoiceKind.HiHatOpen, 9000f, 0.35f, 0.9f, 0.1f),
            ("cr", "White Crash", "#38BDF8", SynthVoiceKind.Crash, 7000f, 1.0f, 0.9f, 0.15f),
            ("b1", "Sub Drop", "#EF4444", SynthVoiceKind.Bass808Glide, 55f, 0.95f, 0.45f, 0.4f),
            ("ld1", "Supersaw C", "#2D8CFF", SynthVoiceKind.LeadSuperSaw, 261.6f, 0.7f, 0.9f, 0.25f),
            ("ld2", "Supersaw D", "#3B82F6", SynthVoiceKind.LeadSuperSaw, 293.7f, 0.7f, 0.9f, 0.25f),
            ("ld3", "Supersaw E", "#60A5FA", SynthVoiceKind.LeadSuperSaw, 329.6f, 0.7f, 0.9f, 0.25f),
            ("ld4", "Supersaw G", "#1D4ED8", SynthVoiceKind.LeadSuperSaw, 392.0f, 0.7f, 0.9f, 0.25f),
            ("plk", "Pluck Future", "#10E88A", SynthVoiceKind.PluckGuitar, 523.2f, 0.42f, 0.85f, 0.2f),
            ("chd", "Chord Future", "#8B5CF6", SynthVoiceKind.ChordStab, 261.6f, 0.65f, 0.85f, 0.2f),
            ("rs", "Riser EDM", "#EC4899", SynthVoiceKind.FxRiser, 180f, 1.4f, 0.9f, 0.25f),
            ("imp", "Drop Impact", "#F43F5E", SynthVoiceKind.FxImpact, 52f, 1.1f, 0.65f, 0.55f),
            ("wh", "Whoosh Air", "#14B8A6", SynthVoiceKind.FxWhoosh, 600f, 0.75f, 0.8f, 0.15f)
        ]);

        AddKit("cinema_fx", "Cinéma & Trailers",
        [
            ("imp1", "Boom Cinéma", "#FF2D46", SynthVoiceKind.FxImpact, 46f, 1.35f, 0.45f, 0.55f),
            ("imp2", "Impact Métal", "#DC2626", SynthVoiceKind.PercMetallic, 145f, 0.95f, 0.8f, 0.45f),
            ("rs1", "Riser Tension", "#F97316", SynthVoiceKind.FxRiser, 140f, 1.5f, 0.85f, 0.3f),
            ("wh1", "Whoosh Rapide", "#00D1E0", SynthVoiceKind.FxWhoosh, 500f, 0.55f, 0.85f, 0.2f),
            ("wh2", "Whoosh Grave", "#0284C7", SynthVoiceKind.FxWhoosh, 260f, 0.90f, 0.6f, 0.25f),
            ("sw1", "Sweep Halo", "#38BDF8", SynthVoiceKind.FxSweep, 320f, 1.1f, 0.75f, 0.15f),
            ("tm1", "Taiko Grave", "#F59E0B", SynthVoiceKind.Tom, 78f, 0.65f, 0.5f, 0.35f),
            ("tm2", "Taiko Médium", "#D97706", SynthVoiceKind.Tom, 130f, 0.45f, 0.6f, 0.3f),
            ("sub", "Drone Sub C", "#EF4444", SynthVoiceKind.SubBass, 49.0f, 1.5f, 0.3f, 0.25f),
            ("str1", "Cordes C", "#8B5CF6", SynthVoiceKind.StringsLush, 261.6f, 1.5f, 0.6f, 0.1f),
            ("str2", "Cordes G", "#7C3AED", SynthVoiceKind.StringsLush, 392.0f, 1.5f, 0.6f, 0.1f),
            ("str3", "Cordes D#", "#6D28D9", SynthVoiceKind.StringsLush, 311.1f, 1.5f, 0.6f, 0.1f),
            ("pad1", "Pad Espace", "#6366F1", SynthVoiceKind.PadCinema, 196.0f, 1.5f, 0.5f, 0.1f),
            ("pad2", "Pad Aurore", "#4F46E5", SynthVoiceKind.PadCinema, 293.7f, 1.5f, 0.55f, 0.1f),
            ("bell", "Cloche Destin", "#EC4899", SynthVoiceKind.LeadFmBell, 220.0f, 1.25f, 0.7f, 0.2f),
            ("chd", "Brass Braaam", "#F43F5E", SynthVoiceKind.ChordStab, 98.0f, 1.2f, 0.75f, 0.55f)
        ]);

        AddKit("afro_world", "Afrobeat & Percs",
        [
            ("k1", "Kick Afro", "#F97316", SynthVoiceKind.Kick808, 56f, 0.30f, 0.55f, 0.25f),
            ("rim1", "Rim Afro", "#FBBF24", SynthVoiceKind.Rimshot, 540f, 0.08f, 0.85f, 0.15f),
            ("cg1", "Conga Basse", "#EA580C", SynthVoiceKind.Conga, 145f, 0.26f, 0.6f, 0.15f),
            ("cg2", "Conga Haute", "#FB923C", SynthVoiceKind.Conga, 240f, 0.20f, 0.7f, 0.15f),
            ("sh1", "Shaker Afro", "#22D3EE", SynthVoiceKind.Shaker, 7200f, 0.12f, 0.8f, 0.05f),
            ("cw", "Cloche Agogo", "#EAB308", SynthVoiceKind.Cowbell, 680f, 0.22f, 0.8f, 0.15f),
            ("cl", "Clap Main", "#F59E0B", SynthVoiceKind.Clap, 1050f, 0.20f, 0.75f, 0.1f),
            ("hh", "Hat Léger", "#38BDF8", SynthVoiceKind.HiHatClosed, 8000f, 0.06f, 0.75f, 0.05f),
            ("b1", "Log Drum C", "#10E88A", SynthVoiceKind.Kick808, 73.4f, 0.42f, 0.65f, 0.35f),
            ("b2", "Log Drum F", "#22C55E", SynthVoiceKind.Kick808, 98.0f, 0.42f, 0.65f, 0.35f),
            ("mb1", "Marimba C", "#8B5CF6", SynthVoiceKind.LeadFmBell, 261.6f, 0.48f, 0.5f, 0.05f),
            ("mb2", "Marimba E", "#7C3AED", SynthVoiceKind.LeadFmBell, 329.6f, 0.48f, 0.5f, 0.05f),
            ("mb3", "Marimba G", "#6D28D9", SynthVoiceKind.LeadFmBell, 392.0f, 0.48f, 0.5f, 0.05f),
            ("gt", "Guitare Afro", "#EC4899", SynthVoiceKind.PluckGuitar, 349.2f, 0.45f, 0.7f, 0.1f),
            ("rh", "Keys Soleil", "#3B82F6", SynthVoiceKind.KeysRhodes, 329.6f, 0.85f, 0.6f, 0.08f),
            ("mt", "Perc Métal", "#14B8A6", SynthVoiceKind.PercMetallic, 420f, 0.32f, 0.75f, 0.15f)
        ]);

        AddKit("synthwave_80s", "Synthwave 80s",
        [
            ("k1", "Kick Linndrum", "#FF2D46", SynthVoiceKind.Kick909, 58f, 0.28f, 0.7f, 0.3f),
            ("s1", "Snare Gated 80s", "#F43F5E", SynthVoiceKind.SnareCrisp, 195f, 0.34f, 0.85f, 0.3f),
            ("c1", "Clap 80s", "#FB7185", SynthVoiceKind.Clap, 1150f, 0.30f, 0.85f, 0.2f),
            ("t1", "Tom Rétro Hi", "#F97316", SynthVoiceKind.Tom, 190f, 0.36f, 0.7f, 0.25f),
            ("t2", "Tom Rétro Lo", "#EA580C", SynthVoiceKind.Tom, 105f, 0.45f, 0.65f, 0.25f),
            ("hhc", "Hat 80s", "#00D1E0", SynthVoiceKind.HiHatClosed, 8800f, 0.06f, 0.85f, 0.1f),
            ("cr", "Crash Néon", "#38BDF8", SynthVoiceKind.Crash, 6600f, 0.9f, 0.85f, 0.15f),
            ("b1", "Basse Analog A", "#10E88A", SynthVoiceKind.BassFmAcid, 110.0f, 0.40f, 0.7f, 0.35f),
            ("b2", "Basse Analog F", "#22C55E", SynthVoiceKind.BassFmAcid, 87.3f, 0.40f, 0.7f, 0.35f),
            ("b3", "Basse Analog G", "#16A34A", SynthVoiceKind.BassFmAcid, 98.0f, 0.40f, 0.7f, 0.35f),
            ("ld1", "Lead Néon A", "#EC4899", SynthVoiceKind.LeadSuperSaw, 440.0f, 0.75f, 0.85f, 0.25f),
            ("ld2", "Lead Néon C", "#D946EF", SynthVoiceKind.LeadSuperSaw, 523.2f, 0.75f, 0.85f, 0.25f),
            ("bell", "Cloche DX7", "#A855F7", SynthVoiceKind.LeadFmBell, 659.2f, 0.85f, 0.75f, 0.1f),
            ("pad", "Pad Outrun", "#6366F1", SynthVoiceKind.PadCinema, 220.0f, 1.35f, 0.6f, 0.15f),
            ("chd", "Synth Brass", "#3B82F6", SynthVoiceKind.ChordStab, 261.6f, 0.6f, 0.8f, 0.25f),
            ("sw", "Laser Sweep", "#06B6D4", SynthVoiceKind.FxSweep, 750f, 0.65f, 0.9f, 0.2f)
        ]);

        AddKit("foley_studio", "Foley & Transitions",
        [
            ("wh1", "Whoosh Transition", "#00D1E0", SynthVoiceKind.FxWhoosh, 550f, 0.45f, 0.85f, 0.15f),
            ("wh2", "Whoosh Air Lent", "#38BDF8", SynthVoiceKind.FxWhoosh, 320f, 0.95f, 0.65f, 0.1f),
            ("imp1", "Hit Montage", "#FF2D46", SynthVoiceKind.FxImpact, 58f, 0.75f, 0.65f, 0.45f),
            ("imp2", "Boom Basse", "#E11D48", SynthVoiceKind.Kick808, 42f, 0.9f, 0.4f, 0.45f),
            ("rs1", "Riser Court", "#F97316", SynthVoiceKind.FxRiser, 260f, 0.8f, 0.85f, 0.2f),
            ("rs2", "Riser Long", "#EA580C", SynthVoiceKind.FxRiser, 160f, 1.5f, 0.85f, 0.25f),
            ("sw1", "Glitch Sweep", "#A855F7", SynthVoiceKind.FxSweep, 900f, 0.45f, 0.9f, 0.45f),
            ("clk", "Clic UI Pop", "#10E88A", SynthVoiceKind.Rimshot, 920f, 0.04f, 0.9f, 0.1f),
            ("bl1", "Notif Bell", "#2D8CFF", SynthVoiceKind.LeadFmBell, 880f, 0.55f, 0.75f, 0.05f),
            ("bl2", "Ding Succès", "#3B82F6", SynthVoiceKind.LeadFmBell, 1046.5f, 0.7f, 0.8f, 0.05f),
            ("mt1", "Coup Métal", "#F59E0B", SynthVoiceKind.PercMetallic, 290f, 0.55f, 0.85f, 0.35f),
            ("sh", "Bruit Papier", "#94A3B8", SynthVoiceKind.Shaker, 5200f, 0.22f, 0.65f, 0.1f),
            ("vin", "Poussière Film", "#64748B", SynthVoiceKind.FxVinylCrackle, 900f, 1.2f, 0.5f, 0.1f),
            ("stb", "Stab Intro", "#EC4899", SynthVoiceKind.ChordStab, 293.7f, 0.55f, 0.8f, 0.25f),
            ("pd", "Ambiance Douce", "#6366F1", SynthVoiceKind.PadCinema, 174.6f, 1.4f, 0.4f, 0.05f),
            ("cr", "Cymbale Reverse", "#14B8A6", SynthVoiceKind.Crash, 6400f, 0.85f, 0.8f, 0.15f)
        ]);

        return list;
    }

    public static AudioBuffer Synthesize(SoundCubePreset preset, int sampleRate = 48000, float velocity = 1f, float pitchSemitones = 0f)
    {
        float pitchMul = MathF.Pow(2f, Math.Clamp(pitchSemitones, -24f, 24f) / 12f);
        float hz = Math.Clamp(preset.BaseFreqHz * pitchMul, 24f, 14000f);
        float decay = Math.Clamp(preset.DecaySec, 0.03f, 2.5f);
        int frames = Math.Max(256, (int)(decay * sampleRate));
        float[] stereo = new float[frames * 2];
        uint rng = (uint)(preset.Id.GetHashCode() ^ 0x5F3759DF);
        float NextNoise() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng / (float)uint.MaxValue) * 2f - 1f; }

        double phase1 = 0, phase2 = 0, phase3 = 0;
        float lp = 0f, hpPrev = 0f, hpOut = 0f;
        float vel = Math.Clamp(velocity, 0.05f, 1.2f);
        float drive = 1f + preset.Drive * 3.5f;

        for (int i = 0; i < frames; i++)
        {
            float t = (float)i / sampleRate;
            float u = (float)i / frames;
            float l = 0f, r = 0f;

            switch (preset.Voice)
            {
                case SynthVoiceKind.Kick808:
                case SynthVoiceKind.Kick909:
                case SynthVoiceKind.KickAcoustic:
                {
                    float pitchDrop = preset.Voice == SynthVoiceKind.Kick909 ? 4.5f : 3.2f;
                    float dropRate = preset.Voice == SynthVoiceKind.Kick808 ? 28f : 48f;
                    float f = hz * (1f + pitchDrop * MathF.Exp(-t * dropRate));
                    phase1 += 2.0 * Math.PI * f / sampleRate;
                    float env = MathF.Exp(-t / Math.Max(0.05f, decay * 0.42f)) * Math.Min(1f, t * 400f);
                    float click = MathF.Exp(-t * 220f) * preset.Tone * 0.45f * NextNoise();
                    float body = MathF.Sin((float)phase1) * env + click;
                    l = r = MathF.Tanh(body * drive);
                    break;
                }
                case SynthVoiceKind.SnareCrisp:
                case SynthVoiceKind.SnareTrap:
                case SynthVoiceKind.SnareAcoustic:
                {
                    float f = hz * (1f + 0.9f * MathF.Exp(-t * 55f));
                    phase1 += 2.0 * Math.PI * f / sampleRate;
                    float body = MathF.Sin((float)phase1) * MathF.Exp(-t * 22f) * 0.65f;
                    float n = NextNoise();
                    hpOut = 0.82f * (hpOut + n - hpPrev); hpPrev = n;
                    float snareNoise = hpOut * MathF.Exp(-t / Math.Max(0.04f, decay * 0.42f)) * (0.55f + preset.Tone * 0.45f);
                    l = MathF.Tanh((body + snareNoise) * drive);
                    r = MathF.Tanh((body + snareNoise * 0.95f) * drive);
                    break;
                }
                case SynthVoiceKind.Clap:
                {
                    float n = NextNoise();
                    hpOut = 0.78f * (hpOut + n - hpPrev); hpPrev = n;
                    float burst = (t < 0.032f && ((int)(t * 1000f) % 10) < 6) ? 1f : MathF.Exp(-(t - 0.03f) * 14f);
                    float env = Math.Clamp(burst, 0f, 1f) * (1f - u * 0.3f);
                    l = MathF.Tanh(hpOut * env * 1.15f);
                    r = MathF.Tanh(hpOut * env * (0.95f + 0.1f * MathF.Sin(t * 90f)));
                    break;
                }
                case SynthVoiceKind.HiHatClosed:
                case SynthVoiceKind.HiHatOpen:
                case SynthVoiceKind.Crash:
                {
                    float n = NextNoise();
                    hpOut = 0.88f * (hpOut + n - hpPrev); hpPrev = n;
                    float metal = MathF.Sin(t * hz * 1.0f) * MathF.Sin(t * hz * 1.414f) * 0.35f;
                    float env = MathF.Exp(-t / Math.Max(0.015f, decay * 0.35f)) * Math.Min(1f, t * 800f);
                    l = (hpOut * 0.8f + metal) * env;
                    r = (hpOut * 0.75f - metal * 0.8f) * env;
                    break;
                }
                case SynthVoiceKind.Tom:
                case SynthVoiceKind.Conga:
                {
                    float f = hz * (1f + 1.4f * MathF.Exp(-t * 24f));
                    phase1 += 2.0 * Math.PI * f / sampleRate;
                    float env = MathF.Exp(-t / Math.Max(0.05f, decay * 0.4f)) * Math.Min(1f, t * 350f);
                    l = r = MathF.Tanh((MathF.Sin((float)phase1) + 0.2f * MathF.Sin((float)phase1 * 2.1f)) * env * drive);
                    break;
                }
                case SynthVoiceKind.Rimshot:
                case SynthVoiceKind.Cowbell:
                case SynthVoiceKind.PercMetallic:
                {
                    phase1 += 2.0 * Math.PI * hz / sampleRate;
                    phase2 += 2.0 * Math.PI * (hz * 1.48f) / sampleRate;
                    float env = MathF.Exp(-t / Math.Max(0.02f, decay * 0.32f));
                    float sig = (MathF.Sign(MathF.Sin((float)phase1)) * 0.45f + MathF.Sin((float)phase2) * 0.55f) * env;
                    lp += (sig - lp) * (0.25f + preset.Tone * 0.5f);
                    l = r = MathF.Tanh(lp * drive);
                    break;
                }
                case SynthVoiceKind.Shaker:
                {
                    float n = NextNoise();
                    hpOut = 0.85f * (hpOut + n - hpPrev); hpPrev = n;
                    float env = MathF.Sin(MathF.Min(1f, u) * MathF.PI) * MathF.Exp(-u * 1.8f);
                    l = hpOut * env * 0.8f;
                    r = hpOut * env * 0.75f;
                    break;
                }
                case SynthVoiceKind.SubBass:
                case SynthVoiceKind.Bass808Glide:
                case SynthVoiceKind.BassFmAcid:
                {
                    float f = preset.Voice == SynthVoiceKind.Bass808Glide ? hz * (1f + 0.35f * MathF.Exp(-t * 18f)) : hz;
                    phase1 += 2.0 * Math.PI * f / sampleRate;
                    phase2 += 2.0 * Math.PI * f * 2.0 / sampleRate;
                    float env = Math.Min(1f, t * 140f) * MathF.Exp(-t / Math.Max(0.1f, decay * 0.55f));
                    float sig = preset.Voice == SynthVoiceKind.BassFmAcid
                        ? MathF.Sin((float)phase1 + 1.8f * MathF.Exp(-t * 9f) * MathF.Sin((float)phase2))
                        : MathF.Sin((float)phase1) + 0.25f * MathF.Sin((float)phase2);
                    lp += (sig - lp) * (0.12f + preset.Tone * 0.45f);
                    l = r = MathF.Tanh(lp * drive) * env;
                    break;
                }
                case SynthVoiceKind.LeadSuperSaw:
                case SynthVoiceKind.ChordStab:
                {
                    float mul2 = preset.Voice == SynthVoiceKind.ChordStab ? 1.1892f : 1.007f;
                    float mul3 = preset.Voice == SynthVoiceKind.ChordStab ? 1.4983f : 0.993f;
                    phase1 += 2.0 * Math.PI * hz / sampleRate;
                    phase2 += 2.0 * Math.PI * hz * mul2 / sampleRate;
                    phase3 += 2.0 * Math.PI * hz * mul3 / sampleRate;
                    float s1 = (float)(2.0 * ((phase1 / (2.0 * Math.PI)) % 1.0) - 1.0);
                    float s2 = (float)(2.0 * ((phase2 / (2.0 * Math.PI)) % 1.0) - 1.0);
                    float s3 = (float)(2.0 * ((phase3 / (2.0 * Math.PI)) % 1.0) - 1.0);
                    float env = Math.Min(1f, t * 90f) * MathF.Exp(-t / Math.Max(0.08f, decay * 0.5f));
                    float cutoff = 0.08f + preset.Tone * 0.55f * MathF.Exp(-t * 3.5f);
                    lp += ((s1 + s2 + s3) * 0.33f - lp) * Math.Clamp(cutoff, 0.05f, 0.85f);
                    l = MathF.Tanh((lp + s2 * 0.15f) * drive) * env;
                    r = MathF.Tanh((lp + s3 * 0.15f) * drive) * env;
                    break;
                }
                case SynthVoiceKind.LeadFmBell:
                case SynthVoiceKind.KeysRhodes:
                case SynthVoiceKind.OrganWarm:
                {
                    float modRatio = preset.Voice == SynthVoiceKind.LeadFmBell ? 3.5f : 2.0f;
                    float modIdx = preset.Voice == SynthVoiceKind.LeadFmBell ? 2.4f : 0.85f;
                    phase1 += 2.0 * Math.PI * hz / sampleRate;
                    phase2 += 2.0 * Math.PI * hz * modRatio / sampleRate;
                    float env = Math.Min(1f, t * 120f) * MathF.Exp(-t / Math.Max(0.12f, decay * 0.55f));
                    float sig = MathF.Sin((float)phase1 + modIdx * MathF.Exp(-t * 5f) * MathF.Sin((float)phase2));
                    if (preset.Voice == SynthVoiceKind.OrganWarm)
                        sig = 0.55f * sig + 0.3f * MathF.Sin((float)phase1 * 2f) + 0.15f * MathF.Sin((float)phase1 * 3f);
                    l = sig * env * 0.85f;
                    r = sig * env * 0.85f * (0.95f + 0.05f * MathF.Sin(t * 25f));
                    break;
                }
                case SynthVoiceKind.PluckGuitar:
                {
                    phase1 += 2.0 * Math.PI * hz / sampleRate;
                    float saw = (float)(2.0 * ((phase1 / (2.0 * Math.PI)) % 1.0) - 1.0);
                    float env = Math.Min(1f, t * 240f) * MathF.Exp(-t / Math.Max(0.08f, decay * 0.38f));
                    float damp = Math.Clamp(0.06f + preset.Tone * 0.7f * MathF.Exp(-t * 9f), 0.04f, 0.85f);
                    lp += (saw - lp) * damp;
                    l = r = MathF.Tanh(lp * drive) * env;
                    break;
                }
                case SynthVoiceKind.PadCinema:
                case SynthVoiceKind.StringsLush:
                {
                    phase1 += 2.0 * Math.PI * hz / sampleRate;
                    phase2 += 2.0 * Math.PI * hz * 1.005f / sampleRate;
                    phase3 += 2.0 * Math.PI * hz * 1.5f / sampleRate;
                    float env = MathF.Sin(Math.Clamp(u, 0f, 1f) * MathF.PI);
                    float w1 = MathF.Sin((float)phase1) + 0.45f * MathF.Sin((float)phase2);
                    float w2 = MathF.Sin((float)phase1 * 0.996f) + 0.35f * MathF.Sin((float)phase3);
                    l = w1 * env * 0.55f;
                    r = w2 * env * 0.55f;
                    break;
                }
                case SynthVoiceKind.FxRiser:
                case SynthVoiceKind.FxSweep:
                {
                    float f = hz * MathF.Pow(preset.Voice == SynthVoiceKind.FxRiser ? 6f : 0.25f, u);
                    phase1 += 2.0 * Math.PI * f / sampleRate;
                    float n = NextNoise() * 0.35f;
                    float env = preset.Voice == SynthVoiceKind.FxRiser ? u * u * (1f - Math.Max(0f, (u - 0.92f) * 12f)) : MathF.Sin(u * MathF.PI);
                    l = (MathF.Sin((float)phase1) * 0.55f + n) * env;
                    r = (MathF.Sin((float)phase1 + 0.6f) * 0.55f - n * 0.8f) * env;
                    break;
                }
                case SynthVoiceKind.FxImpact:
                {
                    float f = hz * (1f + 2.5f * MathF.Exp(-t * 10f));
                    phase1 += 2.0 * Math.PI * f / sampleRate;
                    float env = MathF.Exp(-t / Math.Max(0.15f, decay * 0.48f)) * Math.Min(1f, t * 300f);
                    float rumble = NextNoise() * MathF.Exp(-t * 7f) * 0.45f;
                    lp += (rumble - lp) * 0.18f;
                    l = r = MathF.Tanh((MathF.Sin((float)phase1) + lp) * drive) * env;
                    break;
                }
                case SynthVoiceKind.FxWhoosh:
                {
                    float n = NextNoise();
                    float env = MathF.Sin(u * MathF.PI);
                    float cut = Math.Clamp(0.05f + env * 0.65f, 0.04f, 0.8f);
                    lp += (n - lp) * cut;
                    l = lp * env * (1f - u * 0.4f);
                    r = lp * env * (0.6f + u * 0.4f);
                    break;
                }
                case SynthVoiceKind.FxVinylCrackle:
                {
                    float n = NextNoise();
                    float pop = MathF.Abs(n) > 0.992f ? n * 0.7f : n * 0.04f;
                    l = pop * 0.8f;
                    r = pop * 0.75f;
                    break;
                }
            }

            stereo[i * 2] = Math.Clamp(l * vel, -1f, 1f);
            stereo[i * 2 + 1] = Math.Clamp(r * vel, -1f, 1f);
        }

        return new AudioBuffer(stereo, 2, sampleRate);
    }
}

public sealed class ComposerCubeSlot
{
    public int Index { get; set; }
    public string Name { get; set; } = "Cube";
    public string ColorHex { get; set; } = "#FF2D46";
    public string? SoundPresetId { get; set; }
    public string? CustomAudioPath { get; set; }
    public float PitchSemitones { get; set; }
    public float Gain { get; set; } = 0.9f;
    public string Hotkey { get; set; } = string.Empty;
}

public sealed class ComposerTrack
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Piste";
    public string ColorHex { get; set; } = "#FF2D46";
    public int CubeIndex { get; set; }
    public float Volume { get; set; } = 0.85f;
    public float Pan { get; set; }
    public bool Muted { get; set; }
    public bool Solo { get; set; }
    public bool[] Steps { get; set; } = new bool[16];
    public float[] Velocities { get; set; } = Enumerable.Repeat(0.9f, 16).ToArray();
}

/// <summary>
/// Full serializable Logi Pro Beat/Music Composer project (*.lpcomp.json).
/// </summary>
public sealed class ComposerProject
{
    public string SchemaVersion { get; set; } = "9.0";
    public string Name { get; set; } = "Ma Prod Logi Pro";
    public string ActiveKitId { get; set; } = "trap_808";
    public double Bpm { get; set; } = 120.0;
    public float Swing { get; set; } = 0.08f;
    public int StepCount { get; set; } = 16;
    public int LoopBars { get; set; } = 4;
    public float MasterVolume { get; set; } = 0.9f;
    public List<ComposerCubeSlot> Cubes { get; set; } = [];
    public List<ComposerTrack> Tracks { get; set; } = [];
    public List<AudioEffectNode> MasterEffects { get; set; } = [AudioEffectNode.CreateDefault(AudioEffectKind.Limiter, true)];

    private static readonly string[] PadHotkeys =
    [
        "1","2","3","4","5","6","7","8",
        "A","Z","E","R","T","Y","U","I",
        "Q","S","D","F","G","H","J","K",
        "W","X","C","V","B","N",",",";"
    ];

    public static ComposerProject CreateFromKit(string kitId)
    {
        var proj = new ComposerProject { ActiveKitId = kitId };
        var kitSounds = ProAudioSynth.Catalog.Where(c => c.KitId == kitId).ToList();
        if (kitSounds.Count == 0) kitSounds = ProAudioSynth.Catalog.Take(16).ToList();

        // Fill 32 cubes: first 16 from chosen kit, next 16 from complementary Cinema/Foley/Melody sounds
        var extras = ProAudioSynth.Catalog.Where(c => c.KitId != kitId).Take(16).ToList();
        var combined = kitSounds.Concat(extras).Take(32).ToList();

        for (int i = 0; i < combined.Count; i++)
        {
            var s = combined[i];
            proj.Cubes.Add(new ComposerCubeSlot
            {
                Index = i,
                Name = s.Name,
                ColorHex = s.ColorHex,
                SoundPresetId = s.Id,
                Hotkey = i < PadHotkeys.Length ? PadHotkeys[i] : ""
            });
        }

        // Seed 6 clean starter sequencer tracks (editable / clearable in 1 click)
        int[] starterCubeIdx = [0, 2, 3, 4, 8, 12];
        bool[][] starterPatterns =
        [
            [true,false,false,false, false,false,true,false, true,false,false,false, false,false,false,false],
            [false,false,false,false, true,false,false,false, false,false,false,false, true,false,false,false],
            [false,false,false,false, true,false,false,false, false,false,false,false, true,false,false,true],
            [true,false,true,false, true,false,true,true, true,false,true,false, true,false,true,false],
            [true,false,false,false, false,false,false,false, true,false,false,false, false,false,true,false],
            [true,false,false,true, false,false,true,false, false,false,true,false, false,true,false,false]
        ];

        for (int t = 0; t < starterCubeIdx.Length; t++)
        {
            int ci = Math.Min(starterCubeIdx[t], proj.Cubes.Count - 1);
            var cube = proj.Cubes[ci];
            proj.Tracks.Add(new ComposerTrack
            {
                Name = cube.Name,
                ColorHex = cube.ColorHex,
                CubeIndex = ci,
                Steps = (bool[])starterPatterns[t].Clone(),
                Velocities = Enumerable.Repeat(0.9f, 16).ToArray()
            });
        }

        return proj;
    }

    public static int SamplesPerStep(double bpm, int sampleRate) =>
        Math.Max(64, (int)Math.Round(sampleRate * (60.0 / Math.Clamp(bpm, 40.0, 220.0)) / 4.0));

    /// <summary>Deterministic offline bounce of the composition into a stereo AudioBuffer.</summary>
    public AudioBuffer RenderOffline(int bars, int sampleRate = 48000, Func<ComposerCubeSlot, AudioBuffer?>? sampleResolver = null)
    {
        int barCount = Math.Clamp(bars, 1, 64);
        int stepSamples = SamplesPerStep(Bpm, sampleRate);
        int totalSteps = barCount * Math.Max(4, StepCount);
        int totalFrames = totalSteps * stepSamples + sampleRate; // +1s tail
        float[] mix = new float[totalFrames * 2];

        var cache = new Dictionary<int, AudioBuffer>();
        AudioBuffer ResolveCube(int idx)
        {
            if (cache.TryGetValue(idx, out var cached)) return cached;
            var slot = idx >= 0 && idx < Cubes.Count ? Cubes[idx] : null;
            AudioBuffer? resolved = slot != null ? sampleResolver?.Invoke(slot) : null;
            if (resolved == null && slot != null && !string.IsNullOrWhiteSpace(slot.CustomAudioPath) && File.Exists(slot.CustomAudioPath))
            {
                try { resolved = WavCodec.ReadFile(slot.CustomAudioPath).ToStereo(sampleRate); } catch { }
            }
            if (resolved == null && slot?.SoundPresetId != null)
            {
                var preset = ProAudioSynth.Catalog.FirstOrDefault(p => p.Id == slot.SoundPresetId) ?? ProAudioSynth.Catalog[0];
                resolved = ProAudioSynth.Synthesize(preset, sampleRate, 1f, slot.PitchSemitones);
            }
            resolved ??= AudioBuffer.CreateSilence(0.1, 2, sampleRate);
            cache[idx] = resolved;
            return resolved;
        }

        bool anySolo = Tracks.Any(t => t.Solo);
        for (int step = 0; step < totalSteps; step++)
        {
            int localStep = step % Math.Max(1, StepCount);
            int swingOffset = (localStep & 1) == 1 ? (int)(stepSamples * Math.Clamp(Swing, 0f, 0.45f) * 0.5f) : 0;
            int startFrame = step * stepSamples + swingOffset;

            foreach (var tr in Tracks)
            {
                if (tr.Muted || (anySolo && !tr.Solo)) continue;
                if (localStep >= tr.Steps.Length || !tr.Steps[localStep]) continue;

                var sound = ResolveCube(tr.CubeIndex);
                float vel = localStep < tr.Velocities.Length ? tr.Velocities[localStep] : 0.9f;
                float cubeGain = tr.CubeIndex >= 0 && tr.CubeIndex < Cubes.Count ? Cubes[tr.CubeIndex].Gain : 1f;
                float vol = tr.Volume * vel * cubeGain * MasterVolume;
                float panL = tr.Pan > 0 ? 1f - tr.Pan : 1f;
                float panR = tr.Pan < 0 ? 1f + tr.Pan : 1f;

                int copyFrames = Math.Min(sound.FrameCount, totalFrames - startFrame);
                for (int f = 0; f < copyFrames; f++)
                {
                    int dst = (startFrame + f) * 2;
                    mix[dst] += sound.Samples[f * 2] * vol * panL;
                    mix[dst + 1] += sound.Samples[f * 2 + 1] * vol * panR;
                }
            }
        }

        var result = new AudioBuffer(mix, 2, sampleRate);
        if (MasterEffects.Count > 0)
            result = AudioDsp.ApplyChain(result, MasterEffects);
        return result;
    }

    public string ToJson() => JsonSerializer.Serialize(this, ComposerJsonContext.Default.ComposerProject);

    public static ComposerProject? FromJson(string json) =>
        JsonSerializer.Deserialize(json, ComposerJsonContext.Default.ComposerProject);
}

[JsonSerializable(typeof(ComposerProject))]
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true)]
public partial class ComposerJsonContext : JsonSerializerContext { }
