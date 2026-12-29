// Gives memory back to Windows once the app is down to its tray icon.

using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace OpenAE5.Desktop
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
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                foreach (Window w in desktop.Windows)
                    if (w.IsVisible) return;

            // Twice: the first pass queues finalizers (native resources), the second frees what they released.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);

            // -1, -1 moves the idle pages out of the working set; Windows brings back those that are used again.
            SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }
    }
}
