# OpenCraft Studio Companion — Application Android (Kotlin + Jetpack Compose)

Application mobile compagnon officielle d'**OpenCraft Studio V8** permettant de piloter le montage, la colorimétrie, les thèmes RGB et d'afficher le guide interactif en temps réel depuis un smartphone ou une tablette Android.

## Connexion instantanée sans compilation (PWA Android intégrée)
1. Sur votre PC, ouvrez **OpenCraft Studio V8** → onglet **Sync Pro**.
2. Cochez **Autoriser l'accès Wi-Fi LAN**, cliquez **Démarrer Deck**.
3. Scannez le **QR Code** affiché avec l'appareil photo Android (le PIN 6 chiffres est inclus automatiquement).
4. Dans Chrome Android, appuyez sur **Menu ⋮ → Ajouter à l'écran d'accueil** pour obtenir l'application autonome en plein écran.

## Compiler l'APK natif Android (JDK 17 + Android SDK 35)
```bash
cd android/OpenCraftCompanion
./gradlew assembleRelease
```
*(Ou ouvrez directement `android/OpenCraftCompanion` dans Android Studio et cliquez **Build > Build APK(s)**.)*

## Sécurité
- Toutes les requêtes vers le PC exigent le **PIN d'appairage 6 chiffres** dans l'en-tête `X-OpenCraft-Token`.
- L'API distante n'autorise qu'une **liste blanche stricte de commandes de studio** (aucune commande système, aucun accès disque arbitraire).
