using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClickyKeys
{
    /// <summary>
    /// Reliable "centre over owner" for dialogs opened while the main window
    /// is still settling. On first launch the SizeToContent main window reports
    /// a temporary width of several thousand DIPs when its Loaded event fires,
    /// so WPF's WindowStartupLocation="CenterOwner" placed first-run dialogs
    /// (template gallery, telemetry consent) partly or entirely off-screen.
    /// </summary>
    public static class WindowPlacement
    {
        /// <summary>
        /// Re-centres <paramref name="window"/> over its owner once layout has
        /// settled, keeping it inside the work area of the owner's monitor so
        /// its buttons are always reachable. Call from the constructor.
        /// </summary>
        public static void CenterOverOwnerWhenSettled(Window window)
        {
            window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() => CenterOverOwner(window)));
        }

        private static void CenterOverOwner(Window window)
        {
            if (!window.IsLoaded)
                return;

            var area = GetWorkAreaDip(window.Owner ?? window, window);
            double width = window.ActualWidth;

            if (window.ActualHeight > area.Height)
                window.Height = area.Height;
            double height = Math.Min(window.ActualHeight, area.Height);

            double left = area.Left + (area.Width - width) / 2;
            double top = area.Top + (area.Height - height) / 2;

            if (window.Owner is { } owner && owner.WindowState == WindowState.Normal
                && owner.ActualWidth > 0 && owner.ActualWidth <= area.Width)
            {
                left = owner.Left + (owner.ActualWidth - width) / 2;
                top = owner.Top + (owner.ActualHeight - height) / 2;
            }

            window.Left = Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - width));
            window.Top = Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - height));        }

        /// <summary>
        /// Work area (excluding the taskbar) of the monitor showing
        /// <paramref name="monitorOf"/>, in the DIPs <paramref name="scaleOf"/>
        /// is positioned in. SystemParameters.WorkArea isn't used because it
        /// covers only the primary monitor.
        /// </summary>
        private static Rect GetWorkAreaDip(Window monitorOf, Window scaleOf)
        {
            var monitor = MonitorFromWindow(new WindowInteropHelper(monitorOf).Handle, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
                return SystemParameters.WorkArea;

            double scale = GetPixelsPerDip(scaleOf);
            return new Rect(
                info.rcWork.Left / scale,
                info.rcWork.Top / scale,
                (info.rcWork.Right - info.rcWork.Left) / scale,
                (info.rcWork.Bottom - info.rcWork.Top) / scale);
        }

        /// <summary>Physical pixels per DIP for the monitor the window is on.</summary>
        private static double GetPixelsPerDip(Window window) =>
            VisualTreeHelper.GetDpi(window).DpiScaleX;

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    }
}
