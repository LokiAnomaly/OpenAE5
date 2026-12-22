// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// A global hotkey as text ("Ctrl+Alt+F10"), for ui.txt and the settings page.

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace OpenAE5
{
    struct Hotkey
    {
        public const uint Alt = 1, Control = 2, Shift = 4, Win = 8;   // RegisterHotKey's MOD_ values
        public uint Mods;
        public Keys Key;

        public Hotkey(uint mods, Keys key) { Mods = mods; Key = key; }
        public bool IsNone { get { return Key == Keys.None; } }

        // A plain or Shift-only key would be taken away from every other program, so it needs Ctrl, Alt or Win;
        // function keys F1-F24 are allowed alone.
        public static bool Acceptable(uint mods, Keys key)
        {
            switch (key)
            {
                case Keys.None: case Keys.ControlKey: case Keys.ShiftKey: case Keys.Menu: case Keys.LWin: case Keys.RWin: return false;
            }
            return (mods & (Alt | Control | Win)) != 0 || (key >= Keys.F1 && key <= Keys.F24);
        }

        public override string ToString()
        {
            if (IsNone) return "None";
            string s = ((Mods & Control) != 0 ? "Ctrl+" : "") + ((Mods & Alt) != 0 ? "Alt+" : "") + ((Mods & Shift) != 0 ? "Shift+" : "") + ((Mods & Win) != 0 ? "Win+" : "");
            string k = Key >= Keys.D0 && Key <= Keys.D9 ? ((int)(Key - Keys.D0)).ToString() : Key.ToString();
            return s + k;
        }

        public static Hotkey Parse(string text, Hotkey fallback)
        {
            if (text == null) return fallback;
            if (string.Equals(text.Trim(), "None", StringComparison.OrdinalIgnoreCase)) return new Hotkey();
            uint mods = 0;
            Keys key = Keys.None;
            foreach (string raw in text.Split('+'))
            {
                string p = raw.Trim();
                if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase)) mods |= Control;
                else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase)) mods |= Alt;
                else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase)) mods |= Shift;
                else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase)) mods |= Win;
                else if (p.Length == 1 && p[0] >= '0' && p[0] <= '9') key = Keys.D0 + (p[0] - '0');
                else
                {
                    int number;
                    if (int.TryParse(p, out number)) return fallback;
                    try { key = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch (ArgumentException) { return fallback; }
                }
            }
            return Acceptable(mods, key) ? new Hotkey(mods, key) : fallback;
        }
    }
}
