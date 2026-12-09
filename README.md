# March7thHoney 4.7 — Android Localhost Edition

Standalone Android (`.apk`) port of [Mar7thDev/March7thHoney](https://github.com/Mar7thDev/March7thHoney) (`4.7` branch) designed for running a local Honkai: Star Rail 4.7.0 server directly on your phone without account registration.

> **AGPL-3.0 Notice:** This repository is a modified derivative of `Mar7thDev/March7thHoney` and remains licensed under the **GNU Affero General Public License v3.0** ([LICENSE](LICENSE), [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).

## Key Changes from Upstream

- **Standalone Android App (`AndroidApp/`)**: Runs the Dispatch HTTP server (`:21000`), Game KCP UDP server (`:23301`), SQLite database, Player Console (`/player`), and Admin Panel (`/admin`) inside an Android `ForegroundService`.
- **Account Creation Removed (`ServerOption.LocalhostMode = true`)**:
  - Public registration, email verification codes, password recovery, rate limiting, and risk/ban blocks are disabled.
  - On startup, a single Developer/GM account (`UID 10001`, username `local`, full `*` permissions) is automatically provisioned.
  - Entering **any** username/password in the game client (or opening `/player`) automatically logs into `UID 10001`.
- **Client Switcher Companion (`ClientSwitcherAndroid/`)**:
  - Kotlin + Native C++ (`libm7switcher.so`) Xposed/LSPatch module APK (`dev.march7th.honey.switcher`) for toggling between **Official Servers** and **Local (`http://127.0.0.1:21000`)**.
  - Uses an exported `ContentProvider` config bridge for non-root Android 11+ LSPatch compatibility, Java HTTP/OkHttp/WebView redirection, Java SSL unpinning (active only in Local mode), an editable JSON native RVA hex-patch profile, and a built-in no-PC setup guide (AntiSplit M + Shizuku + LSPatch).
- **Built-in Management UI**:
  - **Server Tab**: Start/Stop Foreground Service, copy `AdminKey`, toggle Localhost (`127.0.0.1`) vs LAN (`0.0.0.0`) binding, auto-download `Resource.bin` from a configured URL, auto-import from storage/Downloads, or pick a file manually.
  - **Console Tab**: Live server log viewer + GM command input (`help`, `scene reload`, `giveall`, etc.).
  - **Web Panel Tab**: Embedded WebView for Player Console (`/player/index.html`) and Admin Panel (`/admin/index.html`).

## Using the Android APK

1. Download `March7thHoney-<version>-android-arm64.apk` from [Releases](../../releases) and install it on an Android 8.0+ (`arm64-v8a`) device.
2. Provide `4.7.0` `Resource.bin` (if not already bundled into the release via `RESOURCE_BIN_URL`):
   - Paste an HTTP/HTTPS `Resource.bin` URL in the app (`Config.json` -> `Path.ResourceDownloadUrl`) and tap **Auto-Download** or **Start Server**; or
   - Place `Resource.bin` into your device's `Downloads` / app external files folder for automatic detection; or
   - Tap **Import File** to select `Resource.bin` manually.
3. Tap **Start Server**.
4. Configure your HSR `4.7.0` Android client/proxy to connect to `http://127.0.0.1:21000`.
5. Log in with any username and password — you will enter directly as `UID 10001` (`Developer` / GM).

## Automated APK Releases (GitHub Actions)

The workflow [`.github/workflows/android-release.yml`](.github/workflows/android-release.yml) automatically:
- Verifies the solution build (`March7thHoney.sln`) and builds `March7thHoney-<version>-android-arm64.apk` on every push to `4.7`.
- Publishes a signed GitHub Release with `March7thHoney-<version>-android-arm64.apk` attached whenever you push a `v*` tag (e.g., `v1.0.1`) or run **Actions → Android APK Release → Run workflow**, preserving annotated tag notes in the release description.

Optional repository secrets for persistent custom APK signing and automated `Resource.bin` bundling:
- `ANDROID_KEYSTORE_BASE64`
- `ANDROID_KEYSTORE_PASSWORD`
- `ANDROID_KEY_ALIAS`
- `ANDROID_KEY_PASSWORD`
- `RESOURCE_BIN_URL` (optional HTTPS URL to download `Config/Resource.bin` into the release APK at build time)

If not set, the workflow generates a valid release signing keystore automatically so every release APK is directly installable.

## Building Locally

Requirements: `.NET 10 SDK` with the `android` workload (`dotnet workload install android`), `JDK 21`, and Android SDK (API 36).

```bash
# Build desktop & shared libraries
dotnet build March7thHoney.sln -c Release

# Publish signed arm64 Android APK (Server)
dotnet publish AndroidApp/March7thHoney.Android.csproj -c Release -f net10.0-android -p:RuntimeIdentifier=android-arm64

# Test & build Client Switcher APK (Kotlin + NDK)
cd ClientSwitcherAndroid && ./gradlew testReleaseUnitTest assembleRelease
```

## License

Licensed under [GNU Affero General Public License v3.0 (AGPL-3.0)](LICENSE). Full upstream credits remain with [Mar7thDev/March7thHoney](https://github.com/Mar7thDev/March7thHoney) and its contributors.
