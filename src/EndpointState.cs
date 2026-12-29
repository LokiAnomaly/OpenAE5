// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Decides when the connection to the card has to move, from what successive looks at its outputs found.
// No card, timer or window here, so the tests can drive it.

namespace OpenAE5
{
    class EndpointState
    {
        string boundId, seenId;
        Card.CardStatus boundStatus, seenStatus;

        public bool Lost { get; private set; }   // no usable output at the moment

        public EndpointState(string id, Card.CardStatus status)
        {
            boundId = seenId = id;
            boundStatus = seenStatus = status;
        }

        // One look: the endpoint the card would be opened on now (null: none) and why.
        // True when the connection must be opened again.
        public bool Update(string id, Card.CardStatus status)
        {
            // Windows enables and disables outputs one at a time, so act only on what two looks in a row agree on.
            bool steady = id == seenId && status == seenStatus;
            seenId = id;
            seenStatus = status;
            if (!steady) return false;
            if (id == null) { Lost = true; return false; }
            // After a loss the old connection may be dead, even when the same output comes back.
            if (!Lost && id == boundId && status == boundStatus) return false;
            boundId = id;
            boundStatus = status;
            Lost = false;
            return true;
        }
    }
}
