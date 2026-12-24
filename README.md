# VR Player Adv

A VR video player for **XREAL One Pro** and **XREAL Air** glasses, driven from a **XREAL Beam Pro**.
The video plays only on the glasses. All controls are on the Beam Pro screen, which works as the remote.

Current version: see `version.json` (shown in the app's title bar too). Download the APK from the
[Releases page](../../releases/latest).

## Features

- **Video on the glasses, controls on the phone.** Library, player controls and settings all live on the Beam Pro screen.
- **Formats.** Flat 2D, 3D side-by-side and top-bottom (half and full), 180° and 360° (mono and 3D), and fisheye 180/190/200/220°. The format is guessed from the file name and resolution, and you can change it with the Format button.
- **Library.** Add any folder on the phone or the SD card with *Add Directory*. Folders show their video count and total size. Videos show size, resume position and format. Tabs: *My folders*, *Favorites*, *Recent*. You can also paste a URL to stream.
- **Thumbnails** (can be turned off in Settings), resume where you left off, and per-file memory of format, zoom, head-tracking and view offset.
- **Favorites, move and delete.** Tap *Select* to pick several files and move them to another folder or delete them. Moves between phone storage and the SD card show progress, speed and time left, and can be cancelled. The star button in the player also marks a favorite.
- **Playback errors.** A video that failed to play shows a red "!" badge on its thumbnail. Unsupported codecs (for example some AV1 files) show a message.
- **Player controls.** Play/pause, 10 s back/forward, seek bar, previous/next video, recenter, head tracking on/off.
- **Touch pad.** Drag on the phone screen to pan and tilt the picture (works with head tracking on); pinch to zoom.
- **Filter.** Three-way picture filter: smooth, bilinear, sharp.
- **Screen size.** Three-way zoom: 0.5x, 0.8x, 1.0x.
- **Glasses detection.** The app shows whether the glasses are connected and in full 3D (3840x1080) mode, and restarts itself if you change the glasses mode while it runs.
- **Upload from your computer.** Turn on *Upload from computer* in Settings. The app shows an address like `http://192.168.x.x:8765/?k=ABC123`. Open it in a browser on the same Wi-Fi, drop in several video files, and watch per-file progress, speed and time left, with pause and cancel per file. Files go to the folder marked with the radio button in *My folders*.
- **Themes.** System, light or dark.

## Using the app

1. Plug the glasses into the Beam Pro. Set the glasses to **full 3D (SBS) mode** in the XREAL controls before starting the app. The app can detect the mode but cannot change it.
2. Start **VR Player Adv**. On first launch it asks to add itself to the home screen.
3. Tap **Add Directory** and pick the folder (or the SD card) that holds your videos.
4. Tap a video. It plays on the glasses and the phone switches to the player controls.
5. If the picture looks wrong, tap **Format** and pick the matching layout (for example *3D SBS (half)* or *180° 3D SBS*).
6. Drag on the touch pad to look around, pinch to zoom, **Recenter** to reset the view. Turn **Head tracking** off for a fixed screen.
7. For VR content use no stabilization in the XREAL settings: the app does the head tracking itself (3DoF).

## Installing on the XREAL Beam Pro

1. Download `VrPlayer-<version>.apk` from the [latest release](../../releases/latest) on the Beam Pro (browser), or copy it over USB.
2. Open it from Files or Downloads. If asked, allow installs from that app (*Settings > Apps > Special access > Install unknown apps*).
3. Tap **Install**, then **Open**. When asked, allow access to all files: the app needs it to read your video folders.
4. The icon appears in the app list. Accept the prompt to add it to the home screen.

### Installing from a PC with a USB cable or wireless debugging

1. On the Beam Pro: *Settings > About* and tap *Build number* 7 times, then enable *Developer options > Wireless debugging*.
2. Tap *Pair device with pairing code* and note the IP, port and code.
3. On the PC (with Android platform-tools): `adb pair <ip>:<pairing-port>`, then `adb connect <ip>:<connect-port>`.
4. `adb install -r VrPlayer-<version>.apk`

## Installing on a Google Pixel or other Android phone (rough)

The app needs Android 12 (API 31) or newer and a 64-bit ARM phone.

1. Download the APK on the phone and open it. Allow *Install unknown apps* for your browser or file manager when prompted.
2. Tap Install. If Play Protect warns about an unknown developer, choose *Install anyway*.
3. Open the app and allow *All files access*.

Notes: this app is built around the Beam Pro's XREAL runtime. On other phones the library, upload page and phone-side UI should work, and XREAL glasses connected over USB-C may work with the XREAL Nebula/SDK services installed, but this is **untested**. Without glasses the app shows "No glasses connected".

## Building from source

- Unity **6000.0.85f2** with the Android module (IL2CPP, ARM64).
- The XREAL SDK 3.1.0 package (`com.xreal.xr`) is not included here (it is XREAL's). Put `com.xreal.xr.tar.gz` in `vendor/`; `Packages/manifest.json` points to it.
- `powershell -ExecutionPolicy Bypass -File tools/build.ps1` builds `Builds/VrPlayer-<version>.apk` (the version goes up by 0.1 once the previous build was uploaded).
- `powershell -ExecutionPolicy Bypass -File tools/deploy.ps1 -Address <ip>:<port>` installs the build over wireless debugging.
- Architecture notes: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Branches

`main` is the released code, `develop` is where new work happens.
