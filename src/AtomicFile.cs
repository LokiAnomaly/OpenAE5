// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Atomic file replacement: write to a unique temporary file in the same directory, then move it over
// the destination. A crash or power loss mid-write therefore leaves either the old file or the new
// one, never a truncated half-written one. Used for every state file the app must not corrupt:
// profiles, the Direct Mode restore state and the startup-profile setting.

using System.Collections.Generic;
using System.IO;

namespace OpenAE5
{
    internal static class AtomicFile
    {
        public static void WriteAllLines(string path, IEnumerable<string> lines)
        {
            List<string> copy = new List<string>();
            if (lines != null) copy.AddRange(lines);
            WriteWithTemp(path, delegate(string tmp) { File.WriteAllLines(tmp, copy.ToArray()); });
        }

        public static void WriteAllText(string path, string text)
        {
            WriteWithTemp(path, delegate(string tmp) { File.WriteAllText(tmp, text); });
        }

        static void WriteWithTemp(string path, System.Action<string> writeTmp)
        {
            string dir = Path.GetDirectoryName(path);
            if (dir != null && dir.Length > 0) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp." + System.Guid.NewGuid().ToString("N");
            try
            {
                writeTmp(tmp);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (System.Exception) { }
            }
        }
    }
}
