# Портирование на macOS и Linux / Cross-Platform Architecture & Porting Roadmap

Начиная с **v3.3.0**, ядро визуализации (`src/Core/Alchemy/`) — **100% чистый открытый C#-порт MIT WMP Alchemy** — работает нативно на **Windows x64** и **macOS Apple Silicon (`arm64`)** (через `.NET 8 NativeAOT` `libAlchemyCore.dylib` + Swift/Metal/CoreAudio), а также собирается и тестируется на **Ubuntu Linux (.NET 8)** в GitHub Actions!

| Слой | Текущий статус (v3.3.0) | Платформы |
| --- | --- | --- |
| `src/Core/` (`AlchemyCore.csproj`, `AlchemyCore.NativeAot.csproj`, `NativeExports.cs`) | **Готово и проверено в CI** (Windows, macOS `osx-arm64` NativeAOT `.dylib`, Linux `.NET 8`) — комбинаторный Random + 3 стиля (`Classic WMP`, `Psychedelic Flow`, `Deep Trance`), асинхронные параллельные LUT-ядра без `IDIV`, 512-pt FFT с быстрой атакой/релизом, 6 генераторов осцилляции, 15 функций C ABI, RU/EN `L10n` | Windows, **macOS**, **Linux** |
| `src/Platform/Windows/` | **Готово (v3.2.2+)** — `DCompPresenter` (D3D11 + HLSL + DirectComposition + автовосстановление), `DesktopWallpaperHost` (`Progman`/`WorkerW`), WinForms Aero UI + кристалльные курсоры | Windows 10/11 (24H2+) |
| `src/Platform/macOS/` | **Готово (v3.3.0)** — Swift/AppKit/SwiftUI Frutiger Aero UI + Retina `AeroCursors`, `Shaders.metal` + `MacMetalEngine` (60/120 Hz ProMotion, общий кадр для всех мониторов), `NSWindow` уровня `.desktopWindow + 1`, CoreAudio Process Tap (`macOS 14.2+`), `SMAppService` Launch at Login, Menu Bar + `.dmg` | macOS 13+ Apple Silicon (`arm64`) |
| `src/Platform/Linux/` | **Открыто для портирования** — достаточно подключить `libAlchemyCore.so` (через тот же `NativeExports.cs` C ABI!) или `AlchemyCore.csproj` напрямую | Linux (Wayland / X11) |

---

## 1. Проверка ядра и C ABI на Linux / macOS прямо сейчас

```bash
# Проверка переносимого ядра и 8 пресетов (.NET 8)
dotnet build src/Core/AlchemyCore.csproj -c Release
dotnet run --project tests/AlchemyCore.SmokeTest/AlchemyCore.SmokeTest.csproj -c Release

# Сборка готового нативного macOS Apple Silicon .app и .dmg
bash src/Platform/macOS/build_macos.sh
```

`ManagedAlchemyBackend.DrawToBgra(bgraPtr, width, height, ref data)` (и C ABI `alchemy_render_frame`) рендерит 32-битные top-down кадры `BGRA8` (`0xFFRRGGBB`, `rowPitch = width * 4`) на CPU со скоростью **>990–1500 FPS @ 960×540** и **~1.8 мс/кадр @ 1080p** — никакого C++ / `aimp_alchemy.dll` не требуется!

---

## 2. Портирование на Linux (`src/Platform/Linux/`)

Благодаря готовому C ABI в `src/Core/NativeExports.cs` и `AlchemyCore.NativeAot.csproj` (`-r linux-x64` / `-r linux-arm64` → `libAlchemyCore.so`), хост под Linux можно написать как на **C#/.NET 8 (Avalonia)**, так и на **C/C++/Rust/GTK4**, вызывая те же 15 функций из `AlchemyCoreBridge.h`!

### 2.1. Поверхность рабочего стола (`IDesktopSurfaceHost`)
- **Wayland (Sway / Hyprland / KDE Plasma 6 / wlroots):**
  - Протокол **`wlr-layer-shell-unstable-v1`** (`zwlr_layer_shell_v1`): создать surface на слое `ZWLR_LAYER_SHELL_V1_LAYER_BACKGROUND`, якоря по всем 4 сторонам, `exclusive_zone = -1`, `keyboard_interactivity = NONE`, пустой input region (`wl_region`) для полного проброса кликов.
  - *Примечание по GNOME Shell:* GNOME не реализует `wlr-layer-shell`; потребуется небольшое GNOME Shell Extension либо окно с `_NET_WM_WINDOW_TYPE_DESKTOP` под XWayland/X11.
- **X11 (i3, XFCE, MATE, Cinnamon, KDE X11):**
  - Окно с `_NET_WM_WINDOW_TYPE_DESKTOP`, `_NET_WM_STATE_BELOW`, `_NET_WM_STATE_STICKY`, `_NET_WM_STATE_SKIP_TASKBAR`, `_NET_WM_STATE_SKIP_PAGER`.

### 2.2. Захват системного звука (`IAudioSignalSource`)
- **PipeWire (современный стандарт):** захват monitor-потока дефолтного sink через `libpipewire-0.3` (`PW_KEY_STREAM_CAPTURE_SINK = "true"`, `SPA_AUDIO_FORMAT_F32_LE`, 2 канала) → передача в `alchemy_push_audio(...)` / `AudioEngine.PushStereoSamples(...)`.
- **Fallback (PulseAudio):** `libpulse-simple` (`pa_simple_new` на `<default_sink>.monitor`).

### 2.3. GPU-апскейлер и VSync (`IFramePresenter`)
- **OpenGL ES 3.0 / Vulkan + EGL (Wayland `wl_egl_window` / X11 GLX):**
  - Перевести `Shaders.metal` / HLSL-шейдер (`Nearest`, `Bilinear`, 4×4 Catmull-Rom `Bicubic`, `Bicubic + CAS`, Kick Chromatic Breath, 9-tap Glow, Brightness/Contrast/Saturation) 1-в-1 в **GLSL 330 / ESSL 300**.
  - Загрузка CPU BGRA-буфера через `glTexSubImage2D(GL_TEXTURE_2D, ..., GL_BGRA, GL_UNSIGNED_BYTE, ptr)`.
  - VSync: `eglSwapInterval(display, 1)` + `wl_surface_frame` callback на Wayland.

### 2.4. UI и трей
- **UI:** Avalonia UI (.NET 8) или GTK4/libadwaita поверх `IWallpaperController` / `AlchemyCoreBridge.h`.
- **Трей:** `StatusNotifierItem` (SNI / AppIndicator через D-Bus).

---

## 3. Инварианты переносимости `src/Core/`

- В `src/Core/` запрещены `System.Windows.Forms`, `System.Drawing` и безусловные Win32 P/Invoke (проверяется в CI джобами `verify-linux-core` и `build-macos`).
- Настройки хранятся в:
  - Windows: `%LOCALAPPDATA%\AlchemyWallpaper\settings.ini`
  - macOS: `~/Library/Application Support/AlchemyWallpaper/settings.ini`
  - Linux: `~/.config/alchemy-wallpaper/settings.ini`
- Единый формат буфера: top-down 32-bit `BGRA8` (`0xFFRRGGBB`, `rowPitch = width * 4`).
