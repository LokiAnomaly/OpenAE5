// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Follows the card's outputs while the app runs, so that enabling or disabling one in Windows takes effect
// without a restart. Looks every two seconds, like the program watcher in AutoEngine.

using System;
using System.Windows.Forms;

namespace OpenAE5
{
    class EndpointWatcher : IDisposable
    {
        readonly Timer timer = new Timer();
        readonly EndpointState state;
        readonly Action<Msg> notify;

        // UI thread.
        public EndpointWatcher(EndpointState state, Action<Msg> notify)
        {
            this.state = state;
            this.notify = notify;
            timer.Interval = 2000;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        void Tick()
        {
            if (Session.Busy) return;
            string id;
            Card.CardStatus status;
            try { id = Card.FindEndpoint(out status); }
            catch (Exception ex) { AppLog.Debug("looking for the card's outputs: " + ex.Message); return; }

            bool wasLost = state.Lost;
            bool move = state.Update(id, status);
            if (state.Lost && !wasLost) AppLog.Add("No active output of the card was found");
            if (!move) return;

            Session.Run(L.M("task.outputs"), delegate
            {
                Card.Rebind(id, status == Card.CardStatus.DigitalOnly);
                return L.M(status == Card.CardStatus.DigitalOnly ? L.K("msg.digital_only") : L.K("msg.outputs_changed"));
            }, delegate(bool ok, Msg message)
            {
                Session.FollowUp();   // the driver can take a moment to settle on the new output
                notify(message);
            });
        }

        public void Dispose() { timer.Dispose(); }
    }
}
