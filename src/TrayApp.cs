// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Tray icon: click or a hotkey toggles Speakers/Headphones; right-click for the menu.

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

    class TrayApp : ApplicationContext
    {
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem miSpeakers = new ToolStripMenuItem();
        readonly ToolStripMenuItem miHeadphones = new ToolStripMenuItem();
        readonly ToolStripMenuItem miDirect = new ToolStripMenuItem();
        readonly ToolStripMenuItem miScout = new ToolStripMenuItem();
        readonly ToolStripMenuItem miProfiles = new ToolStripMenuItem();
        readonly ToolStripMenuItem miAutostart = new ToolStripMenuItem();
        readonly ToolStripMenuItem miSettings = new ToolStripMenuItem();
        readonly ToolStripMenuItem miExit = new ToolStripMenuItem();
        readonly Timer startupTimer = new Timer();
        int startupTries;
        readonly HotkeyWindow hotkey;
        readonly Icon iconSpeakers, iconHeadphones;
        SettingsForm settings;
        QuickPanel panel;
        AutoEngine automation;
        readonly Control marshal = new Control();   // lets other threads call into the UI thread

        public TrayApp()
        {
            IntPtr unused = marshal.Handle;   // forces handle creation on the UI thread
            AppLog.Marshal = marshal;
            Session.Start(marshal);
            AppLog.Add("OpenAE5 " + Application.ProductVersion);   // first line of every run, handy in bug reports
            HardwareInfo hw = Hardware.Detect(Card.ModelName);
            AppLog.Add("Detected hardware: " + hw.Name + " (" + hw.Details + ")");
            if (AppLog.Debugging) LogSettings();
            iconSpeakers = MakeIcon(Color.FromArgb(46, 160, 67), false);
            iconHeadphones = MakeIcon(Color.FromArgb(56, 132, 244), true);
            tray.Icon = iconSpeakers;
            tray.Text = Card.ModelName;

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
            miSettings.Click += delegate { OpenSettings(); };
            miExit.Click += delegate { ExitThread(); };
            menu.Items.Add(miSettings);
            menu.Items.Add(miExit);
            NameMenu();
            L.Changed += OnLanguage;
            menu.Opening += delegate { Session.Refresh(); BuildProfileMenu(); miAutostart.Checked = Autostart.Enabled; };

            tray.ContextMenuStrip = menu;
            ToolStripItemClickedEventHandler logMenu = delegate(object s, ToolStripItemClickedEventArgs e) { AppLog.Debug("tray menu: " + L.ToEnglish(e.ClickedItem.Text)); };
            menu.ItemClicked += logMenu;
            miProfiles.DropDown.ItemClicked += logMenu;
            StyleMenus();
            Theme.Changed += OnTheme;
            SystemEvents.UserPreferenceChanged += OnSystemPrefs;
            Session.StateChanged += ShowState;

            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                AppLog.Debug("tray icon: " + e.Button + " click");
                if (e.Button == MouseButtons.Middle) Toggle();
                else if (e.Button == MouseButtons.Left)
                {
                    if (AppSettings.LeftClick == TrayClick.Toggle) Toggle(); else TogglePanel();
                }
            };
            tray.Visible = true;

            hotkey = new HotkeyWindow();
            GlobalKeys.Start(hotkey, Toggle, ToggleDirect);
            List<string> taken = GlobalKeys.Apply();
            if (taken.Count > 0)
            {
                Msg text = L.M("tray.hotkey_taken", string.Join(", ", taken.ToArray()));
                AppLog.Add(text.English);
                tray.ShowBalloonTip(3000, "OpenAE5", text.Text, ToolTipIcon.Warning);
            }

            Session.Refresh();
            // Apply the startup profile. Right after login the card may not be ready, so retry a few times.
            startupTimer.Interval = 3000;
            startupTimer.Tick += delegate { ApplyStartupProfile(); };
            if (Profiles.StartupProfile != null) ApplyStartupProfile();
            automation = new AutoEngine(Notify);
        }

        static void LogSettings()
        {
            AutoRules rules = AutoEngine.Rules;
            AppLog.Debug("settings: theme " + Theme.Mode + ", tray click " + AppSettings.LeftClick
                + ", hotkeys " + AppSettings.OutputKey + " / " + AppSettings.DirectKey
                + ", startup profile " + (Profiles.StartupProfile ?? "none")
                + ", automation rules " + string.Join("; ", rules.ToLines().ToArray()));
        }

        void StyleMenus()
        {
            Theme.StyleMenu(tray.ContextMenuStrip);
            Theme.StyleMenu(miProfiles.DropDown);
        }

        void OnTheme() { StyleMenus(); }

        void NameMenu()
        {
            miSpeakers.Text = L.T("common.speakers");
            miHeadphones.Text = L.T("common.headphones");
            miDirect.Text = L.T("common.direct_mode");
            miScout.Text = L.T("common.scout_mode");
            miProfiles.Text = L.T("common.profiles");
            miAutostart.Text = L.T("tray.autostart");
            miSettings.Text = L.T("common.settings_button");
            miExit.Text = L.T("tray.exit");
        }

        // The menu is renamed in place; the windows are built again, the settings window where it was.
        void OnLanguage()
        {
            NameMenu();
            if (panel != null) { panel.Dispose(); panel = null; }
            if (Session.Last != null) ShowState(Session.Last);
            if (settings == null || settings.IsDisposed) return;
            bool visible = settings.Visible;
            int page = settings.Page;
            Point where = settings.Location;
            settings.Dispose();
            settings = null;
            if (!visible) return;
            OpenSettings();
            settings.Location = where;
            settings.Page = page;
        }

        // Windows changed its light/dark, accent or contrast setting.
        void OnSystemPrefs(object sender, UserPreferenceChangedEventArgs e)
        {
            try { marshal.BeginInvoke(new Action(Theme.SystemChanged)); } catch (Exception) { }
        }

        void TogglePanel()
        {
            AppLog.Debug(panel != null && panel.Visible ? "quick panel closed" : "quick panel opened");
            if (panel != null && panel.Visible) { panel.HidePanel(); return; }
            // the click that closes the panel first deactivates it; do not reopen it straight away
            if (panel != null && Environment.TickCount - panel.LastHidden < 300) return;
            if (panel == null || panel.IsDisposed)
                panel = new QuickPanel(Apply, ToggleDirect, ToggleScout, LoadProfile, OpenSettings);
            CardState s = Session.Last;
            bool ok = s != null && s.Ok;
            panel.Popup(Cursor.Position, ok ? s.Output : uint.MaxValue, ok && s.Direct, ok && s.Scout);
            Session.Refresh();
        }

        void ApplyStartupProfile()
        {
            startupTimer.Stop();
            string name = Profiles.StartupProfile;
            if (name == null) return;
            bool retry = false;
            Session.Run(L.M("task.startup"), delegate
            {
                try
                {
                    Profiles.LoadResult r = Profiles.LoadDetailed(name);
                    return L.M("msg.profile_applied", name) + Profiles.Describe(r);
                }
                catch (ProfileInvalidException) { throw; }               // damaged profile: retrying won't help
                catch (System.IO.FileNotFoundException) { throw; }       // deleted or renamed: retrying won't help either
                catch (Exception) { retry = true; throw; }
            }, delegate(bool ok, Msg message)
            {
                if (!ok && retry && ++startupTries < 5) startupTimer.Start();
                else Notify(message);
            });
        }

        // Runs a card operation started from the tray, the quick panel or a hotkey, and reports the result.
        void Do(Msg what, Func<Msg> op)
        {
            Session.Run(what, op, delegate(bool ok, Msg message)
            {
                if (ok) Notify(message);
                else
                {
                    if (panel != null && panel.Visible) panel.SetStatus(message.Text);
                    tray.ShowBalloonTip(4000, L.T("tray.error_title"), message.Text, ToolTipIcon.Error);
                }
            });
        }

        void Toggle()
        {
            Do(L.M("task.output"), delegate { return Switch(Card.GetOutput() == Card.Speakers ? Card.Headphones : Card.Speakers); });
        }

        void Apply(uint target) { Do(L.M("task.output"), delegate { return Switch(target); }); }

        static Msg Switch(uint target) { return L.M(Card.SetOutput(target) == Card.Speakers ? L.K("msg.output_speakers") : L.K("msg.output_headphones")); }

        void ToggleDirect()
        {
            Do(L.M("common.direct_mode"), delegate { return L.M(Card.SetDirectMode(!Card.GetDirectMode()) ? L.K("msg.direct_on") : L.K("msg.direct_off")); });
        }

        void ToggleScout()
        {
            Do(L.M("common.scout_mode"), delegate
            {
                if (Card.GetDirectMode()) return L.M("msg.scout_in_direct");
                return L.M(Card.SetScoutMode(!Card.GetScoutMode()) ? L.K("msg.scout_on") : L.K("msg.scout_off"));
            });
        }

        void ToggleAutostart()
        {
            try { Autostart.Enabled = !Autostart.Enabled; miAutostart.Checked = Autostart.Enabled; }
            catch (Exception ex) { tray.ShowBalloonTip(4000, L.T("tray.error_title"), ex.Message, ToolTipIcon.Error); }
        }

        void LoadProfile(string name)
        {
            Do(L.M("task.load"), delegate
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                return L.M("msg.profile_loaded", name) + Profiles.Describe(r);
            });
        }

        void BuildProfileMenu()
        {
            miProfiles.DropDownItems.Clear();
            List<string> names = Profiles.Names();
            string startup = Profiles.StartupProfile;
            foreach (string n in names)
            {
                string name = n;
                ToolStripMenuItem it = new ToolStripMenuItem(name == startup ? L.F("tray.at_start", name) : name);
                it.Click += delegate { LoadProfile(name); };
                miProfiles.DropDownItems.Add(it);
            }
            if (names.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem(L.T("tray.profiles_none"));
                none.Enabled = false;
                miProfiles.DropDownItems.Add(none);
            }
        }

        void Notify(Msg text)
        {
            if (panel != null && panel.Visible) panel.SetStatus(text.Text);   // the open panel shows it instead of a balloon
            else tray.ShowBalloonTip(1500, "OpenAE5", text.Text, ToolTipIcon.Info);
        }

        // Called from the thread pool when a second copy of the exe is started.
        public void RequestSettings()
        {
            try { marshal.BeginInvoke(new Action(OpenSettings)); } catch (Exception) { }
        }

        void OpenSettings()
        {
            AppLog.Debug("settings window opened");
            if (settings == null || settings.IsDisposed) settings = new SettingsForm();
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Show();
            settings.Activate();
        }

        void ShowState(CardState s)
        {
            if (!s.Ok) return;
            miDirect.Checked = s.Direct;
            miScout.Checked = s.Scout;
            miScout.Enabled = !s.Direct;   // greyed out in Direct Mode
            bool sp = s.Output == Card.Speakers;
            miSpeakers.Checked = sp;
            miHeadphones.Checked = s.Output == Card.Headphones;   // not !sp: an unknown output value claims neither
            tray.Icon = sp ? iconSpeakers : iconHeadphones;
            if (panel != null && panel.Visible) panel.SyncState(s.Output, s.Direct, s.Scout);
            string now = Card.ModelName + ": " + L.T(sp ? L.K("common.speakers") : s.Output == Card.Headphones ? L.K("common.headphones") : L.K("tray.unknown_output")) + (s.Direct ? " " + L.T("tray.direct_suffix") : "");
            tray.Text = now.Length > 63 ? now.Substring(0, 63) : now;   // the most a notification icon accepts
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
            Session.StateChanged -= ShowState;
            L.Changed -= OnLanguage;
            AppLog.Debug("exiting");
            GlobalKeys.Stop();
            if (panel != null) panel.Dispose();
            if (settings != null && !settings.IsDisposed) settings.Dispose();
            if (automation != null) { automation.RestoreNow(); automation.Dispose(); }   // after the windows: it logs from the card thread
            AppLog.Marshal = null;
            Session.Stop();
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
