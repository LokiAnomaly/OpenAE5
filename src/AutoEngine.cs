// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Carries out what AutoPlanner decides. Before a program's profile is applied the current settings are saved,
// and they are put back when the program exits.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace OpenAE5
{
    class AutoEngine : IDisposable
    {
        readonly Timer timer = new Timer();
        readonly AutoPlanner planner = new AutoPlanner();
        readonly Action<Msg> notify;
        bool restoreDirect;          // card thread only
        bool haveSnapshot;           // card thread only

        public static AutoRules Rules = AutoRules.Load();   // UI thread; the settings page edits and saves it

        public AutoEngine(Action<Msg> notify)
        {
            this.notify = notify;
            timer.Interval = 2000;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        static string SnapshotDir() { return AppPaths.FileInRoot("auto"); }
        static string Snapshot() { return Path.Combine(SnapshotDir(), "before.txt"); }

        static bool IsRunning(string program)
        {
            Process[] found = Process.GetProcessesByName(program);
            foreach (Process p in found) p.Dispose();
            return found.Length > 0;
        }

        void Tick()
        {
            CardState s = Session.Last;
            if (s == null || !s.Ok || Session.Busy) return;
            if (Rules.IsEmpty && planner.ActiveProgram == null) return;
            AutoAction a = planner.Step(Rules, s.Output, IsRunning, Profiles.StartupProfile != null);
            if (a.Kind == AutoKind.None) return;
            Session.Run(L.M("task.auto"), delegate { return Apply(a); }, delegate(bool ok, Msg message) { notify(message); });
        }

        // Card thread.
        Msg Apply(AutoAction a)
        {
            if (a.Kind == AutoKind.LeaveApp) return Restore(a.Program);
            if (a.Kind == AutoKind.ApplyOutput)
            {
                // Loading a profile ends Direct Mode; switching outputs must not do that behind the user's back.
                if (Card.GetDirectMode()) return L.M("msg.direct_not_applied", a.Profile);
                return Load(a.Profile);
            }
            if (a.Kind == AutoKind.EnterApp)
            {
                haveSnapshot = false;
                restoreDirect = Card.GetDirectMode();
                if (restoreDirect) Card.SetDirectMode(false);
                try
                {
                    if (File.Exists(Snapshot())) File.Delete(Snapshot());
                    Profiles.SaveSnapshot(SnapshotDir(), "before");
                }
                catch (Exception)
                {
                    if (restoreDirect) Card.SetDirectMode(true);   // nothing was saved, so leave things as they were
                    throw;
                }
                haveSnapshot = true;
            }
            else if (a.Kind == AutoKind.ReapplyApp && haveSnapshot)
                Profiles.AddOutputEq(Snapshot());   // the new output's equalizer, before the program's profile overwrites it
            return L.M("msg.program_line", a.Program, Load(a.Profile));
        }

        static Msg Load(string profile)
        {
            Profiles.LoadResult r = Profiles.LoadDetailed(profile);
            return L.M("msg.profile_applied", profile) + Profiles.Describe(r);
        }

        Msg Restore(string program)
        {
            if (!haveSnapshot) return L.M("msg.closed", program);
            Profiles.LoadResult r = Profiles.LoadFile(Snapshot());
            if (restoreDirect) Card.SetDirectMode(true);
            haveSnapshot = restoreDirect = false;
            return L.M("msg.restored", program) + Profiles.DescribeFailures(r);
        }

        // On exit: do not leave a program's profile behind.
        public void RestoreNow()
        {
            timer.Stop();
            string program = planner.ActiveProgram;
            if (program == null) return;
            Session.Run("Restoring settings", delegate
            {
                // Logged here because the app is closing and the usual report back to the UI never runs.
                Msg message;
                try { message = Restore(program); }
                catch (Exception ex) { message = "Restoring settings failed: " + ex.Message; }
                AppLog.Add(message.English);
                return message;
            }, null);
        }

        public void Dispose() { timer.Dispose(); }
    }
}
