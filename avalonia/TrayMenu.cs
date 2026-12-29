// The tray icon's right-click menu. An Avalonia menu needs a control to open from, so it hangs off an
// invisible one-pixel window at the cursor, which goes away with the menu.

using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenAE5.Desktop
{
    static class TrayMenu
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);

        static Window owner;

        public static void Show(ContextMenu menu, PixelPoint cursor)
        {
            Close();
            Window window = owner = new Window
            {
                WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Topmost = true, CanResize = false,
                Width = 1, Height = 1, MinWidth = 1, MinHeight = 1, Position = cursor,
                Background = Brushes.Transparent, TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent }
            };
            Control anchor = new Border();
            window.Content = anchor;
            menu.Placement = PlacementMode.BottomEdgeAlignedLeft;   // flips upwards above a taskbar
            menu.Closed += delegate { window.Close(); if (owner == window) owner = null; };
            window.Deactivated += delegate { menu.Close(); };
            window.Opened += delegate
            {
                // Without this the menu would stay open after a click elsewhere.
                var handle = window.TryGetPlatformHandle();
                if (handle != null && OperatingSystem.IsWindows()) SetForegroundWindow(handle.Handle);
                window.Activate();
                menu.Open(anchor);
            };
            window.Show();
        }

        public static void Close()
        {
            owner?.Close();
            owner = null;
        }
    }
}
