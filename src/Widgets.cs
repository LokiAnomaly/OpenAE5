// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Small owner-drawn controls that follow Theme: label, slider, check box, radio button, tab strip, confirm dialog.
// They keep the members the settings window already used (Text, Checked, Value, ValueChanged...), so the
// window code reads the same as with the stock controls.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenAE5
{
    // Label that draws its own text, so disabled labels stay readable on a dark background.
    class Lbl : Label
    {
        public Lbl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (string.IsNullOrEmpty(Text)) return;
            Rectangle area = new Rectangle(Padding.Left, Padding.Top, Math.Max(1, Width - Padding.Horizontal), Math.Max(1, Height - Padding.Vertical));
            ContentAlignment a = TextAlign;
            bool right = a == ContentAlignment.TopRight || a == ContentAlignment.MiddleRight || a == ContentAlignment.BottomRight;
            bool centre = a == ContentAlignment.TopCenter || a == ContentAlignment.MiddleCenter || a == ContentAlignment.BottomCenter;
            bool top = a == ContentAlignment.TopLeft || a == ContentAlignment.TopCenter || a == ContentAlignment.TopRight;
            bool bottom = a == ContentAlignment.BottomLeft || a == ContentAlignment.BottomCenter || a == ContentAlignment.BottomRight;

            TextFormatFlags f = TextFormatFlags.NoPrefix;
            f |= right ? TextFormatFlags.Right : centre ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
            bool fits = TextRenderer.MeasureText(Text, Font).Width <= area.Width || Text.IndexOf(' ') < 0;
            if (fits) f |= TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | (top ? TextFormatFlags.Top : bottom ? TextFormatFlags.Bottom : TextFormatFlags.VerticalCenter);
            else f |= TextFormatFlags.WordBreak | TextFormatFlags.Top;   // long text wraps from the top
            TextRenderer.DrawText(e.Graphics, Text, Font, area, Enabled ? ForeColor : Theme.Muted, f);
        }
    }

    // Horizontal slider with the TrackBar members the window uses. FillFromZero draws the bar from 0 (for +/- dB ranges).
    class Slider : Control
    {
        int min, max = 10, val;
        bool dragging, hover;
        public bool FillFromZero;
        public event EventHandler ValueChanged;
        // Raised once per user gesture (mouse release, key press, wheel notch), not on every
        // intermediate ValueChanged during a drag. Card writes belong here; labels belong in ValueChanged.
        public event EventHandler ValueCommitted;

        void RaiseCommitted() { EventHandler h = ValueCommitted; if (h != null) h(this, EventArgs.Empty); }

        public Slider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Height = 30;
        }

        public int Minimum { get { return min; } set { min = value; if (max < min) max = min; SetValue(val); Invalidate(); } }
        public int Maximum { get { return max; } set { max = value; if (min > max) min = max; SetValue(val); Invalidate(); } }
        public int Value { get { return val; } set { SetValue(value); } }

        void SetValue(int v)
        {
            v = Math.Max(min, Math.Min(max, v));
            if (v == val) return;
            val = v;
            Invalidate();
            EventHandler h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        float X0 { get { return 10f; } }
        float X1 { get { return Math.Max(X0 + 1, Width - 10f); } }

        float PosOf(int v)
        {
            return max == min ? X0 : X0 + (v - min) / (float)(max - min) * (X1 - X0);
        }

        void FromMouse(int x)
        {
            float t = (x - X0) / (X1 - X0);
            SetValue(min + (int)Math.Round(t * (max - min)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cy = Height / 2f;
            Color fill = Enabled ? Theme.Accent : Theme.Muted;
            using (GraphicsPath track = Theme.RoundRect(new RectangleF(X0, cy - 2, X1 - X0, 4), 2))
            using (SolidBrush b = new SolidBrush(Theme.Border))
                g.FillPath(b, track);

            float p = PosOf(val);
            float from = FillFromZero && min < 0 && max > 0 ? PosOf(0) : X0;
            float l = Math.Min(from, p), w = Math.Abs(p - from);
            if (w >= 1)
                using (GraphicsPath bar = Theme.RoundRect(new RectangleF(l, cy - 2, w, 4), 2))
                using (SolidBrush b = new SolidBrush(fill))
                    g.FillPath(b, bar);
            if (FillFromZero && min < 0 && max > 0)   // small tick at 0 dB
                using (Pen tick = new Pen(Theme.Muted, 1f)) g.DrawLine(tick, PosOf(0), cy - 6, PosOf(0), cy - 4);

            float r = dragging ? 8f : hover ? 7.5f : 7f;
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, p - r, cy - r, r * 2, r * 2);
            using (SolidBrush b = new SolidBrush(Theme.Field)) g.FillEllipse(b, p - r + 3, cy - r + 3, r * 2 - 6, r * 2 - 6);
            if (Focused && ShowFocusCues)
                using (Pen ring = new Pen(Theme.Muted, 1f) { DashStyle = DashStyle.Dot })
                    g.DrawEllipse(ring, p - r - 3, cy - r - 3, (r + 3) * 2, (r + 3) * 2);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            dragging = true;
            Capture = true;
            FromMouse(e.X);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) FromMouse(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDragging = dragging;
            dragging = false;
            Capture = false;
            Invalidate();
            if (wasDragging) RaiseCommitted();   // one write per drag, not one per mouse-move
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            HandledMouseEventArgs h = e as HandledMouseEventArgs;
            if (Focused)
            {
                SetValue(val + (e.Delta > 0 ? 1 : -1));
                RaiseCommitted();
                if (h != null) h.Handled = true;   // only steal the wheel while focused; otherwise the page scrolls
            }
            else base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys key)
        {
            switch (key & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                    return true;
            }
            return base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int large = Math.Max(1, (max - min) / 10);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: SetValue(val - 1); e.Handled = true; break;
                case Keys.Right: case Keys.Up: SetValue(val + 1); e.Handled = true; break;
                case Keys.PageDown: SetValue(val - large); e.Handled = true; break;
                case Keys.PageUp: SetValue(val + large); e.Handled = true; break;
                case Keys.Home: SetValue(min); e.Handled = true; break;
                case Keys.End: SetValue(max); e.Handled = true; break;
            }
            if (e.Handled) RaiseCommitted();
            base.OnKeyDown(e);
        }
    }

    // Drop-down list whose frame and arrow button follow the theme (the stock flat ComboBox always draws a system-grey button).
    class FlatCombo : ComboBox
    {
        const int WM_PAINT = 0x000F;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT && DropDownStyle == ComboBoxStyle.DropDownList && Width > 20 && Height > 4)
            {
                try
                {
                    using (Graphics g = CreateGraphics())
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        Color edge = !Enabled ? Theme.Border : Focused || DroppedDown ? Theme.Accent : Theme.Border;
                        Rectangle btn = new Rectangle(Width - 19, 1, 18, Height - 2);
                        using (SolidBrush b = new SolidBrush(Theme.Field)) g.FillRectangle(b, btn);
                        float cx = btn.X + btn.Width / 2f, cy = btn.Y + btn.Height / 2f;
                        using (Pen p = new Pen(Enabled ? Theme.Text : Theme.Muted, 1.6f))
                            g.DrawLines(p, new PointF[] { new PointF(cx - 3.5f, cy - 1.5f), new PointF(cx, cy + 2f), new PointF(cx + 3.5f, cy - 1.5f) });
                        using (Pen p = new Pen(edge, 1f)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                    }
                }
                catch (Exception) { }
            }
        }
    }

    // Shared drawing for the check box and the radio button.
    static class Glyph
    {
        public static void Draw(Control c, Graphics g, bool radio, bool isChecked, bool hover)
        {
            g.Clear(c.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool on = c.Enabled;
            const int size = 15;
            int y = (c.Height - size) / 2;
            RectangleF box = new RectangleF(1.5f, y + 0.5f, size - 1, size - 1);
            Color edge = !on ? Theme.Border : (isChecked || hover) ? Theme.Accent : Theme.Muted;
            Color fill = !on ? Theme.Surface : isChecked ? Theme.Accent : Theme.Field;
            if (isChecked && !on) fill = Theme.Border;

            if (radio)
            {
                using (SolidBrush b = new SolidBrush(on ? Theme.Field : Theme.Surface)) g.FillEllipse(b, box);
                using (Pen p = new Pen(edge, 1.3f)) g.DrawEllipse(p, box);
                if (isChecked)
                    using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Muted))
                        g.FillEllipse(b, box.X + 3.5f, box.Y + 3.5f, box.Width - 7, box.Height - 7);
            }
            else
            {
                using (GraphicsPath path = Theme.RoundRect(box, 3))
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (Pen p = new Pen(edge, 1.3f)) g.DrawPath(p, path);
                }
                if (isChecked)
                    using (Pen p = new Pen(on ? Theme.OnAccent : Theme.Muted, 2f))
                        g.DrawLines(p, new PointF[] { new PointF(box.X + 3.5f, box.Y + 7.5f), new PointF(box.X + 6.3f, box.Y + 10.5f), new PointF(box.X + 11.5f, box.Y + 4.5f) });
            }

            Rectangle textRect = new Rectangle(size + 8, 0, Math.Max(1, c.Width - size - 8), c.Height);
            TextRenderer.DrawText(g, c.Text, c.Font, textRect, on ? c.ForeColor : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (c.Focused && Control_ShowFocus(c))
            {
                Size ts = TextRenderer.MeasureText(c.Text, c.Font);
                ControlPaint.DrawFocusRectangle(g, new Rectangle(size + 6, Math.Max(0, (c.Height - ts.Height) / 2 - 1), Math.Min(ts.Width + 4, textRect.Width + 2), ts.Height + 2), c.ForeColor, c.BackColor);
            }
        }

        static bool Control_ShowFocus(Control c) { return c is FlatCheck ? ((FlatCheck)c).FocusCues : ((FlatRadio)c).FocusCues; }

        public static Size Preferred(Control c)
        {
            Size ts = TextRenderer.MeasureText(string.IsNullOrEmpty(c.Text) ? " " : c.Text, c.Font);
            return new Size(15 + 8 + ts.Width + 6, Math.Max(20, ts.Height + 4));
        }
    }

    class FlatCheck : CheckBox
    {
        bool hover;
        public bool FocusCues { get { return ShowFocusCues; } }
        public FlatCheck() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e) { Glyph.Draw(this, e.Graphics, false, Checked, hover); }
        public override Size GetPreferredSize(Size proposedSize) { return Glyph.Preferred(this); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    class FlatRadio : RadioButton
    {
        bool hover;
        public bool FocusCues { get { return ShowFocusCues; } }
        public FlatRadio() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e) { Glyph.Draw(this, e.Graphics, true, Checked, hover); }
        public override Size GetPreferredSize(Size proposedSize) { return Glyph.Preferred(this); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // Tab strip with plain Panel pages. Draws the header itself, so it can be dark.
    class TabHost : Control
    {
        const int HeaderH = 36;
        readonly List<string> names = new List<string>();
        readonly List<Panel> pages = new List<Panel>();
        int sel, hot = -1;

        public TabHost()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Dock = DockStyle.Fill;
            Padding = new Padding(0, HeaderH, 0, 0);
        }

        public override Rectangle DisplayRectangle { get { return new Rectangle(0, HeaderH, Width, Math.Max(0, Height - HeaderH)); } }

        public Panel AddPage(string name)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Tag = "page";
            p.Visible = pages.Count == 0;
            names.Add(name);
            pages.Add(p);
            Controls.Add(p);
            Invalidate();
            return p;
        }

        public void SelectTab(int i)
        {
            if (i < 0 || i >= pages.Count || i == sel) return;
            sel = i;
            for (int k = 0; k < pages.Count; k++) pages[k].Visible = k == sel;
            Invalidate();
        }

        Rectangle TabRect(int i)
        {
            int x = 10;
            for (int k = 0; k < i; k++) x += TextRenderer.MeasureText(names[k], Font).Width + 30;
            return new Rectangle(x, 0, TextRenderer.MeasureText(names[i], Font).Width + 30, HeaderH);
        }

        int HitTab(Point p)
        {
            if (p.Y >= HeaderH) return -1;
            for (int i = 0; i < names.Count; i++) if (TabRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            using (Pen line = new Pen(Theme.Border)) g.DrawLine(line, 0, HeaderH - 1, Width, HeaderH - 1);
            for (int i = 0; i < names.Count; i++)
            {
                Rectangle r = TabRect(i);
                Color c = i == sel ? Theme.Text : i == hot ? Theme.Text : Theme.Muted;
                TextRenderer.DrawText(g, names[i], Font, r, c,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                if (i == sel)
                    using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X + 8, HeaderH - 3, r.Width - 16, 3);
                if (i == sel && Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(g, new Rectangle(r.X + 4, 5, r.Width - 8, HeaderH - 12), Theme.Text, BackColor);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = HitTab(e.Location);
            if (i >= 0) { Focus(); SelectTab(i); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = HitTab(e.Location);
            if (i != hot) { hot = i; Invalidate(); }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys key)
        {
            Keys k = key & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) { SelectTab(sel - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { SelectTab(sel + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { SelectTab(0); e.Handled = true; }
            else if (e.KeyCode == Keys.End) { SelectTab(pages.Count - 1); e.Handled = true; }
            base.OnKeyDown(e);
        }
    }

    // Yes/No question in the current theme (the stock MessageBox cannot be made dark).
    static class ThemedDialog
    {
        public static bool Confirm(IWin32Window owner, string text)
        {
            using (Form f = new Form())
            {
                f.Text = "OpenAE5";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.ClientSize = new Size(340, 120);
                f.Font = new Font("Segoe UI", 9f);
                Lbl l = new Lbl();
                l.Text = text;
                l.SetBounds(18, 16, 304, 52);
                Button yes = new Button(); yes.Text = "Yes"; yes.SetBounds(150, 78, 80, 28); yes.DialogResult = DialogResult.Yes;
                Button no = new Button(); no.Text = "No"; no.SetBounds(240, 78, 80, 28); no.DialogResult = DialogResult.No;
                f.Controls.AddRange(new Control[] { l, yes, no });
                f.AcceptButton = yes; f.CancelButton = no;
                Theme.Apply(f);
                return f.ShowDialog(owner) == DialogResult.Yes;
            }
        }
    }
}
