#if NATIVE_AOT
using System;
using System.Runtime.InteropServices;
using System.Text;
using AlchemyWallpaper.Core.Alchemy;

namespace AlchemyWallpaper.Core
{
    // Blittable C ABI settings struct matching src/Platform/macOS/AlchemyCoreBridge.h byte-for-byte (17 x 4 = 68 bytes).
    [StructLayout(LayoutKind.Sequential)]
    public struct AlchemySettingsC
    {
        public int AlchemyStyle;         // 0=ClassicWmp, 1=PsychedelicFlow, 2=DeepTrance
        public int OscillationMode;      // 0=Auto..5=HarmonicLissajous
        public int UpscaleMode;          // 0=Nearest, 1=Bilinear, 2=Bicubic, 3=BicubicSharpen
        public int FramePacing;          // 0=VSync, 1=VSyncHalf, 2=Fixed60, 3=Fixed30, 4=Fixed15
        public int RenderScalePercent;   // 25..100
        public float SharpenStrength;    // 0.0..1.0
        public float Brightness;         // 0.5..1.8
        public float Contrast;           // 0.5..1.8
        public float Saturation;         // 0.0..2.0
        public float GlowStrength;       // 0.0..1.0
        public float AudioGain;          // 0.2..4.0
        public float Smoothing;          // 0.0..0.95
        public float OscSpeed;           // 0.2..3.0
        public float OscEnergy;          // 0.2..1.5
        public float SilenceTimeoutSec;  // 0.5..10.0
        public int AutoPauseFullscreen;  // 0 or 1
        public int StartMinimized;       // 0 or 1
    }

    // Blittable C ABI per-frame telemetry struct matching AlchemyCoreBridge.h byte-for-byte (5 x 4 = 20 bytes).
    [StructLayout(LayoutKind.Sequential)]
    public struct AlchemyFrameInfoC
    {
        public float PeakL;              // 0.0..1.0
        public float PeakR;              // 0.0..1.0
        public float ChromaticPulse;     // 0.0..1.0 (always 0.0 in ClassicWmp)
        public float BassBounceZoom;     // 0.955..1.0
        public int IsLiveAudioActive;    // 0 or 1
    }

    internal sealed class NativeEngineInstance : IDisposable
    {
        public readonly object Sync = new object();
        public readonly object AudioPushSync = new object();
        public readonly ManagedAlchemyBackend Backend;
        public readonly AudioEngine Audio;
        public readonly AppSettings Settings;
        public AimpVisualData VisualData;
        public readonly float[] PcmScratchL = new float[4096];
        public readonly float[] PcmScratchR = new float[4096];
        public bool Disposed;

        public NativeEngineInstance(int width, int height)
        {
            Settings = AppSettings.Load();
            Audio = new AudioEngine(false);
            Backend = new ManagedAlchemyBackend(width, height);
            Backend.Style = Settings.AlchemyStyle;
            VisualData = AimpVisualData.Create();
        }

        public void Dispose()
        {
            lock (Sync)
            {
                if (Disposed) return;
                Disposed = true;
                Backend.Dispose();
                Audio.Dispose();
            }
        }
    }

    // Pure C ABI exports for .NET 8 NativeAOT shared library (libAlchemyCore.dylib on macOS ARM64).
    public static unsafe class NativeExports
    {
        private static NativeEngineInstance GetInstance(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return null;
            GCHandle gh = GCHandle.FromIntPtr(handle);
            if (!gh.IsAllocated) return null;
            return gh.Target as NativeEngineInstance;
        }

        private static string ReadUtf8(byte* ptr)
        {
            if (ptr == null) return string.Empty;
            int len = 0;
            while (len < 4096 && ptr[len] != 0) len++;
            if (len == 0) return string.Empty;
            return Encoding.UTF8.GetString(ptr, len);
        }

        private static int WriteUtf8(string text, byte* outBuf, int bufLen)
        {
            if (outBuf == null || bufLen <= 0) return 0;
            if (string.IsNullOrEmpty(text))
            {
                outBuf[0] = 0;
                return 0;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int maxCopy = bufLen - 1;
            int n = bytes.Length < maxCopy ? bytes.Length : maxCopy;

            // Avoid splitting a multi-byte UTF-8 sequence when truncating
            if (n < bytes.Length)
            {
                while (n > 0 && (bytes[n] & 0xC0) == 0x80)
                    n--;
            }

            for (int i = 0; i < n; i++)
                outBuf[i] = bytes[i];
            outBuf[n] = 0;
            return n;
        }

        private static void ToCSettings(AppSettings s, AlchemySettingsC* dst)
        {
            if (dst == null || s == null) return;
            dst->AlchemyStyle = (int)s.AlchemyStyle;
            dst->OscillationMode = (int)s.OscillationMode;
            dst->UpscaleMode = (int)s.UpscaleMode;
            dst->FramePacing = (int)s.FramePacing;
            dst->RenderScalePercent = s.RenderScalePercent;
            dst->SharpenStrength = s.SharpenStrength;
            dst->Brightness = s.Brightness;
            dst->Contrast = s.Contrast;
            dst->Saturation = s.Saturation;
            dst->GlowStrength = s.GlowStrength;
            dst->AudioGain = s.AudioGain;
            dst->Smoothing = s.Smoothing;
            dst->OscSpeed = s.OscSpeed;
            dst->OscEnergy = s.OscEnergy;
            dst->SilenceTimeoutSec = s.SilenceTimeoutSec;
            dst->AutoPauseFullscreen = s.AutoPauseFullscreen ? 1 : 0;
            dst->StartMinimized = s.StartMinimized ? 1 : 0;
        }

        private static void FromCSettings(AlchemySettingsC* src, string lang, AppSettings dst)
        {
            if (src == null || dst == null) return;
            if (!string.IsNullOrEmpty(lang))
                dst.Language = AppSettings.NormalizeLanguage(lang);
            dst.AlchemyStyle = (AlchemyStyle)src->AlchemyStyle;
            dst.OscillationMode = (OscillationMode)src->OscillationMode;
            dst.UpscaleMode = (UpscaleMode)src->UpscaleMode;
            dst.FramePacing = (FramePacingMode)src->FramePacing;
            dst.RenderScalePercent = src->RenderScalePercent;
            dst.SharpenStrength = src->SharpenStrength;
            dst.Brightness = src->Brightness;
            dst.Contrast = src->Contrast;
            dst.Saturation = src->Saturation;
            dst.GlowStrength = src->GlowStrength;
            dst.AudioGain = src->AudioGain;
            dst.Smoothing = src->Smoothing;
            dst.OscSpeed = src->OscSpeed;
            dst.OscEnergy = src->OscEnergy;
            dst.SilenceTimeoutSec = src->SilenceTimeoutSec;
            dst.AutoPauseFullscreen = src->AutoPauseFullscreen != 0;
            dst.StartMinimized = src->StartMinimized != 0;
            dst.Clamp();
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_create")]
        public static IntPtr Create(int width, int height)
        {
            try
            {
                int w = width < 64 ? 960 : width;
                int h = height < 64 ? 540 : height;
                NativeEngineInstance inst = new NativeEngineInstance(w, h);
                GCHandle gh = GCHandle.Alloc(inst);
                return GCHandle.ToIntPtr(gh);
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_destroy")]
        public static void Destroy(IntPtr handle)
        {
            try
            {
                if (handle == IntPtr.Zero) return;
                GCHandle gh = GCHandle.FromIntPtr(handle);
                if (!gh.IsAllocated) return;
                NativeEngineInstance inst = gh.Target as NativeEngineInstance;
                if (inst != null) inst.Dispose();
                gh.Free();
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_load_settings")]
        public static void LoadSettings(IntPtr handle, AlchemySettingsC* outSettings, byte* langOut, int langCap)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return;
                lock (inst.Sync)
                {
                    if (inst.Disposed) return;
                    ToCSettings(inst.Settings, outSettings);
                    WriteUtf8(inst.Settings.Language, langOut, langCap);
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_apply_settings")]
        public static void ApplySettings(IntPtr handle, AlchemySettingsC* inSettings, byte* langUtf8, int save)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null || inSettings == null) return;
                string lang = ReadUtf8(langUtf8);
                lock (inst.Sync)
                {
                    if (inst.Disposed) return;
                    FromCSettings(inSettings, lang, inst.Settings);
                    inst.Backend.Style = inst.Settings.AlchemyStyle;
                    if (save != 0)
                        inst.Settings.Save();
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_reset_defaults")]
        public static void ResetDefaults(IntPtr handle, AlchemySettingsC* outSettings, byte* langOut, int langCap)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return;
                lock (inst.Sync)
                {
                    if (inst.Disposed) return;
                    inst.Settings.ResetDefaults();
                    inst.Backend.Style = inst.Settings.AlchemyStyle;
                    inst.Settings.Save();
                    ToCSettings(inst.Settings, outSettings);
                    WriteUtf8(inst.Settings.Language, langOut, langCap);
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_push_audio")]
        public static void PushAudio(IntPtr handle, float* left, float* right, int frames)
        {
            try
            {
                if (left == null || right == null || frames <= 0) return;
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null || inst.Disposed) return;

                // Zero-allocation chunked push into AudioEngine ring buffer (safe for CoreAudio realtime IOProc)
                lock (inst.AudioPushSync)
                {
                    int offset = 0;
                    while (offset < frames)
                    {
                        int chunk = frames - offset;
                        if (chunk > inst.PcmScratchL.Length) chunk = inst.PcmScratchL.Length;
                        for (int i = 0; i < chunk; i++)
                        {
                            inst.PcmScratchL[i] = left[offset + i];
                            inst.PcmScratchR[i] = right[offset + i];
                        }
                        inst.Audio.PushStereoSamples(inst.PcmScratchL, inst.PcmScratchR, chunk);
                        offset += chunk;
                    }
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_render_frame")]
        public static int RenderFrame(IntPtr handle, IntPtr bgraPtr, int width, int height, AlchemyFrameInfoC* outInfo)
        {
            try
            {
                if (bgraPtr == IntPtr.Zero || width < 64 || height < 64) return 0;
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return 0;

                lock (inst.Sync)
                {
                    if (inst.Disposed) return 0;
                    if (inst.Backend.DeterministicStepMode)
                        inst.Audio.StepDeterministic(ref inst.VisualData, inst.Settings, 1.0 / 32.0);
                    else
                        inst.Audio.FillVisualData(ref inst.VisualData, inst.Settings);

                    inst.Backend.DrawToBgra(bgraPtr, width, height, ref inst.VisualData);

                    if (outInfo != null)
                    {
                        outInfo->PeakL = inst.Audio.PeakL;
                        outInfo->PeakR = inst.Audio.PeakR;
                        outInfo->ChromaticPulse = inst.Backend.ChromaticPulse;
                        outInfo->BassBounceZoom = inst.Backend.BassBounceZoom;
                        outInfo->IsLiveAudioActive = inst.Audio.IsLiveAudioActive ? 1 : 0;
                    }
                    return 1;
                }
            }
            catch
            {
                return 0;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_next_effect")]
        public static void NextEffect(IntPtr handle)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return;
                lock (inst.Sync)
                {
                    if (inst.Disposed) return;
                    inst.Backend.AutoCycleEnabled = true;
                    inst.Backend.NextPreset();
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_select_preset")]
        public static void SelectPreset(IntPtr handle, int index)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return;
                lock (inst.Sync)
                {
                    if (inst.Disposed) return;
                    inst.Backend.AutoCycleEnabled = false;
                    inst.Backend.SelectPreset(index, true);
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_set_deterministic")]
        public static void SetDeterministic(IntPtr handle, int enabled)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return;
                lock (inst.Sync)
                {
                    if (inst.Disposed) return;
                    inst.Backend.DeterministicStepMode = (enabled != 0);
                }
            }
            catch
            {
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_get_effect_name")]
        public static int GetEffectName(IntPtr handle, byte* utf8Buf, int bufLen)
        {
            try
            {
                NativeEngineInstance inst = GetInstance(handle);
                if (inst == null) return WriteUtf8(string.Empty, utf8Buf, bufLen);
                lock (inst.Sync)
                {
                    if (inst.Disposed) return WriteUtf8(string.Empty, utf8Buf, bufLen);
                    return WriteUtf8(inst.Backend.CurrentPresetName, utf8Buf, bufLen);
                }
            }
            catch
            {
                return 0;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_get_l10n")]
        public static int GetL10n(byte* langUtf8, byte* keyUtf8, byte* outBuf, int bufLen)
        {
            try
            {
                string lang = ReadUtf8(langUtf8);
                string key = ReadUtf8(keyUtf8);
                return WriteUtf8(L10n.Get(lang, key), outBuf, bufLen);
            }
            catch
            {
                return 0;
            }
        }

        // enumKind: 0=AlchemyStyle, 1=UpscaleMode, 2=FramePacingMode, 3=OscillationMode, 4=FramePacingMode(short)
        [UnmanagedCallersOnly(EntryPoint = "alchemy_get_enum_name")]
        public static int GetEnumName(byte* langUtf8, int enumKind, int enumVal, int monitorHz, byte* outBuf, int bufLen)
        {
            try
            {
                string lang = ReadUtf8(langUtf8);
                string text;
                switch (enumKind)
                {
                    case 0: text = L10n.StyleName(lang, (AlchemyStyle)enumVal); break;
                    case 1: text = L10n.UpscaleName(lang, (UpscaleMode)enumVal); break;
                    case 2: text = L10n.PacingName(lang, (FramePacingMode)enumVal, monitorHz); break;
                    case 3: text = L10n.OscName(lang, (OscillationMode)enumVal); break;
                    case 4: text = L10n.PacingShortName(lang, (FramePacingMode)enumVal, monitorHz); break;
                    default: text = string.Empty; break;
                }
                return WriteUtf8(text, outBuf, bufLen);
            }
            catch
            {
                return 0;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_get_settings_dir")]
        public static int GetSettingsDir(byte* outBuf, int bufLen)
        {
            try
            {
                return WriteUtf8(AppSettings.SettingsDirectory, outBuf, bufLen);
            }
            catch
            {
                return 0;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "alchemy_get_preset_count")]
        public static int GetPresetCount()
        {
            return ManagedAlchemyBackend.PresetCount;
        }
    }
}
#endif
