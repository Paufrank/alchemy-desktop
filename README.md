# Alchemy Desktop — Live Wallpaper *(by yar_ep)*

Ностальгические живые аудиореактивные обои рабочего стола Windows на базе легендарной визуализации **Alchemy** из Windows Media Player 10/11 (порт AIMP `aimp_alchemy.dll` / WMP Legacy Visualizers) с GPU-апскейлером (Direct3D 11 HLSL + DirectComposition), нативной поддержкой Windows 11 24H2/25H2+, стеклянной панелью управления в духе WMP Aero и мгновенным переключением языков **RU / EN**.

> **English summary:** Created **by yar_ep** as a nostalgic Windows Media Player 10/11 × Frutiger Aero tribute. Lightweight, zero-dependency (.NET Framework 4.x x64, pure Win32/COM) live desktop wallpaper host for **Alchemy** with a GPU HLSL upscaler (Nearest / Bilinear / Catmull-Rom Bicubic / Bicubic + CAS), post-FX (Glow, Brightness, Contrast, Saturation), monitor-Hz VSync pacing, WASAPI Loopback FFT + 6 oscillation modes, embedded live mini-viewport + stereo VU meters, quick mood presets, instant **RU / EN** UI switching, and native Windows 11 24H2/25H2+ `Progman` / DirectComposition presentation.

---

## Возможности / Features

- **Ностальгический интерфейс WMP 10/11 × Frutiger Aero Obsidian Glass:**
  - Встроенное живое окно предпросмотра (`AlchemyMiniViewport`) с отражением стекла, телеметрией (`Hz • D3D11`) и живыми стерео-индикаторами уровня **VU (L / R)**.
  - Классическая стеклянная кнопка-сфера Play/Pause, 4 быстрых пресета настроения (*Классика*, *Неон*, *Релакс*, *Импульс*) и 3 вкладки без лишнего скролла.
  - Мгновенное переключение интерфейса и трея **RU | EN** прямо в шапке окна (выбор сохраняется в `settings.ini`).
  - Фирменная многослойная иконка-сфера (`AlchemyWallpaper.ico`: 16 / 32 / 48 / 256 px), встраиваемая в EXE.
- **Windows 11 24H2 / 25H2+ (`WS_EX_NOREDIRECTIONBITMAP` Progman)** и классический Windows 10/11 (`<= 23H2`) — нативный рендеринг через **DirectComposition + DXGI Flip-Discard SwapChain** (`DXGI_ALPHA_MODE_IGNORE`) поверх `WorkerW` и строго под иконками `SHELLDLL_DefView`.
- **GPU-апскейлер и пост-обработка (D3D11 HLSL `vs_4_0`/`ps_4_0`):**
  - 4 режима масштабирования: `Nearest`, `Bilinear`, `Bicubic` (4×4 Catmull-Rom), `Bicubic + CAS` (Contrast Adaptive Sharpening).
  - Живые ползунки: масштаб рендера (25%–100%), резкость апскейла, свечение (Glow), яркость, контраст, насыщенность.
- **Плавная синхронизация с герцовкой монитора (выделенный поток рендера):**
  - `VSync (герцовка монитора)`, `VSync / 2`, `60 FPS`, `30 FPS`, `15 FPS` с автоопределением частоты дисплея (`EnumDisplaySettings` + `DwmFlush`).
- **Звук и 6 режимов осцилляции:**
  - WASAPI Loopback (захват системного звука без микрофона + 512-точечный Hann FFT).
  - 6 режимов: Авто (звук ПК + плавный фон в тишине), Только звук ПК, Релакс (`AmbientChill`), Ритм и бас (`SynthPulse`), Шторм (`ElectricStorm`), Гармония (`HarmonicLissajous`).
  - Ползунки усиления, сглаживания спектра, скорости, энергии осцилляции и таймаута тишины.
- **Ноль внешних зависимостей:** компилируется встроенным `csc.exe` (.NET Framework 4.x x64), без NuGet и без Visual Studio.

---

## Структура проекта / Project Layout

```text
alchemy-wallpaper/
├── src/
│   ├── Core/                  # Платформонезависимое ядро: настройки, L10n (RU/EN), интерфейсы, AudioEngine + FFT
│   ├── Platform/Windows/      # Win32/COM, AlchemyPluginHost, D3D11/HLSL/DComp, DesktopWallpaperHost
│   ├── UI/                    # AeroControls, ControlPanelForm (WMP Aero Glass) и TrayController
│   └── Program.cs             # Точка входа, CLI-флаги, single-instance, --self-test, --capture-ui
├── AlchemyWallpaper.manifest  # Win8/10/11 supportedOS + PerMonitorV2 DPI
├── AlchemyWallpaper.ico       # Автогенерируемая иконка-сфера (16/32/48/256 px)
├── build.ps1                  # Генерация .ico и сборка в единый portable AlchemyWallpaper.exe
├── PORTING.md                 # План портирования на Linux и macOS
└── extracted/                 # Локально распакованный aimp_alchemy.dll (не коммитится в git)
```

---

## Сборка / Build Instructions (Windows x64)

1. Поместите 64-битную библиотеку `aimp_alchemy.dll` (из архива `aimp_alchemy.aimppack`, путь внутри архива `aimp_alchemy/x64/aimp_alchemy.dll`) по пути:
   ```text
   extracted\aimp_alchemy\x64\aimp_alchemy.dll
   ```
2. Запустите скрипт сборки в PowerShell:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
3. Готовый автономный файл `AlchemyWallpaper.exe` появится в корне репозитория (`aimp_alchemy.dll` встраивается как ресурс и извлекается в `%LOCALAPPDATA%\AlchemyWallpaper\`).

### Параметры командной строки / CLI Options

| Флаг | Назначение |
| --- | --- |
| *(без аргументов)* | Прикрепляет живые обои к рабочему столу и открывает панель настроек (при повторном запуске активирует уже открытое окно). |
| `--minimized` / `-m` | Запуск на рабочем столе свёрнутым в трей (используется для автозапуска Windows). |
| `--window` / `-w` | Оконный режим предпросмотра. |
| `--self-test <path.png>` | Полная самопроверка D3D11 + HLSL + DirectComposition + всех 4 режимов апскейла и 6 режимов осцилляции с сохранением кадра в PNG. |
| `--capture-ui <dir>` | Безголовый экспорт скриншотов панели управления (`ui_ru_visuals.png`, `ui_ru_audio.png`, `ui_ru_system.png`, `ui_en_visuals.png`) с живым кадром Alchemy. |
| `--install-autostart` / `--uninstall-autostart` | Включить или отключить автозапуск в `HKCU\...\Run`. |

---

## Авторство и благодарности / Credits & Third-Party Notice

- **Alchemy Desktop** — создано **by yar_ep** (открытый хост живых обоев, GPU-апскейлер, VSync-движок и ностальгический интерфейс WMP Aero).
- Оригинальная визуализация **Alchemy** — Microsoft / Averett (Windows Media Player 10/11).
- Порт визуализации для AIMP (`aimp_alchemy.dll`) и **WMP Legacy Visualizers** (MIT) — Raul & Ryan Circelli. Пользователь предоставляет `aimp_alchemy.dll` самостоятельно; бинарный файл исключён из репозитория через `.gitignore`.
