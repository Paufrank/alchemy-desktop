<div align="center">

# Alchemy Desktop

**Nostalgic Windows Media Player Alchemy Live Wallpaper • by yar_ep**

*Ностальгические живые аудиореактивные обои рабочего стола Windows на базе легендарной визуализации Alchemy (WMP 10/11) с GPU-апскейлером и стеклянными контролами в стиле Frutiger Aero.*

<p>
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest">
    <img src="https://img.shields.io/badge/Release-v2.1.0-1f8ef1?style=for-the-badge" alt="Release v2.1.0" />
  </a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20(24H2%2B)-0078D6?style=for-the-badge&logo=windows" alt="Windows 10 / 11 (24H2+)" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-22c55e?style=for-the-badge" alt="License MIT" />
  </a>
  <img src="https://img.shields.io/badge/Dependencies-Zero%20(Pure%20.NET%204.x)-38bdf8?style=for-the-badge" alt="Zero Dependencies" />
</p>

<h3>
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest/download/AlchemyWallpaper.exe">⬇ Download AlchemyWallpaper.exe (v2.1.0 · x64)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest">Release Notes</a>
</h3>

<sub>
  <strong>SHA-256:</strong> <code>0CC4201FEEE8399257E10DD7CCFC98D14988DB80E593B60A443B9601AF9A8834</code><br/>
  <em>SmartScreen note:</em> Because this portable open-source executable is unsigned, Windows Defender SmartScreen may show a warning on first launch — click <strong>More info → Run anyway</strong> (<em>Подробнее → Выполнить в любом случае</em>), or verify the SHA-256 / compile from source in one command via <code>.\build.ps1</code>.
</sub>

</div>

---

## Showcase / Скриншоты

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/ui_en_visuals.png" alt="Alchemy Desktop Aero UI (English)" width="100%" /><br/>
      <sub><b>WMP 10/11 × Frutiger Aero Glass Deck (EN)</b> — live mini-viewport, stereo VU meter, GPU upscaler &amp; mood presets</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/ui_ru_visuals.png" alt="Alchemy Desktop Aero UI (Russian)" width="100%" /><br/>
      <sub><b>Интерфейс на русском языке (RU)</b> — мгновенное переключение <code>RU | EN</code> прямо в шапке окна и в трее</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/ui_ru_system.png" alt="System and Tribute Tab" width="100%" /><br/>
      <sub><b>System &amp; Tribute Tab</b> — fullscreen auto-pause, Windows autostart (minimized to tray) &amp; <code>yar_ep</code> WMP tribute</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/alchemy_preview.png" alt="Live Alchemy Desktop Wallpaper Frame" width="100%" /><br/>
      <sub><b>Live Alchemy Frame</b> — D3D11 HLSL Catmull-Rom Bicubic + CAS + Glow rendered behind desktop icons</sub>
    </td>
  </tr>
</table>

---

## Features / Возможности

- **Native Windows 11 24H2 / 25H2+ & Windows 10 Desktop Integration**
  - Renders directly via **DirectComposition + DXGI Flip-Discard SwapChain** (`DXGI_ALPHA_MODE_IGNORE`) onto a `WS_EX_NOREDIRECTIONBITMAP` child of `Progman`, strictly behind `SHELLDLL_DefView` icons and above `WorkerW` (with automatic fallback for classic Win10/11 `<= 23H2` desktops).
- **D3D11 HLSL GPU Upscaler & Real-Time Post-FX (`vs_4_0` / `ps_4_0`)**
  - **4 Upscale Modes:** `Nearest`, `Bilinear`, `Bicubic` (4×4 Catmull-Rom), and `Bicubic + CAS` (Contrast Adaptive Sharpening).
  - **Live Controls:** Render Scale (`25%–100%`), CAS Sharpen, 9-tap Bloom/Glow, Brightness, Contrast, Saturation.
- **Monitor-Hz VSync Render Thread**
  - Dedicated background render loop with automatic display refresh detection (`EnumDisplaySettings` + `DwmFlush`): **VSync (Monitor Hz)**, **VSync / 2**, **60 FPS**, **30 FPS**, **15 FPS**.
- **WASAPI Loopback Audio + 6 Oscillation Modes**
  - Captures system audio directly via pure-COM WASAPI Loopback + 512-point Hann radix-2 FFT (no microphone required).
  - **6 Modes:** `Auto` (PC audio + organic fallback in silence), `System Only`, `Ambient Chill`, `Synth Pulse`, `Electric Storm`, `Harmonic Lissajous`, with live Audio Gain, Spectrum Smoothing, Speed, Energy, and Silence Timeout sliders.
- **Nostalgic WMP 10/11 × Frutiger Aero Glass UI (`RU | EN`)**
  - Embedded live `AlchemyMiniViewport` with glass reflection, HUD telemetry (`Hz • D3D11`), and live dual-channel **L / R stereo VU meters**.
  - Iconic glowing sapphire Play/Pause orb, **4 Quick Mood Presets** (*Classic WMP*, *Neon Crisp*, *Midnight Chill*, *Electric Pulse*), instant **RU / EN** switcher (UI + tray menu), and multi-resolution (`16/32/48/256 px`) glossy orb `.ico`.
- **Zero External Dependencies**
  - Pure `.NET Framework 4.x` (x64, C# 5.0) + Win32/COM P/Invoke — compiles directly with Windows' built-in `csc.exe`, zero NuGet packages, no Visual Studio required.

---

## Project Layout & Cross-Platform Porting / Структура и портирование

```text
alchemy-desktop/
├── src/
│   ├── Core/                  # Platform-agnostic core: AppSettings, L10n (RU/EN), interfaces, AudioEngine + FFT
│   ├── Platform/Windows/      # Win32/COM, AlchemyPluginHost, D3D11/HLSL/DComp presenter, DesktopWallpaperHost
│   ├── UI/                    # AeroControls, ControlPanelForm (WMP Aero Glass) & TrayController
│   └── Program.cs             # Entry point, single-instance wakeup, CLI flags (--self-test, --capture-ui)
├── docs/screenshots/          # Curated UI & Alchemy showcase screenshots
├── AlchemyWallpaper.manifest  # Win8/10/11 supportedOS + PerMonitorV2 DPI manifest
├── AlchemyWallpaper.ico       # Multi-resolution orb icon (16/32/48/256 px, generated by build.ps1)
├── build.ps1                  # Generates .ico and compiles portable AlchemyWallpaper.exe
├── PORTING.md                 # Architecture & roadmap for Linux (Wayland/X11 + PipeWire) and macOS (Metal)
└── extracted/                 # Local user-supplied aimp_alchemy.dll (gitignored)
```

Interested in bringing Alchemy Desktop to **Linux** or **macOS**? See **[PORTING.md](PORTING.md)** for the clean `src/Core/` abstraction boundaries and platform roadmap.

---

## Build from Source / Сборка из исходников (Windows x64)

1. Place the 64-bit `aimp_alchemy.dll` (from `aimp_alchemy.aimppack`, archive path `aimp_alchemy/x64/aimp_alchemy.dll`) at:
   ```text
   extracted\aimp_alchemy\x64\aimp_alchemy.dll
   ```
2. Run the build script in PowerShell (uses built-in `.NET Framework 4.x csc.exe` — no SDK install needed):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
3. `AlchemyWallpaper.exe` is built in the repository root with `AlchemyWallpaper.ico`, `AlchemyWallpaper.manifest`, and `aimp_alchemy.dll` embedded.

### CLI Options / Параметры командной строки

| Flag | Description / Назначение |
| --- | --- |
| *(no args)* | Attaches live wallpaper to the desktop and opens the Aero Control Panel (second launch wakes the existing window). |
| `--minimized` / `-m` | Starts silently in the system tray (used by Windows Autostart). |
| `--window` / `-w` | Launches standalone resizable preview window mode. |
| `--self-test <path.png>` | Exercises D3D11 + HLSL + DirectComposition, all 4 upscale modes, all 6 oscillation modes, and dynamic resize, exporting a verified PNG. |
| `--capture-ui <dir>` | Headlessly exports UI screenshots (`ui_ru_visuals.png`, `ui_ru_audio.png`, `ui_ru_system.png`, `ui_en_visuals.png`) with a live Alchemy frame. |
| `--install-autostart` / `--uninstall-autostart` | Adds or removes the `HKCU\...\Run` Windows autostart entry. |

---

## Credits & License / Авторство и лицензии

- **Alchemy Desktop** — created by **[yar_ep (Paufrank)](https://github.com/Paufrank/alchemy-desktop)**, released under the **[MIT License](LICENSE)**.
- **AI-assisted development / Соавторство с ИИ:** Built with **Google Antigravity** (Gemini 4 Neon) · Разработано совместно с **Google Antigravity** (Gemini 4 Neon).
- Original **Alchemy** visualizer — **Microsoft / Averett** (Windows Media Player 10/11).
- **WMP Legacy Visualizers** (MIT) & AIMP port (`aimp_alchemy.dll`) — **Ryan Circelli** & **Raul**. The `aimp_alchemy.dll` binary is supplied separately by the user and excluded from this repository via `.gitignore`.
