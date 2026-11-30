using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace AlchemyWallpaper.Core
{
    public enum OscillationMode
    {
        Auto = 0,              // WASAPI system audio + ambient fallback in silence
        SystemOnly = 1,        // WASAPI system audio only (quiet in silence)
        AmbientChill = 2,      // Smooth organic flow
        SynthPulse = 3,        // Rhythmic bass pulse & beat
        ElectricStorm = 4,     // Energetic high-harmonic surges
        HarmonicLissajous = 5  // Phase-shifted stereo waves for symmetric patterns
    }

    public enum UpscaleMode
    {
        Nearest = 0,
        Bilinear = 1,
        Bicubic = 2,
        BicubicSharpen = 3     // Default: Bicubic + Contrast Adaptive Sharpening
    }

    public enum FramePacingMode
    {
        VSync = 0,             // Default: monitor native Hz via VSync
        VSyncHalf = 1,         // Half monitor Hz
        Fixed60 = 2,
        Fixed30 = 3,
        Fixed15 = 4
    }

    public enum AlchemyStyle
    {
        ClassicWmp = 0,        // Default: authentic 1-to-1 Windows Media Player Alchemy
        PsychedelicFlow = 1,   // Hex Kaleidoscope, Spiral Tunnel, Liquid Oil, Silk Lissajous + Kick Chromatic Breath
        DeepTrance = 2         // Viscous 20 Hz hypnotic flow + 165 Hz silk interpolation
    }

    public sealed class AppSettings
    {
        public string Language;
        public AlchemyStyle AlchemyStyle;
        public OscillationMode OscillationMode;
        public UpscaleMode UpscaleMode;
        public FramePacingMode FramePacing;
        public int RenderScalePercent;
        public float SharpenStrength;
        public float Brightness;
        public float Contrast;
        public float Saturation;
        public float GlowStrength;
        public float AudioGain;
        public float Smoothing;
        public float OscSpeed;
        public float OscEnergy;
        public float SilenceTimeoutSec;
        public bool AutoPauseFullscreen;
        public bool StartMinimized;

        public AppSettings()
        {
            Language = DefaultLanguage();
            ResetDefaults();
        }

        public static string DefaultLanguage()
        {
            try
            {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                if (string.Equals(iso, "ru", StringComparison.OrdinalIgnoreCase))
                    return "ru";
            }
            catch
            {
            }
            return "en";
        }

        public static string NormalizeLanguage(string lang)
        {
            if (string.Equals(lang, "ru", StringComparison.OrdinalIgnoreCase))
                return "ru";
            if (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
                return "en";
            return DefaultLanguage();
        }

        public static string SettingsDirectory
        {
            get
            {
#if NETCOREAPP
                if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX))
                {
                    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    return Path.Combine(home, "Library", "Application Support", "AlchemyWallpaper");
                }
                if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux))
                {
                    string cfg = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    return Path.Combine(cfg, "alchemy-wallpaper");
                }
#endif
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AlchemyWallpaper");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        // Resets visual, audio, and system settings to exact Classic WMP defaults while preserving Language.
        public void ResetDefaults()
        {
            AlchemyStyle = AlchemyStyle.ClassicWmp;
            OscillationMode = OscillationMode.Auto;
            UpscaleMode = UpscaleMode.Bicubic;
            FramePacing = FramePacingMode.VSync;
            RenderScalePercent = 75;
            SharpenStrength = 0.30f;
            Brightness = 1.00f;
            Contrast = 1.05f;
            Saturation = 1.05f;
            GlowStrength = 0.22f;
            AudioGain = 1.00f;
            Smoothing = 0.60f;
            OscSpeed = 1.00f;
            OscEnergy = 0.80f;
            SilenceTimeoutSec = 1.5f;
            AutoPauseFullscreen = true;
            StartMinimized = false;
        }

        public AppSettings Clone()
        {
            AppSettings copy = new AppSettings();
            copy.CopyFrom(this);
            return copy;
        }

        public void CopyFrom(AppSettings other)
        {
            if (other == null) return;
            Language = other.Language;
            AlchemyStyle = other.AlchemyStyle;
            OscillationMode = other.OscillationMode;
            UpscaleMode = other.UpscaleMode;
            FramePacing = other.FramePacing;
            RenderScalePercent = other.RenderScalePercent;
            SharpenStrength = other.SharpenStrength;
            Brightness = other.Brightness;
            Contrast = other.Contrast;
            Saturation = other.Saturation;
            GlowStrength = other.GlowStrength;
            AudioGain = other.AudioGain;
            Smoothing = other.Smoothing;
            OscSpeed = other.OscSpeed;
            OscEnergy = other.OscEnergy;
            SilenceTimeoutSec = other.SilenceTimeoutSec;
            AutoPauseFullscreen = other.AutoPauseFullscreen;
            StartMinimized = other.StartMinimized;
            Clamp();
        }

        public void Clamp()
        {
            Language = NormalizeLanguage(Language);
            if ((int)AlchemyStyle < 0 || (int)AlchemyStyle > 2)
                AlchemyStyle = AlchemyStyle.ClassicWmp;
            if ((int)OscillationMode < 0 || (int)OscillationMode > 5)
                OscillationMode = OscillationMode.Auto;
            if ((int)UpscaleMode < 0 || (int)UpscaleMode > 3)
                UpscaleMode = UpscaleMode.Bicubic;
            if ((int)FramePacing < 0 || (int)FramePacing > 4)
                FramePacing = FramePacingMode.VSync;

            RenderScalePercent = ClampInt(RenderScalePercent, 25, 100);
            SharpenStrength = ClampFloat(SharpenStrength, 0.0f, 1.0f);
            Brightness = ClampFloat(Brightness, 0.5f, 1.8f);
            Contrast = ClampFloat(Contrast, 0.5f, 1.8f);
            Saturation = ClampFloat(Saturation, 0.0f, 2.0f);
            GlowStrength = ClampFloat(GlowStrength, 0.0f, 1.0f);
            AudioGain = ClampFloat(AudioGain, 0.2f, 4.0f);
            Smoothing = ClampFloat(Smoothing, 0.0f, 0.95f);
            OscSpeed = ClampFloat(OscSpeed, 0.2f, 3.0f);
            OscEnergy = ClampFloat(OscEnergy, 0.2f, 1.5f);
            SilenceTimeoutSec = ClampFloat(SilenceTimeoutSec, 0.5f, 10.0f);
        }

        public static AppSettings Load()
        {
            return LoadFrom(SettingsPath);
        }

        public static AppSettings LoadFrom(string path)
        {
            AppSettings s = new AppSettings();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return s;

                bool hasOscMode = false;
                bool hasFramePacing = false;
                int legacyAudioMode = -1;
                int legacyTargetFps = -1;

                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    if (string.IsNullOrEmpty(raw)) continue;
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;

                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    int n;
                    float f;

                    if (k == "Language")
                    {
                        if (v.Equals("ru", StringComparison.OrdinalIgnoreCase) || v == "0")
                            s.Language = "ru";
                        else if (v.Equals("en", StringComparison.OrdinalIgnoreCase) || v == "1")
                            s.Language = "en";
                    }
                    else if (k == "AlchemyStyle" && int.TryParse(v, out n) && n >= 0 && n <= 2)
                    {
                        s.AlchemyStyle = (AlchemyStyle)n;
                    }
                    else if (k == "OscillationMode" && int.TryParse(v, out n) && n >= 0 && n <= 5)
                    {
                        s.OscillationMode = (OscillationMode)n;
                        hasOscMode = true;
                    }
                    else if (k == "AudioMode" && int.TryParse(v, out n) && n >= 0 && n <= 2)
                    {
                        legacyAudioMode = n;
                    }
                    else if (k == "UpscaleMode" && int.TryParse(v, out n) && n >= 0 && n <= 3)
                    {
                        s.UpscaleMode = (UpscaleMode)n;
                    }
                    else if (k == "FramePacing" && int.TryParse(v, out n) && n >= 0 && n <= 4)
                    {
                        s.FramePacing = (FramePacingMode)n;
                        hasFramePacing = true;
                    }
                    else if (k == "TargetFps" && int.TryParse(v, out n))
                    {
                        legacyTargetFps = n;
                    }
                    else if (k == "RenderScalePercent" && int.TryParse(v, out n))
                    {
                        s.RenderScalePercent = n;
                    }
                    else if (k == "SharpenStrength" && TryParseFloat(v, out f))
                    {
                        s.SharpenStrength = f;
                    }
                    else if (k == "Brightness" && TryParseFloat(v, out f))
                    {
                        s.Brightness = f;
                    }
                    else if (k == "Contrast" && TryParseFloat(v, out f))
                    {
                        s.Contrast = f;
                    }
                    else if (k == "Saturation" && TryParseFloat(v, out f))
                    {
                        s.Saturation = f;
                    }
                    else if (k == "GlowStrength" && TryParseFloat(v, out f))
                    {
                        s.GlowStrength = f;
                    }
                    else if (k == "AudioGain" && TryParseFloat(v, out f))
                    {
                        s.AudioGain = f;
                    }
                    else if (k == "Smoothing" && TryParseFloat(v, out f))
                    {
                        s.Smoothing = f;
                    }
                    else if (k == "OscSpeed" && TryParseFloat(v, out f))
                    {
                        s.OscSpeed = f;
                    }
                    else if (k == "OscEnergy" && TryParseFloat(v, out f))
                    {
                        s.OscEnergy = f;
                    }
                    else if (k == "SilenceTimeoutSec" && TryParseFloat(v, out f))
                    {
                        s.SilenceTimeoutSec = f;
                    }
                    else if (k == "AutoPauseFullscreen")
                    {
                        s.AutoPauseFullscreen = ParseBool(v);
                    }
                    else if (k == "StartMinimized")
                    {
                        s.StartMinimized = ParseBool(v);
                    }
                }

                // Backwards compatibility with v1 settings.ini keys
                if (!hasOscMode && legacyAudioMode >= 0)
                {
                    if (legacyAudioMode == 0) s.OscillationMode = OscillationMode.Auto;
                    else if (legacyAudioMode == 1) s.OscillationMode = OscillationMode.SystemOnly;
                    else if (legacyAudioMode == 2) s.OscillationMode = OscillationMode.AmbientChill;
                }

                if (!hasFramePacing && legacyTargetFps > 0)
                {
                    if (legacyTargetFps == 15) s.FramePacing = FramePacingMode.Fixed15;
                    else if (legacyTargetFps == 30) s.FramePacing = FramePacingMode.Fixed30;
                    else if (legacyTargetFps == 60) s.FramePacing = FramePacingMode.Fixed60;
                }

                s.Clamp();
            }
            catch
            {
            }
            return s;
        }

        public void Save()
        {
            SaveTo(SettingsPath);
        }

        public void SaveTo(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                Clamp();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                CultureInfo inv = CultureInfo.InvariantCulture;
                string[] lines = new string[]
                {
                    "Language=" + Language,
                    "AlchemyStyle=" + (int)AlchemyStyle,
                    "OscillationMode=" + (int)OscillationMode,
                    "UpscaleMode=" + (int)UpscaleMode,
                    "FramePacing=" + (int)FramePacing,
                    "RenderScalePercent=" + RenderScalePercent.ToString(inv),
                    "SharpenStrength=" + SharpenStrength.ToString("0.###", inv),
                    "Brightness=" + Brightness.ToString("0.###", inv),
                    "Contrast=" + Contrast.ToString("0.###", inv),
                    "Saturation=" + Saturation.ToString("0.###", inv),
                    "GlowStrength=" + GlowStrength.ToString("0.###", inv),
                    "AudioGain=" + AudioGain.ToString("0.###", inv),
                    "Smoothing=" + Smoothing.ToString("0.###", inv),
                    "OscSpeed=" + OscSpeed.ToString("0.###", inv),
                    "OscEnergy=" + OscEnergy.ToString("0.###", inv),
                    "SilenceTimeoutSec=" + SilenceTimeoutSec.ToString("0.###", inv),
                    "AutoPauseFullscreen=" + (AutoPauseFullscreen ? "1" : "0"),
                    "StartMinimized=" + (StartMinimized ? "1" : "0")
                };

                // Atomic save: write temp file first, then swap cleanly so a crash never truncates settings.ini
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines, Encoding.UTF8);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, null, true);
                    }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            catch
            {
            }
        }

        private static bool ParseBool(string v)
        {
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseFloat(string v, out float result)
        {
            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out result))
                return !float.IsNaN(result) && !float.IsInfinity(result);
            if (v.IndexOf(',') >= 0)
            {
                string norm = v.Replace(',', '.');
                if (float.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out result))
                    return !float.IsNaN(result) && !float.IsInfinity(result);
            }
            result = 0f;
            return false;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static float ClampFloat(float v, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return min;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
