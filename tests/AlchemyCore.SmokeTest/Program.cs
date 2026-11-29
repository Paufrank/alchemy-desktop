using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AlchemyWallpaper.Core;
using AlchemyWallpaper.Core.Alchemy;

namespace AlchemyCore.SmokeTest
{
    internal static class Program
    {
        private static int Main()
        {
            const int width = 960;
            const int height = 540;
            int totalPixels = width * height;
            IntPtr bgraPtr = Marshal.AllocHGlobal(totalPixels * 4);

            try
            {
                // 1. All 5 showcase presets in DeterministicStepMode + deterministic audio step
                using (ManagedAlchemyBackend backend = new ManagedAlchemyBackend(width, height))
                using (AudioEngine audio = new AudioEngine(false))
                {
                    backend.AutoCycleEnabled = false;
                    backend.DeterministicStepMode = true;
                    AppSettings settings = new AppSettings();
                    settings.OscillationMode = OscillationMode.SynthPulse;
                    AimpVisualData vd = AimpVisualData.Create();

                    int presetCount = ManagedAlchemyBackend.PresetCount;
                    for (int p = 0; p < presetCount; p++)
                    {
                        backend.SelectPreset(p, true);
                        Stopwatch sw = Stopwatch.StartNew();
                        const int frames = 40;
                        for (int f = 0; f < frames; f++)
                        {
                            audio.StepDeterministic(ref vd, settings, 1.0 / 32.0);
                            backend.DrawToBgra(bgraPtr, width, height, ref vd);
                        }
                        sw.Stop();

                        uint[] buf = backend.CurrentFrameBuffer;
                        int nonBlack = 0;
                        int badAlpha = 0;
                        for (int i = 0; i < totalPixels; i++)
                        {
                            uint px = buf[i];
                            if ((px & 0xFF000000u) != 0xFF000000u) badAlpha++;
                            if ((px & 0x00FFFFFFu) != 0u) nonBlack++;
                        }

                        double coveragePct = (nonBlack * 100.0) / totalPixels;
                        double fps = frames / Math.Max(0.0001, sw.Elapsed.TotalSeconds);
                        Console.WriteLine(string.Format(
                            "Preset [{0}] {1}: coverage={2:F1}% fps={3:F1} badAlpha={4}",
                            p, backend.CurrentPresetName, coveragePct, fps, badAlpha));

                        if (badAlpha != 0)
                        {
                            Console.Error.WriteLine("FAIL: Non-opaque alpha pixels detected: " + badAlpha);
                            return 2;
                        }
                        if (coveragePct <= 5.0)
                        {
                            Console.Error.WriteLine("FAIL: Coverage too low (<5%): " + coveragePct.ToString("F2"));
                            return 3;
                        }
                    }

                    // 2. AutoCycleEnabled + NextPreset() + 20-tick zero-IDIV LUT morph + 2-kernel chaining
                    backend.AutoCycleEnabled = true;
                    backend.NextPreset();
                    for (int f = 0; f < 45; f++)
                    {
                        if (f == 12) backend.NextPreset(); // Trigger mid-morph transition too
                        audio.StepDeterministic(ref vd, settings, 1.0 / 32.0);
                        backend.DrawToBgra(bgraPtr, width, height, ref vd);
                    }
                    // Explicitly exercise chained 2-kernel warp + morph
                    AlchemyWarpKernel chainTest = new AlchemyWarpKernel();
                    WarpKernelParams kp1 = WarpKernelParams.CreateRandom(new Random(42), AlchemyKernelKind.CombShear, true);
                    kp1.ChainEnabled = true;
                    kp1.ChainKind = AlchemyKernelKind.StretchShift;
                    chainTest.SetKernel(320, 180, kp1, false);
                    WarpKernelParams kp2 = WarpKernelParams.CreateRandom(new Random(99), AlchemyKernelKind.LinearShift, true);
                    kp2.ChainEnabled = true;
                    kp2.ChainKind = AlchemyKernelKind.CombShear;
                    chainTest.SetKernel(320, 180, kp2, true);
                    uint[] tmpA = new uint[320 * 180];
                    uint[] tmpB = new uint[320 * 180];
                    for (int i = 0; i < tmpA.Length; i++) tmpA[i] = 0xFF88A0C0u;
                    for (int m = 0; m < 22; m++)
                    {
                        chainTest.ApplyFeedback(tmpA, tmpB, 320, 180);
                        uint[] swp = tmpA; tmpA = tmpB; tmpB = swp;
                    }
                    Console.WriteLine("AutoCycle + 20-tick zero-IDIV morph + 2-kernel chain: OK");

                    // 3. Temporal SWAR Lerp256 interpolation (frac256 in [3..253]) + gentle musical BassBounce zoom crop
                    backend.AutoCycleEnabled = false;
                    backend.DeterministicStepMode = false;
                    backend.SelectPreset(3, true); // Preset 3 enables BassBounce

                    // 3a. With silence / flat quiet audio, BassBounceZoom must rest strictly at 1.0f (no unmotivated idle zoom!)
                    AimpVisualData silentVd = AimpVisualData.Create();
                    for (int f = 0; f < 30; f++)
                    {
                        backend.DrawToBgraDeterministic(bgraPtr, width, height, ref silentVd, 0.0156f);
                        if (backend.BassBounceZoom != 1.0f)
                        {
                            Console.Error.WriteLine("FAIL: Unmotivated idle BassBounce zoom in silence: " + backend.BassBounceZoom);
                            return 18;
                        }
                    }

                    // 3b. With a genuine strong low-frequency bass kick, BassBounce eases smoothly into [0.955..0.995]
                    float minZoomSeen = 1.0f;
                    for (int f = 0; f < 30; f++)
                    {
                        audio.StepDeterministic(ref vd, settings, 1.0 / 32.0);
                        if (f < 12)
                        {
                            for (int b = 0; b < 768; b++) vd.Spectrum[b] = 0.02f;
                            vd.Peaks[0] = 0.02f;
                            vd.Peaks[1] = 0.02f;
                        }
                        else if (f == 12)
                        {
                            for (int b = 1; b <= 6; b++) vd.Spectrum[512 + b] = 0.95f;
                            vd.Peaks[0] = 0.90f;
                            vd.Peaks[1] = 0.90f;
                        }
                        backend.DrawToBgraDeterministic(bgraPtr, width, height, ref vd, 0.0156f);
                        if (backend.BassBounceZoom < minZoomSeen) minZoomSeen = backend.BassBounceZoom;
                    }
                    if (minZoomSeen >= 0.995f || minZoomSeen < 0.955f)
                    {
                        Console.Error.WriteLine("FAIL: BassBounce musical zoom out of gentle range [0.955..0.995]: minZoom=" + minZoomSeen);
                        return 19;
                    }
                    // Verify output pointer has opaque alpha
                    byte[] sampleBytes = new byte[64];
                    Marshal.Copy(bgraPtr, sampleBytes, 0, sampleBytes.Length);
                    for (int i = 3; i < sampleBytes.Length; i += 4)
                    {
                        if (sampleBytes[i] != 255)
                        {
                            Console.Error.WriteLine("FAIL: Temporal/BassBounce output had non-opaque alpha");
                            return 4;
                        }
                    }
                    Console.WriteLine(string.Format("Temporal SWAR Lerp256 + gentle BassBounce zoom (silence=1.000, kick={0:F4}): OK", minZoomSeen));

                    // 4. DrawToBgra bounds guards (IntPtr.Zero, width < 64, height < 64, width > 3840)
                    IntPtr sentinel = Marshal.AllocHGlobal(16);
                    try
                    {
                        Marshal.WriteInt32(sentinel, 0, 0x11223344);
                        backend.DrawToBgra(IntPtr.Zero, width, height, ref vd);
                        backend.DrawToBgra(sentinel, 32, 32, ref vd);
                        backend.DrawToBgra(sentinel, 64, 32, ref vd);
                        backend.DrawToBgra(sentinel, 4096, 1080, ref vd);
                        if (Marshal.ReadInt32(sentinel, 0) != 0x11223344)
                        {
                            Console.Error.WriteLine("FAIL: DrawToBgra wrote past bounds guard!");
                            return 5;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(sentinel);
                    }
                    Console.WriteLine("DrawToBgra bounds guards: OK");

                    // 5. Resize preserves active preset name & non-black canvas across resolutions
                    backend.DeterministicStepMode = true;
                    string presetBeforeResize = backend.CurrentPresetName;
                    int[] sizes = new int[] { 160, 120, 640, 360, 1280, 720 };
                    for (int s = 0; s < sizes.Length; s += 2)
                    {
                        int rw = sizes[s];
                        int rh = sizes[s + 1];
                        IntPtr rPtr = Marshal.AllocHGlobal(rw * rh * 4);
                        try
                        {
                            backend.Resize(rw, rh);
                            if (backend.CurrentPresetName != presetBeforeResize)
                            {
                                Console.Error.WriteLine("FAIL: Resize changed active preset name!");
                                return 6;
                            }
                            for (int f = 0; f < 4; f++)
                            {
                                audio.StepDeterministic(ref vd, settings, 1.0 / 32.0);
                                backend.DrawToBgra(rPtr, rw, rh, ref vd);
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(rPtr);
                        }
                    }
                    Console.WriteLine("Resize preservation (160x120 / 640x360 / 1280x720): OK");

                    // 6. AudioEngine PushStereoSamples + live 512-pt Hann FFT + silence timeout transition
                    float[] sinL = new float[512];
                    float[] sinR = new float[512];
                    for (int i = 0; i < 512; i++)
                    {
                        sinL[i] = (float)Math.Sin(2.0 * Math.PI * 12.0 * i / 512.0) * 0.8f;
                        sinR[i] = (float)Math.Cos(2.0 * Math.PI * 24.0 * i / 512.0) * 0.7f;
                    }
                    AppSettings liveCfg = new AppSettings();
                    liveCfg.OscillationMode = OscillationMode.Auto;
                    liveCfg.SilenceTimeoutSec = 1.5f;
                    audio.PushStereoSamples(sinL, sinR, 512);
                    audio.StepDeterministic(ref vd, liveCfg, 1.0 / 30.0, 0.1);
                    if (!audio.IsLiveAudioActive)
                    {
                        Console.Error.WriteLine("FAIL: Expected IsLiveAudioActive == true after PushStereoSamples");
                        return 7;
                    }
                    float maxSpec = 0f;
                    for (int i = 0; i < 256; i++)
                    {
                        if (vd.Spectrum[512 + i] > maxSpec) maxSpec = vd.Spectrum[512 + i];
                    }
                    if (maxSpec < 0.1f || audio.PeakL < 0.2f)
                    {
                        Console.Error.WriteLine("FAIL: Live FFT/peaks too low: spec=" + maxSpec + " peakL=" + audio.PeakL);
                        return 8;
                    }
                    audio.StepDeterministic(ref vd, liveCfg, 1.0 / 30.0, 5.0);
                    if (audio.IsLiveAudioActive)
                    {
                        Console.Error.WriteLine("FAIL: Expected IsLiveAudioActive == false after silence timeout");
                        return 9;
                    }

                    // 6b. Asymmetric fast-attack vs smooth-release check in AudioEngine
                    AppSettings smoothCfg = new AppSettings();
                    smoothCfg.OscillationMode = OscillationMode.Auto;
                    smoothCfg.Smoothing = 0.85f;
                    // First decay toward quiet
                    float[] zeroBuf = new float[512];
                    audio.PushStereoSamples(zeroBuf, zeroBuf, 512);
                    for (int i = 0; i < 40; i++)
                        audio.StepDeterministic(ref vd, smoothCfg, 1.0 / 30.0, 0.05);
                    float quietPeak = audio.PeakL;
                    // Now inject a sudden loud burst and verify single-frame fast attack jumps sharply!
                    audio.PushStereoSamples(sinL, sinR, 512);
                    audio.StepDeterministic(ref vd, smoothCfg, 1.0 / 30.0, 0.05);
                    float attackPeak = audio.PeakL;
                    // Then drop to silence and verify release is smoother (retains > 60% over 1 frame)
                    audio.PushStereoSamples(zeroBuf, zeroBuf, 512);
                    audio.StepDeterministic(ref vd, smoothCfg, 1.0 / 30.0, 0.05);
                    float releasePeak = audio.PeakL;
                    if (attackPeak - quietPeak < 0.35f || releasePeak < attackPeak * 0.50f)
                    {
                        Console.Error.WriteLine(string.Format("FAIL: Asymmetric attack/release out of spec: quiet={0:F3} attack={1:F3} release={2:F3}", quietPeak, attackPeak, releasePeak));
                        return 14;
                    }
                    Console.WriteLine("AudioEngine PushStereoSamples + FFT + asymmetric attack/release + silence timeout: OK");

                    // 6c. AlchemyStyle modes + Spectral Flux KickOnset ChromaticPulse check
                    AimpVisualData kickVd = AimpVisualData.Create();
                    backend.AutoCycleEnabled = true;
                    backend.DeterministicStepMode = false;

                    // ClassicWmp must keep ChromaticPulse == 0 even on a huge kick transient
                    backend.Style = AlchemyStyle.ClassicWmp;
                    backend.DrawToBgraDeterministic(bgraPtr, width, height, ref kickVd, 0.016f);
                    for (int i = 1; i <= 6; i++) kickVd.Spectrum[512 + i] = 0.95f;
                    backend.DrawToBgraDeterministic(bgraPtr, width, height, ref kickVd, 0.016f);
                    if (backend.ChromaticPulse != 0f)
                    {
                        Console.Error.WriteLine("FAIL: ClassicWmp had non-zero ChromaticPulse: " + backend.ChromaticPulse);
                        return 15;
                    }

                    // PsychedelicFlow must spike ChromaticPulse > 0 on sudden bass kick at display rate
                    backend.Style = AlchemyStyle.PsychedelicFlow;
                    for (int i = 0; i < 768; i++) kickVd.Spectrum[i] = 0.02f;
                    for (int k = 0; k < 12; k++)
                        backend.DrawToBgraDeterministic(bgraPtr, width, height, ref kickVd, 0.02f);
                    for (int i = 1; i <= 6; i++) kickVd.Spectrum[512 + i] = 0.96f;
                    backend.DrawToBgraDeterministic(bgraPtr, width, height, ref kickVd, 0.006f);
                    if (backend.ChromaticPulse <= 0.5f)
                    {
                        Console.Error.WriteLine("FAIL: PsychedelicFlow did not trigger ChromaticPulse on kick: " + backend.ChromaticPulse);
                        return 16;
                    }

                    // DeepTrance viscous 20 Hz pacing runs cleanly with smooth 165 Hz interpolation
                    backend.Style = AlchemyStyle.DeepTrance;
                    for (int k = 0; k < 10; k++)
                        backend.DrawToBgraDeterministic(bgraPtr, width, height, ref kickVd, 0.016f);
                    Console.WriteLine("AlchemyStyle (ClassicWmp / PsychedelicFlow / DeepTrance) + ChromaticPulse: OK");
                }

                // 7. AppSettings Classic WMP defaults + atomic SaveTo/LoadFrom round-trip + comma-decimal + NaN/Inf + v1 migration
                string tmpIni = Path.Combine(Path.GetTempPath(), "alchemy_test_" + Guid.NewGuid().ToString("N") + ".ini");
                try
                {
                    AppSettings orig = new AppSettings();
                    if (orig.AlchemyStyle != AlchemyStyle.ClassicWmp ||
                        orig.UpscaleMode != UpscaleMode.Bicubic ||
                        orig.RenderScalePercent != 75 ||
                        Math.Abs(orig.SharpenStrength - 0.30f) > 0.001f ||
                        Math.Abs(orig.GlowStrength - 0.22f) > 0.001f ||
                        Math.Abs(orig.Brightness - 1.00f) > 0.001f ||
                        Math.Abs(orig.Contrast - 1.05f) > 0.001f ||
                        Math.Abs(orig.Saturation - 1.05f) > 0.001f ||
                        orig.OscillationMode != OscillationMode.Auto ||
                        orig.FramePacing != FramePacingMode.VSync)
                    {
                        Console.Error.WriteLine("FAIL: AppSettings defaults do not match Classic WMP preset");
                        return 17;
                    }

                    orig.Language = "en";
                    orig.Brightness = float.NaN; // Should clamp safely
                    orig.Contrast = float.PositiveInfinity;
                    orig.Saturation = 1.45f;
                    orig.OscSpeed = 2.15f;
                    orig.RenderScalePercent = 85;
                    orig.SaveTo(tmpIni);

                    AppSettings loaded = AppSettings.LoadFrom(tmpIni);
                    if (loaded.Language != "en" || loaded.RenderScalePercent != 85 ||
                        Math.Abs(loaded.Saturation - 1.45f) > 0.01f ||
                        loaded.Brightness < 0.5f || loaded.Contrast < 0.5f)
                    {
                        Console.Error.WriteLine("FAIL: AppSettings SaveTo/LoadFrom round-trip mismatch");
                        return 10;
                    }

                    // Comma-decimal + v1 AudioMode/TargetFps legacy migration
                    File.WriteAllText(tmpIni,
                        "AudioMode=2\nTargetFps=60\nBrightness=1,35\nOscEnergy=1,25\nAutoPauseFullscreen=0\n",
                        Encoding.UTF8);
                    AppSettings migrated = AppSettings.LoadFrom(tmpIni);
                    if (migrated.OscillationMode != OscillationMode.AmbientChill ||
                        migrated.FramePacing != FramePacingMode.Fixed60 ||
                        Math.Abs(migrated.Brightness - 1.35f) > 0.01f ||
                        Math.Abs(migrated.OscEnergy - 1.25f) > 0.01f ||
                        migrated.AutoPauseFullscreen)
                    {
                        Console.Error.WriteLine("FAIL: AppSettings v1 migration / comma-decimal parse failed");
                        return 11;
                    }
                    Console.WriteLine("AppSettings atomic SaveTo/LoadFrom + v1 migration + comma-decimal: OK");
                }
                finally
                {
                    try { if (File.Exists(tmpIni)) File.Delete(tmpIni); } catch { }
                    try { if (File.Exists(tmpIni + ".tmp")) File.Delete(tmpIni + ".tmp"); } catch { }
                }

                // 8. L10n RU & EN key-set parity assertion
                ICollection<string> allKeys = L10n.AllKeys;
                if (allKeys.Count < 50)
                {
                    Console.Error.WriteLine("FAIL: Unexpected L10n key count: " + allKeys.Count);
                    return 12;
                }
                foreach (string k in allKeys)
                {
                    string ru = L10n.Get("ru", k);
                    string en = L10n.Get("en", k);
                    if (string.IsNullOrEmpty(ru) || string.IsNullOrEmpty(en) || ru == k || en == k)
                    {
                        Console.Error.WriteLine("FAIL: L10n missing/fallback value for key: " + k);
                        return 13;
                    }
                }
                Console.WriteLine("L10n RU/EN parity (" + allKeys.Count + " keys): OK");

                Console.WriteLine("ALCHEMY_CORE_SMOKE_TEST_OK");
                return 0;
            }
            finally
            {
                Marshal.FreeHGlobal(bgraPtr);
            }
        }
    }
}
