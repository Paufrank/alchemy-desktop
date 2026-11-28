using System;
using System.Runtime.InteropServices;

namespace AlchemyWallpaper.Core
{
    // Exact AIMP SDK TAIMPVisualData layout (verified against aimp_alchemy.dll x64 binary):
    // +0x0000: float Peaks[2]
    // +0x0008: float Spectrum[3][256]
    // +0x0C08: float WaveForm[2][512]
    // +0x1C08: int Reserved
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct AimpVisualData
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
        public float[] Peaks;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 768)]
        public float[] Spectrum;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 1024)]
        public float[] WaveForm;

        public int Reserved;

        public static AimpVisualData Create()
        {
            AimpVisualData data = new AimpVisualData();
            data.Peaks = new float[2];
            data.Spectrum = new float[768];
            data.WaveForm = new float[1024];
            data.Reserved = 0;
            return data;
        }
    }

    // Platform-agnostic visualizer rendering backend (Windows: AIMP DLL, Linux/macOS: native Alchemy port).
    public interface IVisualizerBackend : IDisposable
    {
        int Width { get; }
        int Height { get; }
        void Resize(int width, int height);
        void Draw(IntPtr renderSurfaceHandle, ref AimpVisualData data);
    }

    // Platform-agnostic audio & synthetic oscillation signal source (Windows: WASAPI, Linux: PipeWire, macOS: CoreAudio).
    public interface IAudioSignalSource : IDisposable
    {
        bool IsLiveAudioActive { get; }
        float PeakL { get; }
        float PeakR { get; }
        void FillVisualData(ref AimpVisualData data, AppSettings settings);
    }

    // Platform-agnostic GPU frame presenter & upscaler (Windows: D3D11 + DirectComposition, Linux: OpenGL/Vulkan, macOS: Metal).
    public interface IFramePresenter : IDisposable
    {
        string DriverName { get; }
        bool IsReady { get; }
        bool AttachTarget(IntPtr nativeWindowHandle, out string error);
        void DetachTarget();
        bool Resize(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, out string error);
        int Present(IntPtr bgraPixels, int sourceWidth, int sourceHeight, AppSettings settings);
    }

    // Platform-agnostic desktop wallpaper surface host (Windows: Progman/WorkerW, Linux: Wayland layer-shell/X11, macOS: NSWindow desktop level).
    public interface IDesktopSurfaceHost : IDisposable
    {
        IntPtr SurfaceHandle { get; }
        int Width { get; }
        int Height { get; }
        int MonitorRefreshHz { get; }
        bool IsAttached { get; }
        bool AttachToDesktop();
        void DetachFromDesktop();
    }
}
