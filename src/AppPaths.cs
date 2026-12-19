// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The one place that knows where OpenAE5 keeps its per-user files: %APPDATA%\OpenAE5.
// Previously this root was recomputed in Card, Profiles and Theme.AppSettings.

using System;
using System.IO;

namespace OpenAE5
{
    static class AppPaths
    {
        public static string Root()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenAE5");
        }

        public static string FileInRoot(string name) { return Path.Combine(Root(), name); }
        public static string ProfilesDir() { return Path.Combine(Root(), "profiles"); }
    }
}
