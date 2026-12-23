// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Windows 11 Mica behind the whole settings window. How it fits together:
//  - the window frame is extended over the client area, so DWM draws Mica wherever the window's pixels are transparent;
//  - every owner-drawn control on the window paints into a 32-bit buffer that keeps the alpha channel: the page is
//    fully transparent and the cards are a translucent wash over the backdrop;
//  - control fills and outlines are translucent too (see Fill and Stroke);
//  - the lists paint through the same buffer (see GlassList), and the log is our own control (LogView);
//  - a native text box cannot paint with alpha. Its text is drawn by the frame around it, and while it has the
//    keyboard the real box is shown in a solid, layered child window (EditHost), as Windows 11 does.
// "mica=off" in ui.txt turns it off. Contrast themes, Windows 10 and early Windows 11 get the solid window.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenAE5
{
    // A plain window (the dialogs) with Mica behind it.
    class MicaForm : Form
    {
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Mica.ExtendFrame(this); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!Mica.Active) { base.OnPaintBackground(e); return; }
            Mica.Black(e.Graphics, ClientSize);
        }
    }

    static class Mica
    {
        // Layered child windows need the compatibility manifest (assets\OpenAE5.manifest). Environment.OSVersion
        // reports 6.2 without it, so this also covers an exe that was built without the manifest.
        public static readonly bool Supported =
            Environment.OSVersion.Version.Major >= 10 && NativeMethods.OsBuild() >= 22621 && AppSettings.Get("mica") != "off";

        public static bool Active { get { return Supported && !Theme.HighContrast; } }

        [StructLayout(LayoutKind.Sequential)]
        struct Margins { public int Left, Right, Top, Bottom; }

        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref Margins margins);

        [DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hWnd, int colorKey, byte alpha, int flags);

        // Call when the window handle exists and again after a theme change.
        public static void ExtendFrame(Form f)
        {
            if (!Supported || !f.IsHandleCreated) return;
            Margins m = new Margins();
            if (Active) m.Left = m.Right = m.Top = m.Bottom = -1;   // the whole client area
            DwmExtendFrameIntoClientArea(f.Handle, ref m);
            f.Invalidate(true);
        }

        // Fluent design gives flyouts Acrylic (Mica is for the windows underneath them).
        public static void Acrylic(Form f)
        {
            if (!Active || !f.IsHandleCreated) return;
            int dark = Theme.Dark ? 1 : 0, transient = 3;
            NativeMethods.DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);        // dark tint in dark mode
            NativeMethods.DwmSetWindowAttribute(f.Handle, 38, ref transient, 4);   // DWMSBT_TRANSIENTWINDOW
            Margins m = new Margins();
            m.Left = m.Right = m.Top = m.Bottom = -1;
            DwmExtendFrameIntoClientArea(f.Handle, ref m);
        }

        public static CreateParams Layered(CreateParams cp)
        {
            if (Supported) cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED
            return cp;
        }

        // For the layered window around a native text box: fully opaque, with rounded corners.
        public static void Composite(Control c)
        {
            if (!Supported || !c.IsHandleCreated) return;
            SetLayeredWindowAttributes(c.Handle, 0, 255, 2);   // LWA_ALPHA
            Region old = c.Region;
            if (!Active || c.Width < 8 || c.Height < 8) c.Region = null;
            else using (GraphicsPath p = Theme.RoundRect(new RectangleF(0, 0, c.Width, c.Height), Theme.Px(3))) c.Region = new Region(p);
            if (old != null) old.Dispose();
        }

        // Whether this control has to paint with alpha: it sits on the settings window, outside the solid editor.
        public static bool On(Control c)
        {
            if (!Active) return false;
            for (; c != null; c = c.Parent)
            {
                if (c is EditHost) return false;
                if (c is SettingsForm || c is QuickPanel || c is MicaForm) return true;
            }
            return false;
        }

        // Black with no alpha is what lets the backdrop through; GDI+ would paint it opaque.
        public static void Black(Graphics g, Size size)
        {
            IntPtr hdc = g.GetHdc();
            try { NativeMethods.FillBlack(hdc, size.Width, size.Height); }
            finally { g.ReleaseHdc(hdc); }
        }

        // The built-in double buffer loses the alpha channel, so it is off wherever a control paints through here.
        public static void Prepare(Control root)
        {
            if (!Supported) return;
            foreach (Control c in root.Controls)
            {
                if (c.GetType().Namespace == "OpenAE5" && !(c is NavHost))
                {
                    MethodInfo set = typeof(Control).GetMethod("SetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                    set.Invoke(c, new object[] { ControlStyles.OptimizedDoubleBuffer, !On(c) });
                }
                Prepare(c);
            }
            root.Invalidate();
        }

        public static Color CardFill { get { return Color.FromArgb(Theme.Dark ? 13 : 179, Color.White); } }
        public static Color CardEdge { get { return Color.FromArgb(Theme.Dark ? 36 : 18, Color.Black); } }

        // The fill for a control: translucent inside the alpha buffer, the given solid colour everywhere else.
        // Colours that carry meaning (the accent) pass through unchanged.
        public static Color Fill(Graphics g, Color solid)
        {
            if (g != buffer) return solid;
            int argb = solid.ToArgb();
            bool dark = Theme.Dark;
            if (argb == Theme.Field.ToArgb()) return Color.FromArgb(dark ? 15 : 179, Color.White);
            if (argb == Theme.Hover.ToArgb()) return Color.FromArgb(dark ? 24 : 128, dark ? Color.White : Color.FromArgb(0xF9, 0xF9, 0xF9));
            if (argb == Theme.Press.ToArgb()) return Color.FromArgb(dark ? 8 : 77, dark ? Color.White : Color.FromArgb(0xF9, 0xF9, 0xF9));
            if (argb == Theme.Surface.ToArgb()) return Color.FromArgb(dark ? 8 : 77, Color.White);   // disabled
            return solid;
        }

        // The outline that goes with Fill.
        public static Color Stroke(Graphics g, Color solid)
        {
            if (g != buffer) return solid;
            int argb = solid.ToArgb();
            if (argb == Theme.Border.ToArgb()) return Theme.Dark ? Color.FromArgb(28, Color.White) : Color.FromArgb(40, Color.Black);
            if (argb == Theme.CardEdge.ToArgb()) return Theme.Dark ? Color.FromArgb(16, Color.White) : Color.FromArgb(18, Color.Black);
            return solid;
        }

        static Graphics buffer;   // the alpha buffer being painted right now (UI thread only)
        static IntPtr bufferBits; // its pixels: premultiplied BGRA, top row first
        static Size bufferSize;

        public static bool Buffering(Graphics g) { return g == buffer; }

        // Controls clear to a solid colour; inside the alpha buffer the backdrop is already there.
        public static void Clear(Graphics g, Color colour) { if (g != buffer) g.Clear(colour); }

        // The wash of a text box or list, on top of whatever is under it.
        public static Color FieldFill { get { return Color.FromArgb(Theme.Dark ? 15 : 179, Color.White); } }

        static Color Over(Color top, Color under)
        {
            int rest = under.A * (255 - top.A) / 255, a = top.A + rest;
            if (a == 0) return Color.Transparent;
            return Color.FromArgb(a, (top.R * top.A + under.R * rest) / a, (top.G * top.A + under.G * rest) / a, (top.B * top.A + under.B * rest) / a);
        }

        // What lies behind a control: the card wash inside a card, the field wash inside a frame, nothing on the page itself.
        public static Color Behind(Control c)
        {
            bool framed = false;
            for (Control p = c.Parent; p != null; p = p.Parent)
            {
                if (p is InputFrame || p is ScrollFrame) framed = true;
                if (p is CardTable) return framed ? Over(FieldFill, CardFill) : CardFill;
            }
            return framed ? FieldFill : Color.Transparent;
        }

        // For a paint method: on Mica, runs it again into an alpha buffer and returns true.
        public static bool Redirect(Control c, PaintEventArgs e, Action<PaintEventArgs> paint)
        {
            if (e.Graphics == buffer || !On(c)) return false;
            Paint(e.Graphics, c.ClientSize, delegate(Graphics g)
            {
                g.Clear(Behind(c));
                paint(new PaintEventArgs(g, c.ClientRectangle));
            });
            return true;
        }

        // For a container with nothing of its own to draw.
        public static bool Backdrop(Control c, PaintEventArgs e)
        {
            if (!On(c)) return false;
            Paint(e.Graphics, c.ClientSize, delegate(Graphics g) { g.Clear(Behind(c)); });
            return true;
        }

        // ---------------- painting with an alpha channel ----------------
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfoHeader
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
        }

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader info, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")]
        static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        static extern bool GdiFlush();

        // A 32-bit top-down bitmap, all zero (transparent black) to begin with.
        static IntPtr CreateBuffer(IntPtr hdc, Size size, out IntPtr bits)
        {
            BitmapInfoHeader info = new BitmapInfoHeader();
            info.Size = Marshal.SizeOf(typeof(BitmapInfoHeader));
            info.Width = size.Width;
            info.Height = -size.Height;
            info.Planes = 1;
            info.BitCount = 32;
            return CreateDIBSection(hdc, ref info, 0, out bits, IntPtr.Zero, 0);
        }

        // Runs draw on a fully transparent buffer and copies it to target, alpha included (GDI+ on a control's
        // own device context, and anything drawn with TextRenderer, would lose the alpha channel).
        public static void Paint(Graphics target, Size size, Action<Graphics> draw)
        {
            if (size.Width <= 0 || size.Height <= 0) return;
            float dpiX = target.DpiX, dpiY = target.DpiY;
            IntPtr hdc = target.GetHdc(), mem = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                IntPtr bits;
                dib = CreateBuffer(hdc, size, out bits);
                if (dib == IntPtr.Zero) return;
                mem = CreateCompatibleDC(hdc);
                old = SelectObject(mem, dib);
                using (Bitmap bmp = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits))
                {
                    bmp.SetResolution(dpiX, dpiY);   // fonts in points must come out the same size as on screen
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        Graphics outer = buffer;
                        IntPtr outerBits = bufferBits;
                        Size outerSize = bufferSize;
                        buffer = g; bufferBits = bits; bufferSize = size;
                        try { draw(g); }
                        finally { buffer = outer; bufferBits = outerBits; bufferSize = outerSize; }
                    }
                }
                BitBlt(hdc, 0, 0, size.Width, size.Height, mem, 0, 0, 0x00CC0020);   // SRCCOPY
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(mem, old);
                if (mem != IntPtr.Zero) DeleteDC(mem);
                if (dib != IntPtr.Zero) DeleteObject(dib);
                target.ReleaseHdc(hdc);
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, bool center)
        {
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (center) flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding;
            Text(g, text, font, r, color, flags);
        }

        // Stands in for TextRenderer.DrawText. GDI text has no alpha value, and GDI+ text is soft, so inside the
        // buffer the text is drawn by GDI white on black, and that picture is used as the alpha of the text colour.
        // Same hinting, size and wrapping as on the solid window.
        public static void Text(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            if (g != buffer) { TextRenderer.DrawText(g, text, font, r, color, flags); return; }
            Rectangle area = Rectangle.Intersect(r, new Rectangle(Point.Empty, bufferSize));
            if (area.Width <= 0 || area.Height <= 0) return;

            IntPtr mem = CreateCompatibleDC(IntPtr.Zero), dib = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                IntPtr bits;
                dib = CreateBuffer(mem, area.Size, out bits);
                if (dib == IntPtr.Zero) return;
                old = SelectObject(mem, dib);
                using (Graphics mask = Graphics.FromHdc(mem))
                    TextRenderer.DrawText(mask, text, font, new Rectangle(r.X - area.X, r.Y - area.Y, r.Width, r.Height), Color.White, flags);
                GdiFlush();
                g.Flush(FlushIntention.Sync);
                Blend(bits, area, color);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(mem, old);
                if (dib != IntPtr.Zero) DeleteObject(dib);
                DeleteDC(mem);
            }
        }

        // Lays `color` over the buffer, as strongly as each mask pixel is bright.
        static void Blend(IntPtr mask, Rectangle area, Color color)
        {
            int[] m = new int[area.Width], d = new int[area.Width];
            for (int y = 0; y < area.Height; y++)
            {
                IntPtr from = new IntPtr(mask.ToInt64() + (long)y * area.Width * 4);
                IntPtr to = new IntPtr(bufferBits.ToInt64() + ((long)(area.Y + y) * bufferSize.Width + area.X) * 4);
                Marshal.Copy(from, m, 0, area.Width);
                Marshal.Copy(to, d, 0, area.Width);
                for (int x = 0; x < area.Width; x++)
                {
                    // the three channels differ with ClearType: their average is the coverage
                    int cover = (((m[x] >> 16) & 255) + ((m[x] >> 8) & 255) + (m[x] & 255)) / 3;
                    if (cover == 0) continue;
                    int a = cover * color.A / 255, rest = 255 - a, under = d[x];
                    int outA = a + ((under >> 24) & 255) * rest / 255;
                    int outR = color.R * a / 255 + ((under >> 16) & 255) * rest / 255;
                    int outG = color.G * a / 255 + ((under >> 8) & 255) * rest / 255;
                    int outB = color.B * a / 255 + (under & 255) * rest / 255;
                    d[x] = (outA << 24) | (outR << 16) | (outG << 8) | outB;
                }
                Marshal.Copy(d, 0, to, area.Width);
            }
        }
    }
}
