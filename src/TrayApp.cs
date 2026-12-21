// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Tray icon: click or Ctrl+Alt+F10 toggles Speakers/Headphones; right-click for the menu.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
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

        public void Dispose()
        {
            foreach (int id in actions.Keys) UnregisterHotKey(Handle, id);
            DestroyHandle();
        }
    }

    class TrayApp : ApplicationContext
    {
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem miSpeakers = new ToolStripMenuItem("Speakers");
        readonly ToolStripMenuItem miHeadphones = new ToolStripMenuItem("Headphones");
        readonly ToolStripMenuItem miDirect = new ToolStripMenuItem("Direct Mode");
        readonly ToolStripMenuItem miScout = new ToolStripMenuItem("Scout Mode");
        readonly ToolStripMenuItem miProfiles = new ToolStripMenuItem("Profiles");
        readonly ToolStripMenuItem miAutostart = new ToolStripMenuItem("Start with Windows");
        readonly Timer startupTimer = new Timer();
        int startupTries;
        bool directOn;
        readonly HotkeyWindow hotkey;
        readonly Icon iconSpeakers, iconHeadphones;
        SettingsForm settings;
        QuickPanel panel;
        bool scoutOn;
        uint outputNow;
        readonly Control marshal = new Control();   // lets other threads (the single-instance wait) call into the UI thread

        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000, VK_F10 = 0x79, VK_F11 = 0x7A;

        public TrayApp()
        {
            IntPtr unused = marshal.Handle;   // forces handle creation on the UI thread
            iconSpeakers = MakeIcon(Color.FromArgb(46, 160, 67), false);
            iconHeadphones = MakeIcon(Color.FromArgb(56, 132, 244), true);

            miSpeakers.Click += delegate { Apply(Card.Speakers); };
            miHeadphones.Click += delegate { Apply(Card.Headphones); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(miSpeakers);
            menu.Items.Add(miHeadphones);
            menu.Items.Add(new ToolStripSeparator());
            miDirect.Click += delegate { ToggleDirect(); };
            miScout.Click += delegate { ToggleScout(); };
            menu.Items.Add(miDirect);
            menu.Items.Add(miScout);
            menu.Items.Add(miProfiles);
            menu.Items.Add(new ToolStripSeparator());
            miAutostart.Click += delegate { ToggleAutostart(); };
            menu.Items.Add(miAutostart);
            menu.Items.Add("Settings...", null, delegate { OpenSettings(); });
            menu.Items.Add("Exit", null, delegate { ExitThread(); });
            menu.Opening += delegate { Refresh(); BuildProfileMenu(); miAutostart.Checked = Autostart.Enabled; };

            menu.Renderer = Theme.MenuRenderer();
            miProfiles.DropDown.Renderer = Theme.MenuRenderer();
            Theme.Changed += OnTheme;
            SystemEvents.UserPreferenceChanged += OnSystemPrefs;

            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Middle) Toggle();
                else if (e.Button == MouseButtons.Left)
                {
                    if (AppSettings.LeftClick == TrayClick.Toggle) Toggle(); else TogglePanel();
                }
            };
            tray.Visible = true;

            hotkey = new HotkeyWindow();
            bool ok1 = hotkey.Register(0x5AE5, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_F10, Toggle);
            bool ok2 = hotkey.Register(0x5AE6, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_F11, ToggleDirect);

            Refresh();
            if (!ok1 || !ok2)
                tray.ShowBalloonTip(3000, "OpenAE5", (ok1 ? "Hotkey Ctrl+Alt+F11 is" : ok2 ? "Hotkey Ctrl+Alt+F10 is" : "Hotkeys Ctrl+Alt+F10 and Ctrl+Alt+F11 are") + " already taken; use the tray menu.", ToolTipIcon.Warning);

            // Apply the startup profile. Right after login the card may not be ready, so retry a few times.
            startupTimer.Interval = 3000;
            startupTimer.Tick += delegate { ApplyStartupProfile(); };
            if (Profiles.StartupProfile != null) ApplyStartupProfile();
        }

        void OnTheme()
        {
            ToolStripRenderer r = Theme.MenuRenderer();
            tray.ContextMenuStrip.Renderer = r;
            miProfiles.DropDown.Renderer = Theme.MenuRenderer();
        }

        // Windows changed its light/dark setting; follow it when the theme is "Follow Windows".
        void OnSystemPrefs(object sender, UserPreferenceChangedEventArgs e)
        {
            try { marshal.BeginInvoke(new Action(Theme.SystemChanged)); } catch (Exception) { }
        }

        void TogglePanel()
        {
            if (panel != null && panel.Visible) { panel.HidePanel(); return; }
            // the click that closes the panel first deactivates it; do not reopen it straight away
            if (panel != null && Environment.TickCount - panel.LastHidden < 300) return;
            if (panel == null || panel.IsDisposed)
                panel = new QuickPanel(Apply, ToggleDirect, ToggleScout, LoadProfile, OpenSettings);
            Refresh();
            panel.Popup(Cursor.Position, outputNow, directOn, scoutOn);
        }

        void ApplyStartupProfile()
        {
            startupTimer.Stop();
            string name = Profiles.StartupProfile;
            if (name == null) return;
            try
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                ReloadSettings();
                Refresh();
                Notify("Profile \"" + name + "\" applied" + Profiles.DescribeFailures(r) + (r.RolledBack ? " (rolled back)" : "") + Profiles.DescribeNote(r));
            }
            catch (ProfileInvalidException ex) { Fail(ex); }   // damaged profile: retrying won't help
            catch (System.IO.FileNotFoundException ex) { Fail(ex); }   // profile was deleted or renamed: retrying won't help either
            catch (Exception ex)
            {
                if (++startupTries < 5) startupTimer.Start();
                else Fail(ex);
            }
        }

        void ReloadSettings()
        {
            if (settings != null && !settings.IsDisposed) settings.Reload();
        }

        void ToggleDirect()
        {
            try { bool now = Card.SetDirectMode(!Card.GetDirectMode()); ReloadSettings(); Refresh(); Notify("Direct Mode " + (now ? "on" : "off")); }
            catch (Exception ex) { Fail(ex); }
        }

        void ToggleScout()
        {
            try
            {
                if (Card.GetDirectMode()) { Notify("Scout Mode is not available in Direct Mode"); return; }
                bool now = Card.SetScoutMode(!Card.GetScoutMode()); ReloadSettings(); Refresh(); Notify("Scout Mode " + (now ? "on" : "off"));
            }
            catch (Exception ex) { Fail(ex); }   // GetDirectMode() above must be inside too: an unhandled COM error here would crash the app
        }

        void ToggleAutostart()
        {
            try { Autostart.Enabled = !Autostart.Enabled; miAutostart.Checked = Autostart.Enabled; }
            catch (Exception ex) { Fail(ex); }
        }

        void LoadProfile(string name)
        {
            try
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                ReloadSettings();
                Refresh();
                Notify("Profile \"" + name + "\" loaded" + Profiles.DescribeFailures(r) + (r.RolledBack ? " (rolled back)" : "") + Profiles.DescribeNote(r));
            }
            catch (Exception ex) { Fail(ex); }
        }

        void BuildProfileMenu()
        {
            miProfiles.DropDownItems.Clear();
            List<string> names = Profiles.Names();
            string startup = Profiles.StartupProfile;
            foreach (string n in names)
            {
                string name = n;
                ToolStripMenuItem it = new ToolStripMenuItem(name + (name == startup ? "  (at start)" : ""));
                it.Click += delegate { LoadProfile(name); };
                miProfiles.DropDownItems.Add(it);
            }
            if (names.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("(none yet - save one in Settings)");
                none.Enabled = false;
                miProfiles.DropDownItems.Add(none);
            }
        }

        void Notify(string text)
        {
            if (panel != null && panel.Visible) panel.SetStatus(text);   // the open panel shows it instead of a balloon
            else tray.ShowBalloonTip(1500, "OpenAE5", text, ToolTipIcon.Info);
        }

        // Called from the thread pool when a second copy of the exe is started.
        public void RequestSettings()
        {
            try { marshal.BeginInvoke(new Action(OpenSettings)); } catch (Exception) { }
        }

        void OpenSettings()
        {
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsForm();
                settings.OutputChanged += Refresh;
            }
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Show();
            settings.Activate();
        }

        void Refresh()
        {
            try
            {
                directOn = Card.GetDirectMode();
                miDirect.Checked = directOn;
                scoutOn = Card.GetScoutMode();
                miScout.Checked = scoutOn;
                miScout.Enabled = !directOn;   // greyed out in Direct Mode
                Show(Card.GetOutput());
            }
            catch (Exception ex) { Fail(ex); }
        }

        void Toggle()
        {
            try { Apply(Card.GetOutput() == Card.Speakers ? Card.Headphones : Card.Speakers); }
            catch (Exception ex) { Fail(ex); }
        }

        void Apply(uint target)
        {
            // The card keeps a separate equalizer (and effect state) per output, so an open settings window must re-read it.
            try { Show(Card.SetOutput(target)); if (settings != null && !settings.IsDisposed) settings.OutputSwitched(); } catch (Exception ex) { Fail(ex); }
        }

        void Show(uint state)
        {
            outputNow = state;
            bool sp = state == Card.Speakers;
            miSpeakers.Checked = sp;
            miHeadphones.Checked = state == Card.Headphones;   // not !sp: an unknown output value claims neither
            tray.Icon = sp ? iconSpeakers : iconHeadphones;
            if (panel != null && panel.Visible) panel.SyncState(outputNow, directOn, scoutOn);
            tray.Text = Card.ModelName + ": " + (sp ? "Speakers" : state == Card.Headphones ? "Headphones" : "unknown output") + (directOn ? " (Direct)" : "");
        }

        void Fail(Exception ex)
        {
            tray.ShowBalloonTip(4000, "OpenAE5 error", ex.Message, ToolTipIcon.Error);
        }

        static Icon MakeIcon(Color c, bool headphones)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Brush b = new SolidBrush(c)) g.FillEllipse(b, 1, 1, 30, 30);
                using (Pen p = new Pen(Color.White, 3f))
                {
                    if (headphones)
                    {
                        g.DrawArc(p, 8, 7, 16, 16, 180, 180);
                        g.FillRectangle(Brushes.White, 6, 15, 4, 9);
                        g.FillRectangle(Brushes.White, 22, 15, 4, 9);
                    }
                    else
                    {
                        g.FillRectangle(Brushes.White, 9, 12, 6, 8);
                        g.FillPolygon(Brushes.White, new Point[] { new Point(15, 12), new Point(22, 7), new Point(22, 25), new Point(15, 20) });
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

        protected override void ExitThreadCore()
        {
            SystemEvents.UserPreferenceChanged -= OnSystemPrefs;
            Theme.Changed -= OnTheme;
            if (panel != null) panel.Dispose();
            if (settings != null && !settings.IsDisposed) settings.Dispose();
            tray.Visible = false;
            tray.Dispose();
            // Icons came from Icon.FromHandle, whose native HICON is not guaranteed to be
            // released by Icon.Dispose alone, so destroy the handle explicitly (harmless
            // no-op if Dispose already did) and then dispose the wrappers.
            if (iconSpeakers != null) { IntPtr h = iconSpeakers.Handle; iconSpeakers.Dispose(); DestroyIcon(h); }
            if (iconHeadphones != null) { IntPtr h = iconHeadphones.Handle; iconHeadphones.Dispose(); DestroyIcon(h); }
            hotkey.Dispose();
            startupTimer.Dispose();
            marshal.Dispose();
            base.ExitThreadCore();
        }
    }
}
