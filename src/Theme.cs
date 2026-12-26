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
using System.Drawing.Text;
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
        static string PathOf() { return AppPaths.FileInRoot("ui.txt"); }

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

        internal static string Get(string key)
        {
            string v;
            return Read().TryGetValue(key, out v) ? v : null;
        }

        internal static void Put(string key, string value)
        {
            try
            {
                Dictionary<string, string> d = Read();
                d[key] = value;
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> kv in d) lines.Add(kv.Key + "=" + kv.Value);
                AtomicFile.WriteAllLines(PathOf(), lines);   // atomic, like the other state files: a crash mid-write keeps the old ui.txt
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

        // "dpi=off" in ui.txt turns DPI awareness off again (blurry but the old fixed layout), in case a display setup misbehaves.
        // A language code, or "" to follow the Windows display language.
        public static string Language { get { return Get("language") ?? ""; } set { Put("language", value); } }

        public static bool DpiAware { get { return Get("dpi") != "off"; } }

        public static Hotkey OutputKey
        {
            get { return Hotkey.Parse(Get("hk.output"), new Hotkey(Hotkey.Control | Hotkey.Alt, Keys.F10)); }
            set { Put("hk.output", value.ToString()); }
        }

        public static Hotkey DirectKey
        {
            get { return Hotkey.Parse(Get("hk.direct"), new Hotkey(Hotkey.Control | Hotkey.Alt, Keys.F11)); }
            set { Put("hk.direct", value.ToString()); }
        }

        public static TrayClick LeftClick
        {
            get { return Get("trayclick") == "toggle" ? TrayClick.Toggle : TrayClick.Panel; }
            set { Put("trayclick", value == TrayClick.Toggle ? "toggle" : "panel"); }
        }
    }

    static class Theme
    {
        // Back = window, Surface = card, Field = input fill, Border = input outline, CardEdge = card outline,
        // Strong = switch/radio outline, Track = slider rail, Thumb = slider thumb, Nav* = navigation item fills.
        public static Color Back, Surface, Field, Border, CardEdge, Separator, Text, Muted, Accent, OnAccent, Hover, Press;
        // Colour for the inside of a checked indicator (toggle knob, radio dot, check tick) on an
        // accent fill. In dark themes the accent fill is the lightened palette shade, so Windows
        // draws these black even when the accent's luma would pick white (a red accent). Button
        // text keeps the luma-based OnAccent.
        public static Color OnAccentIndicator { get { return Dark && !HighContrast ? Color.Black : OnAccent; } }
        public static Color Strong, Track, Thumb, NavSel, NavHover;
        public static bool Dark { get; private set; }

        // Windows 11 (build 22000 and up) gets Mica on the title bar and the newer shapes; Windows 10 gets the flat fallback.
        public static bool Win11 { get { return NativeMethods.OsBuild() >= 22000; } }
        public static event Action Changed;
        public const float BodyPt = 10.5f;   // Windows 11 body text is 14 effective pixels
        public static bool HighContrast { get; private set; }
        // Descriptions. In a contrast theme GrayText means "disabled", so they use the normal text colour there.
        public static Color Secondary { get { return HighContrast ? Text : Muted; } }

        static Theme() { Resolve(); }

        public static ThemeMode Mode
        {
            get { return AppSettings.Mode; }
            set { AppSettings.Mode = value; Resolve(); RaiseChanged(); }
        }

        // Called when a Windows setting changes: light/dark (in "System" mode) or the accent colour (always).
        public static void SystemChanged()
        {
            bool was = Dark, contrast = HighContrast;
            int accent = Accent.ToArgb(), back = Back.ToArgb(), text = Text.ToArgb();
            Resolve();
            if (was != Dark || contrast != HighContrast || accent != Accent.ToArgb() || back != Back.ToArgb() || text != Text.ToArgb()) RaiseChanged();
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
            // Neutrals follow the Windows 11 Settings app; the accent is read from the user's Windows setting.
            if (Dark)
            {
                Back = Color.FromArgb(0x20, 0x20, 0x20);
                Surface = Color.FromArgb(0x2B, 0x2B, 0x2B);
                Field = Color.FromArgb(0x32, 0x32, 0x32);
                Border = Color.FromArgb(0x4D, 0x4D, 0x4D);
                CardEdge = Color.FromArgb(0x38, 0x38, 0x38);
                Separator = Back;   // row separators are cut in with the page background, not a brighter grey line
                Text = Color.FromArgb(0xFF, 0xFF, 0xFF);
                Muted = Color.FromArgb(0xAE, 0xAE, 0xAE);
                Hover = Color.FromArgb(0x38, 0x38, 0x38);
                Press = Color.FromArgb(0x2F, 0x2F, 0x2F);
                Strong = Color.FromArgb(0xCF, 0xCF, 0xCF);
                Track = Color.FromArgb(0x6B, 0x6B, 0x6B);
                Thumb = Color.FromArgb(0x45, 0x45, 0x45);
                NavSel = Color.FromArgb(0x2E, 0x2E, 0x2E);
                NavHover = Color.FromArgb(0x28, 0x28, 0x28);
            }
            else
            {
                Back = Color.FromArgb(0xF3, 0xF3, 0xF3);
                Surface = Color.FromArgb(0xFB, 0xFB, 0xFB);
                Field = Color.FromArgb(0xFD, 0xFD, 0xFD);
                Border = Color.FromArgb(0xC9, 0xC9, 0xC9);
                CardEdge = Color.FromArgb(0xE5, 0xE5, 0xE5);
                Separator = Back;   // row separators are cut in with the page background, not a brighter grey line
                Text = Color.FromArgb(0x1A, 0x1A, 0x1A);
                Muted = Color.FromArgb(0x60, 0x60, 0x60);
                Hover = Color.FromArgb(0xF0, 0xF0, 0xF0);
                Press = Color.FromArgb(0xE6, 0xE6, 0xE6);
                Strong = Color.FromArgb(0x5C, 0x5C, 0x5C);
                Track = Color.FromArgb(0xB8, 0xB8, 0xB8);
                Thumb = Color.FromArgb(0xFF, 0xFF, 0xFF);
                NavSel = Color.FromArgb(0xE8, 0xE8, 0xE8);
                NavHover = Color.FromArgb(0xEC, 0xEC, 0xEC);
            }
            Accent = ReadAccent(Dark);
            OnAccent = Luma(Accent) > 0.6 ? Color.Black : Color.White;

            // A Windows contrast theme overrides everything, including the app's own light/dark choice.
            HighContrast = SystemInformation.HighContrast;
            if (HighContrast)
            {
                Dark = Luma(SystemColors.Window) < 0.5;
                Back = Surface = Field = Thumb = NavSel = NavHover = Press = SystemColors.Window;
                Text = Strong = Track = Border = CardEdge = Separator = SystemColors.WindowText;
                Muted = SystemColors.GrayText;
                Hover = SystemColors.Control;
                Accent = SystemColors.Highlight;
                OnAccent = SystemColors.HighlightText;
            }
        }

        // The Windows 11 keyboard focus visual: a solid 2 px ring in the text colour.
        public static void FocusRing(Graphics g, RectangleF r, float radius)
        {
            SmoothingMode was = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(HighContrast ? Text : Dark ? Color.White : Color.FromArgb(0xE4, 0, 0, 0), 2f * Scale))
                g.DrawPath(pen, p);
            g.SmoothingMode = was;
        }

        static double Luma(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0; }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // The user's Windows accent colour. Windows keeps a palette of seven shades of it
        // (HKCU\...\Explorer\Accent\AccentPalette: 4 bytes R,G,B,0 each: Light3, Light2, Light1, base, Dark1, Dark2, Dark3).
        // Windows 11 draws accent fills with Light2 on dark and Dark1 on light backgrounds; we do the same.
        // Falls back to the DWM accent (with our own shade), then to the default Windows blue.
        static Color ReadAccent(bool dark)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    byte[] pal = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (pal != null && pal.Length >= 28)
                    {
                        int i = (dark ? 1 : 4) * 4;
                        return Color.FromArgb(pal[i], pal[i + 1], pal[i + 2]);
                    }
                }
            }
            catch (Exception) { }
            Color baseColor;
            if (TryDwmColor("AccentColor", true, out baseColor) || TryDwmColor("ColorizationColor", false, out baseColor))
                return dark ? Mix(baseColor, Color.White, 0.35) : Mix(baseColor, Color.Black, 0.2);
            return dark ? Color.FromArgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(0x00, 0x67, 0xC0);   // Windows default blue
        }

        // AccentColor is stored as ABGR, ColorizationColor as ARGB.
        static bool TryDwmColor(string name, bool abgr, out Color c)
        {
            c = Color.Empty;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue(name);
                    if (!(v is int)) return false;
                    uint u = unchecked((uint)(int)v);
                    c = abgr ? Color.FromArgb((int)(u & 0xFF), (int)((u >> 8) & 0xFF), (int)((u >> 16) & 0xFF))
                             : Color.FromArgb((int)((u >> 16) & 0xFF), (int)((u >> 8) & 0xFF), (int)(u & 0xFF));
                    return true;
                }
            }
            catch (Exception) { return false; }
        }

        // ---- fonts and scale ----
        // Segoe UI Variable is the Windows 11 text font; Windows 10 has Segoe UI. Icons come from Segoe Fluent Icons
        // (Windows 11) or Segoe MDL2 Assets (Windows 10); with neither installed the navigation simply has no icons.
        static HashSet<string> fonts;
        static bool Has(string family)
        {
            if (fonts == null)
            {
                HashSet<string> h = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { using (InstalledFontCollection c = new InstalledFontCollection()) foreach (FontFamily f in c.Families) h.Add(f.Name); }
                catch (Exception) { }
                fonts = h;
            }
            return fonts.Contains(family);
        }

        public static string UiFamily { get { return Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI"; } }
        public static Font UiFont(float pt) { return new Font(UiFamily, pt, FontStyle.Regular); }
        public static Font TitleFont(float pt)
        {
            if (Has("Segoe UI Semibold")) return new Font("Segoe UI Semibold", pt, FontStyle.Regular);
            return new Font(UiFamily, pt, FontStyle.Bold);
        }
        public static Font IconFont(float pt)
        {
            if (Has("Segoe Fluent Icons")) return new Font("Segoe Fluent Icons", pt, FontStyle.Regular);
            if (Has("Segoe MDL2 Assets")) return new Font("Segoe MDL2 Assets", pt, FontStyle.Regular);
            return null;
        }

        // Pixels at the current display scale, for the controls that draw themselves.
        // The app is only system DPI aware and gets no DPI-changed event, so the scale is cached for at most a second:
        // long enough that a paint storm does not pay a GetDC per call, short enough that a
        // monitor / DPI change is picked up within a second instead of never.
        static float pxScale = 1f;
        static int pxScaleTick;
        // The display scale as a factor (1.0 at 96 dpi, 1.25 at 125%...). Needs the process to be DPI-aware to be anything but 1.
        public static float Scale { get { Px(0); return pxScale; } }

        public static int Px(int v)
        {
            int now = Environment.TickCount;
            if (now - pxScaleTick > 1000)
            {
                pxScaleTick = now;
                try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) pxScale = g.DpiX / 96f; }
                catch (Exception) { pxScale = 1f; }
                if (pxScale < 1f) pxScale = 1f;
            }
            return (int)Math.Round(v * pxScale);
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
            if (tag == "page") bg = Back;
            if (tag == "card" || tag == "popup") bg = Surface;

            ScrollFrame frame = c as ScrollFrame;
            if (frame != null) { frame.Restyle(bg); return; }
            InputFrame input = c as InputFrame;
            if (input != null) { input.Restyle(bg); return; }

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
                if (tag == "accent")   // the one primary button of a page
                {
                    b.FlatAppearance.BorderSize = 0;
                    b.BackColor = Accent;
                    b.ForeColor = OnAccent;
                    b.FlatAppearance.MouseOverBackColor = Mix(Accent, Dark ? Color.Black : Color.White, 0.12);
                    b.FlatAppearance.MouseDownBackColor = Mix(Accent, Dark ? Color.Black : Color.White, 0.25);
                }
            }
            else if (c is FlatCombo)
            {
                // Owner-drawn with its own popup: it paints from Theme directly, so only keep its colours in step.
                c.BackColor = Field;
                c.ForeColor = Text;
                c.Invalidate();
            }
            else if (c is TextBox)
            {
                TextBox tb = (TextBox)c;
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.BackColor = Field;
                tb.ForeColor = Text;
            }
            else
            {
                c.BackColor = bg;
                c.ForeColor = Text;
            }

            foreach (Control child in c.Controls) Apply(child, bg);
        }

        // ---- native bits: dark title bar (Windows 10 1809 and later; ignored elsewhere) ----
        // P/Invoke declarations live in NativeMethods; call sites are qualified below.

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
                if (NativeMethods.DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0)   // DWMWA_USE_IMMERSIVE_DARK_MODE (19 before build 18985)
                    NativeMethods.DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                if (f.FormBorderStyle != FormBorderStyle.None)
                {
                    int build = NativeMethods.OsBuild();
                    if (build >= 22621) { int mica = 2; NativeMethods.DwmSetWindowAttribute(f.Handle, 38, ref mica, 4); }        // DWMWA_SYSTEMBACKDROP_TYPE = Mica
                    else if (build >= 22000) { int mica = 1; NativeMethods.DwmSetWindowAttribute(f.Handle, 1029, ref mica, 4); } // early Windows 11: DWMWA_MICA_EFFECT
                }   // Windows 10: nothing more, the plain dark/light title bar above is the fallback
                if (redraw && f.Visible)   // make the already visible caption repaint now
                {
                    // WM_NCACTIVATE off/on alone left the DWM-drawn caption on the old dark/light
                    // colour until the next focus change or resize. Rebuild the frame instead:
                    // SWP_FRAMECHANGED (0x20) forces WM_NCCALCSIZE and a frame repaint, and
                    // RedrawWindow invalidates the frame immediately.
                    NativeMethods.SetWindowPos(f.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x27);   // NOMOVE | NOSIZE | NOZORDER | FRAMECHANGED
                    NativeMethods.RedrawWindow(f.Handle, IntPtr.Zero, IntPtr.Zero, 0x505);  // FRAME | INVALIDATE | ERASE | UPDATENOW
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

        // Flyout look for a context menu or submenu: rounded corners (Windows 11), roomier rows, themed renderer.
        public static void StyleMenu(ToolStripDropDown menu)
        {
            menu.Renderer = MenuRenderer();
            menu.Font = UiFont(BodyPt);
            menu.Padding = new Padding(Px(1), Px(4), Px(1), Px(4));
            menu.HandleCreated -= OnMenuHandle;
            menu.HandleCreated += OnMenuHandle;
        }

        static void OnMenuHandle(object sender, EventArgs e) { RoundCorners(((Control)sender).Handle); }

        public static void RoundCorners(IntPtr handle)
        {
            if (!Win11) return;
            try { int round = 2; NativeMethods.DwmSetWindowAttribute(handle, 33, ref round, 4); } catch (Exception) { }
        }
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

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, new Rectangle(Point.Empty, e.Item.Size));
            if (!e.Item.Selected || !e.Item.Enabled) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(Theme.Px(4), 1, e.Item.Width - Theme.Px(8), e.Item.Height - 2);
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Px(4)))
            {
                using (SolidBrush b = new SolidBrush(Theme.Hover)) g.FillPath(b, p);
                if (Theme.HighContrast) using (Pen pen = new Pen(Theme.Accent, 1f)) g.DrawPath(pen, p);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, new Rectangle(Point.Empty, e.Item.Size));
            using (Pen pen = new Pen(Theme.Border)) g.DrawLine(pen, Theme.Px(12), e.Item.Height / 2, e.Item.Width - Theme.Px(12), e.Item.Height / 2);
        }

        // The default paints a lighter strip beside the menu's top and bottom padding; the background is already right.
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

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
            using (Pen pen = new Pen(Theme.Text, 1.5f * Theme.Scale))
            {
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, u = Theme.Scale;
                g.DrawLines(pen, new PointF[] { new PointF(cx - 5 * u, cy), new PointF(cx - 1.5f * u, cy + 3.5f * u), new PointF(cx + 5 * u, cy - 3.5f * u) });
            }
        }
    }
}
