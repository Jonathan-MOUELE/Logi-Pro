# Logi Pro V9 (OpenCraft Studio)

**Suite gratuite et open source (licence MIT) de montage vidéo, retouche photo, étalonnage couleur Pro + éditeur de grain pellicule, éditeur audio, compositeur musical 32 Cubes, profils caméras Pro et compagnon Android / iOS** — inspirée de **DaVinci Resolve Studio**, **CapCut**, **Clipchamp**, **GarageBand**, **Adobe** et **Apple Silicon / Samsung One UI**.

---

## Nouveautés V9 — Suite Logi Pro

1. **Éditeur Audio & Compositeur Musical 32 Cubes (Suite Logi Pro)** :
   - **Éditeur Audio natif** (WAV PCM 16/24/32 + Float32 sans dépendance externe, import MP3/FLAC/OGG/M4A via FFmpeg optionnel) : forme d'onde interactive, spectre 32 bandes temps réel, mesure LUFS, coupe/trim/silence/inverser, time-stretch **WSOLA** (sans changer le pitch), 10 presets pro (Podcast, Cinéma, Studio, Lo-Fi, Radio…) et rack d'effets **avec interrupteur On/Off + Reset** (EQ 10 bandes, Compresseur, Limiteur, Noise Gate, Reverb Freeverb, Delay Stéréo, Chorus, Distorsion/Bitcrush, Réduction de bruit, Largeur stéréo).
   - **Compositeur 32 Cubes (Grille 8×4 + Séquenceur 16 pas)** : **160 sons synthétisés réels** répartis en **10 kits pro** (*Trap 808*, *Lo-Fi Chill*, *Synthwave 80s*, *House/EDM*, *Acoustic Drum Kit*, *Orchestral Cinéma*, *Cinematic SFX*, *Afro/Reggaeton*, *Jazz/Neo-Soul*, *Vocal & Ambient*). Importez vos propres fichiers `.wav`/`.mp3` ou un dossier complet dans n'importe quel Cube, jouez en direct (audio Windows natif `winmm` < 25 ms), enregistrez vos motifs, exportez en `.wav` ou envoyez directement sur la timeline (**Bounce → Timeline**).
2. **Étalonnage Couleur Pro, Éditeur de Grain Pellicule & 168 Filtres Empilables** :
   - **Éditeur de Grain Pellicule complet** : **11 émulations réelles** (*65mm IMAX*, *35mm Kodak 500T*, *16mm*, *Super 8mm*, *Kodak Portra 400*, *CineStill 800T*, *Tri-X 400*, *Ilford HP5*, *ISO 6400*…) + taille, rugosité, poids Ombres/Médiums/Hautes Lumières, grain chromatique ou monochrome, animé.
   - **Optique, Halo & Split Toning** : Halation pellicule (seuil + roue chromatique), Bloom, Aberration chromatique, Clarté, Dehaze, Netteté, Noir délavé, Vignette teintée, Split Toning (roues chromatiques Ombres / Hautes Lumières + balance), Mixeur RVB 3×3 et nœuds série.
   - **168 Filtres Pro** répartis en **17 catégories** avec **miniatures photo réelles**, **empilables** par clip (plusieurs filtres simultanés, On/Off individuel, intensité, Reset, Tout effacer, et bouton **Appliquer à tous les clips**).
   - **Pile d'Effets avec On/Off & Reset** : cliquer un effet active/désactive son état au lieu d'empiler des doublons ; chaque effet dispose d'un interrupteur `On/Off`, d'un bouton `Reset` individuel et d'un `Tout Reset`.
3. **Roues Chromatiques HSV Partout** :
   - Sélecteur visuel **Cercle Chromatique HSV + Teinte + Saturation/Luminosité + Nuancier** dans tous les panneaux (Photo Pinceau & Texte, Montage Texte & Contour, Couleur Halation/Vignette/Split Toning, Compositeur Cubes, Paramètres Thème RGB).
4. **Montage Style CapCut : Transitions sur la Même Ligne, Mode Simple 3 Pistes, Cartes Carrées & Double-Clic** :
   - **Transitions intégrées sur la ligne des clips** : badge nœud papillon (`▷◁`) directement entre les clips, glisser-déposer magnétique sur les raccords et application en 1 clic même sans clip pré-sélectionné.
   - **Mode Simple (3 pistes)** / **Mode Pro (Multipiste)** en 1 clic sur la timeline : démarre épuré avec 3 pistes (`V1`, `T1`, `A1`) et passe en multipiste illimité quand nécessaire.
   - **Légende des pistes** : `V1, V2…` = pistes **Vidéo / Photo** superposées ; `T1, T2…` = pistes **Texte / Stickers / Sous-titres** ; `A1, A2…` = pistes **Audio / Musique / Voix** ; `ADJ` = **Calque de réglage** (filtre/couleur global sur tout ce qui est dessous).
   - **Cartes Médias Carrées + Aperçu Double-Clic** : grille carrée compacte style CapCut, **double-clic** sur n'importe quel média pour le prévisualiser instantanément dans le Moniteur Source, sous-onglet **Bibliothèque** (fonds, fond vert, mires), onglet **Sous-titres / Captions**, menu **Disposition** (Flex Layouts : *Défaut*, *Média*, *Attributs*, *Vertical 9:16*), **Flèche circulaire Reset Position** sur la visionneuse et **Partager (Link Share)** (lien direct Wi-Fi local + plateformes).
   - **Visionneuse & Photo corrigés** : poignée de transformation non rognée aux bords, et outil **Déplacer / Échelle (V)** en Photo qui sélectionne directement l'image ou le texte visible (même si un calque de réglage est au-dessus).
5. **512 Stickers & Overlays (480 Open Source Microsoft Fluent Emoji 3D MIT + 32 HUD Pro)** :
   - **480 stickers 3D glossy réels** issus de **Microsoft Fluent Emoji (licence MIT)** + **32 overlays vectoriels animés** (*Viseur REC*, *HUD Timecode*, *Égaliseur Audio*, *Breaking News*, *Callouts*…), organisés en **17+ catégories**, Favoris, Récents et cartes carrées.
6. **Gouverneur de Ressources & Mode Éco 4K (RAM / Disque / GPU)** :
   - Architecture **Hub Unifié + Mode Éco (1 module lourd actif à la fois)** : au changement d'onglet (*Montage 4K* ↔ *Photo* ↔ *Audio*), les caches inactifs sont automatiquement libérés pour éviter la saturation RAM/VRAM.
   - Caches LRU bornés (`BoundedLruCache`), purge automatique du cache disque (`MaxDiskCacheMb`), barre RAM temps réel et bouton **`Libérer RAM`** en 1 clic dans la barre d'état, réglables dans *Paramètres → Ressources & 4K*.
7. **Compagnon Mobile Android & iOS V9 (PWA + Kotlin Compose)** :
   - Compatibilité **iOS Safari** (mode plein écran PWA, zones sûres encoche, icône écran d'accueil, zéro délai tactile) et **Android Chrome**.
   - **Transfert Téléphone → PC** (`POST /api/upload`, jusqu'à 2 Go, filtrage strict des extensions média, import automatique dans Logi Pro) et **PC → Téléphone** (téléchargement du dernier export).
   - **Zéro CPU au repos** (encodage aperçu JPEG automatiquement suspendu quand 0 téléphone connecté), qualité/FPS adaptatifs, max 2 clients simultanés, PIN temps constant avec verrouillage après 5 échecs (HTTP 429).

---

## Exécutables & Installation (`exe/`)

- **Installateur Windows V9** : `exe/Windows/OpenCraftStudio-Setup.exe` (installation propre, désinstallation depuis *Paramètres Windows > Applications*).
- **Portable Windows V9** : `exe/Windows/Portable/OpenCraftStudio.exe` (+ `opencraft-cli.exe` et tous les dossiers `Presets/`).
- **macOS Apple Silicon (M1–M4)** : `exe/Mac_Apple_Silicon/` (`Installer_OpenCraft_Mac.command`, `Lancer_OpenCraft_Mac.command`, `Desinstaller_OpenCraft_Mac.command`).
- **macOS Intel** : `exe/Mac_Intel/`.
- **Compagnon Android & iOS** : scannez le **QR Code** dans *Sync Pro* (installation instantanée PWA sur Android et iPhone/iPad), ou compilez l'application native Kotlin/Compose dans `android/OpenCraftCompanion/` (copiée dans `exe/Android_Companion/`).

### Recompiler depuis Windows
```bat
packaging\build-all.bat
```

> **Export MP4/MOV/WebM :** L'export d'images (`PNG`, `JPEG`, `WebP`), l'export audio (`WAV`) et les séquences PNG fonctionnent nativement sans outil tiers. Pour `MP4`/`MOV`/`WebM` et les proxies vidéo, installez **FFmpeg** (`winget install Gyan.FFmpeg` sur Windows ou `brew install ffmpeg` sur macOS) ou cliquez sur **Localiser `ffmpeg.exe`...** dans *Exporter*.
