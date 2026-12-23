// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Small owner-drawn controls that follow Theme and the Windows 11 Settings look: label, slider, toggle switch,
// radio button, rounded button and drop-down, cards, left navigation, confirm dialog.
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

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Mica.Clear(e.Graphics, BackColor);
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
            Mica.Text(e.Graphics, Text, Font, area, Enabled ? ForeColor : Theme.Muted, f);
        }
    }

    // Slider (horizontal, or upright with Vertical) with the TrackBar members the window uses. FillFromZero draws the bar from 0 (for +/- dB ranges).
    class Slider : Control
    {
        int min, max = 10, val;
        bool dragging, hover;
        public bool FillFromZero;
        public bool Vertical;            // minimum at the bottom, maximum at the top
        public bool Dragging { get { return dragging; } }
        public Func<string> ValueText;   // what a screen reader says, e.g. "+3.0 dB"
        public event EventHandler ValueChanged;
        // Raised once per user gesture (mouse release, key press, wheel notch), not on every
        // intermediate ValueChanged during a drag. Card writes belong here; labels belong in ValueChanged.
        public event EventHandler ValueCommitted;

        void RaiseCommitted()
        {
            if (AppLog.Debugging) AppLog.Action(this, "slider to " + (ValueText != null ? ValueText() : val.ToString()) + " on");
            EventHandler h = ValueCommitted;
            if (h != null) h(this, EventArgs.Empty);
        }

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
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Accessible(this); }

        class Accessible : ControlAccessibleObject
        {
            readonly Slider s;
            public Accessible(Slider s) : base(s) { this.s = s; }
            public override AccessibleRole Role { get { return AccessibleRole.Slider; } }
            public override string Value
            {
                get { int v = s.Value; return s.ValueText != null ? s.ValueText() : v.ToString(); }
                set { int v; if (int.TryParse(value, out v)) { s.SetValue(v); s.RaiseCommitted(); } }
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && dragging) { dragging = false; Invalidate(); RaiseCommitted(); }   // Alt+Tab during a drag
        }

        // Positions are measured along the track from its minimum end; At() turns one into a point on the control.
        float Start { get { return Theme.Px(12); } }
        float Length { get { return Math.Max(1, (Vertical ? Height : Width) - 2 * Start); } }

        float PosOf(int v) { return Start + (max == min ? 0 : (v - min) / (float)(max - min) * Length); }

        PointF At(float pos) { return Vertical ? new PointF(Width / 2f, Height - pos) : new PointF(pos, Height / 2f); }

        // The 4 px thick bar between two positions.
        RectangleF Span(float a, float b)
        {
            PointF p = At(a), q = At(b);
            return Vertical ? new RectangleF(p.X - 2, Math.Min(p.Y, q.Y), 4, Math.Abs(q.Y - p.Y))
                            : new RectangleF(Math.Min(p.X, q.X), p.Y - 2, Math.Abs(q.X - p.X), 4);
        }

        void FromMouse(MouseEventArgs e)
        {
            float t = ((Vertical ? Height - e.Y : e.X) - Start) / Length;
            SetValue(min + (int)Math.Round(t * (max - min)));
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Enabled ? Theme.Accent : Theme.Muted;
            using (GraphicsPath track = Theme.RoundRect(Span(Start, Start + Length), 2))
            using (SolidBrush b = new SolidBrush(Theme.Track))
                g.FillPath(b, track);

            bool zeroInside = FillFromZero && min < 0 && max > 0;
            float p = PosOf(val);
            float from = zeroInside ? PosOf(0) : Start;
            if (Math.Abs(p - from) >= 1)
                using (GraphicsPath bar = Theme.RoundRect(Span(from, p), 2))
                using (SolidBrush b = new SolidBrush(fill))
                    g.FillPath(b, bar);
            if (zeroInside)   // small tick at 0 dB
                using (Pen tick = new Pen(Theme.Muted, 1f))
                {
                    PointF z = At(PosOf(0));
                    if (Vertical) g.DrawLine(tick, z.X - 7, z.Y, z.X - 5, z.Y);
                    else g.DrawLine(tick, z.X, z.Y - 7, z.X, z.Y - 5);
                }

            // WinUI thumb: a round 20 px knob with a smaller accent dot that grows on hover and shrinks while dragging.
            float r = Theme.Px(10);
            float dot = dragging ? r * 0.45f : hover ? r * 0.7f : r * 0.6f;
            PointF c = At(p);
            float cx = c.X, cy = c.Y;
            using (SolidBrush b = new SolidBrush(Theme.Thumb)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
            using (Pen edge = new Pen(Theme.Dark ? Theme.CardEdge : Theme.Border, 1f)) g.DrawEllipse(edge, cx - r + 0.5f, cy - r + 0.5f, r * 2 - 1, r * 2 - 1);
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, cx - dot, cy - dot, dot * 2, dot * 2);
            if (Focused && ShowFocusCues) Theme.FocusRing(g, new RectangleF(cx - r - 2, cy - r - 2, (r + 2) * 2, (r + 2) * 2), r + 2);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            dragging = true;
            Capture = true;
            FromMouse(e);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) FromMouse(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDragging = dragging;
            dragging = false;   // before releasing capture, so the capture-lost handler does not commit a second time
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

    // Drop-down with a Windows 11 popup. The stock ComboBox dropdown is a native ComboLBox window
    // (system border, whole-row accent fill for the current item) that cannot be recoloured, so this is
    // a plain control with its own popup Form: Surface background, rounded corners, Hover fill under
    // the mouse and an accent bar beside the current value, as in Windows 11 Settings. Only
    // DropDownList (read-only) is used anywhere; the surface kept is the ComboBox one the settings
    // code already uses: Items, SelectedIndex, SelectedIndexChanged, DropDownStyle.
    class FlatCombo : Control
    {
        public class ItemCollection : System.Collections.IEnumerable
        {
            readonly FlatCombo owner;
            readonly List<object> inner = new List<object>();
            public ItemCollection(FlatCombo o) { owner = o; }
            public int Count { get { return inner.Count; } }
            public object this[int i] { get { return inner[i]; } }
            public void AddRange(object[] items) { if (items != null) inner.AddRange(items); owner.Invalidate(); }
            public void Clear() { inner.Clear(); owner.selectedIndex = -1; owner.ClosePopup(); }
            public int IndexOf(object item) { return inner.IndexOf(item); }
            public System.Collections.IEnumerator GetEnumerator() { return inner.GetEnumerator(); }
        }

        readonly ItemCollection items;
        int selectedIndex = -1;
        FlatComboPopup popup;
        int dismissedAt;   // TickCount of the last close by clicking elsewhere (including on this box)

        public FlatCombo()
        {
            items = new ItemCollection(this);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Height = 32; Width = 160;   // 96-dpi values: DpiScaler scales the control once it is in a table
            Theme.Changed += OnThemeChanged;
        }

        void OnThemeChanged() { ClosePopup(); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { Theme.Changed -= OnThemeChanged; ClosePopup(); }
            base.Dispose(disposing);
        }

        public ItemCollection Items { get { return items; } }
        public ComboBoxStyle DropDownStyle { get; set; }   // only DropDownList is supported
        public bool DroppedDown { get { return popup != null; } }
        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                if (value != selectedIndex && value >= -1 && value < items.Count)
                {
                    selectedIndex = value;
                    Invalidate();
                    EventHandler h = SelectedIndexChanged;
                    if (h != null) h(this, EventArgs.Empty);
                    if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                }
            }
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Accessible(this); }

        class Accessible : ControlAccessibleObject
        {
            readonly FlatCombo c;
            public Accessible(FlatCombo c) : base(c) { this.c = c; }
            public override AccessibleRole Role { get { return AccessibleRole.ComboBox; } }
            public override string Value { get { return c.SelectedItem == null ? "" : c.SelectedItem.ToString(); } }
            public override AccessibleStates State { get { return base.State | (c.DroppedDown ? AccessibleStates.Expanded : AccessibleStates.Collapsed); } }
            public override string DefaultAction { get { return "Open"; } }
            public override void DoDefaultAction() { c.OpenPopup(); }
        }

        // A choice made by the user (not one made by the app to show the card's state).
        internal void Pick(int i)
        {
            if (i >= 0 && i < items.Count) AppLog.Action(this, "chose " + items[i] + " in");
            SelectedIndex = i;
        }

        public object SelectedItem { get { return selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : null; } }
        public event EventHandler SelectedIndexChanged;

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, Theme.Field);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 4))
            {
                using (SolidBrush b = new SolidBrush(Mica.Fill(g, Theme.Field))) g.FillPath(b, gp);
                Color edge = !Enabled ? Theme.CardEdge : DroppedDown ? Theme.Accent : Theme.Border;
                using (Pen p = new Pen(Mica.Stroke(g, edge), 1f)) g.DrawPath(p, gp);
            }
            if (Focused && ShowFocusCues) Theme.FocusRing(g, new RectangleF(1.5f, 1.5f, Width - 3, Height - 3), 3);
            if (selectedIndex >= 0 && selectedIndex < items.Count)
                Mica.Text(g, items[selectedIndex].ToString(), Font,
                    new Rectangle(Theme.Px(12), 0, Math.Max(1, Width - Theme.Px(12) - Theme.Px(32)), Height),
                    Enabled ? Theme.Text : Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            // Chevron only: Windows 11 has no separate grey button box on the right.
            float cx = Width - Theme.Px(16), cy = Height / 2f;
            using (Pen p = new Pen(Enabled ? Theme.Text : Theme.Muted, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new PointF[] { new PointF(cx - 3.5f, cy - 1.5f), new PointF(cx, cy + 2f), new PointF(cx + 3.5f, cy - 1.5f) });
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            // The click on an open drop-down's box first deactivates (closes) the popup; it must not reopen it.
            if (popup != null) ClosePopup();
            else if (Environment.TickCount - dismissedAt > 200) OpenPopup();
            dismissedAt = 0;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled) { base.OnKeyDown(e); return; }
            if (popup != null)
            {
                if (e.KeyCode == Keys.Escape) { ClosePopup(); e.Handled = true; }
                else if (e.KeyCode == Keys.Up) { popup.MoveHover(-1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { popup.MoveHover(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { popup.ChooseHover(); e.Handled = true; }
            }
            else if (e.KeyCode == Keys.Down)
            {
                if (e.Alt) { OpenPopup(); e.Handled = true; }
                else if (selectedIndex < items.Count - 1) { Pick(selectedIndex + 1); e.Handled = true; }
            }
            else if (e.KeyCode == Keys.Up && selectedIndex > 0) { Pick(selectedIndex - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OpenPopup(); e.Handled = true; }
            if (!e.Handled) base.OnKeyDown(e);
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); ClosePopup(); }
        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); ClosePopup(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (!Enabled) ClosePopup(); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        void OpenPopup()
        {
            if (!Enabled || items.Count == 0 || popup != null) return;
            popup = new FlatComboPopup(this);
            popup.ShowPopup();
            Invalidate();
        }

        internal void ClosePopup()
        {
            if (popup != null) { FlatComboPopup p = popup; popup = null; p.ClosePopup(); }
            Invalidate();
        }

        internal void PopupClosed(FlatComboPopup p) { if (popup == p) popup = null; Invalidate(); }
        internal void Dismissed() { if (RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) dismissedAt = Environment.TickCount; }
    }

    // The popup under a FlatCombo: one rounded Surface card, rows of the owner's items.
    class FlatComboPopup : Form
    {
        readonly FlatCombo owner;
        readonly bool glass;   // Acrylic behind the list
        int hover = -1;
        bool closing;

        // While an Acrylic list is open, its window keeps looking active, so its Mica does not turn solid.
        internal static bool HoldsActivation;

        int ItemH { get { return Theme.Px(32); } }
        int Pad { get { return Theme.Px(6); } }

        public FlatComboPopup(FlatCombo o)
        {
            owner = o;
            glass = Mica.On(o);
            hover = o.SelectedIndex;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            Font = o.Font;
            SetStyle(ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, !glass);
            Width = Math.Max(o.Width, Theme.Px(160));
            Height = Pad * 2 + o.Items.Count * ItemH;
            if (!Theme.Win11)   // Windows 11 rounds (and shadows) the window itself
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(0, 0, Width, Height), Theme.Px(6)))
                    Region = new Region(p);
            Deactivate += delegate
            {
                bool elsewhere = !closing;
                if (elsewhere) owner.Dismissed();
                ClosePopup();
                if (elsewhere && glass) ReleaseActivation(owner.FindForm());
            };   // a click anywhere else dismisses it
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
            if (glass) Mica.Acrylic(this);
        }

        // The click went to another program: let the window under the list look inactive after all.
        static void ReleaseActivation(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            f.BeginInvoke((MethodInvoker)delegate
            {
                if (!f.IsDisposed && Form.ActiveForm != f) NativeMethods.SendMessage(f.Handle, 0x0086, IntPtr.Zero, IntPtr.Zero);   // WM_NCACTIVATE
            });
        }

        public void ShowPopup()
        {
            Rectangle b = new Rectangle(owner.PointToScreen(new Point(0, 0)), owner.Size);
            Rectangle wa = Screen.FromControl(owner).WorkingArea;
            int top = b.Bottom + 4;
            if (top + Height > wa.Bottom) top = b.Top - Height - 4;   // open upwards near the bottom of the screen
            Location = new Point(b.X, Math.Max(wa.Top, top));
            if (glass)
            {
                HoldsActivation = true;
                Show(owner.FindForm());   // no fade: window opacity would switch the backdrop off
            }
            else
            {
                Motion.FadeIn(this);
                Show();
            }
        }

        public void ClosePopup()
        {
            if (closing) return;
            closing = true;
            HoldsActivation = false;
            owner.PopupClosed(this);
            Close();
        }

        public void MoveHover(int d) { hover = Math.Max(-1, Math.Min(owner.Items.Count - 1, hover + d)); Invalidate(); }
        public void ChooseHover() { if (hover >= 0) owner.Pick(hover); ClosePopup(); owner.Focus(); }

        int IndexAt(int y)
        {
            if (y < Pad) return -1;
            int i = (y - Pad) / ItemH;
            return i < owner.Items.Count ? i : -1;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!glass) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (glass && !Mica.Buffering(g))
            {
                Mica.Paint(g, ClientSize, delegate(Graphics into) { OnPaint(new PaintEventArgs(into, ClientRectangle)); });
                return;
            }
            Mica.Clear(g, Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!glass)   // on Acrylic, Windows supplies the surface and the rounded edge
            using (GraphicsPath gp = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Px(Theme.Win11 ? 8 : 6)))
            {
                using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillPath(b, gp);
                using (Pen p = new Pen(Theme.Border, 1f)) g.DrawPath(p, gp);
            }
            for (int i = 0; i < owner.Items.Count; i++)
            {
                int y = Pad + i * ItemH;
                if (i == hover)
                    using (GraphicsPath gp = Theme.RoundRect(new RectangleF(Theme.Px(4), y, Width - Theme.Px(8), ItemH), 4))
                    using (SolidBrush b = new SolidBrush(glass ? Color.FromArgb(Theme.Dark ? 24 : 16, Theme.Dark ? Color.White : Color.Black) : Theme.Hover)) g.FillPath(b, gp);
                if (i == owner.SelectedIndex)   // accent bar beside the current value, not a filled row
                    using (GraphicsPath gp = Theme.RoundRect(new RectangleF(Theme.Px(10), y + (ItemH - Theme.Px(18)) / 2f, 3, Theme.Px(18)), 1.5f))
                    using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, gp);
                Mica.Text(g, owner.Items[i].ToString(), Font,
                    new Rectangle(Theme.Px(24), y, Math.Max(1, Width - Theme.Px(24) - Theme.Px(8)), ItemH),
                    Enabled ? Theme.Text : Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Y);
            if (i != hover) { hover = i; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            int i = IndexAt(e.Y);
            if (i >= 0) owner.Pick(i);
            ClosePopup();
            owner.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { ClosePopup(); owner.Focus(); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { MoveHover(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { MoveHover(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { ChooseHover(); e.Handled = true; }
            if (!e.Handled) base.OnKeyDown(e);
        }
    }

    // Shared drawing for the check box and the radio button.
    static class Glyph
    {
        public static void Draw(Control c, Graphics g, bool radio, bool isChecked, bool hover)
        {
            Mica.Clear(g, c.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool on = c.Enabled;
            int size = Theme.Px(radio ? 20 : 18);
            float k = size / 18f;   // the check mark below is drawn in 18 px units
            int y = (c.Height - size) / 2;
            RectangleF box = new RectangleF(1.5f, y + 0.5f, size - 1, size - 1);
            Color edge = !on ? Theme.Border : (isChecked || hover) ? Theme.Accent : Theme.Muted;
            Color fill = !on ? Theme.Surface : isChecked ? Theme.Accent : Theme.Field;
            if (isChecked && !on) fill = Theme.Border;

            if (radio)
            {
                // Windows 11: unchecked = thin outline; checked = accent disc with a smaller dot
                // (black in dark themes, OnAccent in light).
                if (isChecked)
                {
                    using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Border)) g.FillEllipse(b, box);
                    using (SolidBrush b = new SolidBrush(on ? Theme.OnAccentIndicator : Theme.Muted))
                        g.FillEllipse(b, box.X + 4f * k, box.Y + 4f * k, box.Width - 8f * k, box.Height - 8f * k);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Mica.Fill(g, on ? Theme.Field : Theme.Surface))) g.FillEllipse(b, box);
                    using (Pen p = new Pen(on ? (hover ? Theme.Text : Theme.Strong) : Theme.Border, 1.2f)) g.DrawEllipse(p, box);
                }
            }
            else
            {
                using (GraphicsPath path = Theme.RoundRect(box, 3))
                {
                    using (SolidBrush b = new SolidBrush(Mica.Fill(g, fill))) g.FillPath(b, path);
                    using (Pen p = new Pen(edge, 1.3f)) g.DrawPath(p, path);
                }
                if (isChecked)
                    using (Pen p = new Pen(on ? Theme.OnAccentIndicator : Theme.Muted, 2f))
                        g.DrawLines(p, new PointF[] { new PointF(box.X + 3.5f * k, box.Y + 7.5f * k), new PointF(box.X + 6.3f * k, box.Y + 10.5f * k), new PointF(box.X + 11.5f * k, box.Y + 4.5f * k) });
            }

            int gap = Theme.Px(8);
            Rectangle textRect = new Rectangle(size + gap, 0, Math.Max(1, c.Width - size - gap), c.Height);
            Mica.Text(g, c.Text, c.Font, textRect, on ? c.ForeColor : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (c.Focused && Control_ShowFocus(c))
            {
                Theme.FocusRing(g, new RectangleF(1, 1, c.Width - 2, c.Height - 2), Theme.Px(4));
            }
        }

        static bool Control_ShowFocus(Control c) { return c is FlatCheck ? ((FlatCheck)c).FocusCues : ((FlatRadio)c).FocusCues; }

        public static Size Preferred(Control c)
        {
            Size ts = TextRenderer.MeasureText(string.IsNullOrEmpty(c.Text) ? " " : c.Text, c.Font);
            return new Size(Theme.Px(20 + 8 + 6) + ts.Width, Math.Max(Theme.Px(24), ts.Height + 6));
        }
    }

    // Windows 11 toggle switch. The title sits on the left, an optional grey description under it, and the
    // switch (with an On/Off word when there is room) on the right edge. Same members as a CheckBox.
    class FlatCheck : CheckBox
    {
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            AppLog.Action(this, "clicked switch");
        }

        bool hover;
        public string Sub;   // optional second line
        public bool FocusCues { get { return ShowFocusCues; } }
        public FlatCheck() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        float knob = -1;   // 0 = off side, 1 = on side; -1 = not drawn yet
        Timer slide;

        void Slide()
        {
            float target = Checked ? 1f : 0f;
            knob = target > knob ? Math.Min(target, knob + 0.2f) : Math.Max(target, knob - 0.2f);
            if (knob == target) slide.Stop();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && slide != null) slide.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool on = Enabled;
            int sw = Theme.Px(40), sh = Theme.Px(20);
            Rectangle track = new Rectangle(Width - sw - Theme.Px(2), (Height - sh) / 2, sw, sh);

            // state word ("On"/"Off") left of the switch when the row is wide enough
            int textRight = track.X - Theme.Px(10);
            if (Width >= Theme.Px(230))
            {
                Rectangle w = new Rectangle(track.X - Theme.Px(44), 0, Theme.Px(38), Height);
                Mica.Text(g, L.T(Checked ? L.K("common.on") : L.K("common.off")), Font, w, on ? Theme.Text : Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                textRight = w.X - Theme.Px(6);
            }

            Color fg = on ? ForeColor : Theme.Muted;
            Rectangle area = new Rectangle(Theme.Px(2), 0, Math.Max(1, textRight - Theme.Px(2)), Height);
            const TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            if (string.IsNullOrEmpty(Sub))
                Mica.Text(g, Text, Font, area, fg, tf | TextFormatFlags.VerticalCenter);
            else
            {
                int th = TextRenderer.MeasureText("Ag", Font).Height;
                using (Font small = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1f)))
                {
                    int sh2 = TextRenderer.MeasureText("Ag", small).Height;
                    int top = (Height - th - sh2 - 1) / 2;
                    Mica.Text(g, Text, Font, new Rectangle(area.X, top, area.Width, th), fg, tf | TextFormatFlags.Top);
                    Mica.Text(g, Sub, small, new Rectangle(area.X, top + th + 1, area.Width, sh2), Enabled ? Theme.Secondary : Theme.Muted, tf | TextFormatFlags.Top);
                }
            }

            // the switch
            using (GraphicsPath tp = Theme.RoundRect(new RectangleF(track.X + 0.5f, track.Y + 0.5f, track.Width - 1, track.Height - 1), track.Height / 2f))
            {
                if (Checked)
                    using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Border)) g.FillPath(b, tp);
                else
                    using (Pen p = new Pen(on ? (hover ? Theme.Text : Theme.Strong) : Theme.Border, 1.2f)) g.DrawPath(p, tp);
            }
            float d = (hover && on ? 14f : 12f) * track.Height / 20f;
            float cy = track.Y + track.Height / 2f;
            if (knob < 0 || slide == null || !slide.Enabled) knob = Checked ? 1f : 0f;
            float off = track.X + track.Height / 2f + 1f, onX = track.Right - track.Height / 2f - 1f;
            float cx = off + (onX - off) * knob;
            // On knob is black in dark themes (OnAccentIndicator) and the off knob is the light
            // Strong grey, as in Windows dark; both fall back to OnAccent / Border when disabled.
            using (SolidBrush b = new SolidBrush(Checked ? (on ? Theme.OnAccentIndicator : Theme.Muted) : (on ? Theme.Strong : Theme.Border)))
                g.FillEllipse(b, cx - d / 2f, cy - d / 2f, d, d);
            if (Focused && ShowFocusCues) Theme.FocusRing(g, new RectangleF(1, 1, Width - 2, Height - 2), Theme.Px(4));
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size ts = TextRenderer.MeasureText(string.IsNullOrEmpty(Text) ? " " : Text, Font);
            return new Size(ts.Width + Theme.Px(40 + 18), string.IsNullOrEmpty(Sub) ? Math.Max(Theme.Px(28), ts.Height + 8) : Theme.Px(48));
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            if (IsHandleCreated && Visible && knob >= 0 && NativeMethods.AnimationsEnabled())
            {
                if (slide == null) { slide = new Timer(); slide.Interval = 15; slide.Tick += delegate { Slide(); }; }
                slide.Start();
            }
            Invalidate();
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    class FlatRadio : RadioButton
    {
        protected override void OnClick(EventArgs e)
        {
            AppLog.Action(this, "selected");
            base.OnClick(e);
        }

        bool hover;
        public bool FocusCues { get { return ShowFocusCues; } }
        public FlatRadio() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Glyph.Draw(this, e.Graphics, true, Checked, hover);
        }
        public override Size GetPreferredSize(Size proposedSize) { return Glyph.Preferred(this); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // Windows 11 Settings style navigation: a list of pages on the left (icon + name, accent bar on the selected one),
    // the page title on top of the content. Pages are plain Panels, like the tabs before.
    class NavHost : Control
    {
        static int HeaderH { get { return Theme.Px(60); } }
        static int NavW { get { return Theme.Px(188); } }
        static int ItemH { get { return Theme.Px(40); } }
        readonly List<string> names = new List<string>();
        readonly List<string> icons = new List<string>();
        readonly List<Panel> pages = new List<Panel>();
        int sel, hot = -1;
        readonly HashSet<int> badges = new HashSet<int>();

        public int Selected { get { return sel; } }

        // A small accent dot on a navigation entry (used for "new error in the log").
        public void SetBadge(int index, bool on)
        {
            if (on ? badges.Add(index) : badges.Remove(index)) Invalidate();
        }

        public NavHost()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Dock = DockStyle.Fill;
        }

        public override Rectangle DisplayRectangle { get { return new Rectangle(NavW, HeaderH, Math.Max(0, Width - NavW), Math.Max(0, Height - HeaderH)); } }

        // glyph: a code point of Segoe Fluent Icons / Segoe MDL2 Assets, e.g. "\uE767" (volume)
        public Panel AddPage(string name, string glyph)
        {
            Panel p = new SmoothPanel();
            p.Dock = DockStyle.Fill;
            p.Tag = "page";
            p.Visible = pages.Count == 0;
            names.Add(name);
            icons.Add(glyph);
            pages.Add(p);
            Controls.Add(p);
            Invalidate();
            return p;
        }

        public void SelectTab(int i)
        {
            if (i >= 0 && i < pages.Count && i != sel) AppLog.Debug("ui: opened page \"" + L.ToEnglish(names[i]) + "\"");
            if (i < 0 || i >= pages.Count || i == sel) return;
            sel = i;
            badges.Remove(i);
            for (int k = 0; k < pages.Count; k++) pages[k].Visible = k == sel;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Selection, i);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Accessible(this); }

        // The entries are drawn, not child controls, so describe them to screen readers here.
        class Accessible : ControlAccessibleObject
        {
            readonly NavHost n;
            public Accessible(NavHost n) : base(n) { this.n = n; }
            public override AccessibleRole Role { get { return AccessibleRole.PageTabList; } }
            public override string Name { get { return L.T("nav.pages"); } set { } }
            public override int GetChildCount() { return n.names.Count; }
            public override AccessibleObject GetChild(int index) { return new Entry(n, index, this); }
            public override AccessibleObject GetSelected() { return GetChild(n.sel); }
            public override AccessibleObject GetFocused() { return n.Focused ? GetChild(n.sel) : null; }
        }

        class Entry : AccessibleObject
        {
            readonly NavHost n; readonly int i; readonly AccessibleObject parent;
            public Entry(NavHost n, int i, AccessibleObject parent) { this.n = n; this.i = i; this.parent = parent; }
            public override string Name { get { return n.badges.Contains(i) ? L.F("nav.new_errors", n.names[i]) : n.names[i]; } set { } }
            public override AccessibleRole Role { get { return AccessibleRole.PageTab; } }
            public override AccessibleObject Parent { get { return parent; } }
            public override Rectangle Bounds { get { return n.RectangleToScreen(n.ItemRect(i)); } }
            public override AccessibleStates State
            {
                get { return AccessibleStates.Selectable | (i == n.sel ? AccessibleStates.Selected | (n.Focused ? AccessibleStates.Focused : AccessibleStates.None) : AccessibleStates.None); }
            }
            public override string DefaultAction { get { return "Open"; } }
            public override void DoDefaultAction() { n.SelectTab(i); }
        }

        Rectangle ItemRect(int i)
        {
            int m = Theme.Px(8);
            return new Rectangle(m, Theme.Px(10) + i * (ItemH + Theme.Px(2)), NavW - 2 * m, ItemH);
        }

        int HitItem(Point p)
        {
            for (int i = 0; i < names.Count; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        // After a theme change: Mica needs its own buffer instead of the built-in double buffer.
        public void RefreshMica()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer, !Mica.Active);
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RefreshMica(); }

        // Windows can drop what was painted before the window was on screen, leaving black patches.
        // Hiding and showing the page (what switching tabs does) makes all of it paint again.
        public void RepaintPage()
        {
            if (!Mica.Active || sel >= pages.Count) return;
            Form f = FindForm();
            Control focused = f == null ? null : f.ActiveControl;
            pages[sel].Visible = false;
            pages[sel].Visible = true;
            if (focused != null && focused.CanFocus) focused.Focus();
            Invalidate(true);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.Active) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Active) Mica.Paint(e.Graphics, ClientSize, delegate(Graphics g) { Draw(g, true); });
            else
            {
                e.Graphics.Clear(Theme.Back);
                Draw(e.Graphics, false);
            }
        }

        void Draw(Graphics g, bool mica)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // On Mica the highlights are a translucent wash, so the backdrop stays visible through them.
            Color selFill = mica ? Color.FromArgb(Theme.Dark ? 24 : 14, Theme.Dark ? Color.White : Color.Black) : Theme.NavSel;
            Color hotFill = mica ? Color.FromArgb(Theme.Dark ? 14 : 8, Theme.Dark ? Color.White : Color.Black) : Theme.NavHover;
            Font icon = Theme.IconFont(11f);
            using (Font body = Theme.UiFont(Theme.BodyPt))
            {
                for (int i = 0; i < names.Count; i++)
                {
                    Rectangle r = ItemRect(i);
                    if (i == sel || i == hot)
                        using (GraphicsPath gp = Theme.RoundRect(r, Theme.Px(4)))
                        using (SolidBrush b = new SolidBrush(i == sel ? selFill : hotFill))
                            g.FillPath(b, gp);
                    if (i == sel)
                        using (GraphicsPath pill = Theme.RoundRect(new RectangleF(r.X + Theme.Px(3), r.Y + (r.Height - Theme.Px(16)) / 2f, Theme.Px(3), Theme.Px(16)), Theme.Px(2)))
                        using (SolidBrush b = new SolidBrush(Theme.Accent))
                            g.FillPath(b, pill);
                    int textX = r.X + Theme.Px(16);
                    if (icon != null)
                    {
                        Rectangle iconBox = new Rectangle(r.X + Theme.Px(12), r.Y, Theme.Px(24), r.Height);
                        if (mica) Mica.DrawText(g, icons[i], icon, iconBox, Theme.Text, true);
                        else Mica.Text(g, icons[i], icon, iconBox, Theme.Text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        textX = r.X + Theme.Px(44);
                    }
                    Rectangle nameBox = new Rectangle(textX, r.Y, r.Right - textX, r.Height);
                    if (mica) Mica.DrawText(g, names[i], body, nameBox, Theme.Text, false);
                    else Mica.Text(g, names[i], body, nameBox, Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    if (badges.Contains(i))
                        using (SolidBrush b = new SolidBrush(Theme.Accent))
                            g.FillEllipse(b, r.Right - Theme.Px(20), r.Y + (r.Height - Theme.Px(8)) / 2f, Theme.Px(8), Theme.Px(8));
                    if (i == sel && Focused && ShowFocusCues) Theme.FocusRing(g, r, Theme.Px(4));
                }
            }
            if (icon != null) icon.Dispose();
            if (sel >= 0 && sel < names.Count)
                using (Font title = Theme.TitleFont(21f))
                {
                    Rectangle box = new Rectangle(NavW + Theme.Px(16), 0, Math.Max(1, Width - NavW - Theme.Px(16)), HeaderH);
                    if (mica) Mica.DrawText(g, names[sel], title, box, Theme.Text, false);
                    else Mica.Text(g, names[sel], title, box, Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = HitItem(e.Location);
            if (i >= 0) { Focus(); SelectTab(i); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = HitItem(e.Location);
            if (i != hot) { hot = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys key)
        {
            Keys k = key & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Left) { SelectTab(sel - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Right) { SelectTab(sel + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { SelectTab(0); e.Handled = true; }
            else if (e.KeyCode == Keys.End) { SelectTab(pages.Count - 1); e.Handled = true; }
            base.OnKeyDown(e);
        }
    }

    // Rounded button in the Windows 11 style. Colours come from the ordinary Button properties that Theme.Apply sets
    // (BackColor, ForeColor, FlatAppearance), so tags such as "plain", "seg" and "accent" keep working.
    class FlatButton : Button
    {
        bool hover, down;

        // Logged before the handlers run, so the line stands above whatever the button does.
        protected override void OnClick(EventArgs e)
        {
            AppLog.Action(this, "clicked");
            base.OnClick(e);
        }

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = !Enabled ? Theme.Surface : down ? FlatAppearance.MouseDownBackColor : hover ? FlatAppearance.MouseOverBackColor : BackColor;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (GraphicsPath gp = Theme.RoundRect(r, 4))
            {
                // "plain" buttons have no fill of their own at rest
                bool bare = FlatAppearance.BorderSize == 0 && Enabled && !hover && !down && Tag as string == "plain" && Mica.Buffering(g);
                using (SolidBrush b = new SolidBrush(bare ? Color.Transparent : Mica.Fill(g, fill))) g.FillPath(b, gp);
                if (FlatAppearance.BorderSize > 0)
                    using (Pen p = new Pen(Mica.Stroke(g, Enabled ? FlatAppearance.BorderColor : Theme.CardEdge), 1f)) g.DrawPath(p, gp);
            }
            ContentAlignment a = TextAlign;
            bool left = a == ContentAlignment.TopLeft || a == ContentAlignment.MiddleLeft || a == ContentAlignment.BottomLeft;
            Rectangle area = new Rectangle(Padding.Left + 1, 0, Math.Max(1, Width - Padding.Horizontal - 2), Height);
            Mica.Text(g, Text, Font, area, Enabled ? ForeColor : Theme.Muted,
                (left ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) Theme.FocusRing(g, new RectangleF(1.5f, 1.5f, Width - 3, Height - 3), 3);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size ts = TextRenderer.MeasureText(string.IsNullOrEmpty(Text) ? " " : Text, Font);
            return new Size(Math.Max(Theme.Px(80), ts.Width + Padding.Horizontal + Theme.Px(28)), Math.Max(Theme.Px(32), ts.Height + Theme.Px(12)));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // 2 px row separator in Theme.Separator, painted as its own control so it is never covered by
    // the opaque background of the rows above and below it (a line drawn in the card's background
    // sits underneath the row controls and disappears).
    class CardSeparator : Control
    {
        // Margin must be 0: the default 3 px margin pushed a 2 px separator row 3 px down into
        // the next row, so the line floated above the next row instead of sitting on the boundary.
        public CardSeparator() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Margin = new Padding(0); }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            if (Mica.Buffering(e.Graphics)) { e.Graphics.Clear(Color.Transparent); return; }   // on Mica: a cut in the card
            using (SolidBrush b = new SolidBrush(Theme.Separator)) e.Graphics.FillRectangle(b, new Rectangle(0, 0, Width, Height));
        }
    }

    // A one-pixel divider that also shows on a translucent backdrop.
    class Rule : Control
    {
        public Rule() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); TabStop = false; }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            using (SolidBrush b = new SolidBrush(Mica.Stroke(e.Graphics, Theme.Border))) e.Graphics.FillRectangle(b, ClientRectangle);
        }
    }

    // A group of setting rows on a rounded card (like the cards in the Windows 11 Settings app). Row heights are
    // fixed so the card knows its own height; Divider(row) adds a 2 px separator row under a row.
    // Containers that paint into a buffer first. Without it a repaint clears the area on screen before drawing
    // it again, which shows as flicker while a slider changes.
    class SmoothPanel : Panel
    {
        public SmoothPanel() { DoubleBuffered = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.Backdrop(this, e)) base.OnPaintBackground(e); }
    }

    class SmoothFlowPanel : FlowLayoutPanel
    {
        public SmoothFlowPanel() { DoubleBuffered = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.Backdrop(this, e)) base.OnPaintBackground(e); }
    }

    // A table cell that places a drop-down itself: centred in the row, at most 200 px wide (96 dpi). Leaving that to
    // the table (anchors plus a MaximumSize) made the Smart Volume mode box vanish on a real Windows machine.
    class ComboHost : SmoothPanel
    {
        readonly FlatCombo combo;

        public ComboHost(FlatCombo combo)
        {
            this.combo = combo;
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            Controls.Add(combo);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Theme.Px(32), left = Theme.Px(3);
            int w = Math.Max(0, Math.Min(Width - 2 * left, Theme.Px(200)));
            combo.SetBounds(left, (Height - h) / 2, w, h);
        }
    }

    class CardTable : TableLayoutPanel
    {
        int used;
        readonly List<int> dividers = new List<int>();   // fallback only, for a Divider() on a row that is not the last yet
        readonly List<CardSeparator> separators = new List<CardSeparator>();

        public CardTable()
        {
            Tag = "card";
            Padding = new Padding(12, 6, 12, 6);
            Margin = new Padding(0, 0, 0, 8);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        // Adds a row of the given height and returns its index.
        public int NewRow(int height)
        {
            int r = RowCount;
            RowCount = r + 1;
            RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            used += height;
            Height = used + Padding.Vertical;
            return r;
        }

        public void Divider(int row)
        {
            // Every call site adds the separator straight after its row, so the separator is a
            // new 2 px row at the end (a TableLayoutPanel cannot insert a row in the middle).
            if (row < 0 || row != RowCount - 1) { dividers.Add(row); return; }
            int r = NewRow(2);
            CardSeparator sep = new CardSeparator();
            sep.Margin = new Padding(0);
            sep.Dock = DockStyle.Fill;
            Controls.Add(sep, 0, r);
            if (ColumnCount > 0) SetColumnSpan(sep, ColumnCount);
            separators.Add(sep);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // Windows 11 separators run edge to edge, but TableLayoutPanel insets every cell by
            // Padding: stretch the separator rows to the full card width after each layout.
            foreach (CardSeparator sep in separators)
                if (sep.Left != 0 || sep.Width != Width)
                {
                    sep.SuspendLayout();
                    sep.SetBounds(0, sep.Top, Width, sep.Height);
                    sep.ResumeLayout(false);
                }
        }

        // After the row styles were scaled: the card is exactly its rows plus its padding.
        public void RefreshHeight()
        {
            int h = 0;
            foreach (RowStyle rs in RowStyles) if (rs.SizeType == SizeType.Absolute) h += (int)rs.Height;
            Height = h + Padding.Vertical;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaintBackground)) return;
            Graphics g = e.Graphics;
            bool mica = Mica.Buffering(g);
            Mica.Clear(g, Parent != null ? Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Px(4)))
            {
                using (SolidBrush b = new SolidBrush(mica ? Mica.CardFill : BackColor)) g.FillPath(b, gp);
                using (Pen p = new Pen(mica ? Mica.CardEdge : Theme.CardEdge, 1f)) g.DrawPath(p, gp);
            }
            g.SmoothingMode = SmoothingMode.None;
            // Row heights as laid out right now (they are scaled with the display DPI, so they are not the numbers passed to NewRow).
            int[] heights = GetRowHeights();
            if (mica) g.CompositingMode = CompositingMode.SourceCopy;   // cut the line out instead of painting it
            using (Pen p = new Pen(mica ? Color.Transparent : Theme.Separator, 2f))
                foreach (int row in dividers)
                    if (row >= 0 && row < heights.Length)
                    {
                        int y = Padding.Top;
                        for (int i = 0; i <= row; i++) y += heights[i];
                        g.DrawLine(p, 1, y - 1, Width - 2, y - 1);
                    }
        }
    }

    // Vertical, scrolling stack of cards (also the quick panel's profile list). The native scroll bar is not used:
    // the cards sit in an inner panel clipped to this panel and shifted by the scroll offset, and a FluentScrollBar
    // sits in a 12 px lane on the right. The lane is reserved whether the bar is showing or not, so showing it never
    // pushes the cards sideways (no horizontal bar, no jitter).
    class CardStack : Panel, IScrollSource
    {
        readonly FlowLayoutPanel inner = new SmoothFlowPanel();
        readonly FluentScrollBar bar;
        int offset, wheelRest;

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.Backdrop(this, e)) base.OnPaintBackground(e); }

        public int Offset { get { return offset; } }
        public int MaxOffset { get { return Math.Max(0, ContentHeight - ClientSize.Height); } }
        public int ContentHeight
        {
            get
            {
                int h = inner.Padding.Vertical;
                foreach (Control c in inner.Controls) h += c.Height + c.Margin.Vertical;
                return h;
            }
        }

        int IScrollSource.ScrollPos { get { return offset; } }
        int IScrollSource.ViewSize { get { return ClientSize.Height; } }
        int IScrollSource.ContentSize { get { return ContentHeight; } }
        int IScrollSource.SmallStep { get { return Theme.Px(16); } }
        void IScrollSource.ScrollTo(int pos) { SetOffset(pos); }

        public CardStack() : this(new Padding(16, 2, 0, 12)) { }

        public CardStack(Padding content)
        {
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            inner.FlowDirection = FlowDirection.TopDown;
            inner.WrapContents = false;
            inner.Padding = content;
            Controls.Add(inner);   // wheel events bubble from the inner panel to this one
            bar = new FluentScrollBar(this);
            Controls.Add(bar);
            Watch(inner);
            MouseWheel += OnWheel;
        }

        public void AddCard(Control c) { inner.Controls.Add(c); Fit(); }

        // Keyboard focus moving to a control that is scrolled out of view brings it into view (the stock AutoScroll
        // did this; a custom scroll offset has to do it itself).
        void Watch(Control c)
        {
            c.GotFocus += OnChildFocus;
            c.ControlAdded += delegate(object s, ControlEventArgs e) { Watch(e.Control); };
            foreach (Control child in c.Controls) Watch(child);
        }

        void OnChildFocus(object sender, EventArgs e)
        {
            if (MouseButtons != MouseButtons.None) return;   // a click must not move the control from under the pointer
            Control c = (Control)sender;
            if (!c.IsHandleCreated) return;
            Rectangle r = RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
            int margin = Theme.Px(8);
            if (r.Top < margin) SetOffset(offset + r.Top - margin);
            else if (r.Bottom > ClientSize.Height - margin) SetOffset(offset + Math.Min(r.Top - margin, r.Bottom - ClientSize.Height + margin));
        }

        // Proportional to the wheel delta, so precision touchpads (many small deltas) scroll smoothly instead of
        // jumping a full notch for each message.
        void OnWheel(object sender, MouseEventArgs e)
        {
            int lines = SystemInformation.MouseWheelScrollLines;   // -1 means "one screen at a time"
            int notch = lines < 0 ? ClientSize.Height : Theme.Px(16) * lines;
            wheelRest += e.Delta * notch;
            int move = wheelRest / 120;
            wheelRest -= move * 120;
            SetOffset(offset - move);
            ((HandledMouseEventArgs)e).Handled = true;
        }

        public void SetOffset(int value)
        {
            int next = Math.Max(0, Math.Min(MaxOffset, value));
            if (next != offset) CloseDropDowns(inner);   // an open drop-down would stay behind while its box moves away
            offset = next;
            inner.Top = -offset;
            bar.Invalidate();
            bar.Reveal();
        }

        static void CloseDropDowns(Control c)
        {
            FlatCombo combo = c as FlatCombo;
            if (combo != null) combo.ClosePopup();
            foreach (Control child in c.Controls) CloseDropDowns(child);
        }

        protected override void OnLayout(LayoutEventArgs levent) { Fit(); base.OnLayout(levent); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }

        void Fit()
        {
            if (bar == null || ClientSize.Width < 60 || ClientSize.Height < 10) return;
            int lane = Theme.Px(12);
            inner.Left = 0;
            inner.Width = ClientSize.Width - lane;
            inner.Height = ContentHeight;
            int w = inner.ClientSize.Width - inner.Padding.Horizontal;   // left + right padding (right is 0, so Left * 2 was 16 px too narrow)
            foreach (Control c in inner.Controls) c.Width = w - c.Margin.Horizontal;
            // Placed here (not docked) so DpiScaler cannot scale the lane a second time.
            bar.SetBounds(ClientSize.Width - lane, 0, lane, ClientSize.Height);
            int next = Math.Max(0, Math.Min(MaxOffset, offset));
            if (next != offset) SetOffset(next); else { inner.Top = -offset; bar.Invalidate(); }
        }
    }

    // Row heading with a grey description under it (like "Mono audio / Combine left and right..." in Settings).
    class RowTitle : Control
    {
        public string Sub;
        // Margin 0 (not the 3 px default): switch rows zero their margin too, so pair-row and
        // switch-row text start at the same inset from the card edge.
        public RowTitle() { Margin = new Padding(0); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            const TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.Top;
            Color fg = Enabled ? ForeColor : Theme.Muted;
            if (string.IsNullOrEmpty(Sub))
            {
                Mica.Text(g, Text, Font, new Rectangle(Theme.Px(2), 0, Width - Theme.Px(2), Height), fg, (tf & ~TextFormatFlags.Top) | TextFormatFlags.VerticalCenter);
                return;
            }
            int th = TextRenderer.MeasureText("Ag", Font).Height;
            using (Font small = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1f)))
            {
                int sh = TextRenderer.MeasureText("Ag", small).Height;
                int top = (Height - th - sh - 1) / 2;
                Mica.Text(g, Text, Font, new Rectangle(Theme.Px(2), top, Width - Theme.Px(2), th), fg, tf);
                Mica.Text(g, Sub, small, new Rectangle(Theme.Px(2), top + th + 1, Width - Theme.Px(2), sh), Enabled ? Theme.Secondary : Theme.Muted, tf);
            }
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    }

    // Small rounded square showing the Windows accent colour (the Appearance row on the Profiles page).
    class Swatch : Control
    {
        public Swatch() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 4))
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, gp);
                using (Pen p = new Pen(Theme.Border, 1f)) g.DrawPath(p, gp);
            }
        }
    }

    // Scales a window that was laid out in 96-dpi pixels to the display scale, once, right after it was built.
    // WinForms' own AutoScale only runs for forms that go through SuspendLayout/ResumeLayout the way the designer
    // does, and it never ran for these hand-built windows, so the layout stayed small while the text grew. This does
    // the same job explicitly: bounds, margins, padding, minimum sizes and the table layouts' fixed rows and columns.
    static class DpiScaler
    {
        static int S(int v, float f) { return (int)Math.Round(v * f); }
        static Padding S(Padding p, float f) { return new Padding(S(p.Left, f), S(p.Top, f), S(p.Right, f), S(p.Bottom, f)); }

        public static void Apply(Control root, float f)
        {
            if (f < 1.01f) return;
            root.SuspendLayout();
            try
            {
                Form form = root as Form;
                if (form != null) form.ClientSize = new Size(S(form.ClientSize.Width, f), S(form.ClientSize.Height, f));
                ScaleChildren(root, f);
            }
            finally { root.ResumeLayout(true); }
        }

        static void ScaleChildren(Control parent, float f)
        {
            foreach (Control c in parent.Controls)
            {
                c.SuspendLayout();
                c.Margin = S(c.Margin, f);
                c.Padding = S(c.Padding, f);
                if (c.MinimumSize != Size.Empty) c.MinimumSize = new Size(S(c.MinimumSize.Width, f), S(c.MinimumSize.Height, f));
                if (c.MaximumSize != Size.Empty) c.MaximumSize = new Size(S(c.MaximumSize.Width, f), S(c.MaximumSize.Height, f));
                // A docked control's position and its filling dimension belong to its parent's layout (and the pages of a NavHost
                // are already placed in real pixels): scaling them again moved the first page away until the next tab switch.
                // Only the dimension the dock edge keeps (the height of a bottom bar, the width of a left bar) is scaled.
                if (c.Dock == DockStyle.None)
                {
                    // Inside a table or flow layout the position is the layout's business; only the size is ours.
                    if (parent is TableLayoutPanel || parent is FlowLayoutPanel) c.Size = new Size(S(c.Width, f), S(c.Height, f));
                    else c.Bounds = new Rectangle(S(c.Left, f), S(c.Top, f), S(c.Width, f), S(c.Height, f));
                }
                else if (c.Dock == DockStyle.Top || c.Dock == DockStyle.Bottom) c.Height = S(c.Height, f);
                else if (c.Dock == DockStyle.Left || c.Dock == DockStyle.Right) c.Width = S(c.Width, f);
                TableLayoutPanel t = c as TableLayoutPanel;
                if (t != null)
                {
                    foreach (RowStyle rs in t.RowStyles) if (rs.SizeType == SizeType.Absolute) rs.Height = (float)Math.Round(rs.Height * f);
                    foreach (ColumnStyle cs in t.ColumnStyles) if (cs.SizeType == SizeType.Absolute) cs.Width = (float)Math.Round(cs.Width * f);
                }
                ScaleChildren(c, f);
                CardTable card = c as CardTable;
                if (card != null) card.RefreshHeight();
                c.ResumeLayout(false);
            }
        }
    }

    // Questions and messages in the current theme (the stock MessageBox cannot be made dark).
    static class ThemedDialog
    {
        public static bool Confirm(IWin32Window owner, string text) { return Show(owner, text, true) == DialogResult.Yes; }

        public static void Info(IWin32Window owner, string text) { Show(owner, text, false); }

        static DialogResult Show(IWin32Window owner, string text, bool question)
        {
            using (Form f = new MicaForm())
            {
                f.Text = "OpenAE5";
                f.AutoScaleMode = AutoScaleMode.None;   // scaled by DpiScaler below
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
                f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = owner == null;
                f.Font = Theme.UiFont(Theme.BodyPt);
                // Measured text is in real pixels; the layout below is in 96-dpi units until DpiScaler runs.
                Size need = TextRenderer.MeasureText(text, f.Font, new Size((int)(360 * Theme.Scale), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int h = Math.Max(44, (int)Math.Ceiling(need.Height / Theme.Scale) + 8);
                f.ClientSize = new Size(396, h + 80);
                Lbl l = new Lbl();
                l.Text = text;
                l.SetBounds(18, 16, 360, h);
                Button first = new FlatButton(); first.Text = L.T(question ? L.K("common.yes") : L.K("common.ok")); first.Tag = "accent";
                first.SetBounds(question ? 206 : 298, h + 32, 80, 32); first.DialogResult = question ? DialogResult.Yes : DialogResult.OK;
                f.Controls.Add(l); f.Controls.Add(first);
                Button no = null;
                if (question)
                {
                    no = new FlatButton(); no.Text = L.T("common.no"); no.SetBounds(298, h + 32, 80, 32); no.DialogResult = DialogResult.No;
                    f.Controls.Add(no);
                }
                f.AcceptButton = question ? no : first;   // Enter must not confirm a destructive question
                f.CancelButton = question ? no : first;
                DpiScaler.Apply(f, Theme.Scale);
                Theme.Apply(f);
                Mica.Prepare(f);
                AppLog.Debug("dialog: " + L.ToEnglish(text));
                DialogResult answer = owner == null ? f.ShowDialog() : f.ShowDialog(owner);
                AppLog.Debug("dialog answered: " + answer);
                return answer;
            }
        }
    }
}
