// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Profiles (named snapshots of EQ, effects, headphone gain and DAC filter), the startup-profile setting
// and "start with Windows". Everything lives under %APPDATA%\OpenAE5 and HKCU, no admin rights needed.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;
using OpenAE5.Com;

namespace OpenAE5
{
    static class Profiles
    {
        struct Item
        {
            public uint Feature, Id; public int Type;
            public Item(uint f, uint id, int type) { Feature = f; Id = id; Type = type; }
        }

        // What a profile stores. Output (speakers/headphones), line-out mode and Direct Mode are deliberately left out.
        static readonly List<Item> Items = BuildItems();

        static List<Item> BuildItems()
        {
            List<Item> l = new List<Item>();
            l.Add(new Item(Feature.GraphicEq, EqParam.Enable, ParamType.Bool));
            l.Add(new Item(Feature.GraphicEq, EqParam.Preamp, ParamType.Float));
            for (uint i = 0; i < EqParam.BandCount; i++) l.Add(new Item(Feature.GraphicEq, EqParam.Band0 + i, ParamType.Float));
            foreach (uint f in new uint[] { Feature.Cmss3d, Feature.Crystalizer, Feature.XBass, Feature.SmartVolume, Feature.DialogPlus })
            {
                l.Add(new Item(f, FxParam.Enable, ParamType.Bool));
                l.Add(new Item(f, FxParam.Strength, ParamType.Float));
            }
            l.Add(new Item(Feature.XBass, FxParam.XBassFreq, ParamType.Float));
            l.Add(new Item(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword));
            l.Add(new Item(Feature.DeviceControl, DevParam.HpLoadSelect, ParamType.Dword));
            l.Add(new Item(Feature.DeviceControl, DevParam.DacFilterTypeSelect, ParamType.Dword));
            return l;
        }

        static string Root()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenAE5");
        }
        static string Dir() { return Path.Combine(Root(), "profiles"); }
        static string FileOf(string name) { return Path.Combine(Dir(), CleanName(name) + ".txt"); }

        // Letters, digits, space and . _ - only (profile names become file names).
        public static string CleanName(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (name ?? "").Trim())
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '_' || c == '-') sb.Append(c);
            string s = sb.ToString().Trim().TrimEnd('.');
            return s.Length > 40 ? s.Substring(0, 40).Trim() : s;
        }

        public static List<string> Names()
        {
            List<string> l = new List<string>();
            if (Directory.Exists(Dir()))
                foreach (string f in Directory.GetFiles(Dir(), "*.txt")) l.Add(Path.GetFileNameWithoutExtension(f));
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }

        public static void Save(string name)
        {
            name = CleanName(name);
            if (name.Length == 0) throw new InvalidOperationException("Enter a profile name first.");
            // In Direct Mode every effect enable reads 0, so a snapshot now would store "everything off".
            if (Card.GetDirectMode()) throw new InvalidOperationException("Turn Direct Mode off before saving a profile.");
            List<string> lines = new List<string>();
            foreach (Item it in Items)
                lines.Add(it.Feature.ToString("X8") + " " + it.Id + " " + it.Type + " " + Card.GetRaw(it.Feature, it.Id));
            Directory.CreateDirectory(Dir());
            File.WriteAllLines(FileOf(name), lines.ToArray());
        }

        // Returns the number of values that could not be applied.
        public static int Load(string name)
        {
            string path = FileOf(name);
            if (!File.Exists(path)) throw new FileNotFoundException("Profile not found: " + name);
            // Profile values are only meaningful with the effects active; this also restores the pre-Direct state first.
            if (Card.GetDirectMode()) Card.SetDirectMode(false);
            int failed = 0;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] p = line.Split(' ');
                uint f, id, raw; int type;
                if (p.Length != 4
                    || !uint.TryParse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out f)
                    || !uint.TryParse(p[1], out id) || !int.TryParse(p[2], out type) || !uint.TryParse(p[3], out raw))
                { failed++; continue; }
                try { Card.SetRaw(f, id, type, raw); } catch (Exception) { failed++; }
            }
            return failed;
        }

        public static void Delete(string name)
        {
            string path = FileOf(name);
            if (File.Exists(path)) File.Delete(path);
            if (StartupProfile == CleanName(name)) StartupProfile = null;
        }

        // ---- startup profile (settings.txt: "startupProfile=<name>") ----
        static string SettingsPath() { return Path.Combine(Root(), "settings.txt"); }

        public static string StartupProfile
        {
            get
            {
                try
                {
                    if (!File.Exists(SettingsPath())) return null;
                    foreach (string line in File.ReadAllLines(SettingsPath()))
                        if (line.StartsWith("startupProfile=")) { string n = line.Substring(15).Trim(); return n.Length == 0 ? null : n; }
                }
                catch (Exception) { }
                return null;
            }
            set
            {
                Directory.CreateDirectory(Root());
                File.WriteAllText(SettingsPath(), "startupProfile=" + (value ?? "") + "\r\n");
            }
        }
    }

    // "Start with Windows": a per-user Run key entry pointing at this exe.
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "OpenAE5";

        public static bool Enabled
        {
            get
            {
                try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(ValueName) != null; }
                catch (Exception) { return false; }
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(ValueName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                    else k.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
