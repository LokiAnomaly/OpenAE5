// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.


// Logging of clicks in the WinForms windows. Kept apart so that AppLog itself knows nothing about them.

using System.Windows.Forms;

namespace OpenAE5
{
    static partial class AppLog
    {
        // Something the user did to a control.
        public static void Action(Control c, string what)
        {
            if (!Debugging || c == null) return;
            string name = string.IsNullOrEmpty(c.AccessibleName) ? c.Text : c.AccessibleName;
            Form form = c.FindForm();
            string where = form is QuickPanel ? " (quick panel)" : form is SettingsForm ? " (settings)" : "";
            Debug("ui" + where + ": " + L.ToEnglish(what) + " \"" + L.ToEnglish(name) + "\"");
        }
    }
}
