// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace OpenAE5
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // System DPI awareness: Windows no longer stretches the window as a bitmap (the blur at 125% and up).
            // Must happen before the first window is created. Windows scaled to a different DPI per monitor are
            // still stretched by Windows after a move to a monitor with another scale; restart the app there.
            if (AppSettings.DpiAware) { try { NativeMethods.SetProcessDPIAware(); } catch (Exception) { } }

            // "--debug" can stand anywhere on the line; the rest is read as before.
            bool debug = Array.IndexOf(args, "--debug") >= 0;
            if (debug) args = Array.FindAll(args, delegate(string a) { return a != "--debug"; });
            AppLog.Debugging = debug;

            if (IntPtr.Size != 4)
            {
                MessageBox.Show("OpenAE5 must run as a 32-bit process (the sound card's COM server is 32-bit only).", "OpenAE5");
                return 1;
            }

            if (args.Length > 0 && (args[0] == "--version" || args[0] == "-v"))
            {
                MessageBox.Show("OpenAE5 " + System.Diagnostics.FileVersionInfo.GetVersionInfo(Application.ExecutablePath).ProductVersion, "OpenAE5");
                return 0;
            }
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?"))
            {
                MessageBox.Show("OpenAE5 [endpoint-id]\n\n  --dump [--redact] [endpoint-id]   write OpenAE5-dump.txt to the desktop\n  --watch [endpoint-id]             log what another app writes to the card\n  --debug                           log every action and card write to app.log\n  --version                         show the version\n\nWithout arguments OpenAE5 finds the card itself and runs in the tray.", "OpenAE5");
                return 0;
            }
            if (args.Length > 0 && args[0].StartsWith("--") && args[0] != "--dump" && args[0] != "--watch")
            {
                // An unknown option used to be taken as an endpoint id and failed with a confusing error.
                MessageBox.Show("Unknown option " + args[0] + ". Run OpenAE5.exe --help for the list.", "OpenAE5");
                return 1;
            }

            // "--dump [--redact] [endpoint]": write a read-only parameter report for bug reports / new-card support, then exit.
            // --redact masks hardware ids (GUIDs and PCI instance serials) before the file is written.
            if (args.Length > 0 && args[0] == "--dump")
            {
                bool redact = false; string endpoint = null;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i] == "--redact") redact = true;
                    else if (endpoint == null) endpoint = args[i];
                }
                return Diagnostics.Run(endpoint, redact);
            }

            // "--watch [endpoint]": log changes on the card while another app is used (read-only), then exit.
            if (args.Length > 0 && args[0] == "--watch")
                return Diagnostics.Watch(args.Length > 1 ? args[1] : null);

            // Single instance: a second launch just asks the running copy to open its settings window.
            // Non-blocking WaitOne (not the initialOwner constructor) so a previous copy that died
            // while holding the mutex surfaces as AbandonedMutexException instead of blocking us,
            // and so the mutex is always released explicitly in the finally below.
            EventWaitHandle showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.ShowSettings");
            EventWaitHandle startDebug = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.Debug");
            Mutex mutex = new Mutex(false, @"Local\OpenAE5.SingleInstance");
            bool first;
            try { first = mutex.WaitOne(0, false); }
            catch (AbandonedMutexException) { first = true; } // previous copy died holding it: we are the first now
            if (!first)
            {
                if (debug) startDebug.Set();   // the running copy starts logging in detail
                showSettings.Set();
                showSettings.Dispose();
                startDebug.Dispose();
                mutex.Dispose();
                return 0;
            }

            // Register the wait BEFORE doing anything slow (endpoint lookup, TrayApp construction).
            // If a second launch signals before TrayApp exists, remember it and open settings
            // as soon as it does, instead of losing the signal.
            TrayApp app = null;
            bool pendingSettings = false;
            RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showSettings,
                delegate { if (app != null) app.RequestSettings(); else pendingSettings = true; }, null, Timeout.Infinite, false);
            RegisteredWaitHandle debugWait = ThreadPool.RegisterWaitForSingleObject(startDebug,
                delegate { AppLog.Debugging = true; AppLog.Debug("detailed logging switched on by a second start with --debug"); }, null, Timeout.Infinite, false);
            try
            {
                string endpoint;
                try { endpoint = args.Length > 0 ? args[0] : Card.FindEndpoint(); }
                catch (Exception) { endpoint = null; }   // an unreadable registry key is "no card found", not a crash
                if (endpoint == null)
                {
                    Application.EnableVisualStyles();
                    ThemedDialog.Info(null, "Could not find an active 'Speakers' endpoint of an AE-5, AE-7, AE-9 or AE-3.\n\nPass the endpoint id as an argument, e.g.\nOpenAE5.exe \"{0.0.0.00000000}.{GUID}\"");
                    return 2;
                }
                Card.Init(endpoint);
                AppLog.Debug("starting: Windows " + Environment.OSVersion.Version + ", arguments \"" + string.Join(" ", args) + "\", endpoint " + endpoint);

                Application.EnableVisualStyles();
                // A bug in a click handler should not end in the stock .NET crash dialog: keep running and write the details to crash.log.
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { ReportCrash(e.Exception); };
                app = new TrayApp();
                if (pendingSettings) app.RequestSettings();
                Application.Run(app);
                return 0;
            }
            finally
            {
                if (wait != null) wait.Unregister(null);
                if (debugWait != null) debugWait.Unregister(null);
                startDebug.Dispose();
                Card.Close();
                try { mutex.ReleaseMutex(); } catch (Exception) { }
                mutex.Dispose();
                showSettings.Dispose();
            }
        }

        // Appends the exception to %APPDATA%\OpenAE5\crash.log (best effort) and tells the user once per incident.
        static void ReportCrash(Exception ex)
        {
            try
            {
                string path = AppPaths.FileInRoot("crash.log");
                Directory.CreateDirectory(AppPaths.Root());
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 256 * 1024) File.Delete(path);   // keep the log from growing without bound
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch (Exception) { }
            AppLog.Add("Unexpected error: " + ex.Message);
            ThemedDialog.Info(null, "OpenAE5 hit an unexpected error and kept running:\n\n" + ex.Message + "\n\nDetails were written to %APPDATA%\\OpenAE5\\crash.log. Please attach it to a bug report.");
        }
    }
}
