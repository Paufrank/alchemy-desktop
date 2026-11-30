<div align="center">

# Alchemy Desktop

**100% Open-Source Nostalgic Windows Media Player Alchemy Live Wallpaper • by yar_ep**

*Ностальгические живые аудиореактивные обои рабочего стола для **Windows 10/11** и **macOS (Apple Silicon)** на базе собственного открытого C#-движка **Alchemy** (вдохновлённого WMP 10/11) с GPU-апскейлером (Direct3D 11 / Metal) и стеклянными контролами в стиле Frutiger Aero — без сторонних DLL.*

<p>
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest">
    <img src="https://img.shields.io/github/v/release/Paufrank/alchemy-desktop?style=for-the-badge&color=1f8ef1&label=Release" alt="Latest Release" />
  </a>
  <a href="https://github.com/Paufrank/alchemy-desktop/actions/workflows/build-and-release.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/Paufrank/alchemy-desktop/build-and-release.yml?style=for-the-badge&label=CI%20Win%20%2F%20macOS%20%2F%20Linux" alt="CI Win / macOS / Linux" />
  </a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20(24H2%2B)-0078D6?style=for-the-badge&logo=windows" alt="Windows 10 / 11 (24H2+)" />
  <img src="https://img.shields.io/badge/macOS-13%2B%20Apple%20Silicon-111827?style=for-the-badge&logo=apple" alt="macOS 13+ Apple Silicon" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-22c55e?style=for-the-badge" alt="License MIT" />
  </a>
  <img src="https://img.shields.io/badge/Engine-100%25%20Pure%20C%23%20(Zero%20DLLs)-38bdf8?style=for-the-badge" alt="100% Pure C# Zero DLLs" />
</p>

<h3>
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest/download/AlchemyWallpaper.exe">⬇ Download Windows (x64 .exe)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest/download/AlchemyDesktop-macOS-arm64.dmg">⬇ Download macOS (Apple Silicon .dmg)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Paufrank/alchemy-desktop/releases/latest">Release Notes &amp; SHA-256</a>
</h3>

<sub>
  Built automatically via <strong>GitHub Actions</strong> from 100% open-source code with <code>SHA256SUMS.txt</code> attached to every release.<br/>
  <em>Windows SmartScreen note:</em> Click <strong>More info → Run anyway</strong> (<em>Подробнее → Выполнить в любом случае</em>), or build from source in one command via <code>.\build.ps1</code>.<br/>
  <em>macOS Gatekeeper note:</em> Because the app is ad-hoc signed without a paid Apple Developer ID, drag <strong>Alchemy Desktop.app</strong> to <code>/Applications</code> and run once in Terminal: <code>xattr -cr "/Applications/Alchemy Desktop.app"</code>.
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
      <sub><b>System &amp; Tribute Tab</b> — fullscreen auto-pause, autostart (minimized to tray/menu bar) &amp; <code>yar_ep</code> WMP tribute</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/screenshots/alchemy_preview.png" alt="Live Alchemy Desktop Wallpaper Frame" width="100%" /><br/>
      <sub><b>Pure C# Alchemy Frame</b> — D3D11 HLSL / Metal Catmull-Rom Bicubic + CAS + Glow rendered behind desktop icons</sub>
    </td>
  </tr>
</table>

---

## Quick Start / Установка (Windows & macOS)

### Windows 10 / 11 (x64)
1. Download **[AlchemyWallpaper.exe](https://github.com/Paufrank/alchemy-desktop/releases/latest/download/AlchemyWallpaper.exe)** (portable single file, no installer needed).
2. Double-click to launch — if Windows Defender SmartScreen prompts on first run, click **More info → Run anyway** (*Подробнее → Выполнить в любом случае*).
3. The live wallpaper attaches behind your desktop icons immediately; closing the settings panel minimizes to the **system tray**, and optional **Autostart with Windows** (`--minimized`) is available in the **System** tab.

### macOS 13+ (Apple Silicon `arm64`)
1. Download **[AlchemyDesktop-macOS-arm64.dmg](https://github.com/Paufrank/alchemy-desktop/releases/latest/download/AlchemyDesktop-macOS-arm64.dmg)** and drag **Alchemy Desktop.app** into **Applications**.
2. Run the one-time Gatekeeper command in Terminal (required for unsigned open-source builds):
   ```bash
   xattr -cr "/Applications/Alchemy Desktop.app"
   ```
3. Launch **Alchemy Desktop** from Applications. On **macOS 14.2+**, grant **System Audio Recording** when prompted to react live to Mac playback (or use the built-in oscillators immediately on macOS 13–15). Control anytime from the **Menu Bar** orb icon and enable **Launch at Login** in the **System** tab.

---

## Features / Возможности

- **100% Open-Source Pixel-Faithful Pure C# Alchemy Engine (Zero Third-Party DLLs!)**
  - Authentic 1-to-1 MIT port in `src/Core/Alchemy/` faithfully recreating Windows Media Player 10/11 Alchemy (via Ryan Circelli's MIT WMP Legacy Visualizers):
    - **3 Alchemy Styles:** **`Classic WMP`** (default on first run, 100% authentic WMP pool), **`Psychedelic Flow`** (adds 6-fold `Hex Kaleidoscope`, `Spiral Tunnel`, `Liquid Oil` standing-wave refraction, `Silk Lissajous` harmonograph curves & subtle Kick Chromatic Breath), and **`Deep Trance`** (hypnotic viscous 20 Hz flow with silky high-Hz interpolation).
    - **Ultra-Low-Latency (~15–25 ms) Audio Sync:** 20 ms WASAPI Loopback on Windows & CoreAudio Process Tap on macOS 14.2+, asymmetric fast-attack / smooth-release spectrum response, and a display-rate 3-band Spectral Flux onset detector with calm damped `BassBounce` zoom (`<= 2.8%–4.5%` on strong bass hits, zero idle breathing).
    - **Zero-Stutter Async Multi-Threaded Pipeline:** background parallel `BuildLut` with O(1) swap, fused zero-IDIV morph + parallel SWAR blur (`>990–1500 FPS @ 960×540` deterministic, `~1.8 ms` avg @ 1080p).
- **Native Windows 10/11 (24H2/25H2+) & Native macOS (Apple Silicon `arm64`)**
  - **Windows:** DirectComposition + DXGI Flip-Discard SwapChain (`DXGI_ALPHA_MODE_IGNORE`) + D3D11 HLSL (`vs_4_0`/`ps_4_0`) on a `WS_EX_NOREDIRECTIONBITMAP` child of `Progman` behind `SHELLDLL_DefView` icons, plus classic Win10 fallback.
  - **macOS 13+ (Apple Silicon):** Native Swift/AppKit/SwiftUI `.app` linking `.NET 8 NativeAOT` `libAlchemyCore.dylib`, Metal GPU upscaler (`Shaders.metal` — 1-to-1 port of HLSL), ProMotion 60/120 Hz VSync, click-through `NSWindow` per display behind Finder icons & Desktop Widgets, CoreAudio Process Tap (`macOS 14.2+`), `SMAppService` Launch at Login, and Menu Bar icon.
- **GPU Upscaler & Real-Time Post-FX (HLSL & Metal)**
  - **4 Upscale Modes:** `Nearest`, `Bilinear`, `Bicubic` (4×4 Catmull-Rom — Classic WMP default), and `Bicubic + CAS` (Contrast Adaptive Sharpening).
  - **Live Controls:** Render Scale (`25%–100%`), CAS Sharpen, 9-tap Bloom/Glow, Brightness, Contrast, Saturation.
- **Nostalgic WMP 10/11 × Frutiger Aero Glass UI (`RU | EN`)**
  - Embedded live mini-viewport with active preset HUD, glass reflection, telemetry (`Hz • D3D11 / Metal`), live dual-channel **L / R stereo VU meters**, custom **Frutiger Aero crystal-glass cursors** inside the settings window, 4 Quick Mood Presets (*Classic WMP*, *Neon Crisp*, *Midnight Chill*, *Electric Pulse*), and instant **RU / EN** switcher.
- **Automated Multi-Platform CI/CD**
  - GitHub Actions builds & self-tests **Windows x64 `.exe`** (`windows-latest`), **macOS Apple Silicon `.dmg`** (`macos-15`), and verifies **Linux `.NET 8`** portable core (`ubuntu-latest`) on every push, publishing merged releases with `SHA256SUMS.txt` on `v*` tags.

---

## Project Layout / Структура проекта

```text
alchemy-desktop/
├── src/
│   ├── Core/
│   │   ├── Alchemy/                     # 100% pure C# MIT Alchemy engine (Palette, Kernels, Effects, Backend)
│   │   ├── AlchemyCore.csproj           # Portable .NET 8 library (zero Win32/GDI deps, verified on Linux CI)
│   │   ├── AlchemyCore.NativeAot.csproj # .NET 8 NativeAOT osx-arm64 shared library (libAlchemyCore.dylib)
│   │   ├── NativeExports.cs             # UnmanagedCallersOnly C ABI exports for macOS/Linux hosts
│   │   ├── Interfaces.cs / Settings.cs / Localization.cs / AudioEngine.cs
│   ├── Platform/
│   │   ├── Windows/                     # Win32/COM, D3D11/HLSL/DComp presenter, DesktopWallpaperHost
│   │   └── macOS/                       # Native Swift/AppKit/SwiftUI/Metal/CoreAudio host + build_macos.sh
│   ├── UI/                              # Windows AeroControls (incl. AeroCursorSet), ControlPanelForm & TrayController
│   └── Program.cs                       # Windows entry point, single-instance wakeup, CLI flags
├── tests/AlchemyCore.SmokeTest/         # Cross-platform .NET 8 smoke test (runs on Linux & Windows)
├── .github/workflows/                   # Automated Windows .exe + macOS .dmg + Ubuntu Linux .NET 8 CI
├── docs/screenshots/                    # Curated UI & Alchemy showcase screenshots
├── AlchemyWallpaper.manifest            # Win8/10/11 supportedOS + PerMonitorV2 DPI manifest
├── build.ps1                            # Windows zero-dependency build script (csc.exe)
└── PORTING.md                           # Cross-platform architecture & Linux porting roadmap
```

---

## Build from Source / Сборка из исходников

### Windows x64 (Zero external dependencies — uses built-in `.NET Framework 4.x csc.exe`)
```powershell
git clone https://github.com/Paufrank/alchemy-desktop.git
cd alchemy-desktop
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

### macOS Apple Silicon (`arm64`, macOS 13+, Xcode Command Line Tools + .NET 8 SDK)
```bash
git clone https://github.com/Paufrank/alchemy-desktop.git
cd alchemy-desktop
bash src/Platform/macOS/build_macos.sh
```
Produces `Alchemy Desktop.app`, `AlchemyDesktop-macOS-arm64.dmg`, and `SHA256SUMS-macos.txt`, and runs `--self-test` automatically.

### CLI Options / Параметры командной строки

| Flag | Platform | Description / Назначение |
| --- | --- | --- |
| *(no args)* | Win & macOS | Attaches live wallpaper to desktop(s) and opens the Aero Control Panel. |
| `--minimized` / `-m` | Win & macOS | Starts silently in the system tray / menu bar (used by Autostart / Launch at Login). |
| `--window` / `-w` | Win & macOS | Launches standalone resizable preview window mode. |
| `--self-test <path.png>` | Win & macOS | Runs full engine + GPU self-test across all 8 presets and exports a verified PNG. |
| `--capture-presets <dir>` | Windows | Renders all 8 built-in Alchemy presets to PNG files (`preset_0_*.png` … `preset_7_*.png`). |
| `--capture-ui <dir>` | Windows | Headlessly exports RU/EN UI screenshots with a live Alchemy frame. |
| `--legacy-dll <path>` | Windows | Optional: loads an external 64-bit `aimp_alchemy.dll` instead of the built-in pure C# engine. |
| `--install-autostart` / `--uninstall-autostart` | Windows | Adds or removes the `HKCU\...\Run` Windows autostart entry. |

---

## Credits & License / Авторство и лицензии

- **Alchemy Desktop** — created by **[yar_ep (Paufrank)](https://github.com/Paufrank/alchemy-desktop)**, released under the **[MIT License](LICENSE)**.
- **AI-assisted development / Соавторство с ИИ:** Built with **Google Antigravity** (Gemini 4 Neon) · Разработано совместно с **Google Antigravity** (Gemini 4 Neon).
- Original **Alchemy** visualizer concept — **Microsoft / Averett** (Windows Media Player 10/11).
- MIT algorithm reference & community preservation — **Ryan Circelli** (**WMP Legacy Visualizers**, MIT) & **Raul** (AIMP port).
