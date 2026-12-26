// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.


// Global hotkeys. Shared by the classic app and the WPF app.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenAE5
{
    // Message-only window that receives the global hotkey.
    class HotkeyWindow : NativeWindow, IDisposable
    {
        const int WM_HOTKEY = 0x0312;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        readonly Dictionary<int, Action> actions = new Dictionary<int, Action>();

        public HotkeyWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Parent = (IntPtr)(-3); // HWND_MESSAGE
            CreateHandle(cp);
        }

        // Returns false if another program already owns the key combination.
        public bool Register(int id, uint mods, uint vk, Action action)
        {
            actions[id] = action;
            return RegisterHotKey(Handle, id, mods, vk);
        }

        protected override void WndProc(ref Message m)
        {
            Action a;
            if (m.Msg == WM_HOTKEY && actions.TryGetValue(m.WParam.ToInt32(), out a)) a();
            base.WndProc(ref m);
        }

        public void Unregister()
        {
            foreach (int id in actions.Keys) UnregisterHotKey(Handle, id);
            actions.Clear();
        }

        public void Dispose()
        {
            Unregister();
            DestroyHandle();
        }
    }

    // The global hotkeys, as the settings page sees them.
    static class GlobalKeys
    {
        static HotkeyWindow window;
        static Action output, direct;

        public static void Start(HotkeyWindow w, Action toggleOutput, Action toggleDirect) { window = w; output = toggleOutput; direct = toggleDirect; }
        public static void Stop() { window = null; }

        public static void Suspend() { if (window != null) window.Unregister(); }

        // Registers the keys from ui.txt again and returns the ones another program already owns.
        public static List<string> Apply()
        {
            List<string> taken = new List<string>();
            if (window == null) return taken;
            window.Unregister();
            Register(0x5AE5, AppSettings.OutputKey, output, taken);
            Register(0x5AE6, AppSettings.DirectKey, direct, taken);
            return taken;
        }

        static void Register(int id, Hotkey key, Action action, List<string> taken)
        {
            const uint MOD_NOREPEAT = 0x4000;
            if (key.IsNone) return;
            string text = key.ToString();
            Action pressed = delegate { AppLog.Debug("hotkey " + text); action(); };
            if (!window.Register(id, key.Mods | MOD_NOREPEAT, (uint)key.Key, pressed)) taken.Add(text);
            else AppLog.Debug("hotkey registered: " + text);
        }
    }
}
