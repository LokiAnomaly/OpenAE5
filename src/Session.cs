// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The only route from the windows to the card. One background STA thread owns the COM connection; the UI posts
// work to it and gets the result back on the UI thread, so a busy or refusing driver (which is retried with
// pauses) never freezes a window.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace OpenAE5
{
    static class Session
    {
        static Control ui, pump;
        static Thread thread;
        static int pending;                 // jobs queued or running
        static bool refreshQueued;
        static readonly Dictionary<string, Action> latest = new Dictionary<string, Action>();   // coalesced writes
        static System.Windows.Forms.Timer follow;
        static int followTicks, readFailures;
        static uint lastOutput = uint.MaxValue;
        static string lastIssues = "";

        public static CardState Last;                        // newest snapshot (UI thread)
        public static event Action<CardState> StateChanged;  // raised on the UI thread

        public static bool Busy { get { return Volatile.Read(ref pending) > 0; } }

        // Call once on the UI thread. `marshal` is a control whose handle lives there.
        public static void Start(Control marshal)
        {
            ui = marshal;
            ManualResetEvent ready = new ManualResetEvent(false);
            thread = new Thread(delegate()
            {
                pump = new Control();
                IntPtr unused = pump.Handle;
                ready.Set();
                Application.Run();   // a message loop, as an STA COM object expects
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "OpenAE5 card";
            thread.Start();
            ready.WaitOne();
            follow = new System.Windows.Forms.Timer();
            follow.Interval = 400;
            follow.Tick += delegate { if (++followTicks >= 12) follow.Stop(); Refresh(); };
        }

        // Lets queued writes finish, closes the connection on its own thread and ends the thread.
        public static void Stop()
        {
            if (pump == null) return;
            follow.Dispose();
            try { pump.BeginInvoke(new Action(delegate { Card.Close(); Application.ExitThread(); })); } catch (Exception) { }
            thread.Join(5000);
            pump = null;
        }

        static void Queue(Action job)
        {
            if (pump == null) return;
            Interlocked.Increment(ref pending);
            pump.BeginInvoke(job);
        }

        static void ToUi(Action a)
        {
            try { if (ui != null && !ui.IsDisposed) ui.BeginInvoke(a); }
            catch (InvalidOperationException) { }   // shutting down
        }

        // Ends a job: if it was the last one, read a snapshot so the windows catch up, then report on the UI thread.
        static void Finish(Action report)
        {
            CardState s = null;
            if (Interlocked.Decrement(ref pending) == 0)
            {
                try { s = CardState.Read(); }
                catch (Exception ex) { s = new CardState(); s.Error = ex.Message; }
            }
            ToUi(delegate
            {
                if (report != null) report();
                if (s != null) Publish(s);
            });
        }

        static void Publish(CardState s)
        {
            if (!s.Ok)
            {
                // The card can still be busy right after Windows or the driver starts; try again a few times.
                AppLog.Add("Could not read the card: " + s.Error);
                if (++readFailures <= 3) { followTicks = 9; follow.Start(); }
            }
            else
            {
                readFailures = 0;
                if (s.Issues != lastIssues) { lastIssues = s.Issues; if (s.Issues.Length > 0) AppLog.Add(s.Issues); }
                // The driver swaps the equalizer to the new output's a moment after the switch has returned,
                // so keep reading for a few seconds after any output change.
                if (lastOutput != uint.MaxValue && s.Output != lastOutput) { followTicks = 0; follow.Start(); }
                lastOutput = s.Output;
            }
            Last = s;
            Action<CardState> h = StateChanged;
            if (h != null) h(s);
        }

        // Keeps reading for a few seconds, for changes the driver finishes after the call has returned. UI thread.
        public static void FollowUp()
        {
            if (follow == null) return;
            followTicks = 0;
            follow.Start();
        }

        public static void Refresh()
        {
            if (refreshQueued) return;
            refreshQueued = true;
            Queue(delegate { refreshQueued = false; Finish(null); });
        }

        // Runs `op` on the card thread. It returns the line to show and log (logged in English); `done` (UI thread)
        // gets success and that line.
        public static void Run(Msg what, Func<Msg> op, Action<bool, Msg> done)
        {
            Queue(delegate
            {
                bool ok = true;
                Msg message;
                AppLog.Debug("task: " + what.English);
                try { message = op(); }
                catch (Exception ex) { ok = false; message = L.M("msg.failed", what, L.Reason(ex)); }
                Finish(delegate
                {
                    AppLog.Add(message.English);
                    if (done != null) done(ok, message);
                });
            });
        }

        // Like Run, for values that change quickly (sliders held with the keyboard): only the newest write
        // of each `key` that has not started yet is carried out.
        public static void Write(string key, string what, Action write)
        {
            bool queued;
            lock (latest) { queued = latest.ContainsKey(key); latest[key] = write; }
            if (queued) return;
            Queue(delegate
            {
                Action a;
                lock (latest) { a = latest[key]; latest.Remove(key); }
                string error = null;
                AppLog.Debug("task: set " + what);
                try { a(); }
                catch (Exception ex) { error = what + " write failed: " + ex.Message; }
                Finish(delegate { if (error != null) AppLog.Add(error); });
            });
        }
    }
}
