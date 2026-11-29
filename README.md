<div align="center">

# Alchemy Desktop

**100% Open-Source Nostalgic Windows Media Player Alchemy Live Wallpaper • by yar_ep**

*Ностальгические живые аудиореактивные обои рабочего стола Windows на базе собственного открытого C#-движка **Alchemy** (вдохновлённого WMP 10/11) с GPU-апскейлером и стеклянными контролами в стиле Frutiger Aero — без сторонних DLL.*

<p>
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest">
    <img src="https://img.shields.io/badge/Release-v3.2.0-1f8ef1?style=for-the-badge" alt="Release v3.2.0" />
  </a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20(24H2%2B)-0078D6?style=for-the-badge&logo=windows" alt="Windows 10 / 11 (24H2+)" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-22c55e?style=for-the-badge" alt="License MIT" />
  </a>
  <img src="https://img.shields.io/badge/Engine-100%25%20Pure%20C%23%20(Zero%20DLLs)-38bdf8?style=for-the-badge" alt="100% Pure C# Zero DLLs" />
</p>

<h3>
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest/download/AlchemyWallpaper.exe">⬇ Download AlchemyWallpaper.exe (Latest · x64)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest">Release Notes &amp; SHA-256</a>
</h3>

<sub>
  Built automatically via <strong>GitHub Actions</strong> from 100% open-source code with <code>SHA256SUMS.txt</code> attached to every release.<br/>
  <em>SmartScreen note:</em> Because this portable open-source executable is unsigned, Windows Defender SmartScreen may show a warning on first launch — click <strong>More info → Run anyway</strong> (<em>Подробнее → Выполнить в любом случае</em>), or build directly from a fresh <code>git clone</code> in one command via <code>.\build.ps1</code>.
</sub>

</div>

---

## Showcase / Скриншоты

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/screenshots/ui_en_visuals.png" alt="Alchemy Desktop Aero UI (English)" width="100%" /><br/>
      <sub><b>WMP 10/11 × Frutiger Aero Glass Deck (EN)</b> — live mini-viewport, active preset HUD, stereo VU meter &amp; GPU upscaler</sub>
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
      <sub><b>Pure C# Alchemy Frame</b> — D3D11 HLSL Catmull-Rom Bicubic + CAS + Glow rendered behind desktop icons</sub>
    </td>
  </tr>
</table>

---

## Features / Возможности

- **100% Open-Source Pixel-Faithful Pure C# Alchemy Engine (v3.2 — Zero Third-Party DLLs!)**
  - Authentic 1-to-1 MIT port in `src/Core/Alchemy/` faithfully recreating Windows Media Player 10/11 Alchemy (via Ryan Circelli's MIT WMP Legacy Visualizers):
    - **3 Alchemy Styles:** **`Classic WMP`** (100% untouched authentic WMP pool), **`Psychedelic Flow`** (adds 6-fold `Hex Kaleidoscope`, `Spiral Tunnel`, `Liquid Oil` standing-wave refraction, `Silk Lissajous` harmonograph curves & subtle HLSL Kick Chromatic Breath), and **`Deep Trance`** (hypnotic viscous 20 Hz flow with silky 165 Hz interpolation).
    - **Ultra-Low-Latency (~15–25 ms) 165 Hz Audio Sync:** 20 ms WASAPI Loopback capture, asymmetric fast-attack / smooth-release spectrum response, and a display-rate 3-band Spectral Flux onset detector for instant kick/snare/hi-hat reactions with zero missed transients.
    - **Combinatorial Multi-Slot Random Engine:** asynchronously pairs 1–2 layered foreground effects (`Atom Balls`, `Super Star`, `Wonder Wave`, `Silk Lissajous`) with randomized morphing warp kernels (`Comb Shear`, `Stretch Shift`, `Linear Shift`, 5 `Shift O' Scope` kaleidoscopes, `Hex Kaleidoscope`, `Spiral Tunnel`, `Liquid Oil`) + `Bass Bounce` zoom spring so the wallpaper flows organically and never loops!
    - **Silky 32 Hz Physics + 165 Hz Temporal Cross-Interpolation:** runs authentic ~32 Hz WMP Alchemy simulation & 5-tap SWAR velvet blur with pure lerp ink and smooth frame-to-frame SWAR blending on high-refresh displays (`>330–400 FPS @ 960×540` deterministic, `>190 FPS @ 1920×1080` on CPU).
    - **Portable across OSes:** `src/Core/AlchemyCore.csproj` has **zero Win32 / GDI / `System.Drawing` dependencies** and is CI-verified on **Ubuntu Linux (.NET 8)** on every push!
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
  - Embedded live `AlchemyMiniViewport` with active preset HUD, glass reflection, telemetry (`Hz • D3D11`), and live dual-channel **L / R stereo VU meters**.
  - Iconic glowing sapphire Play/Pause orb, **4 Quick Mood Presets** (*Classic WMP*, *Neon Crisp*, *Midnight Chill*, *Electric Pulse*), instant **RU / EN** switcher (UI + tray menu), and multi-resolution (`16/32/48/256 px`) glossy orb `.ico`.
- **Zero External Dependencies & Automated CI/CD**
  - Compiles on a fresh `git clone` with Windows' built-in `.NET Framework 4.x csc.exe` — zero NuGet packages, zero third-party binaries, no Visual Studio required.
  - Automated GitHub Actions workflow builds & self-tests `AlchemyWallpaper.exe` on `windows-latest`, verifies `AlchemyCore.csproj` + smoke tests on `ubuntu-latest`, and publishes signed-hash releases on `v*` tags.

---

## Project Layout & Cross-Platform Porting / Структура и портирование

```text
alchemy-desktop/
├── src/
│   ├── Core/
│   │   ├── Alchemy/               # 100% pure C# MIT Alchemy engine (Palette, Kernels, Effects, Backend)
│   │   ├── AlchemyCore.csproj     # Portable .NET 8 library project (zero Win32/GDI deps, verified on Linux CI)
│   │   ├── Interfaces.cs          # IVisualizerBackend, IAudioSignalSource, IFramePresenter, IDesktopSurfaceHost
│   │   ├── Settings.cs            # AppSettings + INI persistence
│   │   ├── Localization.cs        # Symmetric RU/EN localization (L10n)
│   │   └── AudioEngine.cs         # 512-pt Hann FFT + 6 oscillation generators (+ Win32 WASAPI capture)
│   ├── Platform/Windows/          # Win32/COM, D3D11/HLSL/DComp presenter, DesktopWallpaperHost (+ optional legacy DLL host)
│   ├── UI/                        # AeroControls, ControlPanelForm (WMP Aero Glass) & TrayController
│   └── Program.cs                 # Entry point, single-instance wakeup, CLI flags
├── tests/AlchemyCore.SmokeTest/   # Cross-platform .NET 8 smoke test (runs on Linux & Windows)
├── .github/workflows/             # Automated Windows EXE build/release + Ubuntu Linux .NET 8 CI
├── docs/screenshots/              # Curated UI & Alchemy showcase screenshots
├── AlchemyWallpaper.manifest      # Win8/10/11 supportedOS + PerMonitorV2 DPI manifest
├── build.ps1                      # Generates .ico and compiles portable AlchemyWallpaper.exe
└── PORTING.md                     # Architecture & roadmap for Linux (Wayland/X11 + PipeWire) and macOS (Metal)
```

Interested in bringing Alchemy Desktop to **Linux** or **macOS**? The pure C# Alchemy visualization engine (`src/Core/Alchemy/`) already builds and renders natively on Linux — see **[PORTING.md](PORTING.md)** for the thin OS-layer roadmap!

---

## Build from Source / Сборка из исходников (Windows x64)

No third-party DLLs, no NuGet packages, and no Visual Studio required — works straight from a fresh `git clone`:

```powershell
git clone https://github.com/Paufrank/alchemy-desktop.git
cd alchemy-desktop
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

`AlchemyWallpaper.exe` is built in the repository root with `AlchemyWallpaper.ico` and `AlchemyWallpaper.manifest` embedded.

### CLI Options / Параметры командной строки

| Flag | Description / Назначение |
| --- | --- |
| *(no args)* | Attaches live wallpaper to the desktop and opens the Aero Control Panel (second launch wakes the existing window). |
| `--minimized` / `-m` | Starts silently in the system tray (used by Windows Autostart). |
| `--window` / `-w` | Launches standalone resizable preview window mode. |
| `--self-test <path.png>` | Exercises Pure C# Alchemy (all 5 presets) + D3D11 + HLSL + DirectComposition + all 4 upscale modes & 6 oscillation modes + dynamic resize, reporting real FPS and exporting a verified PNG. |
| `--capture-presets <dir>` | Renders all 5 built-in Alchemy presets to PNG files (`preset_0_atom_balls.png` … `preset_4_shift_o_scope.png`). |
| `--capture-ui <dir>` | Headlessly exports UI screenshots (`ui_ru_visuals.png`, `ui_ru_audio.png`, `ui_ru_system.png`, `ui_en_visuals.png`) with a live Alchemy frame. |
| `--legacy-dll <path>` | Optional: loads an external 64-bit `aimp_alchemy.dll` instead of the built-in pure C# engine. |
| `--install-autostart` / `--uninstall-autostart` | Adds or removes the `HKCU\...\Run` Windows autostart entry. |

---

## Credits & License / Авторство и лицензии

- **Alchemy Desktop** — created by **[yar_ep (Paufrank)](https://github.com/Paufrank/alchemy-desktop)**, released under the **[MIT License](LICENSE)**.
- **AI-assisted development / Соавторство с ИИ:** Built with **Google Antigravity** (Gemini 4 Neon) · Разработано совместно с **Google Antigravity** (Gemini 4 Neon).
- Original **Alchemy** visualizer concept — **Microsoft / Averett** (Windows Media Player 10/11).
- MIT algorithm reference & community preservation — **Ryan Circelli** (**WMP Legacy Visualizers**, MIT) & **Raul** (AIMP port).
