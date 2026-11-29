using System;
using System.Collections.Generic;
using System.Globalization;

namespace AlchemyWallpaper.Core
{
    // Complete Russian / English localization registry for UI, tray, presets, and About/Tribute cards.
    public static class L10n
    {
        private static readonly Dictionary<string, string> _ru = BuildRu();
        private static readonly Dictionary<string, string> _en = BuildEn();

        public static bool IsRu(string lang)
        {
            return string.Equals(lang, "ru", StringComparison.OrdinalIgnoreCase);
        }

        public static string Get(string lang, string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            string val;
            if (IsRu(lang))
            {
                if (_ru.TryGetValue(key, out val)) return val;
            }
            if (_en.TryGetValue(key, out val)) return val;
            if (_ru.TryGetValue(key, out val)) return val;
            return key;
        }

        public static string T(string lang, string key)
        {
            return Get(lang, key);
        }

        public static string Format(string lang, string key, params object[] args)
        {
            string fmt = Get(lang, key);
            if (args == null || args.Length == 0) return fmt;
            try
            {
                return string.Format(CultureInfo.InvariantCulture, fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        public static string StyleName(string lang, AlchemyStyle style)
        {
            switch (style)
            {
                case AlchemyStyle.PsychedelicFlow: return Get(lang, "style.psychedelic");
                case AlchemyStyle.DeepTrance: return Get(lang, "style.trance");
                case AlchemyStyle.ClassicWmp:
                default: return Get(lang, "style.classic");
            }
        }

        public static string UpscaleName(string lang, UpscaleMode mode)
        {
            switch (mode)
            {
                case UpscaleMode.Nearest: return Get(lang, "upscale.nearest");
                case UpscaleMode.Bilinear: return Get(lang, "upscale.bilinear");
                case UpscaleMode.Bicubic: return Get(lang, "upscale.bicubic");
                case UpscaleMode.BicubicSharpen:
                default: return Get(lang, "upscale.bicubic_sharpen");
            }
        }

        public static string PacingName(string lang, FramePacingMode mode, int monitorHz)
        {
            switch (mode)
            {
                case FramePacingMode.VSync:
                    return monitorHz > 0
                        ? Format(lang, "pacing.vsync_hz", monitorHz)
                        : Get(lang, "pacing.vsync");
                case FramePacingMode.VSyncHalf:
                    return monitorHz > 0
                        ? Format(lang, "pacing.vsync_half_hz", Math.Max(1, monitorHz / 2))
                        : Get(lang, "pacing.vsync_half");
                case FramePacingMode.Fixed60: return Get(lang, "pacing.fixed60");
                case FramePacingMode.Fixed30: return Get(lang, "pacing.fixed30");
                case FramePacingMode.Fixed15: return Get(lang, "pacing.fixed15");
                default: return Get(lang, "pacing.vsync");
            }
        }

        public static string PacingShortName(string lang, FramePacingMode mode, int monitorHz)
        {
            switch (mode)
            {
                case FramePacingMode.VSync:
                    return monitorHz > 0
                        ? string.Format(CultureInfo.InvariantCulture, "VSync ({0} {1})", monitorHz, Get(lang, "status.hz_suffix"))
                        : "VSync";
                case FramePacingMode.VSyncHalf:
                    return monitorHz > 0
                        ? string.Format(CultureInfo.InvariantCulture, "VSync 1/2 ({0} {1})", Math.Max(1, monitorHz / 2), Get(lang, "status.hz_suffix"))
                        : "VSync 1/2";
                case FramePacingMode.Fixed60: return "60 FPS";
                case FramePacingMode.Fixed30: return "30 FPS";
                case FramePacingMode.Fixed15: return "15 FPS";
                default: return "VSync";
            }
        }

        public static string OscName(string lang, OscillationMode mode)
        {
            switch (mode)
            {
                case OscillationMode.Auto: return Get(lang, "osc.auto");
                case OscillationMode.SystemOnly: return Get(lang, "osc.system_only");
                case OscillationMode.AmbientChill: return Get(lang, "osc.ambient_chill");
                case OscillationMode.SynthPulse: return Get(lang, "osc.synth_pulse");
                case OscillationMode.ElectricStorm: return Get(lang, "osc.electric_storm");
                case OscillationMode.HarmonicLissajous: return Get(lang, "osc.harmonic_lissajous");
                default: return Get(lang, "osc.auto");
            }
        }

        public static ICollection<string> AllKeys
        {
            get { return _en.Keys; }
        }

        private static Dictionary<string, string> BuildRu()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);

            // Branding & Header
            d.Add("app.title", "Alchemy Desktop");
            d.Add("app.tagline", "Windows Media Player Alchemy • Живые обои");
            d.Add("app.badge", "WMP TRIBUTE");
            d.Add("app.by", "by yar_ep");
            d.Add("app.tray_tooltip", "Alchemy Desktop · by yar_ep");
            d.Add("btn.minimize_tray_tip", "Свернуть в трей");
            d.Add("btn.close_tray_tip", "Скрыть в трей");
            d.Add("btn.lang_tip", "Переключить язык (RU / EN)");

            // Tabs
            d.Add("tab.visuals", "Графика");
            d.Add("tab.audio", "Осцилляция");
            d.Add("tab.system", "Система");

            // Transport & Actions
            d.Add("btn.play_pause_tip", "Пауза / Продолжить анимацию обоев");
            d.Add("btn.next_effect", "Эффект");
            d.Add("btn.next_effect_tip", "Сменить эффект (новый пресет Alchemy)");
            d.Add("btn.preview_window", "Окно");
            d.Add("btn.preview_window_tip", "Открыть или закрыть окно предпросмотра");
            d.Add("btn.reset", "Сброс");
            d.Add("btn.reset_tip", "Сбросить настройки графики и звука по умолчанию");
            d.Add("btn.hide_tray", "В трей");
            d.Add("btn.exit", "Выход");

            // Mini-Viewport & Live Status
            d.Add("preview.live", "LIVE");
            d.Add("preview.paused", "ПАУЗА");
            d.Add("status.audio_live", "Звук ПК");
            d.Add("status.audio_gen", "Генератор");
            d.Add("status.paused", "Пауза");
            d.Add("status.wallpaper_active", "Обои активны");
            d.Add("status.preview_mode", "Предпросмотр");
            d.Add("status.hz_suffix", "Гц");
            d.Add("status.renderer_dcomp", "D3D11 + DComp");
            d.Add("status.renderer_gdi", "GDI");

            // Quick Mood Presets
            d.Add("presets.label", "Пресеты");
            d.Add("preset.classic", "Classic WMP");
            d.Add("preset.neon", "Neon Crisp");
            d.Add("preset.chill", "Midnight Chill");
            d.Add("preset.pulse", "Electric Pulse");

            // Visuals Tab Controls
            d.Add("lbl.alchemy_style", "Стиль Alchemy");
            d.Add("style.classic", "Classic WMP");
            d.Add("style.psychedelic", "Психоделика");
            d.Add("style.trance", "Глубокий транс");
            d.Add("lbl.upscale_mode", "Апскейл");
            d.Add("lbl.frame_pacing", "Частота кадров");
            d.Add("lbl.render_scale", "Масштаб рендера");
            d.Add("lbl.sharpen", "Резкость (CAS)");
            d.Add("lbl.glow", "Свечение (Glow)");
            d.Add("lbl.brightness", "Яркость");
            d.Add("lbl.contrast", "Контраст");
            d.Add("lbl.saturation", "Насыщенность");

            // Audio & Flow Tab Controls
            d.Add("lbl.osc_mode", "Режим осцилляции");
            d.Add("lbl.audio_gain", "Усиление звука");
            d.Add("lbl.smoothing", "Плавность спектра");
            d.Add("lbl.osc_speed", "Скорость осцилляции");
            d.Add("lbl.osc_energy", "Энергия осцилляции");
            d.Add("lbl.silence_timeout", "Пауза тишины до фона");
            d.Add("unit.percent", "%");
            d.Add("unit.sec", "с");

            // System & About Tab
            d.Add("sec.system", "Поведение и автозапуск");
            d.Add("chk.autopause", "Пауза в полноэкранных играх и приложениях");
            d.Add("chk.autostart", "Автозапуск с Windows (свернуто в трей)");
            d.Add("chk.start_minimized", "Всегда запускать свернутым в трей");
            d.Add("about.title", "Alchemy Desktop · crafted by yar_ep");
            d.Add("about.desc", "100% открытый C#-движок Alchemy без сторонних DLL: трибьют WMP Alchemy с GPU-апскейлом (D3D11 + DirectComposition), VSync и откликом на звук ПК.");
            d.Add("about.credits", "Оригинал: Microsoft & Averett (WMP) · Справка WMP Legacy Visualizers: Ryan Circelli (MIT) · Чистый C#-движок Alchemy, D3D11-шейдер и Aero UI: yar_ep (MIT).");
            d.Add("hud.effect", "Эффект");
            d.Add("btn.open_data_folder", "Папка настроек и логов");

            // Footer
            d.Add("footer.hint", "Закрытие сворачивает в трей · by yar_ep");

            // Tray Menu
            d.Add("tray.open", "Открыть настройки");
            d.Add("tray.pause", "Пауза");
            d.Add("tray.resume", "Продолжить");
            d.Add("tray.next_effect", "Сменить эффект");
            d.Add("tray.preview", "Окно предпросмотра");
            d.Add("tray.autostart", "Автозапуск с Windows");
            d.Add("tray.data_folder", "Папка настроек");
            d.Add("tray.exit", "Выход (снять обои)");

            // Enums: UpscaleMode
            d.Add("upscale.nearest", "Nearest (пиксельный)");
            d.Add("upscale.bilinear", "Bilinear (гладкий)");
            d.Add("upscale.bicubic", "Bicubic (Catmull-Rom)");
            d.Add("upscale.bicubic_sharpen", "Bicubic + резкость (CAS)");

            // Enums: FramePacingMode
            d.Add("pacing.vsync", "VSync (частота монитора)");
            d.Add("pacing.vsync_hz", "VSync ({0} Гц монитора)");
            d.Add("pacing.vsync_half", "VSync 1/2 (половина частоты)");
            d.Add("pacing.vsync_half_hz", "VSync 1/2 ({0} Гц)");
            d.Add("pacing.fixed60", "60 FPS");
            d.Add("pacing.fixed30", "30 FPS");
            d.Add("pacing.fixed15", "15 FPS (экономный)");

            // Enums: OscillationMode
            d.Add("osc.auto", "Авто (звук ПК + фон в тишине)");
            d.Add("osc.system_only", "Только звук ПК");
            d.Add("osc.ambient_chill", "Релакс (плавный поток)");
            d.Add("osc.synth_pulse", "Ритм и бас (Synth Pulse)");
            d.Add("osc.electric_storm", "Шторм (энергичные всплески)");
            d.Add("osc.harmonic_lissajous", "Гармония (волны Лиссажу)");

            return d;
        }

        private static Dictionary<string, string> BuildEn()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);

            // Branding & Header
            d.Add("app.title", "Alchemy Desktop");
            d.Add("app.tagline", "Windows Media Player Alchemy • Live Wallpaper");
            d.Add("app.badge", "WMP TRIBUTE");
            d.Add("app.by", "by yar_ep");
            d.Add("app.tray_tooltip", "Alchemy Desktop · by yar_ep");
            d.Add("btn.minimize_tray_tip", "Minimize to tray");
            d.Add("btn.close_tray_tip", "Hide to tray");
            d.Add("btn.lang_tip", "Switch language (RU / EN)");

            // Tabs
            d.Add("tab.visuals", "Visuals");
            d.Add("tab.audio", "Audio & Flow");
            d.Add("tab.system", "System & About");

            // Transport & Actions
            d.Add("btn.play_pause_tip", "Pause / Resume wallpaper animation");
            d.Add("btn.next_effect", "Next Effect");
            d.Add("btn.next_effect_tip", "Switch to a new random Alchemy preset");
            d.Add("btn.preview_window", "Pop-out");
            d.Add("btn.preview_window_tip", "Toggle floating preview window");
            d.Add("btn.reset", "Reset");
            d.Add("btn.reset_tip", "Reset visual and audio sliders to defaults");
            d.Add("btn.hide_tray", "Minimize");
            d.Add("btn.exit", "Exit");

            // Mini-Viewport & Live Status
            d.Add("preview.live", "LIVE");
            d.Add("preview.paused", "PAUSED");
            d.Add("status.audio_live", "PC Audio");
            d.Add("status.audio_gen", "Generator");
            d.Add("status.paused", "Paused");
            d.Add("status.wallpaper_active", "Wallpaper Active");
            d.Add("status.preview_mode", "Preview Mode");
            d.Add("status.hz_suffix", "Hz");
            d.Add("status.renderer_dcomp", "D3D11 + DComp");
            d.Add("status.renderer_gdi", "GDI");

            // Quick Mood Presets
            d.Add("presets.label", "Mood Presets");
            d.Add("preset.classic", "Classic WMP");
            d.Add("preset.neon", "Neon Crisp");
            d.Add("preset.chill", "Midnight Chill");
            d.Add("preset.pulse", "Electric Pulse");

            // Visuals Tab Controls
            d.Add("lbl.alchemy_style", "Alchemy Style");
            d.Add("style.classic", "Classic WMP");
            d.Add("style.psychedelic", "Psychedelic Flow");
            d.Add("style.trance", "Deep Trance");
            d.Add("lbl.upscale_mode", "Upscaling");
            d.Add("lbl.frame_pacing", "Frame Pacing");
            d.Add("lbl.render_scale", "Render Scale");
            d.Add("lbl.sharpen", "CAS Sharpen");
            d.Add("lbl.glow", "Glow");
            d.Add("lbl.brightness", "Brightness");
            d.Add("lbl.contrast", "Contrast");
            d.Add("lbl.saturation", "Saturation");

            // Audio & Flow Tab Controls
            d.Add("lbl.osc_mode", "Oscillation Mode");
            d.Add("lbl.audio_gain", "Audio Gain");
            d.Add("lbl.smoothing", "Spectrum Smoothing");
            d.Add("lbl.osc_speed", "Oscillation Speed");
            d.Add("lbl.osc_energy", "Oscillation Energy");
            d.Add("lbl.silence_timeout", "Silence Fallback");
            d.Add("unit.percent", "%");
            d.Add("unit.sec", "s");

            // System & About Tab
            d.Add("sec.system", "Behavior & Startup");
            d.Add("chk.autopause", "Auto-pause in fullscreen apps/games");
            d.Add("chk.autostart", "Start with Windows (minimized to tray)");
            d.Add("chk.start_minimized", "Always start minimized to tray");
            d.Add("about.title", "Alchemy Desktop · crafted by yar_ep");
            d.Add("about.desc", "100% open-source pure C# Alchemy engine (zero external DLLs): nostalgic WMP tribute with D3D11 GPU upscaling, DirectComposition VSync & PC audio.");
            d.Add("about.credits", "Original Alchemy: Microsoft & Averett (WMP) · WMP Legacy Visualizers reference: Ryan Circelli (MIT) · Pure C# engine, D3D11 shader & Aero UI: yar_ep (MIT).");
            d.Add("hud.effect", "Effect");
            d.Add("btn.open_data_folder", "Open Settings & Logs");

            // Footer
            d.Add("footer.hint", "Closing minimizes to tray · by yar_ep");

            // Tray Menu
            d.Add("tray.open", "Open Settings");
            d.Add("tray.pause", "Pause");
            d.Add("tray.resume", "Resume");
            d.Add("tray.next_effect", "Next Effect");
            d.Add("tray.preview", "Preview Window");
            d.Add("tray.autostart", "Start with Windows");
            d.Add("tray.data_folder", "Settings Folder");
            d.Add("tray.exit", "Exit (Detach Wallpaper)");

            // Enums: UpscaleMode
            d.Add("upscale.nearest", "Nearest (Pixelated)");
            d.Add("upscale.bilinear", "Bilinear (Smooth)");
            d.Add("upscale.bicubic", "Bicubic (Catmull-Rom)");
            d.Add("upscale.bicubic_sharpen", "Bicubic + Sharpen (CAS)");

            // Enums: FramePacingMode
            d.Add("pacing.vsync", "VSync (Monitor Hz)");
            d.Add("pacing.vsync_hz", "VSync ({0} Hz Monitor)");
            d.Add("pacing.vsync_half", "VSync 1/2 (Half Refresh)");
            d.Add("pacing.vsync_half_hz", "VSync 1/2 ({0} Hz)");
            d.Add("pacing.fixed60", "60 FPS");
            d.Add("pacing.fixed30", "30 FPS");
            d.Add("pacing.fixed15", "15 FPS (Eco)");

            // Enums: OscillationMode
            d.Add("osc.auto", "Auto (PC Audio + Ambient Fallback)");
            d.Add("osc.system_only", "PC Audio Only");
            d.Add("osc.ambient_chill", "Ambient Chill (Smooth Flow)");
            d.Add("osc.synth_pulse", "Synth Pulse (Rhythmic Bass)");
            d.Add("osc.electric_storm", "Electric Storm (High Surges)");
            d.Add("osc.harmonic_lissajous", "Harmonic Lissajous (Symmetric)");

            return d;
        }
    }
}
