// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Gives memory back to Windows once the app is down to its tray icon.

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace OpenAE5.Wpf
{
    static class MemoryTrim
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

        static DispatcherTimer timer;

        // UI thread. Waits a few seconds, so that closing and reopening a window does not pay for a trim.
        public static void Schedule()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                timer.Tick += delegate { timer.Stop(); Run(); };
            }
            timer.Stop();
            timer.Start();
        }

        static void Run()
        {
            foreach (Window w in Application.Current.Windows)
                if (w.IsVisible) return;

            // Twice: the first pass queues finalizers (WPF's native resources), the second frees what they released.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);

            // -1, -1 moves the idle pages out of the working set; Windows brings back those that are used again.
            SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }
    }
}
