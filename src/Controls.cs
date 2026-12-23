// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Controls added for the settings window: rounded text box, hotkey box, equalizer curve, themed tooltip,
// and the short fade used by flyouts.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenAE5
{
    static class Motion
    {
        // Call before Show(). Does nothing when Windows' animation effects are off.
        public static void FadeIn(Form f)
        {
            if (!NativeMethods.AnimationsEnabled()) return;
            f.Opacity = 0.01;
            Timer t = new Timer();
            t.Interval = 15;
            t.Tick += delegate
            {
                if (f.IsDisposed || f.Opacity >= 1) { t.Dispose(); return; }
                f.Opacity = Math.Min(1.0, f.Opacity + 0.15);
            };
            t.Start();
        }
    }

    // The solid window a native text box lives in on a Mica window: GDI text has no alpha, so on the glass itself
    // it would not be readable.
    class EditHost : Panel
    {
        protected override CreateParams CreateParams { get { return Mica.Layered(base.CreateParams); } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Mica.Composite(this); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Mica.Composite(this); }
    }

    // Windows 11 text box: rounded outline, accent line under it while it has the keyboard.
    // On Mica the box is translucent like the other controls and draws the text itself; the native TextBox appears
    // (solid, as in Windows 11) only while the box has the keyboard.
    class InputFrame : Panel
    {
        readonly TextBox box;
        readonly EditHost host = new EditHost();

        public InputFrame(TextBox box)
        {
            this.box = box;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, Mica.Supported);
            TabStop = Mica.Active;
            AccessibleRole = AccessibleRole.Text;
            box.BorderStyle = BorderStyle.None;
            box.GotFocus += delegate { Invalidate(); };
            box.LostFocus += delegate { Invalidate(); };
            box.TextChanged += delegate { Invalidate(); };
            host.Visible = !Mica.Active;
            host.Controls.Add(box);
            Controls.Add(host);
            Height = 32;
        }

        void StartEditing()
        {
            if (!host.Visible)
            {
                host.Visible = true;
                host.Invalidate(true);
                box.SelectionStart = box.TextLength;
            }
            TabStop = false;   // otherwise Shift+Tab from the box would land here and jump straight back
            box.Focus();
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            // Focus cannot be moved from inside the Enter event, so this runs right after it.
            if (Mica.Active && !host.Visible && IsHandleCreated) BeginInvoke((MethodInvoker)StartEditing);
        }

        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            if (!Mica.Active) return;
            host.Visible = false;
            TabStop = true;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            StartEditing();
        }

        // Called by Theme.Apply instead of the generic recolouring.
        public void Restyle(Color behind)
        {
            BackColor = behind;
            host.BackColor = box.BackColor = Theme.Field;
            box.ForeColor = Theme.Text;
            host.Visible = !Mica.Active || box.Focused;
            TabStop = Mica.Active && !box.Focused;
            Mica.Composite(host);
            PerformLayout();
            Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (box == null || host == null) return;
            int pad = Theme.Px(10), edge = Theme.Px(3);
            host.SetBounds(edge, 1, Math.Max(1, Width - 2 * edge), Math.Max(1, Height - 1 - Theme.Px(3)));
            box.SetBounds(pad - edge, Math.Max(0, (Height - box.PreferredHeight) / 2 - 1), Math.Max(1, Width - 2 * pad), box.PreferredHeight);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Px(4)))
            {
                using (SolidBrush b = new SolidBrush(box.Focused ? Theme.Field : Mica.Fill(g, Theme.Field))) g.FillPath(b, p);
                using (Pen pen = new Pen(Mica.Stroke(g, Theme.Border), 1f)) g.DrawPath(pen, p);
            }
            float h = box.Focused ? 2f : 1f;
            Color line = box.Focused ? Theme.Accent : Theme.Strong;
            if (!box.Focused && Mica.Buffering(g)) line = Color.FromArgb(Theme.Dark ? 139 : 114, Theme.Dark ? Color.White : Color.Black);
            using (SolidBrush b = new SolidBrush(line))
                g.FillRectangle(b, Theme.Px(3), Height - h, Width - 2 * Theme.Px(3), h);
            if (!host.Visible)
                Mica.Text(g, box.Text, box.Font, new Rectangle(Theme.Px(10), 0, Math.Max(1, Width - 2 * Theme.Px(10)), Height - 2), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // Shows a hotkey; with the keyboard focus, the next key combination replaces it. Backspace or Delete clears it.
    class HotkeyBox : Control
    {
        Hotkey value;
        public event EventHandler Changed;

        public HotkeyBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Height = 32;
            Width = 200;
        }

        public Hotkey Value { get { return value; } set { this.value = value; Invalidate(); } }

        void Set(Hotkey k)
        {
            Value = k;
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Tab || key == Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);   // keep keyboard navigation
            if ((key == Keys.Back || key == Keys.Delete) && (keyData & Keys.Modifiers) == 0) { Set(new Hotkey()); return true; }
            uint mods = ((keyData & Keys.Control) != 0 ? Hotkey.Control : 0) | ((keyData & Keys.Alt) != 0 ? Hotkey.Alt : 0) | ((keyData & Keys.Shift) != 0 ? Hotkey.Shift : 0);
            if (Hotkey.Acceptable(mods, key)) Set(new Hotkey(mods, key));
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Px(4)))
            {
                using (SolidBrush b = new SolidBrush(Mica.Fill(g, Theme.Field))) g.FillPath(b, p);
                using (Pen pen = new Pen(Focused ? Theme.Accent : Mica.Stroke(g, Theme.Border), Focused ? 2f : 1f)) g.DrawPath(pen, p);
            }
            Mica.Text(g, value.IsNone ? L.T(Focused ? L.K("auto.press_keys") : L.K("auto.no_key")) : value.ToString(), Font, ClientRectangle, Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Accessible(this); }

        class Accessible : ControlAccessibleObject
        {
            readonly HotkeyBox b;
            public Accessible(HotkeyBox b) : base(b) { this.b = b; }
            public override AccessibleRole Role { get { return AccessibleRole.HotkeyField; } }
            public override string Value { get { Hotkey h = b.Value; return h.ToString(); } }
        }
    }

    // The equalizer as a curve: 10 bands from left to right, +-12 dB, shifted by the preamp. Each point sits in the
    // middle of a tenth of the width, so it lines up with the band's slider below.
    class EqCurve : Control
    {
        readonly float[] bands = new float[10];
        float preamp;
        bool on = true;

        public EqCurve()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleName = L.T("eq.curve");
            AccessibleRole = AccessibleRole.Graphic;
        }

        public void SetBand(int i, float db) { if (bands[i] != db) { bands[i] = db; Invalidate(); } }
        public void SetPreamp(float db) { if (preamp != db) { preamp = db; Invalidate(); } }
        public bool Active { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pad = Theme.Px(8), w = Width, h = Height - 2 * pad, mid = pad + h / 2f;
            if (w <= 0 || h <= 0) return;
            using (Pen grid = new Pen(Theme.Dark ? Color.FromArgb(0x20, Color.White) : Color.FromArgb(0x18, Color.Black), 1f))
            {
                g.DrawLine(grid, 0, pad, w, pad);
                g.DrawLine(grid, 0, mid, w, mid);
                g.DrawLine(grid, 0, pad + h, w, pad + h);
            }
            PointF[] pts = new PointF[bands.Length];
            for (int i = 0; i < bands.Length; i++)
            {
                float db = Math.Max(-12f, Math.Min(12f, bands[i] + preamp));
                pts[i] = new PointF(w * (i + 0.5f) / bands.Length, mid - db / 12f * h / 2f);
            }
            Color line = Enabled && on ? Theme.Accent : Theme.Muted;
            using (GraphicsPath area = new GraphicsPath())
            {
                area.AddCurve(pts, 0.3f);
                area.AddLine(pts[pts.Length - 1].X, mid, pts[0].X, mid);
                area.CloseFigure();
                using (SolidBrush b = new SolidBrush(Color.FromArgb(0x28, line))) g.FillPath(b, area);
            }
            using (Pen p = new Pen(line, 2f * Theme.Scale)) g.DrawCurve(p, pts, 0.3f);
        }
    }

    static class ThemedToolTip
    {
        public static ToolTip Create()
        {
            ToolTip t = new ToolTip();
            t.OwnerDraw = true;
            t.Popup += delegate(object s, PopupEventArgs e)
            {
                string text = ((ToolTip)s).GetToolTip(e.AssociatedControl);
                Size size = TextRenderer.MeasureText(text, SystemFonts.StatusFont, new Size(Theme.Px(320), 0), TextFormatFlags.WordBreak);
                e.ToolTipSize = new Size(size.Width + Theme.Px(16), size.Height + Theme.Px(10));
            };
            t.Draw += delegate(object s, DrawToolTipEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Theme.Surface)) e.Graphics.FillRectangle(b, e.Bounds);
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, SystemFonts.StatusFont, Rectangle.Inflate(e.Bounds, -Theme.Px(8), -Theme.Px(5)), Theme.Text, TextFormatFlags.WordBreak);
            };
            return t;
        }
    }
}
