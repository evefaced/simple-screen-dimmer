<p align="center">
  <img src="icon.png" width="96" alt="Simple Screen Dimmer icon">
</p>

<h1 align="center">Simple Screen Dimmer</h1>

<p align="center">
  A tiny Windows app to set <b>brightness</b> and <b>warmth</b> for each monitor individually — a lightweight, free alternative to paid eye-comfort tools.
</p>

<p align="center">
  <img src="screenshot.png" width="380" alt="Simple Screen Dimmer screenshot">
</p>

---

## Features

- **Per-monitor control** — every display gets its own brightness and warmth slider.
- **Brightness** — dims the screen via software (down to 20%, never fully black).
- **Warmth** — lowers the colour temperature from 6500K (neutral) toward ~3000K, cutting blue light for easier evening viewing.
- **Lives in the system tray** — closing the window keeps it running in the background; the effect stays active.
- **Remembers your settings** and re-applies them on the next launch.
- **Tiny and self-contained** — a single ~28 KB `.exe`, no installer, no dependencies.

## How it works

The app adjusts each monitor's **gamma ramp** through the Windows graphics API
(`SetDeviceGammaRamp`) — the same technique used by tools like f.lux. Because the
adjustment happens at the GPU's output stage, it:

- never draws a layer over your other windows,
- does not appear in screenshots or screen recordings,
- and cannot interfere with games or any other program.

When you quit, it restores each monitor's original gamma, leaving no trace.

## Privacy & safety

- **No admin rights**, **no network access**, no background service, no autostart.
- It only changes display colour output — nothing else on your system is touched.
- Settings are stored locally in `%APPDATA%\SimpleScreenDimmer\settings.txt`.

## Usage

1. Run **`SimpleScreenDimmer.exe`**.
2. Drag the **Brightness** / **Warmth** sliders for each monitor.
3. **Close (X)** the window to tuck it into the tray (the sun icon by the clock).
   - Double-click the tray icon to reopen it.
   - Right-click it for **Open / Reset all / Quit**.
4. **Quit** (from the tray menu) fully exits and restores your original display settings.

> **Tip:** to start it automatically with Windows, press `Win + R`, type
> `shell:startup`, press Enter, and drop a shortcut to the `.exe` into that folder.

## Building from source

You don't need Visual Studio or any SDK — Windows already includes the C# compiler.

1. Download/clone this repository.
2. Double-click **`build.bat`**.
3. It produces `SimpleScreenDimmer.exe` in the same folder.

The build renders the app icon (`app.ico`) from the same source code, then compiles
`ScreenDimmer.cs` with the icon embedded.

## Notes & limitations

- A few setups (HDR enabled, or some laptop GPUs) clamp gamma ramps, which limits
  how dark or warm the screen can go. This is a Windows limitation shared by other
  gamma-based tools.
- Tested on Windows 10 and 11.

## License

[MIT](LICENSE) — free to use, modify, and share.
