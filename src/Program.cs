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

            // "--dump [endpoint]": write a read-only parameter report for bug reports / new-card support, then exit.
            if (args.Length > 0 && args[0] == "--dump")
                return Diagnostics.Run(args.Length > 1 ? args[1] : null);

            // "--watch [endpoint]": log changes on the card while another app is used (read-only), then exit.
            if (args.Length > 0 && args[0] == "--watch")
                return Diagnostics.Watch(args.Length > 1 ? args[1] : null);

            // Single instance: a second launch just asks the running copy to open its settings window.
            bool first;
            Mutex mutex = new Mutex(true, @"Local\OpenAE5.SingleInstance", out first);
            EventWaitHandle showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.ShowSettings");
            if (!first)
            {
                showSettings.Set();
                return 0;
            }

            string endpoint = args.Length > 0 ? args[0] : Card.FindEndpoint();
            if (endpoint == null)
            {
                MessageBox.Show("Could not find an active 'Speakers' endpoint of an AE-5, AE-7, AE-9 or AE-3.\n\nPass the endpoint id as an argument, e.g.\nOpenAE5.exe \"{0.0.0.00000000}.{GUID}\"", "OpenAE5");
                return 2;
            }
            Card.Init(endpoint);

            Application.EnableVisualStyles();
            TrayApp app = new TrayApp();
            RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showSettings,
                delegate { app.RequestSettings(); }, null, Timeout.Infinite, false);
            Application.Run(app);
            wait.Unregister(null);
            GC.KeepAlive(mutex);
            return 0;
        }
    }
}
