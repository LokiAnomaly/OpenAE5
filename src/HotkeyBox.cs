// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Shows a hotkey; with the keyboard focus, the next key combination replaces it. Backspace or Delete clears it.

using System;
using System.Windows.Controls;
using System.Windows.Input;
using Keys = System.Windows.Forms.Keys;

namespace OpenAE5.Wpf
{
    class HotkeyBox : Button
    {
        Hotkey value;
        public event EventHandler Changed;

        public HotkeyBox()
        {
            Width = 240;
            SetResourceReference(StyleProperty, typeof(Button));
            Click += delegate { Focus(); };
            GotKeyboardFocus += delegate { Show(); };
            LostKeyboardFocus += delegate { Show(); };
        }

        public Hotkey Value { get { return value; } set { this.value = value; Show(); } }

        void Show()
        {
            Content = value.IsNone ? L.T(IsKeyboardFocused ? L.K("auto.press_keys") : L.K("auto.no_key")) : value.ToString();
        }

        void Set(Hotkey k)
        {
            Value = k;
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab || key == Key.Escape) { base.OnPreviewKeyDown(e); return; }   // keep keyboard navigation
            e.Handled = true;
            ModifierKeys m = Keyboard.Modifiers;
            if ((key == Key.Back || key == Key.Delete) && m == ModifierKeys.None) { Set(new Hotkey()); return; }
            uint mods = ((m & ModifierKeys.Control) != 0 ? Hotkey.Control : 0) | ((m & ModifierKeys.Alt) != 0 ? Hotkey.Alt : 0) | ((m & ModifierKeys.Shift) != 0 ? Hotkey.Shift : 0);
            Keys k = (Keys)KeyInterop.VirtualKeyFromKey(key);
            // Left and right modifier keys on their own are not a combination.
            if (k >= Keys.LShiftKey && k <= Keys.RMenu) return;
            if (Hotkey.Acceptable(mods, k)) Set(new Hotkey(mods, k));
        }
    }
}
