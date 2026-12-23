// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Small flyout opened from the tray icon: output, Direct Mode, Scout Mode and profiles in one click each.
// It closes when it loses focus. All actions are delegates into TrayApp, so it holds no card logic.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenAE5
{
    class QuickPanel : Form
    {
        // Layout is written in 96-dpi pixels; every number below goes through S() so it follows the display scale.
        static int S(int v) { return Theme.Px(v); }
        static int W { get { return S(312); } }
        static int M { get { return S(14); } }
        readonly Action<uint> setOutput;
        readonly Action toggleDirect, toggleScout, openSettings;
        readonly Action<string> loadProfile;
        Button bSpk, bHp;
        FlatCheck cDirect, cScout;
        Lbl status;
        string pendingStatus = "";

        public int LastHidden;   // Environment.TickCount of the last hide; the tray uses it to tell "click closes" from "click opens"

        public QuickPanel(Action<uint> setOutput, Action toggleDirect, Action toggleScout, Action<string> loadProfile, Action openSettings)
        {
            this.setOutput = setOutput; this.toggleDirect = toggleDirect; this.toggleScout = toggleScout;
            this.loadProfile = loadProfile; this.openSettings = openSettings;
            FormBorderStyle = FormBorderStyle.None;
            DoubleBuffered = true;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;   // scaled by hand with S(): Build() recreates the controls on every popup
            Font = Theme.UiFont(Theme.BodyPt);
            Deactivate += delegate { HidePanel(); };
            Theme.Changed += OnTheme;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Mica.Acrylic(this); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!Mica.Active) { base.OnPaintBackground(e); return; }
            Mica.Black(e.Graphics, ClientSize);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
                cp.ExStyle |= 0x80;         // WS_EX_TOOLWINDOW: keep it out of Alt+Tab
                return cp;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Theme.Changed -= OnTheme;
            base.Dispose(disposing);
        }

        void OnTheme() { if (Visible) { Theme.Apply(this); Restyle(); Mica.Acrylic(this); Mica.Prepare(this); } }

        public void HidePanel()
        {
            if (!Visible) return;
            Hide();
            LastHidden = Environment.TickCount;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { HidePanel(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Opens the panel next to the cursor (the tray icon was just clicked).
        public void Popup(Point cursor, uint output, bool direct, bool scout)
        {
            pendingStatus = "";
            Build();
            SyncState(output, direct, scout);
            Rectangle wa = Screen.FromPoint(cursor).WorkingArea;
            int x = Math.Max(wa.Left + S(8), Math.Min(cursor.X - Width / 2, wa.Right - Width - S(8)));
            int y = cursor.Y < wa.Top + wa.Height / 2 ? wa.Top + S(8) : wa.Bottom - Height - S(8);   // taskbar at top or bottom
            Location = new Point(x, y);
            if (!Mica.Active) Motion.FadeIn(this);   // window opacity would switch the backdrop off
            Show();
            Activate();
        }

        void Build()
        {
            SuspendLayout();
            while (Controls.Count > 0) { Control c = Controls[0]; Controls.RemoveAt(0); c.Dispose(); }
            int y = S(14);

            Lbl title = new Lbl();
            title.Text = "OpenAE5";
            title.Font = Theme.TitleFont(12f);
            title.SetBounds(M, y, S(130), S(26));
            title.TextAlign = ContentAlignment.MiddleLeft;
            Button settings = new FlatButton();
            settings.Text = L.T("common.settings_button");
            settings.Tag = "plain";
            int settingsWidth = Math.Max(S(96), TextRenderer.MeasureText(settings.Text, Font).Width + S(16));
            settings.SetBounds(W - M - settingsWidth, y, settingsWidth, S(28));
            settings.Click += delegate { HidePanel(); openSettings(); };
            Controls.Add(title); Controls.Add(settings);
            y += S(40);

            bSpk = Seg(L.T("common.speakers"), M, y, delegate { setOutput(Card.Speakers); });
            bHp = Seg(L.T("common.headphones"), M + (W - 2 * M) / 2 + S(2), y, delegate { setOutput(Card.Headphones); });
            y += S(44);

            cDirect = new FlatCheck(); cDirect.Text = L.T("common.direct_mode"); cDirect.SetBounds(M, y, W - 2 * M, S(30));
            cDirect.Click += delegate { toggleDirect(); };
            y += S(32);
            cScout = new FlatCheck(); cScout.Text = L.T("common.scout_mode"); cScout.SetBounds(M, y, W - 2 * M, S(30));
            cScout.Click += delegate { toggleScout(); };
            y += S(34);
            Controls.Add(cDirect); Controls.Add(cScout);

            Control line = new Rule(); line.Tag = "line"; line.SetBounds(M, y, W - 2 * M, 1);
            Controls.Add(line);
            y += S(10);

            Lbl ph = new Lbl(); ph.Text = L.T("common.profiles"); ph.Tag = "muted"; ph.SetBounds(M, y, W - 2 * M, S(20));
            Controls.Add(ph);
            y += S(22);

            List<string> names = Profiles.Names();
            if (names.Count == 0)
            {
                Lbl none = new Lbl(); none.Text = L.T("panel.no_profiles"); none.Tag = "muted";
                none.SetBounds(M, y, W - 2 * M, S(22));
                Controls.Add(none);
                y += S(26);
            }
            else
            {
                int rowH = S(28); const int maxRows = 6;
                CardStack list = new CardStack(new Padding(0));
                list.Dock = DockStyle.None;
                list.SetBounds(M, y, W - M - S(2), Math.Min(names.Count, maxRows) * rowH);   // the scroll lane uses the right margin
                for (int i = 0; i < names.Count; i++)
                {
                    string name = names[i];
                    Button b = new FlatButton();
                    b.Text = name;
                    b.Tag = "plain";
                    b.TextAlign = ContentAlignment.MiddleLeft;
                    b.Padding = new Padding(S(6), 0, 0, 0);
                    b.Margin = new Padding(0, 0, 0, S(2));
                    b.Height = rowH - S(2);
                    b.Click += delegate { loadProfile(name); };
                    list.AddCard(b);
                }
                Controls.Add(list);
                y += list.Height + S(6);
            }

            status = new Lbl(); status.Tag = "muted"; status.Text = pendingStatus; status.SetBounds(M, y, W - 2 * M, S(20));
            Controls.Add(status);
            y += S(28);

            ClientSize = new Size(W, y);
            Theme.Apply(this);
            Restyle();
            Mica.Prepare(this);
            ResumeLayout();
            Theme.TitleBar(this);   // harmless on a borderless window; keeps the call path in one place
            Theme.RoundCorners(Handle);
            Mica.Acrylic(this);
        }

        Button Seg(string text, int x, int y, Action click)
        {
            Button b = new FlatButton();
            b.Text = text;
            b.Tag = "seg";
            b.SetBounds(x, y, (W - 2 * M) / 2 - S(2), S(32));
            b.Click += delegate { click(); };
            Controls.Add(b);
            return b;
        }

        // Colours that depend on state or on a tag (Theme.Apply does the generic part).
        void Restyle()
        {
            foreach (Control c in Controls)
            {
                string tag = c.Tag as string;
                if (tag == "line") c.BackColor = Theme.Border;
                if (tag == "muted") c.ForeColor = Theme.Secondary;
            }
            SegColor(bSpk, spkOn);
            SegColor(bHp, hpOn);
        }

        bool spkOn, hpOn;   // tracked separately: an unknown output value highlights neither

        static void SegColor(Button b, bool on)
        {
            if (b == null) return;
            b.BackColor = on ? Theme.Accent : Theme.Field;
            b.ForeColor = on ? Theme.OnAccent : Theme.Text;
            b.FlatAppearance.BorderColor = on ? Theme.Accent : Theme.Border;
        }

        // Shows the card's current state in the controls. Setting Checked does not raise Click, so this never writes.
        public void SyncState(uint output, bool direct, bool scout)
        {
            spkOn = output == Card.Speakers;
            hpOn = output == Card.Headphones;
            if (cDirect == null) return;
            cDirect.Checked = direct;
            cScout.Checked = scout;   // show the card's real state; Enabled below greys it out in Direct Mode
            cScout.Enabled = !direct;
            Restyle();
        }

        public void SetStatus(string text)
        {
            pendingStatus = text;
            if (status != null) status.Text = text;
        }
    }
}
