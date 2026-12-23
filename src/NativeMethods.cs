// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The one place for P/Invoke declarations shared by more than one form. (Hotkey and tray-icon
// imports stay local to TrayApp, which is their only user.)

using System;
using System.Runtime.InteropServices;

namespace OpenAE5
{
    static class NativeMethods
    {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);

        [DllImport("gdi32.dll")]
        static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, int rop);

        public static void FillBlack(IntPtr hdc, int w, int h) { PatBlt(hdc, 0, 0, w, h, 0x00000042); }   // BLACKNESS

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        // Force a non-client (frame) repaint, e.g. after changing the DWM dark-mode attribute:
        // the caption is drawn by DWM and does not repaint on its own until a focus/resize.
        [DllImport("user32.dll")]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprc, IntPtr hrgn, uint flags);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(int action, int param, out int value, int flags);

        // Settings > Accessibility > Visual effects > Animation effects. True when it cannot be read.
        public static bool AnimationsEnabled()
        {
            const int SPI_GETCLIENTAREAANIMATION = 0x1042;
            try { int on; return !SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out on, 0) || on != 0; }
            catch (Exception) { return true; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OsVersionInfo
        {
            public int Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string CsdVersion;
        }

        [DllImport("ntdll.dll")]
        static extern int RtlGetVersion(ref OsVersionInfo info);

        static int build = -1;

        // Windows build number (22000 or higher is Windows 11). Environment.OSVersion lies for apps without a
        // compatibility manifest, so ask ntdll directly. 0 when it cannot be determined (e.g. not Windows).
        public static int OsBuild()
        {
            if (build >= 0) return build;
            try
            {
                OsVersionInfo v = new OsVersionInfo();
                v.Size = Marshal.SizeOf(typeof(OsVersionInfo));
                build = RtlGetVersion(ref v) == 0 ? v.Build : 0;
            }
            catch (Exception) { build = 0; }
            return build;
        }
    }
}
