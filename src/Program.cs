// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

using System;
using System.Threading;
using System.Windows.Forms;

namespace OpenAE5
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (IntPtr.Size != 4)
            {
                MessageBox.Show("OpenAE5 must run as a 32-bit process (the sound card's COM server is 32-bit only).", "OpenAE5");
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
            Mutex mutex = new Mutex(false, @"Local\OpenAE5.SingleInstance");
            bool first;
            try { first = mutex.WaitOne(0, false); }
            catch (AbandonedMutexException) { first = true; } // previous copy died holding it: we are the first now
            if (!first)
            {
                showSettings.Set();
                showSettings.Dispose();
                return 0;
            }

            // Register the wait BEFORE doing anything slow (endpoint lookup, TrayApp construction).
            // If a second launch signals before TrayApp exists, remember it and open settings
            // as soon as it does, instead of losing the signal.
            TrayApp app = null;
            bool pendingSettings = false;
            RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showSettings,
                delegate { if (app != null) app.RequestSettings(); else pendingSettings = true; }, null, Timeout.Infinite, false);
            try
            {
                string endpoint = args.Length > 0 ? args[0] : Card.FindEndpoint();
                if (endpoint == null)
                {
                    MessageBox.Show("Could not find an active 'Speakers' endpoint of an AE-5, AE-7, AE-9 or AE-3.\n\nPass the endpoint id as an argument, e.g.\nOpenAE5.exe \"{0.0.0.00000000}.{GUID}\"", "OpenAE5");
                    return 2;
                }
                Card.Init(endpoint);

                Application.EnableVisualStyles();
                app = new TrayApp();
                if (pendingSettings) app.RequestSettings();
                Application.Run(app);
                return 0;
            }
            finally
            {
                if (wait != null) wait.Unregister(null);
                Card.Close();
                try { mutex.ReleaseMutex(); } catch (Exception) { }
                mutex.Dispose();
                showSettings.Dispose();
            }
        }
    }
}
