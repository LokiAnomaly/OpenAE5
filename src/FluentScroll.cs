// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Windows 11 (WinUI) vertical scroll bar, and the frame that puts it on a stock TextBox or ListBox.
// Sizes, colours and timings follow WinUI's ScrollBar_themeresources.xaml:
//   * 12 px lane; hidden while idle;
//   * a 2 px indicator while the pointer moves over the content or the content scrolls;
//   * after 400 ms with the pointer on the lane it expands (167 ms) to a 6 px thumb with a track and
//     arrow buttons; it contracts 500 ms after the pointer leaves and fades out after 2 s without activity.
// Windows' "Always show scrollbars" keeps it expanded, and "Animation effects: off" removes the transitions.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OpenAE5
{
    // What a scroll bar scrolls. Units are whatever the content uses (pixels, text lines, list items).
    interface IScrollSource
    {
        int ScrollPos { get; }
        int ViewSize { get; }      // how much fits at once
        int ContentSize { get; }
        int SmallStep { get; }     // one arrow click
        void ScrollTo(int pos);    // the source clamps
    }

    class FluentScrollBar : Control
    {
        const int ExpandDelay = 400, ContractDelay = 500, HideDelay = 2000;
        const float ExpandMs = 167f, FadeMs = 83f;

        enum Part { None, ArrowUp, ArrowDown, TrackUp, TrackDown, Thumb }

        readonly IScrollSource source;
        readonly Timer timer = new Timer();
        float expand, opacity;                 // 0..1, animated
        bool wantExpand, over;
        Part pressed = Part.None;
        int overSince, leftSince, lastActive, lastTick, nextRepeat;
        int dragY, dragPos, mouseY;
        int seenPos, seenView, seenContent;
        Point seenCursor;
        bool alwaysShow, animate = true;
        int wheelRest;

        public FluentScrollBar(IScrollSource source)
        {
            this.source = source;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);   // like Windows: using the bar does not steal keyboard focus
            TabStop = false;
            timer.Tick += delegate { Step(); };
        }

        bool Scrollable { get { return source.ContentSize > source.ViewSize && source.ViewSize > 0; } }
        int MaxPos { get { return Math.Max(0, source.ContentSize - source.ViewSize); } }

        // ---- geometry (96-dpi values through Theme.Px) ----
        int ArrowZone { get { return Theme.Px(16); } }   // 4 px margin + 12 px button

        Rectangle ThumbRect()
        {
            if (!Scrollable) return Rectangle.Empty;
            int lane = Height - 2 * ArrowZone;
            if (lane < Theme.Px(8)) return Rectangle.Empty;
            int h = (int)Math.Min(lane, Math.Max(Theme.Px(30), (long)lane * source.ViewSize / source.ContentSize));
            int pos = Math.Max(0, Math.Min(MaxPos, source.ScrollPos));
            int y = ArrowZone + (int)((long)(lane - h) * pos / Math.Max(1, MaxPos));
            return new Rectangle(0, y, Width, h);
        }

        Part HitTest(int y)
        {
            if (!Scrollable) return Part.None;
            if (y < ArrowZone) return Part.ArrowUp;
            if (y >= Height - ArrowZone) return Part.ArrowDown;
            Rectangle t = ThumbRect();
            if (t.IsEmpty) return Part.None;
            return y < t.Top ? Part.TrackUp : y >= t.Bottom ? Part.TrackDown : Part.Thumb;
        }

        // ---- state ----
        void ReadPreferences()
        {
            alwaysShow = SystemInformation.HighContrast;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Accessibility"))
                {
                    object v = k == null ? null : k.GetValue("DynamicScrollbars");
                    if (v is int && (int)v == 0) alwaysShow = true;
                }
            }
            catch (Exception) { }
            animate = NativeMethods.AnimationsEnabled();
        }

        public void Reveal()
        {
            lastActive = Environment.TickCount;
            if (Visible) Run(15);
        }

        void Run(int interval)
        {
            if (timer.Interval != interval) timer.Interval = interval;
            if (!timer.Enabled) { lastTick = Environment.TickCount; timer.Start(); }
        }

        static float Toward(float value, float target, float step)
        {
            return value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
        }

        void Step()
        {
            // Hiding a parent does not raise OnVisibleChanged on its children, so stop here; showing it again does.
            if (!Visible) { timer.Stop(); return; }

            int now = Environment.TickCount;
            float dt = Math.Max(1, Math.Min(100, now - lastTick));
            lastTick = now;

            // The content can scroll or grow by itself (wheel, keyboard, new log lines).
            int pos = source.ScrollPos, view = source.ViewSize, content = source.ContentSize;
            bool changed = pos != seenPos || view != seenView || content != seenContent;
            if (changed) { seenPos = pos; seenView = view; seenContent = content; lastActive = now; }

            // Pointer movement over the scrolling area shows the thin indicator. Child controls swallow mouse
            // messages, so the cursor position is polled instead.
            Point cursor = Cursor.Position;
            if (cursor != seenCursor)
            {
                seenCursor = cursor;
                if (Parent != null && Parent.RectangleToScreen(Parent.ClientRectangle).Contains(cursor)) lastActive = now;
            }

            if (pressed != Part.None && pressed != Part.Thumb && now - nextRepeat >= 0) { Act(pressed); nextRepeat = now + 50; }

            if (over && !wantExpand && now - overSince >= ExpandDelay) wantExpand = true;
            if (!over && pressed == Part.None && wantExpand && now - leftSince >= ContractDelay) wantExpand = false;

            bool active = alwaysShow || over || pressed != Part.None || wantExpand || now - lastActive < HideDelay;
            float e = alwaysShow || wantExpand ? 1f : 0f, o = active ? 1f : 0f;
            float ne = animate ? Toward(expand, e, dt / ExpandMs) : e;
            float no = animate ? Toward(opacity, o, dt / FadeMs) : o;
            bool moving = ne != expand || no != opacity;
            expand = ne; opacity = no;
            if (moving || changed) Invalidate();

            // Fast ticks only while something is happening; 10 Hz is enough to notice the pointer or a scroll.
            bool busy = ne != e || no != o || over || pressed != Part.None || wantExpand;
            Run(busy ? 15 : 100);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                ReadPreferences();
                expand = alwaysShow ? 1f : 0f;
                opacity = 1f;   // show the indicator briefly, so a page that scrolls says so
                wantExpand = false; over = false; pressed = Part.None;
                lastActive = Environment.TickCount;
                seenCursor = Cursor.Position;
                Run(15);
            }
            else timer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        // ---- input ----
        void Act(Part part)
        {
            Rectangle t = ThumbRect();
            if (part == Part.ArrowUp) source.ScrollTo(source.ScrollPos - source.SmallStep);
            else if (part == Part.ArrowDown) source.ScrollTo(source.ScrollPos + source.SmallStep);
            else if (part == Part.TrackUp && mouseY < t.Top) source.ScrollTo(source.ScrollPos - Math.Max(1, source.ViewSize));      // stops at the pointer
            else if (part == Part.TrackDown && mouseY >= t.Bottom) source.ScrollTo(source.ScrollPos + Math.Max(1, source.ViewSize));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            over = true; overSince = Environment.TickCount; Reveal(); Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            over = false; leftSince = lastActive = Environment.TickCount; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            mouseY = e.Y;
            pressed = HitTest(e.Y);
            if (pressed == Part.None) return;
            Capture = true;
            wantExpand = true;
            if (pressed == Part.Thumb) { dragY = e.Y; dragPos = source.ScrollPos; }
            else { Act(pressed); nextRepeat = Environment.TickCount + 400; }
            Run(15);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouseY = e.Y;
            if (pressed != Part.Thumb) { Invalidate(); return; }
            int travel = Height - 2 * ArrowZone - ThumbRect().Height;
            if (travel > 0) source.ScrollTo(dragPos + (int)((long)(e.Y - dragY) * MaxPos / travel));
            Invalidate();
        }

        void Release()
        {
            if (pressed == Part.None) return;
            pressed = Part.None;
            leftSince = lastActive = Environment.TickCount;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Release(); Capture = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) Release(); }

        // Wheel over the bar itself. A CardStack handles the wheel as the parent; a framed TextBox or ListBox does not.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!(source is ScrollFrame)) { base.OnMouseWheel(e); return; }
            wheelRest += e.Delta * 3 * source.SmallStep;
            int steps = wheelRest / 120;
            wheelRest -= steps * 120;
            if (steps != 0) source.ScrollTo(source.ScrollPos - steps);
            HandledMouseEventArgs h = e as HandledMouseEventArgs;
            if (h != null) h.Handled = true;
            Reveal();
        }

        // ---- painting ----
        static Color Fade(Color c, float a) { return Color.FromArgb((int)Math.Round(c.A * Math.Max(0f, Math.Min(1f, a))), c); }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            if (!Scrollable || opacity <= 0f) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            bool contrast = SystemInformation.HighContrast;
            // ControlStrongFillColorDefault, TextFillColorSecondary and the acrylic track's fallback colour.
            Color strong = contrast ? SystemColors.ControlText : Theme.Dark ? Color.FromArgb(0x8B, 255, 255, 255) : Color.FromArgb(0x72, 0, 0, 0);
            Color bright = contrast ? SystemColors.Highlight : Theme.Dark ? Color.FromArgb(0xC5, 255, 255, 255) : Color.FromArgb(0x9E, 0, 0, 0);
            Color track = contrast ? SystemColors.Control : Theme.Dark ? Color.FromArgb(0x2C, 0x2C, 0x2C) : Color.FromArgb(0xF9, 0xF9, 0xF9);

            float t = 1f - (1f - expand) * (1f - expand);   // ease out
            float u = Theme.Scale;

            Rectangle r = ThumbRect();
            if (t > 0f)
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(0, 0, Width, Height), 6 * u))
                using (SolidBrush b = new SolidBrush(Fade(track, t * opacity)))
                    g.FillPath(b, p);

            if (!r.IsEmpty)
            {
                float w = (2f + 4f * t) * u;                      // 2 px indicator -> 6 px thumb
                float centre = Width / 2f + 2f * u * (1f - t);    // the indicator sits 2 px towards the edge
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(centre - w / 2f, r.Y, w, r.Height), w / 2f))
                using (SolidBrush b = new SolidBrush(Fade(strong, opacity)))
                    g.FillPath(b, p);
            }

            if (t > 0f)
            {
                DrawArrow(g, true, Fade(over && HitTest(mouseY) == Part.ArrowUp ? bright : strong, t * opacity), pressed == Part.ArrowUp ? 0.875f : 1f);
                DrawArrow(g, false, Fade(over && HitTest(mouseY) == Part.ArrowDown ? bright : strong, t * opacity), pressed == Part.ArrowDown ? 0.875f : 1f);
            }
        }

        void DrawArrow(Graphics g, bool up, Color colour, float scale)
        {
            float u = Theme.Scale * scale;
            float cx = Width / 2f, cy = up ? Theme.Px(4) + Theme.Px(12) / 2f : Height - Theme.Px(4) - Theme.Px(12) / 2f;
            float w = 3.5f * u, h = 2.25f * u * (up ? 1f : -1f);
            using (SolidBrush b = new SolidBrush(colour))
                g.FillPolygon(b, new PointF[] { new PointF(cx, cy - h), new PointF(cx + w, cy + h), new PointF(cx - w, cy + h) });
        }
    }

    // A rounded Windows 11 input frame around a multi-line TextBox or a ListBox, with a FluentScrollBar in place of
    // the native one. The native bar stays enabled (wheel, keyboard and selection keep working as before) but is
    // pushed outside a clipping panel, so it is never seen.
    class ScrollFrame : Panel, IScrollSource
    {
        readonly Control content;
        readonly Panel clip = new Panel();
        readonly FluentScrollBar bar;

        public ScrollFrame(Control content)
        {
            this.content = content;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TextBox tb = content as TextBox;
            if (tb != null) tb.BorderStyle = BorderStyle.None;
            ListBox lb = content as ListBox;
            if (lb != null) { lb.BorderStyle = BorderStyle.None; lb.IntegralHeight = false; }
            content.Dock = DockStyle.None;
            bar = new FluentScrollBar(this);
            clip.Controls.Add(content);
            Controls.Add(clip);
            Controls.Add(bar);
        }

        // A layered child is composited as solid, which the native text box and list need on a Mica window.
        protected override CreateParams CreateParams { get { return Mica.Layered(base.CreateParams); } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Mica.Composite(this); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Mica.Composite(this); }

        // Called by Theme.Apply instead of the generic recolouring.
        public void Restyle(Color behind)
        {
            BackColor = behind;
            clip.BackColor = content.BackColor = bar.BackColor = Theme.Field;
            content.ForeColor = Theme.Text;
            Mica.Composite(this);
            PerformLayout();
            Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int pad = Theme.Px(6), lane = Theme.Px(12), edge = Theme.Px(2);
            int w = Width - pad - lane - edge, h = Height - 2 * pad;
            if (w < 1 || h < 1) return;
            clip.SetBounds(pad, pad, w, h);
            content.SetBounds(0, 0, w + SystemInformation.VerticalScrollBarWidth, h);
            bar.SetBounds(pad + w, edge, lane, Math.Max(1, Height - 2 * edge));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Px(4)))
            {
                using (SolidBrush b = new SolidBrush(Theme.Field)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Border, 1f)) g.DrawPath(pen, p);
            }
        }

        // ---- IScrollSource: lines for a TextBox, items for a ListBox ----
        public int ScrollPos
        {
            get
            {
                ListBox lb = content as ListBox;
                if (lb != null) return lb.TopIndex;
                TextBox tb = (TextBox)content;
                if (!tb.IsHandleCreated) return 0;
                const int EM_GETFIRSTVISIBLELINE = 0x00CE;
                try { return (int)NativeMethods.SendMessage(tb.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero); }
                catch (Exception) { return 0; }
            }
        }

        public int ViewSize
        {
            get
            {
                ListBox lb = content as ListBox;
                int line = lb != null ? lb.ItemHeight : TextRenderer.MeasureText("Ag", content.Font, Size.Empty, TextFormatFlags.NoPadding).Height;
                return Math.Max(1, content.ClientSize.Height / Math.Max(1, line));
            }
        }

        public int ContentSize
        {
            get
            {
                ListBox lb = content as ListBox;
                if (lb != null) return lb.Items.Count;
                TextBox tb = (TextBox)content;
                if (!tb.IsHandleCreated || tb.TextLength == 0) return 0;
                return tb.GetLineFromCharIndex(tb.TextLength) + 1;   // counts wrapped lines
            }
        }

        public int SmallStep { get { return 1; } }

        public void ScrollTo(int pos)
        {
            pos = Math.Max(0, Math.Min(Math.Max(0, ContentSize - ViewSize), pos));
            ListBox lb = content as ListBox;
            if (lb != null) { if (lb.Items.Count > 0) lb.TopIndex = pos; }
            else
            {
                int delta = pos - ScrollPos;
                const int EM_LINESCROLL = 0x00B6;
                if (delta != 0) try { NativeMethods.SendMessage(content.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta); } catch (Exception) { }
            }
            bar.Invalidate();
        }
    }
}
