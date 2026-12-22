// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Automatic profiles: one per output, and one per running program. This file holds the rules and the decision
// of what to do (no card access, so it is unit-tested); AutoEngine in AutoEngine.cs carries it out.

using System;
using System.Collections.Generic;
using System.IO;

namespace OpenAE5
{
    class AutoRules
    {
        public string Speakers, Headphones;                                   // profile names, or null
        public readonly List<KeyValuePair<string, string>> Apps = new List<KeyValuePair<string, string>>();   // program -> profile

        public string ForOutput(uint output) { return output == 1 ? Speakers : output == 0 ? Headphones : null; }

        public bool IsEmpty { get { return Speakers == null && Headphones == null && Apps.Count == 0; } }

        // "game.exe", "C:\x\Game.EXE" and "game" all mean the process "game".
        public static string ProcessName(string program)
        {
            string s = (program ?? "").Trim().Trim('"');
            int cut = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
            if (cut >= 0) s = s.Substring(cut + 1);
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s.Replace("|", "").Trim();
        }

        public void SetApp(string program, string profile)
        {
            string name = ProcessName(program);
            Apps.RemoveAll(delegate(KeyValuePair<string, string> kv) { return string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase); });
            if (name.Length > 0 && !string.IsNullOrEmpty(profile)) Apps.Add(new KeyValuePair<string, string>(name, profile));
        }

        public static AutoRules Parse(IEnumerable<string> lines)
        {
            AutoRules r = new AutoRules();
            foreach (string line in lines)
            {
                int i = (line ?? "").IndexOf('=');
                if (i <= 0) continue;
                string key = line.Substring(0, i).Trim(), val = line.Substring(i + 1).Trim();
                if (val.Length == 0) continue;
                if (key == "speakers") r.Speakers = val;
                else if (key == "headphones") r.Headphones = val;
                else if (key == "app")
                {
                    int bar = val.IndexOf('|');
                    if (bar > 0) r.SetApp(val.Substring(0, bar), val.Substring(bar + 1).Trim());
                }
            }
            return r;
        }

        public List<string> ToLines()
        {
            List<string> l = new List<string>();
            if (Speakers != null) l.Add("speakers=" + Speakers);
            if (Headphones != null) l.Add("headphones=" + Headphones);
            foreach (KeyValuePair<string, string> kv in Apps) l.Add("app=" + kv.Key + "|" + kv.Value);
            return l;
        }

        static string PathOf() { return AppPaths.FileInRoot("auto.txt"); }

        public static AutoRules Load()
        {
            try { if (File.Exists(PathOf())) return Parse(File.ReadAllLines(PathOf())); }
            catch (Exception) { }
            return new AutoRules();
        }

        public void Save() { AtomicFile.WriteAllLines(PathOf(), ToLines()); }
    }

    enum AutoKind { None, ApplyOutput, EnterApp, SwitchApp, ReapplyApp, LeaveApp }

    struct AutoAction
    {
        public AutoKind Kind; public string Profile, Program;
        public AutoAction(AutoKind kind, string profile, string program) { Kind = kind; Profile = profile; Program = program; }
    }

    class AutoPlanner
    {
        string app;                       // program whose rule is in force, or null
        uint output = uint.MaxValue;      // output seen last

        public string ActiveProgram { get { return app; } }

        static int Find(AutoRules rules, string program)
        {
            for (int i = 0; i < rules.Apps.Count; i++)
                if (string.Equals(rules.Apps[i].Key, program, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // Called regularly with the current output. `hasStartupProfile`: the startup profile wins at launch.
        public AutoAction Step(AutoRules rules, uint now, Predicate<string> running, bool hasStartupProfile)
        {
            bool first = output == uint.MaxValue, changed = !first && now != output;
            output = now;

            // The program in force keeps its profile until it exits, even if another rule's program starts.
            int cur = app == null ? -1 : Find(rules, app);
            if (cur >= 0 && running(app))
                return changed ? new AutoAction(AutoKind.ReapplyApp, rules.Apps[cur].Value, app) : new AutoAction();

            foreach (KeyValuePair<string, string> kv in rules.Apps)
                if (running(kv.Key))
                {
                    AutoKind kind = app == null ? AutoKind.EnterApp : AutoKind.SwitchApp;
                    app = kv.Key;
                    return new AutoAction(kind, kv.Value, app);
                }

            if (app != null)
            {
                string left = app;
                app = null;
                return new AutoAction(AutoKind.LeaveApp, null, left);
            }
            string p = rules.ForOutput(now);
            if (p != null && (changed || (first && !hasStartupProfile))) return new AutoAction(AutoKind.ApplyOutput, p, null);
            return new AutoAction();
        }
    }
}
