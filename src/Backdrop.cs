// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Mica behind a borderless window, with rounded corners. Windows 11 22H2 or later; elsewhere the window stays solid.

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace OpenAE5.Wpf
{
    static class Backdrop
    {
        const int DarkMode = 20, CornerPreference = 33, BackdropType = 38;   // DWMWINDOWATTRIBUTE
        const int Round = 2, Mica = 2;                                       // 3 would be Acrylic

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static bool Supported
        {
            get { return Environment.OSVersion.Version.Build >= 22621 && !SystemParameters.HighContrast; }
        }

        // Before the window has a handle: lets the backdrop cover the whole window.
        public static void Prepare(Window window)
        {
            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1),
                UseAeroCaptionButtons = false
            });
            window.Background = Brushes.Transparent;
        }

        // Once it has one, and again after a theme change.
        public static void Apply(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
            HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor = Colors.Transparent;
            // Light text means a dark theme, whether it was chosen here or in Windows.
            SolidColorBrush text = window.TryFindResource("TextFillColorPrimaryBrush") as SolidColorBrush;
            Set(handle, DarkMode, text != null && text.Color.R > 128 ? 1 : 0);
            Set(handle, CornerPreference, Round);
            Set(handle, BackdropType, Mica);
        }

        static void Set(IntPtr handle, int attribute, int value) { DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int)); }
    }
}
