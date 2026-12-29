// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Entry point: command line, single instance, then the tray icon.

using System;
using System.IO;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace OpenAE5.Wpf
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool debug = Array.IndexOf(args, "--debug") >= 0;
            if (debug) args = Array.FindAll(args, delegate(string a) { return a != "--debug"; });
            AppLog.Debugging = debug;

            L.LoadFolder(Path.Combine(AppContext.BaseDirectory, "lang"));
            L.Use(AppSettings.Language);

            if (IntPtr.Size != 4)
            {
                MessageBox.Show(L.T("app.needs_32bit"), "OpenAE5");
                return 1;
            }
            if (args.Length > 0 && (args[0] == "--version" || args[0] == "-v"))
            {
                MessageBox.Show("OpenAE5 " + Forms.Application.ProductVersion, "OpenAE5");
                return 0;
            }
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?"))
            {
                MessageBox.Show(L.T("app.help"), "OpenAE5");
                return 0;
            }
            if (args.Length > 0 && args[0].StartsWith("--", StringComparison.Ordinal) && args[0] != "--dump" && args[0] != "--watch")
            {
                MessageBox.Show(L.F("app.unknown_option", args[0]), "OpenAE5");
                return 1;
            }
            if (args.Length > 0 && args[0] == "--dump")
            {
                bool redact = false; string target = null;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i] == "--redact") redact = true;
                    else if (target == null) target = args[i];
                }
                return Diagnostics.Run(target, redact);
            }
            if (args.Length > 0 && args[0] == "--watch")
                return Diagnostics.Watch(args.Length > 1 ? args[1] : null);

            // Single instance. The names are those of 1.1.0, so an old copy still running is not driven against.
            using (EventWaitHandle showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.ShowSettings"))
            using (EventWaitHandle startDebug = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.Debug"))
            using (Mutex mutex = new Mutex(false, @"Local\OpenAE5.SingleInstance"))
            {
                bool first;
                try { first = mutex.WaitOne(0, false); }
                catch (AbandonedMutexException) { first = true; }
                if (!first)
                {
                    if (debug) startDebug.Set();
                    showSettings.Set();
                    return 0;
                }

                TrayController tray = null;
                EndpointState outputs = null;
                bool pendingSettings = false;
                RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showSettings,
                    delegate { if (tray != null) tray.RequestSettings(); else pendingSettings = true; }, null, Timeout.Infinite, false);
                RegisteredWaitHandle debugWait = ThreadPool.RegisterWaitForSingleObject(startDebug,
                    delegate { AppLog.Debugging = true; AppLog.Debug("detailed logging switched on by a second start with --debug"); }, null, Timeout.Infinite, false);
                try
                {
                    string endpoint;
                    Card.CardStatus status = Card.CardStatus.NotFound;
                    try { endpoint = args.Length > 0 ? args[0] : Card.FindEndpoint(out status); }
                    catch (Exception) { endpoint = null; }
                    if (endpoint == null)
                    {
                        MessageBox.Show(status == Card.CardStatus.SpeakersDisabled ? L.T("app.speakers_disabled")
                                        : L.F("app.no_card", "{0.0.0.00000000}.{GUID}"), "OpenAE5");
                        return 2;
                    }
                    Card.DigitalOnly = status == Card.CardStatus.DigitalOnly;
                    Card.Init(endpoint);
                    // An endpoint given on the command line is kept; otherwise the card's outputs are followed.
                    outputs = args.Length > 0 ? null : new EndpointState(endpoint, status);
                    AppLog.Debug("starting: Windows " + Environment.OSVersion.Version + ", arguments \"" + string.Join(" ", args) + "\", endpoint " + endpoint);

                    // Errors in either UI stack are logged and the app keeps running.
                    Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.CatchException);
                    Forms.Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { ReportCrash(e.Exception); };
                    // Session hands results back through a WinForms control; WPF's message loop delivers them.
                    Forms.WindowsFormsSynchronizationContext.AutoInstall = false;

                    // The UI is small and mostly still: drawing it on the CPU avoids loading Direct3D and the GPU driver.
                    System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                    Application app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;   // closing the window leaves the tray icon
                    app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                    {
                        e.Handled = true;
                        ReportCrash(e.Exception);
                    };
                    ApplyTheme(AppSettings.Mode);

                    tray = new TrayController(outputs);
                    try
                    {
                        if (pendingSettings) tray.RequestSettings();
                        app.Run();
                    }
                    finally { tray.Dispose(); }
                    return 0;
                }
                finally
                {
                    wait.Unregister(null);
                    debugWait.Unregister(null);
                    Card.Close();
                    mutex.ReleaseMutex();
                }
            }
        }

        public static void ApplyTheme(OpenAE5.ThemeMode mode)
        {
            Application.Current.ThemeMode = mode == OpenAE5.ThemeMode.Light ? System.Windows.ThemeMode.Light
                                          : mode == OpenAE5.ThemeMode.Dark ? System.Windows.ThemeMode.Dark
                                          : System.Windows.ThemeMode.System;
        }

        // Appends the exception to %APPDATA%\OpenAE5\crash.log (best effort) and tells the user.
        static void ReportCrash(Exception ex)
        {
            try
            {
                string path = AppPaths.FileInRoot("crash.log");
                Directory.CreateDirectory(AppPaths.Root());
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 256 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch (Exception) { }
            AppLog.Add("Unexpected error: " + ex.Message);
            MessageBox.Show(L.F("app.crash", ex.Message), "OpenAE5");
        }
    }
}
