// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.


// The interface choices, stored in %APPDATA%\OpenAE5\ui.txt.

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace OpenAE5
{
    enum ThemeMode { System, Light, Dark }
    enum TrayClick { Panel, Toggle }

    // Small key=value file for interface choices (kept apart from settings.txt, which Profiles rewrites as a whole).
    static class AppSettings
    {
        static string PathOf() { return AppPaths.FileInRoot("ui.txt"); }

        static Dictionary<string, string> Read()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(PathOf()))
                    foreach (string line in File.ReadAllLines(PathOf()))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
            }
            catch (Exception) { }
            return d;
        }

        internal static string Get(string key)
        {
            string v;
            return Read().TryGetValue(key, out v) ? v : null;
        }

        internal static void Put(string key, string value)
        {
            try
            {
                Dictionary<string, string> d = Read();
                d[key] = value;
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> kv in d) lines.Add(kv.Key + "=" + kv.Value);
                AtomicFile.WriteAllLines(PathOf(), lines);   // atomic, like the other state files: a crash mid-write keeps the old ui.txt
            }
            catch (Exception) { }   // a read-only profile folder must not break the app; the choice just isn't remembered
        }

        public static ThemeMode Mode
        {
            get
            {
                string v = Get("theme");
                if (v == "light") return ThemeMode.Light;
                if (v == "dark") return ThemeMode.Dark;
                return ThemeMode.System;
            }
            set { Put("theme", value == ThemeMode.Light ? "light" : value == ThemeMode.Dark ? "dark" : "system"); }
        }

        // A language code, or "" to follow the Windows display language.
        public static string Language { get { return Get("language") ?? ""; } set { Put("language", value); } }

        public static readonly Hotkey DefaultOutputKey = new Hotkey(Hotkey.Control | Hotkey.Alt, Keys.F10);
        public static readonly Hotkey DefaultDirectKey = new Hotkey(Hotkey.Control | Hotkey.Alt, Keys.F11);

        public static Hotkey OutputKey
        {
            get { return Hotkey.Parse(Get("hk.output"), DefaultOutputKey); }
            set { Put("hk.output", value.ToString()); }
        }

        public static Hotkey DirectKey
        {
            get { return Hotkey.Parse(Get("hk.direct"), DefaultDirectKey); }
            set { Put("hk.direct", value.ToString()); }
        }

        public static bool StatusLine { get { return Get("statusline") == "on"; } set { Put("statusline", value ? "on" : "off"); } }

        // The speakers the Calibration page shows: a mask from Calibration.Layouts, or 0 to follow the card.
        public static uint SpeakerLayout
        {
            get { uint v; return uint.TryParse(Get("speakers"), out v) && Array.IndexOf(Calibration.Layouts, v) >= 0 ? v : 0; }
            set { Put("speakers", value.ToString()); }
        }

        public static TrayClick LeftClick
        {
            get { return Get("trayclick") == "toggle" ? TrayClick.Toggle : TrayClick.Panel; }
            set { Put("trayclick", value == TrayClick.Toggle ? "toggle" : "panel"); }
        }
    }
}
