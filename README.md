# OpenCraft Studio V6

**Suite gratuite et open source (licence MIT) de montage vidéo, retouche photo, étalonnage couleur et synchronisation matériel pro** pour **Windows** et **macOS** — inspirée de **CapCut**, **Clipchamp**, **DaVinci Resolve Studio** et de l'architecture ouverte **ArtCraft** (`storytold`).

---

## Pour les créateurs : ce que vous pouvez faire dès l'ouverture

1. **Nouveau Projet Vierge & Dossier de base (Drafts)** :
   - Choisissez votre dossier de base (`Documents\OpenCraft Studio\Drafts` par défaut) dès l'écran d'accueil ou dans *Paramètres*.
   - **Créer un projet** génère un projet **100 % vide** (0 média imposé) avec sa structure dédiée (`project.ocproj`, `draft_meta.json`, `media/`, `proxies/`, `cache/`, `autosave/`, `exports/`), recherche, duplication et corbeille.
2. **14 Formats & Ratios Vidéo/Photo** :
   - `16:9` Paysage (`1920×1080`), `9:16` Vertical TikTok/Reels (`1080×1920`), `1:1` Carré (`1080×1080`), `4:5` Portrait Social (`1080×1350`), `4:3`, `3:4`, `3:2`, `2:3`, `21:9` Ultra-Large, `2.39:1` Anamorphique, `2:1` Univisium, `4K UHD` (`3840×2160`), `4K Vertical` (`2160×3840`), `4K DCI` (`4096×2160`).
3. **65+ Transitions GPU SkSL & 12 Polices OFL Google Fonts** :
   - **65 transitions GPU** (16 transitions studio + 49 transitions `gl-transitions` licence MIT) avec aperçus vignettes, recherche, catégories et rechargement automatique de shaders `.sksl` personnalisés (`Presets/Transitions/`).
   - **12 polices SIL OFL incluses** (*Bebas Neue*, *Anton*, *Montserrat*, *Oswald*, *Playfair Display*, *JetBrains Mono*, *Poppins*, *Syne*, *Bangers*, *Cinzel*, *Space Grotesk*) chargées dans SkiaSharp avec **12 presets texte** (`Presets/TextTemplates/`).
4. **Éditeur Photo, Étalonnage 12 LUTs `.cube`, 23 Effets GPU & Scopes Temps Réel** :
   - Pinceau, gomme, masque non destructif, texte stylisé, glisser-déposer direct dans la fenêtre et 6 filtres photo 1-clic.
   - 4 roues chromatiques, courbes `Y/R/G/B`, HSL 6 bandes, **12 LUTs 3D `.cube` exportables/éditables** (`Presets/LUTs/`), **4 scopes en direct** (Parade RVB, Waveform, Vectorscope, Histogramme) et **23 effets GPU SkSL** (dont *Fond Vert Chroma Key*, *VHS Retro Tape*, *Anamorphic Flare*, *Bandes Cinéma Letterbox*, *Motion Blur Directionnel*, *Symétrie Miroir* et *Split Toning Pro*).
   - **Glisser-déposer complet (OS + interne)** : déposez vos vidéos, photos, musiques, dossiers complets, projets `.ocproj`, LUTs `.cube`, sous-titres `.srt` ou shaders `.sksl` n'importe où (overlay lumineux) ou directement sur une piste/position précise de la timeline ; glissez médias, titres, 65 transitions (bord entrée/sortie), 12 LUTs, 23 effets GPU et animations depuis les galeries vers la timeline ou le lecteur ; réordonnez les calques Photo par glisser-déposer.
   - **Manipulation directe & Timeline pro** : déplacement de clips entre pistes (`V1` ↔ `V2`), ligne guide de magnétisme cyan, poignées de rognage au survol, menu contextuel clic droit (Couper, Dupliquer `Ctrl+D`, Réinitialiser, Supprimer), cadre de transformation interactif directement sur le lecteur vidéo et le canevas photo (outil *Déplacer / Échelle `V`*), panneaux redimensionnables (`GridSplitter`) et notifications toast.
   - **Zéro image IA / zéro projet pré-rempli** : tout nouveau projet s'ouvre vierge prêt à recevoir vos propres rushs, photos et musiques (les vignettes des galeries filtres/effets/transitions utilisent uniquement 6 photographies réelles Unsplash sous licence libre).
   - **Moteur fluide anti-gel (« Ne répond plus » corrigé)** : rendu compositeur, scopes vidéo et compositing caméra déportés hors thread UI avec coalescing atomique, chargement paresseux des vignettes et regroupement des snapshots Undo pendant les glissements de curseurs.
5. **Synchronisation Matériel Pro & Échanges NLE (`Sync Pro`)** :
   - **OSC 1.0 UDP** (`9000` écoute / `9001` télémétrie) compatible TouchOSC / Loupedeck / régie live.
   - **HTTP Web Control Deck & Stream Deck / Bitfocus Companion** (`http://127.0.0.1:17890/`).
   - **Surface MIDI USB** (Windows `winmm.dll`, profil `Presets/HardwareProfiles/midi_xtouch_mini.json`).
   - **Capture Caméra Tether & Scanner cartes SD/CFexpress** (`DCIM`, `PRIVATE/M4ROOT/CLIP`, `BMD`, `CLIP`).
   - **Moniteur Référence Clean Feed** (fenêtre plein écran `F11`).
   - **Échange Éditorial Pro** : Import/Export **FCPXML 1.10**, **OpenTimelineIO (`.otio`)**, **CMX 3600 EDL (`.edl`)** et sous-titres **`.srt`**.

---

## Installer ou lancer les exécutables (`exe/` et `dist/`)

- **Installateur Windows** : lancez `exe\Windows\OpenCraftStudio-Setup.exe`. Installe le logiciel, crée les raccourcis, configure `Drafts/` + `Presets/`, associe `.ocproj` et enregistre la désinstallation dans **Paramètres Windows > Applications > Applications installées**.
- **Version Portable Windows** : `exe\Windows\Portable\OpenCraftStudio.exe` (+ `opencraft-cli.exe`).
- **macOS Apple Silicon (M1-M4)** : `exe\Mac_Apple_Silicon\` — lancez `Installer_OpenCraft_Mac.command` (copie vers `/Applications/`, retire la quarantaine et initialise `Presets/`), `Desinstaller_OpenCraft_Mac.command` ou `Lancer_OpenCraft_Mac.command`.
- **macOS Intel** : `exe\Mac_Intel\` (mêmes scripts et bundle `OpenCraft Studio.app`).

### Recompiler depuis Windows
```bat
packaging\build-all.bat
```

> **Export MP4/MOV/WebM :** L'export d'images (`PNG`, `JPEG`, `WebP`) et **Séquence PNG** fonctionne nativement sans logiciel tiers. Pour exporter en `MP4`/`MOV`/`WebM`, installez **FFmpeg** (`winget install Gyan.FFmpeg` sur Windows ou `brew install ffmpeg` sur macOS).

---

## Architecture Technique (.NET 10 + Avalonia 12 + SkiaSharp 3 SkSL)

- `src/OpenCraft.Core` : temps rationnel, 14 ratios, `AppWorkspaceConfig`, `ProjectLibraryService`, `TimelineInterchangeService` (EDL/FCPXML/OTIO/SRT), 12 LUTs `.cube`, 12 presets texte.
- `src/OpenCraft.Engine` : session headless *command-first*, 68 commandes typées (dont `timeline.duplicate_clip` et `photo.reorder_layer` par index), Undo/Redo 100 niveaux.
- `src/OpenCraft.Rendering` : 65 transitions SkSL (`GlTransitionsSksl`) + loader `.sksl`, 23 effets GPU SkSL (`SkslShaders`), polices OFL (`TextOverlayRenderer`), compositeur 4K asynchrone, scopes, webcam réelle + mire SMPTE et pont FFmpeg.
- `src/OpenCraft.Automation` & `src/OpenCraft.Cli` : CLI (`opencraft-cli`), serveur **MCP JSON-RPC 2.0**, ponts matériel `OscHardwareBridge`, `RemoteDeckServer`, `MidiControlSurface`, `CameraWatchFolderService`.
- `src/OpenCraft.Desktop` : interface sombre obsidienne & cyan (`#00C6D7`) CapCut × DaVinci en Avalonia 12 avec icônes vectorielles **Lucide** (ISC), Drag & Drop natif, barre de statut, `CleanFeedWindow` et `HardwareSyncWorkspaceView`.
- `src/OpenCraft.Installer` : installateur/désinstallateur natif Windows (`OpenCraftStudio-Setup.exe`).
