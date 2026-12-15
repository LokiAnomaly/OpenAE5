// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Tray icon: click or Ctrl+Alt+F10 toggles Speakers/Headphones; right-click for the menu.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenAE5
{
    // Message-only window that receives the global hotkey.
    class HotkeyWindow : NativeWindow, IDisposable
    {
        const int WM_HOTKEY = 0x0312;
        const int HotkeyId = 0x5AE5;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public event Action Pressed;
        public bool Registered;

        public HotkeyWindow(uint mods, uint vk)
        {
            CreateParams cp = new CreateParams();
            cp.Parent = (IntPtr)(-3); // HWND_MESSAGE
            CreateHandle(cp);
            Registered = RegisterHotKey(Handle, HotkeyId, mods, vk);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId && Pressed != null) Pressed();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterHotKey(Handle, HotkeyId);
            DestroyHandle();
        }
    }

    class TrayApp : ApplicationContext
    {
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem miSpeakers = new ToolStripMenuItem("Speakers");
        readonly ToolStripMenuItem miHeadphones = new ToolStripMenuItem("Headphones");
        readonly HotkeyWindow hotkey;
        readonly Icon iconSpeakers, iconHeadphones;
        SettingsForm settings;

        const uint MOD_ALT = 1, MOD_CONTROL = 2, VK_F10 = 0x79;

        public TrayApp()
        {
            iconSpeakers = MakeIcon(Color.FromArgb(46, 160, 67), false);
            iconHeadphones = MakeIcon(Color.FromArgb(56, 132, 244), true);

            miSpeakers.Click += delegate { Apply(Card.Speakers); };
            miHeadphones.Click += delegate { Apply(Card.Headphones); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(miSpeakers);
            menu.Items.Add(miHeadphones);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Settings...", null, delegate { OpenSettings(); });
            menu.Items.Add("Exit", null, delegate { ExitThread(); });
            menu.Opening += delegate { Refresh(); };

            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(); };
            tray.Visible = true;

            hotkey = new HotkeyWindow(MOD_CONTROL | MOD_ALT, VK_F10);
            hotkey.Pressed += Toggle;

            Refresh();
            if (!hotkey.Registered)
                tray.ShowBalloonTip(3000, "OpenAE5", "Hotkey Ctrl+Alt+F10 is already taken; use the tray icon.", ToolTipIcon.Warning);
        }

        void OpenSettings()
        {
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsForm();
                settings.OutputChanged += Refresh;
            }
            settings.Show();
            settings.Activate();
        }

        void Refresh()
        {
            try { Show(Card.GetOutput()); } catch (Exception ex) { Fail(ex); }
        }

        void Toggle()
        {
            try { Apply(Card.GetOutput() == Card.Speakers ? Card.Headphones : Card.Speakers); }
            catch (Exception ex) { Fail(ex); }
        }

        void Apply(uint target)
        {
            try { Show(Card.SetOutput(target)); } catch (Exception ex) { Fail(ex); }
        }

        void Show(uint state)
        {
            bool sp = state == Card.Speakers;
            miSpeakers.Checked = sp;
            miHeadphones.Checked = !sp;
            tray.Icon = sp ? iconSpeakers : iconHeadphones;
            tray.Text = "AE-5: " + (sp ? "Speakers" : "Headphones");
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

        protected override void ExitThreadCore()
        {
            tray.Visible = false;
            tray.Dispose();
            hotkey.Dispose();
            base.ExitThreadCore();
        }
    }
}
