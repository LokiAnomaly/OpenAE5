// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Light / dark / system theme. WinForms has no dark mode of its own, so the few controls that cannot be
// recoloured (tabs, sliders, check boxes, labels when disabled) are small owner-drawn classes in Widgets.cs,
// and Theme.Apply recolours everything else. Choices are stored in %APPDATA%\OpenAE5\ui.txt.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OpenAE5
{
    enum ThemeMode { System, Light, Dark }
    enum TrayClick { Panel, Toggle }

    // Small key=value file for interface choices (kept apart from settings.txt, which Profiles rewrites as a whole).
    static class AppSettings
    {
        static string PathOf()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenAE5"), "ui.txt");
        }

        static Dictionary<string, string> Read()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(PathOf()))
                    foreach (string line in File.ReadAllLines(PathOf()))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
            }
            catch (Exception) { }
            return d;
        }

        static string Get(string key)
        {
            string v;
            return Read().TryGetValue(key, out v) ? v : null;
        }

        static void Put(string key, string value)
        {
            try
            {
                Dictionary<string, string> d = Read();
                d[key] = value;
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf()));
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> kv in d) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(PathOf(), lines.ToArray());
            }
            catch (Exception) { }   // a read-only profile folder must not break the app; the choice just isn't remembered
        }

        public static ThemeMode Mode
        {
            get
            {
                string v = Get("theme");
                if (v == "light") return ThemeMode.Light;
                if (v == "dark") return ThemeMode.Dark;
                return ThemeMode.System;
            }
            set { Put("theme", value == ThemeMode.Light ? "light" : value == ThemeMode.Dark ? "dark" : "system"); }
        }

        public static TrayClick LeftClick
        {
            get { return Get("trayclick") == "toggle" ? TrayClick.Toggle : TrayClick.Panel; }
            set { Put("trayclick", value == TrayClick.Toggle ? "toggle" : "panel"); }
        }
    }

    static class Theme
    {
        public static Color Back, Surface, Field, Border, Text, Muted, Accent, Hover, Press;
        public static readonly Color OnAccent = Color.White;
        public static bool Dark { get; private set; }
        public static event Action Changed;

        static Theme() { Resolve(); }

        public static ThemeMode Mode
        {
            get { return AppSettings.Mode; }
            set { AppSettings.Mode = value; Resolve(); RaiseChanged(); }
        }

        // Called when Windows' own light/dark setting changes: only matters in "System" mode.
        public static void SystemChanged()
        {
            if (AppSettings.Mode != ThemeMode.System) return;
            bool was = Dark;
            Resolve();
            if (was != Dark) RaiseChanged();
        }

        static void RaiseChanged() { Action a = Changed; if (a != null) a(); }

        static bool SystemIsDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch (Exception) { return false; }
        }

        static void Resolve()
        {
            ThemeMode m = AppSettings.Mode;
            Dark = m == ThemeMode.Dark || (m == ThemeMode.System && SystemIsDark());
            if (Dark)
            {
                Back = Color.FromArgb(0x16, 0x1A, 0x26);
                Surface = Color.FromArgb(0x1E, 0x23, 0x33);
                Field = Color.FromArgb(0x29, 0x2F, 0x44);
                Border = Color.FromArgb(0x3A, 0x41, 0x5A);
                Text = Color.FromArgb(0xE6, 0xE9, 0xF2);
                Muted = Color.FromArgb(0x84, 0x8C, 0xA3);
                Accent = Color.FromArgb(0x3B, 0x9B, 0xF0);
                Hover = Color.FromArgb(0x33, 0x3A, 0x54);
                Press = Color.FromArgb(0x3D, 0x45, 0x63);
            }
            else
            {
                Back = Color.FromArgb(0xE9, 0xEB, 0xF2);
                Surface = Color.FromArgb(0xF8, 0xF9, 0xFC);
                Field = Color.White;
                Border = Color.FromArgb(0xC3, 0xC9, 0xD8);
                Text = Color.FromArgb(0x1B, 0x1F, 0x2A);
                Muted = Color.FromArgb(0x7A, 0x80, 0x93);
                Accent = Color.FromArgb(0x1F, 0x78, 0xD6);
                Hover = Color.FromArgb(0xE2, 0xE6, 0xF0);
                Press = Color.FromArgb(0xD2, 0xD8, 0xE6);
            }
        }

        // ---- recolouring ----

        // Recolours a control tree. Panels tagged "page" (tab pages) use the Surface colour, everything else the window colour.
        public static void Apply(Control root)
        {
            Apply(root, root is Form ? Back : root.BackColor);
            if (root is Form) { root.BackColor = Back; root.ForeColor = Text; TitleBar((Form)root); }
            root.Invalidate(true);
        }

        static void Apply(Control c, Color bg)
        {
            string tag = c.Tag as string;
            if (tag == "page") bg = Surface;
            if (tag == "popup") bg = Surface;

            if (c is Button)
            {
                Button b = (Button)c;
                b.UseVisualStyleBackColor = false;
                b.FlatStyle = FlatStyle.Flat;
                b.ForeColor = Text;
                if (tag == "plain")
                {
                    b.FlatAppearance.BorderSize = 0;
                    b.BackColor = bg;
                }
                else if (tag != "seg")   // "seg" buttons are coloured by their owner (selected state)
                {
                    b.FlatAppearance.BorderSize = 1;
                    b.FlatAppearance.BorderColor = Border;
                    b.BackColor = Field;
                }
                b.FlatAppearance.MouseOverBackColor = Hover;
                b.FlatAppearance.MouseDownBackColor = Press;
            }
            else if (c is ComboBox)
            {
                ComboBox cb = (ComboBox)c;
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = Field;
                cb.ForeColor = Text;
                cb.DrawMode = DrawMode.OwnerDrawFixed;
                cb.ItemHeight = 18;
                cb.DrawItem -= DrawComboItem;
                cb.DrawItem += DrawComboItem;
            }
            else if (c is TextBox)
            {
                TextBox tb = (TextBox)c;
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.BackColor = Field;
                tb.ForeColor = Text;
            }
            else if (c is ListBox)
            {
                ListBox lb = (ListBox)c;
                lb.BorderStyle = BorderStyle.FixedSingle;
                lb.BackColor = Field;
                lb.ForeColor = Text;
                ScrollBars(lb);
            }
            else
            {
                c.BackColor = bg;
                c.ForeColor = Text;
                if (c is Panel && ((Panel)c).AutoScroll) ScrollBars(c);
            }

            foreach (Control child in c.Controls) Apply(child, bg);
        }

        static void DrawComboItem(object sender, DrawItemEventArgs e)
        {
            ComboBox cb = (ComboBox)sender;
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            Color bg = sel ? Accent : Field;
            Color fg = !cb.Enabled ? Muted : sel ? OnAccent : Text;
            using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
            Rectangle r = new Rectangle(e.Bounds.X + 3, e.Bounds.Y, e.Bounds.Width - 3, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, cb.Items[e.Index].ToString(), cb.Font, r, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        // ---- native bits: dark scroll bars and dark title bar (Windows 10 1809 and later; ignored elsewhere) ----
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string appName, string idList);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        static void ScrollBars(Control c)
        {
            c.HandleCreated -= OnScrollHandle;
            c.HandleCreated += OnScrollHandle;
            if (c.IsHandleCreated) SetScrollTheme(c);
        }

        static void OnScrollHandle(object sender, EventArgs e) { SetScrollTheme((Control)sender); }

        static void SetScrollTheme(Control c)
        {
            try { SetWindowTheme(c.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null); }
            catch (Exception) { }
        }

        public static void TitleBar(Form f)
        {
            f.HandleCreated -= OnFormHandle;
            f.HandleCreated += OnFormHandle;
            if (f.IsHandleCreated) SetTitleBar(f, true);
        }

        static void OnFormHandle(object sender, EventArgs e) { SetTitleBar((Form)sender, false); }

        static void SetTitleBar(Form f, bool redraw)
        {
            try
            {
                int on = Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0)   // DWMWA_USE_IMMERSIVE_DARK_MODE (19 before build 18985)
                    DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                if (redraw && f.Visible)   // make the already visible caption repaint now
                {
                    SendMessage(f.Handle, 0x86, IntPtr.Zero, IntPtr.Zero);        // WM_NCACTIVATE off
                    SendMessage(f.Handle, 0x86, (IntPtr)1, IntPtr.Zero);          // and on again
                }
            }
            catch (Exception) { }
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            GraphicsPath p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---- tray / context menu look ----
        public static ToolStripRenderer MenuRenderer() { return new ThemedMenuRenderer(); }
    }

    class ThemedMenuColors : ProfessionalColorTable
    {
        public ThemedMenuColors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Hover; } }
        public override Color MenuItemSelected { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientMiddle { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Hover; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Surface; } }
        public override Color CheckBackground { get { return Theme.Accent; } }
        public override Color CheckSelectedBackground { get { return Theme.Accent; } }
        public override Color CheckPressedBackground { get { return Theme.Accent; } }
    }

    class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemedMenuRenderer() : base(new ThemedMenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = e.ImageRectangle;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.RoundRect(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), 3))
            using (SolidBrush b = new SolidBrush(Theme.Accent))
                g.FillPath(b, p);
            using (Pen pen = new Pen(Theme.OnAccent, 2f))
            {
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                g.DrawLines(pen, new PointF[] { new PointF(cx - 4, cy), new PointF(cx - 1, cy + 3), new PointF(cx + 4, cy - 3) });
            }
        }
    }
}
