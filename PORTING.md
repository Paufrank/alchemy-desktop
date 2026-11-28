# Портирование на Linux и macOS / Cross-Platform Porting Roadmap

Архитектура v2 разделяет приложение на три слоя, чтобы перенос на Linux и macOS требовал замены только платформенного слоя (`src/Platform/*`) и тонкого UI, не затрагивая бизнес-логику в `src/Core/`:

| Слой | Текущая реализация (Windows) | Роль при портировании |
| --- | --- | --- |
| `src/Core/` | `Interfaces.cs`, `Settings.cs`, `AudioEngine.cs` (FFT + 6 генераторов осцилляции) | **Переносится напрямую** на .NET 8/9 (или 1-в-1 портируется на C++/Rust). У `AudioEngine` платформозависим только поток захвата PCM-сэмплов (WASAPI). |
| `src/Platform/Windows/` | `AlchemyPluginHost` (`aimp_alchemy.dll`), `DCompPresenter` (D3D11 + HLSL + DirectComposition), `DesktopWallpaperHost` (`Progman`/`WorkerW`) | **Заменяется** на `src/Platform/Linux/` или `src/Platform/macOS/`. |
| `src/UI/` | WinForms `ControlPanelForm` + `TrayController` | Заменяется на Avalonia / GTK4 / SwiftUI, работающие через единый контракт `IWallpaperController`. |

---

## 1. Главный шаг для обеих ОС: нативный движок визуализации (`IVisualizerBackend`)

В Windows рендер кадров выполняет бинарная Win64-библиотека `aimp_alchemy.dll` (GDI `SetDIBitsToDevice` в 32-битный BGRA DIB-буфер). На Linux и macOS её нужно заменить на нативную реализацию `IVisualizerBackend`:

1. **Сборка открытого C++ порта Alchemy (WMP Legacy Visualizers, MIT)** как разделяемой библиотеки (`libalchemy.so` на Linux, `libalchemy.dylib` на macOS):
   - Убрать Win32 GDI-вывод (`SetDIBitsToDevice`) и отдавать сырой буфер `uint32_t* bgra` размером `width * height` по плоскому C ABI:
     ```c
     void* alchemy_create(int width, int height);
     void  alchemy_resize(void* ctx, int width, int height);
     void  alchemy_draw(void* ctx, const AimpVisualData* data, uint32_t* out_bgra);
     void  alchemy_destroy(void* ctx);
     ```
   - `AimpVisualData` (`Peaks[2]`, `Spectrum[3][256]`, `WaveForm[2][512]`, `Pack = 1`) остаётся бинарно идентичным.
2. **Альтернатива для быстрого прототипа:** вынести саму математику Alchemy в кроссплатформенный compute/fragment-шейдер (GLSL/WGSL) или библиотеку на C++ без зависимости от Windows API.

---

## 2. Портирование на Linux (`src/Platform/Linux/`)

### 2.1. Поверхность рабочего стола (`IDesktopSurfaceHost`)
- **Wayland (GNOME/Sway/Hyprland/KDE Plasma 6):**
  - Протокол **`wlr-layer-shell-unstable-v1`** (`zwlr_layer_shell_v1`): создать surface на слое `ZWLR_LAYER_SHELL_V1_LAYER_BACKGROUND`, якоря по всем 4 сторонам, `exclusive_zone = -1`, `keyboard_interactivity = NONE`, пустой input region (`wl_region`) для полного проброса кликов.
  - *Примечание по GNOME Shell:* GNOME не реализует `wlr-layer-shell`; для GNOME потребуется небольшое GNOME Shell Extension либо режим окна с типом `_NET_WM_WINDOW_TYPE_DESKTOP` под XWayland/X11.
- **X11 (i3, XFCE, MATE, Cinnamon, KDE X11):**
  - Создать окно с `_NET_WM_WINDOW_TYPE` = `_NET_WM_WINDOW_TYPE_DESKTOP`, `_NET_WM_STATE_BELOW`, `_NET_WM_STATE_STICKY`, `_NET_WM_STATE_SKIP_TASKBAR`, `_NET_WM_STATE_SKIP_PAGER`, либо прикрепиться к root-окну (`RootWindow`) / виртуальному root (`__SWM_VROOT`).

### 2.2. Захват системного звука (`IAudioSignalSource`)
- **PipeWire (современный стандарт):** захват monitor-потока дефолтного sink через `libpipewire-0.3` (`PW_KEY_STREAM_CAPTURE_SINK = "true"`, формат `SPA_AUDIO_FORMAT_F32_LE`, 2 канала) → подача в существующий кольцевой буфер и 512-точечный FFT из `src/Core/AudioEngine.cs`.
- **Fallback (PulseAudio):** `libpulse-simple` (`pa_simple_new` на `<default_sink>.monitor`).

### 2.3. GPU-апскейлер и VSync (`IFramePresenter`)
- **OpenGL ES 3.0 / Vulkan + EGL (Wayland `wl_egl_window` / X11 GLX):**
  - Перевести HLSL-шейдер апскейлера (`Nearest`, `Bilinear`, 4×4 Catmull-Rom `Bicubic`, `Bicubic + CAS`, 9-tap Glow, Brightness/Contrast/Saturation) 1-в-1 в **GLSL 330 / ESSL 300**.
  - Загрузка CPU BGRA-буфера через `glTexSubImage2D(GL_TEXTURE_2D, ..., GL_BGRA, GL_UNSIGNED_BYTE, ptr)` (или PBO double-buffering).
  - VSync: `eglSwapInterval(display, 1)` + `wl_surface_frame` callback на Wayland (нативная герцовка монитора без холостого цикла).

### 2.4. UI и трей
- **UI:** Avalonia UI (.NET 8) или GTK4/libadwaita, привязанный к `IWallpaperController`.
- **Трей:** `StatusNotifierItem` (SNI / AppIndicator через D-Bus) — работает в KDE, GNOME (с расширением AppIndicator), Sway/Waybar, XFCE.

---

## 3. Портирование на macOS (`src/Platform/macOS/`)

### 3.1. Поверхность рабочего стола (`IDesktopSurfaceHost`)
- **`NSWindow` на уровне обоев:**
  - `window.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)))` (либо `.desktopWindow + 1`, чтобы лежать выше статических обоев и строго под иконками Finder на уровне `.desktopIconWindow`).
  - `window.styleMask = [.borderless]`
  - `window.ignoresMouseEvents = true`
  - `window.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]` (показывается на всех Spaces, не участвует в Mission Control / Cmd+Tab).
  - Подписка на `NSApplication.didChangeScreenParametersNotification` для пересоздания размера при подключении/смене мониторов (Retina `backingScaleFactor`).

### 3.2. Захват системного звука (`IAudioSignalSource`)
- **macOS 14.2+ (рекомендуется):** CoreAudio Process Tap API (`AudioHardwareCreateProcessTap` с `CATapDescription(stereoGlobalTapButExcludeProcesses: [])`) — нативный захват системного звука без виртуальных аудиодрайверов (нужно разрешение Screen & System Audio Recording).
- **macOS 13.0–14.1:** `ScreenCaptureKit` (`SCStream` с `capturesAudio = true`, `excludesCurrentProcessAudio = true`, минимальный видео-кадр).
- Полученные Float32 PCM-фреймы подаются в общий FFT и осцилляторный движок `src/Core/`.

### 3.3. GPU-апскейлер и VSync (`IFramePresenter`)
- **Metal (`CAMetalLayer` на `contentView`):**
  - Портировать HLSL-шейдер (fullscreen triangle + 4 режима апскейла + CAS + Glow + цветокоррекция) в **Metal Shading Language (MSL)** — синтаксис почти идентичен HLSL.
  - Загрузка CPU BGRA-буфера в `MTLTexture` (`MTLPixelFormat.bgra8Unorm`) через `texture.replace(region:mipmapLevel:withBytes:bytesPerRow:)`.
  - VSync на нативной частоте (включая ProMotion 120 Гц): `CADisplayLink` (macOS 14+) или `CVDisplayLink` (macOS 12–13) с `layer.displaySyncEnabled = true`.

### 3.4. UI и трей
- **Menu Bar:** `NSStatusBar.system.statusItem(withLength: .squareLength)` с иконкой и `NSMenu`.
- **Окно настроек:** SwiftUI `Settings` / `NSWindow` (или Avalonia UI, если сохранять единую кодовую базу на .NET 8) поверх `IWallpaperController`.

---

## 4. Чеклист переносимости `src/Core/`

- Не добавлять `System.Windows.Forms`, `System.Drawing` или Win32 P/Invoke в `src/Core/`.
- Все параметры визуализации хранить в `AppSettings` (INI/JSON в `~/.config/alchemy-wallpaper/` на Linux и `~/Library/Application Support/AlchemyWallpaper/` на macOS).
- Сохранить единую систему координат и формат буфера: top-down 32-bit `BGRA8` (`rowPitch = width * 4`), непрозрачный вывод (`alpha = 1.0` в шейдере).
