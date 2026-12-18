# OpenCraft Studio V8

**Suite gratuite et open source (licence MIT) de montage vidéo, retouche photo, étalonnage couleur IA, mixage audio, profils caméras Pro et compagnon Android** pour **Windows**, **macOS** et **Android** — inspirée de **DaVinci Resolve Studio**, **CapCut**, **Clipchamp**, **Adobe** et **Apple Silicon / Samsung One UI**.

---

## Nouveautés V8

1. **Thèmes Studio Dynamiques Rouge / Bleu / Vert RGB / Cyan / RGB Perso** :
   - **Rouge Crimson (`#FF2D46`)** par défaut + changement en 1 clic dans la barre haute (**Rouge**, **Bleu Pro**, **Vert RGB**, **Cyan**) et curseurs **R / G / B personnalisés** dans *Paramètres → Thème & RGB*.
2. **Ajout & Gestion de Pistes Illimitées + Défilement Vertical Auto** :
   - Boutons directs **`+ Vidéo`**, **`+ Texte`**, **`+ Audio`**, **`+ Réglage`** sur la barre d'outils de la timeline et dans *Détails* (plus clic droit sur les en-têtes de pistes pour ajouter ou supprimer une piste).
   - Auto-scroll immédiat vers la piste créée + **barre de défilement verticale interactive** et molette souris.
3. **Aperçu Visuel des Projets sur l'Accueil** :
   - Chaque carte projet de la bibliothèque **Drafts** affiche automatiquement la **miniature réelle du projet** (`thumbnail.png` générée à l'enregistrement et à l'import).
4. **Catalogues Massivement Étendus** :
   - **98 polices Google Fonts SIL OFL intégrées** (+ toutes les polices système OS + recherche instantanée de police) et **32 presets texte** avec **18 animations texte** (*Karaoké*, *Word Pop*, *Decode Hacker*, *Wave*, *Roll Credits*, *Typewriter*…).
   - **106 transitions GPU SkSL** (*Whip Pan*, *Crash Zoom*, *Cube 3D*, *Flip 3D*, *Page Turn*, *Ink Bleed*, *Paper Tear*, *Barn Doors*, *Clock Wipe*, `gl-transitions` MIT + loader `.sksl`).
   - **61 effets vidéo GPU SkSL** (*Bokeh*, *Spin Blur*, *VHS II*, *Bad TV*, *CRT Scanlines*, *Grain 8mm/16mm/35mm*, *Film Burn*, *Wave Warp*, *Kaleidoscope*, *Data Mosh*, *Neon Outline*, *God Rays*, *Oil Paint*, *Cartoon*, *Halftone*, *Thermal*, *Night Vision*, *X-Ray*, *Chroma Key*…).
   - **32 LUTs 3D `.cube`** : **24 looks cinéma** (*Kodak 2383*, *Portra 400*, *Gold 200*, *Fuji Velvia/Eterna*, *CineStill 800T*, *Teal & Orange*…) + **8 LUTs techniques Caméra Log → Rec.709** (*Nikon N-Log*, *Leica L-Log*, *Samsung Log/HLG*, *Sony S-Log3*, *Canon C-Log3*, *Apple Log*, *ARRI/BMD*, *DJI D-Log M*).
   - **41 animations mouvement** (Entrée/Sortie & Boucles) + **32 stickers & overlays vectoriels animés** (*S'abonner*, *Like*, *Viseur REC*, *HUD Timecode*, *Égaliseur Audio*, *Breaking News*, *Flèches Néon*…).
5. **Matériel Caméras Pro (`camera-profiles.json`) & Proxies Automatiques** :
   - Base JSON éditable (`Presets/HardwareProfiles/camera-profiles.json`) avec profils **Nikon (Z8/Z9/Z6 III/Zf)**, **Leica (SL3/SL2-S/Q3/M11)**, **Samsung (Galaxy S24/S25 Ultra)**, **Sony FX/Alpha**, **Canon EOS R/Cinema**, **Blackmagic**, **DJI**, **GoPro** et **Apple ProRes Log**.
   - Détection USB/cartes, **Ingest Pro vérifié SHA-256**, génération de **proxies 720p FFmpeg** et application auto de la LUT Log.
6. **IA Colorimétrie Configurable (`ai-color-config.json`)** :
   - Analyseur colorimétrique local 100 % hors ligne (luminance, clipping hautes lumières/ombres, balance RGB, détection profil Log) + 5 styles cinéma et support optionnel d'un endpoint Vision LLM (Ollama/OpenAI/Gemini) dans `Presets/AI/ai-color-config.json`.
7. **Application Compagnon Android + QR Code LAN Sécurisé** :
   - Dans **Sync Pro**, activez le Companion Deck et scannez le **QR Code** depuis votre téléphone Android (PWA installable sur l'écran d'accueil avec aperçu direct `/api/preview.jpg`, transport, couleur, thèmes RGB PC et **Guide Pro interactif**).
   - Projet Android natif **Kotlin + Jetpack Compose** inclus dans [`android/OpenCraftCompanion/`](android/OpenCraftCompanion/README.md) (et copié dans `exe/Android_Companion/`).
8. **Sécurité & Stabilité de Lancement Durcies** :
   - **API LAN sécurisée** par **PIN 6 chiffres** (`X-OpenCraft-Token`), liste blanche stricte de commandes, contrôle `Origin` anti-CSRF et limite de corps `64 Ko`.
   - **FFmpeg sans injection** (`ProcessStartInfo.ArgumentList`), **FCPXML anti-XXE** (`DtdProcessing.Prohibit`, `XmlResolver = null`), blocage des chemins UNC/SMB/HTTP SSRF, **Zip-Slip** durci, écritures atomiques `.tmp` et journalisation globale des crashs (`Logs/crash.log`).

---

## Installer ou lancer les exécutables (`exe/` et `dist/`)

- **Installateur Windows V8** : `exe\Windows\OpenCraftStudio-Setup.exe` (assistant sombre Crimson V8, désinstallation dans *Paramètres Windows > Applications*).
- **Portable Windows V8** : `exe\Windows\Portable\OpenCraftStudio.exe` (ou `exe\Windows\Portable_v8\OpenCraftStudio.exe` si une ancienne instance verrouille `Portable\`).
- **macOS Apple Silicon (M1–M4)** : `exe\Mac_Apple_Silicon\` (`Installer_OpenCraft_Mac.command`, `Lancer_OpenCraft_Mac.command`, `Desinstaller_OpenCraft_Mac.command`).
- **macOS Intel** : `exe\Mac_Intel\`.
- **Android Companion** : QR Code PWA direct dans *Sync Pro*, ou projet Kotlin/Compose natif dans `android\OpenCraftCompanion\` (`exe\Android_Companion\`).

### Recompiler depuis Windows
```bat
packaging\build-all.bat
```

> **Export MP4/MOV/WebM :** L'export d'images (`PNG`, `JPEG`, `WebP`) et **Séquence PNG** fonctionne nativement sans logiciel tiers. Pour `MP4`/`MOV`/`WebM` et les proxies vidéo, installez **FFmpeg** (`winget install Gyan.FFmpeg` sur Windows ou `brew install ffmpeg` sur macOS) ou cliquez sur **Localiser `ffmpeg.exe`...** dans *Exporter*.
