// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The list and the log view that can sit on Mica: everything they show is painted with an alpha channel.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace OpenAE5
{
    // A stock ListBox (keyboard, selection and accessibility are Windows') with Windows 11 rows: subtle fill and an
    // accent bar. On Mica it also takes over WM_PAINT, because the native control paints without alpha.
    class GlassList : ListBox
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PaintStruct
        {
            public IntPtr Hdc;
            public int Erase, Left, Top, Right, Bottom, Restore, IncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved;
        }

        [DllImport("user32.dll")]
        static extern IntPtr BeginPaint(IntPtr hWnd, out PaintStruct ps);
        [DllImport("user32.dll")]
        static extern bool EndPaint(IntPtr hWnd, ref PaintStruct ps);

        public GlassList() { DrawMode = DrawMode.OwnerDrawFixed; }

        protected override void WndProc(ref Message m)
        {
            if (!Mica.On(this)) { base.WndProc(ref m); return; }
            if (m.Msg == 0x0014) { m.Result = (IntPtr)1; return; }   // WM_ERASEBKGND: WM_PAINT covers everything
            if (m.Msg == 0x000F) { PaintGlass(); return; }           // WM_PAINT
            base.WndProc(ref m);
            // Messages after which the native list may have drawn or scrolled by itself.
            switch (m.Msg)
            {
                case 0x0005: case 0x0007: case 0x0008:                             // size, focus
                case 0x0100: case 0x0102: case 0x0115: case 0x020A:                // keys, scroll, wheel
                case 0x0201: case 0x0202:                                          // mouse button
                case 0x0180: case 0x0181: case 0x0182: case 0x0184:                // items added or removed
                case 0x0186: case 0x0197:                                          // selection, top row
                    Invalidate(); break;
                case 0x0200:                                                       // dragging the selection
                    if (MouseButtons != MouseButtons.None) Invalidate();
                    break;
            }
        }

        void PaintGlass()
        {
            PaintStruct ps;
            IntPtr hdc = BeginPaint(Handle, out ps);
            try
            {
                using (Graphics screen = Graphics.FromHdc(hdc))
                    Mica.Paint(screen, ClientSize, delegate(Graphics g)
                    {
                        g.Clear(Mica.Behind(this));
                        for (int i = Math.Max(0, TopIndex); i < Items.Count; i++)
                        {
                            Rectangle r = GetItemRectangle(i);
                            if (r.Top >= ClientSize.Height) break;
                            PaintRow(g, i, r, GetSelected(i));
                        }
                    });
            }
            finally { EndPaint(Handle, ref ps); }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (Mica.On(this)) { Invalidate(); return; }   // the native list draws on the spot: redo it with alpha
            using (SolidBrush b = new SolidBrush(Theme.Field)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0 && e.Index < Items.Count) PaintRow(e.Graphics, e.Index, e.Bounds, (e.State & DrawItemState.Selected) != 0);
        }

        void PaintRow(Graphics g, int index, Rectangle row, bool selected)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (selected)
            {
                RectangleF r = new RectangleF(row.X + Theme.Px(2), row.Y + 1, row.Width - Theme.Px(4), row.Height - 2);
                using (GraphicsPath p = Theme.RoundRect(r, Theme.Px(4)))
                {
                    using (SolidBrush b = new SolidBrush(Mica.Fill(g, Theme.Hover))) g.FillPath(b, p);
                    if (Theme.HighContrast) using (Pen pen = new Pen(Theme.Accent, 1f)) g.DrawPath(pen, p);
                }
                using (GraphicsPath pill = Theme.RoundRect(new RectangleF(row.X + Theme.Px(5), row.Y + (row.Height - Theme.Px(16)) / 2f, Theme.Px(3), Theme.Px(16)), Theme.Px(2)))
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, pill);
            }
            Mica.Text(g, Items[index].ToString(), Font,
                new Rectangle(row.X + Theme.Px(16), row.Y, row.Width - Theme.Px(20), row.Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // The log: read-only lines, word wrapped, with whole-line selection (drag, Shift+click, Ctrl+A, Ctrl+C).
    // Scroll units are wrapped rows.
    class LogView : Control, IScrollSource
    {
        struct Row { public int Line; public string Text; }

        const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        readonly List<string> lines = new List<string>();
        readonly List<Row> rows = new List<Row>();
        int wrappedAt = -1;            // characters per row the rows were built for
        int top, wheelRest, length;
        int anchor = -1, head = -1;    // selected lines
        bool follow = true;            // stay at the newest line

        public LogView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.IBeam;
            AccessibleRole = AccessibleRole.Text;
            ContextMenuStrip = new ContextMenuStrip();
            ContextMenuStrip.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                ContextMenuStrip.Items.Clear();
                if (anchor >= 0) ContextMenuStrip.Items.Add(L.T("log.copy"), null, delegate { CopySelection(); });
                e.Cancel = anchor < 0;
            };
        }

        public int TextLength { get { return length; } }
        public string AllText { get { return Join(0, lines.Count - 1); } }

        string Join(int from, int to)
        {
            StringBuilder s = new StringBuilder();
            for (int i = from; i <= to; i++) s.Append(lines[i]).Append("\r\n");
            return s.ToString();
        }

        public void Append(string line)
        {
            lines.Add(line);
            length += line.Length + 2;
            if (wrappedAt > 0) Wrap(lines.Count - 1);
            Invalidate();
        }

        public void Clear()
        {
            lines.Clear();
            rows.Clear();
            length = top = 0;
            anchor = head = -1;
            follow = true;
            Invalidate();
        }

        // ---- layout (the font is fixed width, so wrapping is counting characters) ----
        int RowHeight { get { return Math.Max(1, TextRenderer.MeasureText("Ag", Font, Size.Empty, TextFormatFlags.NoPadding).Height); } }

        void Layout2()
        {
            int ten = Math.Max(10, TextRenderer.MeasureText("MMMMMMMMMM", Font, Size.Empty, Flags).Width);
            int columns = Math.Max(8, (Width - 2) * 10 / ten);
            if (columns == wrappedAt) return;
            wrappedAt = columns;
            rows.Clear();
            for (int i = 0; i < lines.Count; i++) Wrap(i);
        }

        void Wrap(int line)
        {
            string rest = lines[line];
            while (rest.Length > wrappedAt)
            {
                int cut = rest.LastIndexOf(' ', wrappedAt);
                if (cut <= 0) cut = wrappedAt;
                Row part = new Row(); part.Line = line; part.Text = rest.Substring(0, cut);
                rows.Add(part);
                rest = rest.Substring(cut).TrimStart(' ');
            }
            Row last = new Row(); last.Line = line; last.Text = rest;
            rows.Add(last);
        }

        // ---- scrolling ----
        public int ViewSize { get { return Math.Max(1, Height / RowHeight); } }
        public int ContentSize { get { Layout2(); return rows.Count; } }
        public int SmallStep { get { return 1; } }
        int MaxTop { get { return Math.Max(0, ContentSize - ViewSize); } }
        public int ScrollPos { get { int max = MaxTop; return follow ? max : Math.Min(top, max); } }

        public void ScrollTo(int pos)
        {
            int max = MaxTop;
            top = Math.Max(0, Math.Min(max, pos));
            follow = top >= max;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            wheelRest += e.Delta * 3;
            int steps = wheelRest / 120;
            wheelRest -= steps * 120;
            if (steps != 0) ScrollTo(ScrollPos - steps);
            HandledMouseEventArgs h = e as HandledMouseEventArgs;
            if (h != null) h.Handled = true;
        }

        // ---- selection ----
        int LineAt(int y)
        {
            int count = ContentSize;
            if (count == 0) return -1;
            int row = ScrollPos + (y < 0 ? -1 : y / RowHeight);
            return rows[Math.Max(0, Math.Min(count - 1, row))].Line;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            int line = LineAt(e.Y);
            if ((ModifierKeys & Keys.Shift) == 0 || anchor < 0) anchor = line;
            head = line;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button != MouseButtons.Left || anchor < 0) return;
            if (e.Y < 0) ScrollTo(ScrollPos - 1);
            else if (e.Y >= Height) ScrollTo(ScrollPos + 1);
            head = LineAt(e.Y);
            Invalidate();
        }

        void CopySelection()
        {
            if (anchor < 0 || lines.Count == 0) return;
            try { Clipboard.SetText(Join(Math.Min(anchor, head), Math.Max(anchor, head))); }
            catch (ExternalException) { }   // another program holds the clipboard
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.C) CopySelection();
            else if (e.Control && e.KeyCode == Keys.A && lines.Count > 0) { anchor = 0; head = lines.Count - 1; Invalidate(); }
            else if (e.KeyCode == Keys.Up) ScrollTo(ScrollPos - 1);
            else if (e.KeyCode == Keys.Down) ScrollTo(ScrollPos + 1);
            else if (e.KeyCode == Keys.PageUp) ScrollTo(ScrollPos - ViewSize);
            else if (e.KeyCode == Keys.PageDown) ScrollTo(ScrollPos + ViewSize);
            else if (e.KeyCode == Keys.Home) ScrollTo(0);
            else if (e.KeyCode == Keys.End) ScrollTo(int.MaxValue);
            else return;
            e.Handled = true;
        }

        // ---- painting ----
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Mica.On(this)) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Mica.Redirect(this, e, OnPaint)) return;
            Graphics g = e.Graphics;
            Mica.Clear(g, BackColor);
            int h = RowHeight, first = ScrollPos;
            int from = Math.Min(anchor, head), to = Math.Max(anchor, head);
            for (int i = first, y = 0; i < rows.Count && y < Height; i++, y += h)
            {
                bool selected = anchor >= 0 && rows[i].Line >= from && rows[i].Line <= to;
                if (selected)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(Theme.HighContrast ? 255 : 80, Theme.Accent))) g.FillRectangle(b, 0, y, Width, h);
                Mica.Text(g, rows[i].Text, Font, new Rectangle(0, y, Width, h), selected && Theme.HighContrast ? Theme.OnAccent : ForeColor, Flags);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Accessible(this); }

        class Accessible : ControlAccessibleObject
        {
            readonly LogView view;
            public Accessible(LogView view) : base(view) { this.view = view; }
            public override string Value { get { return view.AllText; } set { } }
        }
    }
}
