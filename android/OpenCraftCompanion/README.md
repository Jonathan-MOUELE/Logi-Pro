# Logi Pro Companion — Android & iOS (V9)

## 1. Mode Immédiat Android & iOS (Sans installation APK / App Store)
1. Dans **Logi Pro**, ouvrez **Sync Pro**, cochez **Autoriser l'accès Wi-Fi LAN**, puis cliquez **Démarrer Deck**.
2. Scannez le **QR Code** avec l'appareil photo de votre iPhone (iOS Safari) ou Android (Chrome).
3. Touchez **Partager → Sur l'écran d'accueil** (iOS) ou **Installer l'application** (Android).
4. Fonctions disponibles en direct :
   - Aperçu temps réel adaptatif (qualité et FPS ajustés selon le Wi-Fi, pause automatique à 0 client).
   - Transport (`Lecture/Pause`, `Image ±1`, `Couper`, `Marqueur`, `Dupliquer`, `Annuler/Rétablir`, `Freeze`).
   - **Téléphone → PC** : envoyez vos photos/vidéos/audios (JPG/PNG/HEIC/MP4/MOV/WAV/MP3, 2 Go max) directement dans Logi Pro sans câble ni cloud.
   - **PC → Téléphone** : téléchargez votre dernier export via `/api/exports/latest`.
   - Couleur rapide + synchronisation thème RGB + sécurité PIN 6 chiffres (verrouillage auto après 5 tentatives).

## 2. Projet Android Natif (Kotlin + Jetpack Compose)
- Code source complet dans `android/OpenCraftCompanion/` (copié aussi dans `exe/Android_Companion/`).
- Ouvrir le dossier dans **Android Studio** (JDK 17 + Android SDK 35) puis **Build → Build APK(s)**.
