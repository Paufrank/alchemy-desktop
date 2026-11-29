# Портирование на Linux и macOS / Cross-Platform Porting Roadmap

Начиная с **v3.1**, ядро визуализации (`src/Core/Alchemy/`) представляет собой **100% чистый открытый C#-порт MIT WMP Alchemy** без зависимостей от Win32, GDI, `System.Drawing` и сторонних DLL, с комбинаторным многослотовым движком Random, аутентичной 32 Гц физикой + темпоральной интерполяцией для 165 Гц, и собирается + тестируется на **Ubuntu Linux (.NET 8)** в GitHub Actions!

| Слой | Текущий статус (v3.1) | Роль при портировании на Linux / macOS |
| --- | --- | --- |
| `src/Core/` (`AlchemyCore.csproj`) | **Готово и проверено на Linux CI** (`ManagedAlchemyBackend` с `DrawToBgra`, комбинаторный Random + 5 шоукейс-пресетов, упакованные `(y<<16)|x` LUT-ядра + SWAR-блюр без целочисленных делений, 512-pt FFT, 6 генераторов осцилляции, атомарный `AppSettings`, RU/EN `L10n`) | **Переносится без изменений** (`dotnet build src/Core/AlchemyCore.csproj`). У `AudioEngine` платформозависим только источник PCM-сэмплов (достаточно вызывать `PushStereoSamples(left, right, count)`). |
| `src/Platform/Windows/` | `DCompPresenter` (D3D11 + HLSL + DirectComposition + автовосстановление при `DXGI_ERROR_DEVICE_REMOVED`), `DesktopWallpaperHost` (`Progman`/`WorkerW`) | **Заменяется** на `src/Platform/Linux/` или `src/Platform/macOS/`. |
| `src/UI/` | WinForms `ControlPanelForm` + `AeroControls` + `TrayController` | Заменяется на Avalonia UI (.NET 8) / GTK4 / SwiftUI поверх единого контракта `IWallpaperController`. |

---

## 1. Проверка ядра на Linux/macOS прямо сейчас

```bash
dotnet build src/Core/AlchemyCore.csproj -c Release
dotnet run --project tests/AlchemyCore.SmokeTest/AlchemyCore.SmokeTest.csproj -c Release
```

`ManagedAlchemyBackend.DrawToBgra(bgraPtr, width, height, ref data)` рендерит 32-битные top-down кадры `BGRA8` (`0xFFRRGGBB`, `rowPitch = width * 4`) на CPU со скоростью **>480 FPS @ 960×540** и **>190 FPS @ 1920×1080** (и >75 FPS при 1080p 20-тиковом морфинге ядер без `IDIV`) — никакого C++ / `aimp_alchemy.dll` больше не требуется!

---

## 2. Портирование на Linux (`src/Platform/Linux/`)

### 2.1. Поверхность рабочего стола (`IDesktopSurfaceHost`)
- **Wayland (Sway / Hyprland / KDE Plasma 6 / wlroots):**
  - Протокол **`wlr-layer-shell-unstable-v1`** (`zwlr_layer_shell_v1`): создать surface на слое `ZWLR_LAYER_SHELL_V1_LAYER_BACKGROUND`, якоря по всем 4 сторонам, `exclusive_zone = -1`, `keyboard_interactivity = NONE`, пустой input region (`wl_region`) для полного проброса кликов.
  - *Примечание по GNOME Shell:* GNOME не реализует `wlr-layer-shell`; для GNOME потребуется небольшое GNOME Shell Extension либо окно с типом `_NET_WM_WINDOW_TYPE_DESKTOP` под XWayland/X11.
- **X11 (i3, XFCE, MATE, Cinnamon, KDE X11):**
  - Создать окно с `_NET_WM_WINDOW_TYPE` = `_NET_WM_WINDOW_TYPE_DESKTOP`, `_NET_WM_STATE_BELOW`, `_NET_WM_STATE_STICKY`, `_NET_WM_STATE_SKIP_TASKBAR`, `_NET_WM_STATE_SKIP_PAGER`, либо прикрепиться к root-окну (`RootWindow`).

### 2.2. Захват системного звука (`IAudioSignalSource`)
- **PipeWire (современный стандарт):** захват monitor-потока дефолтного sink через `libpipewire-0.3` (`PW_KEY_STREAM_CAPTURE_SINK = "true"`, формат `SPA_AUDIO_FORMAT_F32_LE`, 2 канала) → передача в `AudioEngine.PushStereoSamples(left, right, count)`.
- **Fallback (PulseAudio):** `libpulse-simple` (`pa_simple_new` на `<default_sink>.monitor`).

### 2.3. GPU-апскейлер и VSync (`IFramePresenter`)
- **OpenGL ES 3.0 / Vulkan + EGL (Wayland `wl_egl_window` / X11 GLX):**
  - Перевести HLSL-шейдер апскейлера (`Nearest`, `Bilinear`, 4×4 Catmull-Rom `Bicubic`, `Bicubic + CAS`, 9-tap Glow, Brightness/Contrast/Saturation) 1-в-1 в **GLSL 330 / ESSL 300**.
  - Загрузка CPU BGRA-буфера из `ManagedAlchemyBackend.CurrentFrameBuffer` через `glTexSubImage2D(GL_TEXTURE_2D, ..., GL_BGRA, GL_UNSIGNED_BYTE, ptr)`.
  - VSync: `eglSwapInterval(display, 1)` + `wl_surface_frame` callback на Wayland.

### 2.4. UI и трей
- **UI:** Avalonia UI (.NET 8) или GTK4/libadwaita, привязанный к `IWallpaperController`.
- **Трей:** `StatusNotifierItem` (SNI / AppIndicator через D-Bus).

---

## 3. Портирование на macOS (`src/Platform/macOS/`)

### 3.1. Поверхность рабочего стола (`IDesktopSurfaceHost`)
- **`NSWindow` на уровне обоев:**
  - `window.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)))` (выше статических обоев и строго под иконками Finder на уровне `.desktopIconWindow`).
  - `window.styleMask = [.borderless]`, `window.ignoresMouseEvents = true`.
  - `window.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]`.
  - Подписка на `NSApplication.didChangeScreenParametersNotification` для обновления при смене мониторов / Retina `backingScaleFactor`.

### 3.2. Захват системного звука (`IAudioSignalSource`)
- **macOS 14.2+ (рекомендуется):** CoreAudio Process Tap API (`AudioHardwareCreateProcessTap` с `CATapDescription(stereoGlobalTapButExcludeProcesses: [])`) → передача Float32 PCM в `AudioEngine.PushStereoSamples(...)`.
- **macOS 13.0–14.1:** `ScreenCaptureKit` (`SCStream` с `capturesAudio = true`, `excludesCurrentProcessAudio = true`).

### 3.3. GPU-апскейлер и VSync (`IFramePresenter`)
- **Metal (`CAMetalLayer` на `contentView`):**
  - Портировать HLSL-шейдер (fullscreen triangle + 4 режима апскейла + CAS + Glow + цветокоррекция) в **Metal Shading Language (MSL)** — синтаксис почти идентичен HLSL.
  - Загрузка BGRA-буфера в `MTLTexture` (`MTLPixelFormat.bgra8Unorm`) через `texture.replace(region:mipmapLevel:withBytes:bytesPerRow:)`.
  - VSync (включая ProMotion 120 Гц): `CADisplayLink` (macOS 14+) или `CVDisplayLink` (macOS 12–13).

### 3.4. UI и трей
- **Menu Bar:** `NSStatusBar.system.statusItem(withLength: .squareLength)` с иконкой и `NSMenu`.
- **Окно настроек:** SwiftUI или Avalonia UI (.NET 8) поверх `IWallpaperController`.

---

## 4. Инварианты переносимости `src/Core/`

- В `src/Core/` запрещены `System.Windows.Forms`, `System.Drawing` и безусловные Win32 P/Invoke (проверяется в CI джобой `verify-linux-core`).
- Все параметры визуализации хранятся в `AppSettings` (`~/.config/alchemy-wallpaper/` на Linux, `~/Library/Application Support/AlchemyWallpaper/` на macOS, `%LOCALAPPDATA%\AlchemyWallpaper\` на Windows).
- Единый формат буфера: top-down 32-bit `BGRA8` (`0xFFRRGGBB`, `rowPitch = width * 4`).
