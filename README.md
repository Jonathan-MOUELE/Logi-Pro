# OpenCraft Studio V7

**Suite gratuite et open source (licence MIT) de montage vidéo, retouche photo, étalonnage couleur, mixage audio et synchronisation matériel pro** pour **Windows** et **macOS** — conçue pour rivaliser avec **DaVinci Resolve Studio**, **CapCut** et **Clipchamp**, inspirée de l'architecture ouverte **ArtCraft** (`storytold`).

---

## Nouveautés V7 (DaVinci Resolve+ & Drag & Drop 60 fps)

1. **Glisser-déposer 60 fps ultra-fluide (Timeline, Lecteur, Photo & Explorateur OS)** :
   - Moteur de glisser-déposer interne temps réel à 60 fps avec **carte fantôme flottante** (vignette + badge de type) qui suit le curseur partout dans la fenêtre, **prévisualisation lumineuse directement sur la piste et l'instant exact** de la timeline (avec magnétisme cyan et positionnement entrée/sortie pour les transitions) et annulation `Échap`.
   - Déposez vos vidéos, photos, musiques, dossiers entiers, projets `.ocproj`, LUTs `.cube`, sous-titres `.srt` ou shaders `.sksl` depuis l'Explorateur Windows / Finder **directement sur une piste et un timecode précis** de la timeline ou sur le lecteur.
2. **Outils Montage & Audio dignes de DaVinci Resolve** :
   - **Filmstrips vidéo** directement dans les clips de la timeline, aiguille de lecture rouge DaVinci et bandes de couleur par type de piste (`T1` magenta, `V1`/`V2` cyan, `ADJ` ambre, `A1` émeraude).
   - **Marqueurs colorés sur la règle** (`M` pour poser, clic ou `Shift+↑/↓` pour sauter entre marqueurs).
   - **Suppression Propagation / Ripple Delete** (`Shift+Suppr`), **Arrêt sur image (Freeze Frame)**, **Inversion de lecture (Reverse)** et **Courbes Speed Ramp** (`Constant`, `Montage`, `Hero Moment`, `Bullet Time`, `Flash In`, `Flash Out`, `Jump Cut`).
   - **Keyframes visuels en direct (`◆`)** dans l'inspecteur (Position X/Y, Échelle, Rotation, Opacité) et losanges ambre affichés sur les clips de la timeline.
   - **VU-Mètre stéréo L/R 24 segments LED** en temps réel (façon Fairlight) avec maintien des crêtes, panoramique audio (`Pan`) et volume Master.
3. **Étalonnage Pro & Film Look Creator** :
   - **Auto-Balance** en 1 clic, **Copier / Coller l'étalonnage** entre clips, 4 roues chromatiques, courbes `Y/R/G/B`, HSL 6 bandes, 12 LUTs `.cube` et **4 scopes temps réel** (Parade RVB, Waveform, Vectorscope, Histogramme).
   - Nouvel onglet **Film Look Creator** : **Grain 35mm**, **Halation pellicule**, **Vignette**, **Vibrance** et **4 looks cinéma 1-clic** (*Kodak 2383*, *Fuji Eterna*, *Noir 35mm*, *Rêve Pastel*).
4. **Design Studio Modernisé & Typographie Pro** :
   - Interface sombre obsidienne étagée (`#08090D` / `#11131A` / `#00D1E0`), barre de titre unifiée sans doublon, icône vectorielle dédiée (`AppIcon.ico` / `AppIcon.png`), police UI **Inter** + timecodes **JetBrains Mono**, panneaux redimensionnables (`GridSplitter`) et toasts flottants.
   - Découverte automatique élargie de **FFmpeg** (PATH, WinGet, Scoop, Chocolatey) + bouton **Localiser `ffmpeg.exe`...** dans l'onglet Export.
5. **Installateur Windows Dark Studio V7 (`OpenCraftStudio-Setup.exe`)** :
   - Assistant moderne sombre sans bordure `780×500` avec barre latérale dégradée, suivi des 4 étapes en direct, calcul de l'espace disque disponible, barre de progression réelle d'extraction `0..100 %`, association `.ocproj` et désinstallation complète depuis **Paramètres Windows > Applications > Applications installées**.

---

## Fonctionnalités complètes de la suite

1. **Nouveau Projet Vierge & Dossier de base (Drafts)** :
   - Choisissez votre dossier de base (`Documents\OpenCraft Studio\Drafts` par défaut) dès l'écran d'accueil ou dans *Paramètres*.
   - **Créer un projet** génère un projet **100 % vide** (zéro image IA imposée) avec sa structure dédiée (`project.ocproj`, `draft_meta.json`, `media/`, `proxies/`, `cache/`, `autosave/`, `exports/`), recherche, duplication et corbeille.
2. **14 Formats & Ratios Vidéo/Photo** :
   - `16:9` Paysage (`1920×1080`), `9:16` Vertical TikTok/Reels (`1080×1920`), `1:1` Carré (`1080×1080`), `4:5` Portrait Social (`1080×1350`), `4:3`, `3:4`, `3:2`, `2:3`, `21:9` Ultra-Large, `2.39:1` Anamorphique, `2:1` Univisium, `4K UHD` (`3840×2160`), `4K Vertical` (`2160×3840`), `4K DCI` (`4096×2160`).
3. **65+ Transitions GPU SkSL, 23 Effets GPU & 12 Polices OFL Google Fonts** :
   - **65 transitions GPU** (16 transitions studio + 49 transitions `gl-transitions` licence MIT) + rechargement de shaders `.sksl` personnalisés (`Presets/Transitions/`).
   - **12 polices SIL OFL incluses** (*Bebas Neue*, *Anton*, *Montserrat*, *Oswald*, *Playfair Display*, *JetBrains Mono*, *Poppins*, *Syne*, *Bangers*, *Cinzel*, *Space Grotesk*) avec **12 presets texte** (`Presets/TextTemplates/`).
   - **Éditeur Photo non destructif** : pinceau, gomme, masque, texte stylisé, réordonnancement des calques par glisser-déposer, cadre de transformation direct (`V`) et 6 filtres photo 1-clic.
   - **Moteur asynchrone anti-gel** : rendu compositeur, scopes vidéo, vignettes filmstrip et webcam déportés hors thread UI.
4. **Synchronisation Matériel Pro & Échanges NLE (`Sync Pro`)** :
   - **OSC 1.0 UDP** (`9000` écoute / `9001` télémétrie), **HTTP Web Control Deck & Stream Deck / Bitfocus Companion** (`http://127.0.0.1:17890/`), **Surface MIDI USB** (`midi_xtouch_mini.json`), **Capture Tether & Scanner cartes SD/CFexpress**, **Clean Feed plein écran (`F11`)**, Import/Export **FCPXML 1.10**, **OpenTimelineIO (`.otio`)**, **CMX 3600 EDL (`.edl`)** et sous-titres **`.srt`**.

---

## Installer ou lancer les exécutables (`exe/` et `dist/`)

- **Installateur Windows V7** : lancez `exe\Windows\OpenCraftStudio-Setup.exe`. Installe le logiciel, crée les raccourcis, configure `Drafts/` + `Presets/`, associe `.ocproj` et enregistre la désinstallation dans **Paramètres Windows > Applications > Applications installées**.
- **Version Portable Windows V7** : `exe\Windows\Portable_v7\OpenCraftStudio.exe` (+ `opencraft-cli.exe`). *(Remplacez `exe\Windows\Portable\` dès qu'aucune instance précédente n'est ouverte.)*
- **macOS Apple Silicon (M1-M4)** : `exe\Mac_Apple_Silicon\` — lancez `Installer_OpenCraft_Mac.command`, `Desinstaller_OpenCraft_Mac.command` ou `Lancer_OpenCraft_Mac.command`.
- **macOS Intel** : `exe\Mac_Intel\` (mêmes scripts et bundle `OpenCraft Studio.app`).

### Recompiler depuis Windows
```bat
packaging\build-all.bat
```

> **Export MP4/MOV/WebM :** L'export d'images (`PNG`, `JPEG`, `WebP`) et **Séquence PNG** fonctionne nativement sans logiciel tiers. Pour exporter en `MP4`/`MOV`/`WebM`, installez **FFmpeg** (`winget install Gyan.FFmpeg` sur Windows ou `brew install ffmpeg` sur macOS) ou cliquez sur **Localiser `ffmpeg.exe`...** dans l'onglet Export.

---

## Architecture Technique (.NET 10 + Avalonia 12 + SkiaSharp 3 SkSL)

- `src/OpenCraft.Core` : temps rationnel, 14 ratios, `SpeedRampPreset`, `TimelineMarker`, `AppWorkspaceConfig`, `ProjectLibraryService`, `TimelineInterchangeService` (EDL/FCPXML/OTIO/SRT), 12 LUTs `.cube`, 12 presets texte.
- `src/OpenCraft.Engine` : session headless *command-first*, **75 commandes typées** (dont `timeline.add_marker`, `timeline.delete_marker`, `timeline.ripple_delete_clip`, `timeline.freeze_frame`, `timeline.toggle_reverse`, `timeline.set_speed_ramp`, `timeline.set_track_mixer`), Undo/Redo 100 niveaux.
- `src/OpenCraft.Rendering` : 65 transitions SkSL (`GlTransitionsSksl`) + loader `.sksl`, 23 effets GPU SkSL (`SkslShaders`), polices OFL (`TextOverlayRenderer`), compositeur 4K asynchrone avec courbes speed-ramp/freeze/reverse, scopes, webcam réelle + mire SMPTE et pont FFmpeg à auto-détection étendue.
- `src/OpenCraft.Automation` & `src/OpenCraft.Cli` : CLI (`opencraft-cli`), serveur **MCP JSON-RPC 2.0**, ponts matériel `OscHardwareBridge`, `RemoteDeckServer`, `MidiControlSurface`, `CameraWatchFolderService`.
- `src/OpenCraft.Desktop` : interface sombre obsidienne & cyan (`#00D1E0`) en Avalonia 12 avec police **Inter** + **JetBrains Mono**, icônes vectorielles **Lucide** (ISC), Drag & Drop 60 fps (`StudioDragDrop`), VU-mètre stéréo (`AudioMeterControl`), filmstrips timeline, `CleanFeedWindow` et `HardwareSyncWorkspaceView`.
- `src/OpenCraft.Installer` : installateur/désinstallateur natif Windows Dark Studio (`OpenCraftStudio-Setup.exe`).
