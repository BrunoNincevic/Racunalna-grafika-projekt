using System;
using System.Runtime.InteropServices;
using Stride.Games;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Fullscreen as a window without a frame over the whole monitor. Stride 4.4.3 crashes when it switches to
    /// exclusive fullscreen (GraphicsDeviceManager.IsFullScreen: "Access is denied" from the swap chain), so don't use that.
    /// Stride notices the new window size by itself and resizes the back buffer.
    /// </summary>
    public sealed class FullscreenWindow
    {
        private readonly GameWindow game;
        private readonly IntPtr window;
        private WindowPlacement before;

        public bool On { get; private set; }

        public FullscreenWindow(GameWindow game) { this.game = game; window = game.NativeWindow.Handle; }

        public void Toggle()
        {
            if (!On)
            {
                var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                before.Length = Marshal.SizeOf<WindowPlacement>();
                if (!GetWindowPlacement(window, ref before) || !GetMonitorInfo(MonitorFromWindow(window, NearestMonitor), ref monitor)) return;
                game.IsBorderLess = true; // through Stride: a frame taken off behind its back comes back
                var m = monitor.Monitor;
                SetWindowPos(window, IntPtr.Zero, m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top, NoOwnerZOrder | FrameChanged);
            }
            else
            {
                game.IsBorderLess = false;
                SetWindowPlacement(window, ref before);
            }
            On = !On;
        }

        // ------------------------------------------------------------------ Windows

        private const uint NearestMonitor = 2, FrameChanged = 0x20, NoOwnerZOrder = 0x200;

        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)] private struct WindowPlacement { public int Length, Flags, ShowCmd, MinX, MinY, MaxX, MaxY; public Rect Normal; }

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr window, ref WindowPlacement placement);
        [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr window, ref WindowPlacement placement);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
