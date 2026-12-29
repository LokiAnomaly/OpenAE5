// Mica behind a window, and rounded corners for a borderless one. Windows 11 22H2 or later; elsewhere solid.

using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace OpenAE5.Desktop
{
    static class Backdrop
    {
        const int CornerPreference = 33, Round = 2;   // DWMWINDOWATTRIBUTE

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static bool Supported =>
            OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)
            && Application.Current?.PlatformSettings?.GetColorValues().ContrastPreference != ColorContrastPreference.High;

        public static void Prepare(Window window)
        {
            window.TransparencyBackgroundFallback = Brushes.Transparent;
            if (Supported)
            {
                window.TransparencyLevelHint = new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.None };
                window.Background = Brushes.Transparent;
                // Windows may still refuse Mica (transparency effects off, remote desktop): paint solid then.
                window.Opened += delegate { if (window.ActualTransparencyLevel != WindowTransparencyLevel.Mica) Solid(window); };
                SolidWhileInactive(window);
            }
            else Solid(window);
        }

        static void Solid(Window window) => window.Brush(Window.BackgroundProperty, "WindowFallback");

        // Windows' own Mica turns solid in a window without the focus; Avalonia's keeps showing the wallpaper.
        static void SolidWhileInactive(Window window)
        {
            IDisposable solid = null;
            window.Deactivated += delegate
            {
                solid ??= window.Bind(Window.BackgroundProperty, window.GetResourceObservable("WindowFallback"));
            };
            window.Activated += delegate
            {
                if (solid == null) return;
                if (window.ActualTransparencyLevel != WindowTransparencyLevel.Mica) return;   // stays solid
                solid.Dispose();
                solid = null;
                window.Background = Brushes.Transparent;
            };
        }

        public static void RoundCorners(Window window)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
            var handle = window.TryGetPlatformHandle();
            if (handle == null) return;
            int value = Round;
            DwmSetWindowAttribute(handle.Handle, CornerPreference, ref value, sizeof(int));
        }
    }
}
