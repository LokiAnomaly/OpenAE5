// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The log the Log page shows, also appended to %APPDATA%\OpenAE5\app.log so it survives closing the window
// (and the app). Errors from the tray and the hotkeys land here too. Started with --debug, every action and
// every write to the card is logged as well.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace OpenAE5
{
    static class AppLog
    {
        const int Keep = 500;
        static long MaxBytes { get { return Debugging ? 5 * 1024 * 1024 : 256 * 1024; } }
        static readonly List<string> lines = new List<string>();
        static string last = "";

        public static event Action<string> Added;
        public static volatile bool Debugging;   // --debug
        public static Control Marshal;           // lines from other threads reach the windows through this

        // Written only with --debug. Repeats are kept: two clicks are two actions.
        public static void Debug(string message)
        {
            if (Debugging) Write("[debug] " + message, false);
        }

        // Something the user did to a control.
        public static void Action(Control c, string what)
        {
            if (!Debugging || c == null) return;
            string name = string.IsNullOrEmpty(c.AccessibleName) ? c.Text : c.AccessibleName;
            Form form = c.FindForm();
            string where = form is QuickPanel ? " (quick panel)" : form is SettingsForm ? " (settings)" : "";
            Debug("ui" + where + ": " + L.ToEnglish(what) + " \"" + L.ToEnglish(name) + "\"");
        }

        public static string[] Lines { get { lock (lines) return lines.ToArray(); } }
        public static void Clear() { lock (lines) { lines.Clear(); last = ""; } }

        public static bool LooksLikeError(string s)
        {
            string l = s.ToLowerInvariant();
            return l.Contains("fail") || l.Contains("could not") || l.Contains("denied") || l.Contains("error") || l.Contains("refused") || l.Contains("rejected");
        }

        public static void Add(string message) { Write(message, true); }

        static void Write(string message, bool skipRepeat)
        {
            if (string.IsNullOrEmpty(message)) return;
            message = message.Replace("(Exception from HRESULT: ", "(").Replace("\r", " ").Replace("\n", " ");   // drop the .NET boilerplate, keep the code
            string line;
            lock (lines)
            {
                if (skipRepeat && message == last) return;
                last = message;
                line = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + message;
                lines.Add(line);
                if (lines.Count > Keep) lines.RemoveRange(0, lines.Count - Keep);
                try
                {
                    string path = AppPaths.FileInRoot("app.log");
                    Directory.CreateDirectory(AppPaths.Root());
                    FileInfo fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > MaxBytes)   // keep one older file
                    {
                        string old = AppPaths.FileInRoot("app.old.log");
                        File.Delete(old);
                        File.Move(path, old);
                    }
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd ", CultureInfo.InvariantCulture) + line + Environment.NewLine);
                }
                catch (Exception) { }   // logging must never break the app
            }
            Action<string> h = Added;
            if (h == null) return;
            Control ui = Marshal;
            try
            {
                if (ui != null && ui.IsHandleCreated && ui.InvokeRequired) ui.BeginInvoke(h, line);
                else h(line);
            }
            catch (InvalidOperationException) { }   // shutting down
        }
    }
}
