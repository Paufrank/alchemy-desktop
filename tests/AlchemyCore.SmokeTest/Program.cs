using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
                using (ManagedAlchemyBackend backend = new ManagedAlchemyBackend(width, height))
                using (AudioEngine audio = new AudioEngine(false))
                {
                    backend.AutoCycleEnabled = false;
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
                            audio.FillVisualData(ref vd, settings);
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

                    // Dynamic resize stress test (bounds safety across resolutions)
                    int[] sizes = new int[] { 160, 120, 640, 360, 1280, 720 };
                    for (int s = 0; s < sizes.Length; s += 2)
                    {
                        int rw = sizes[s];
                        int rh = sizes[s + 1];
                        IntPtr rPtr = Marshal.AllocHGlobal(rw * rh * 4);
                        try
                        {
                            backend.Resize(rw, rh);
                            for (int f = 0; f < 5; f++)
                            {
                                audio.FillVisualData(ref vd, settings);
                                backend.DrawToBgra(rPtr, rw, rh, ref vd);
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(rPtr);
                        }
                    }

                    Console.WriteLine("ALCHEMY_CORE_SMOKE_TEST_OK");
                    return 0;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(bgraPtr);
            }
        }
    }
}
