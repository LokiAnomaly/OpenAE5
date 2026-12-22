// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Settings window. It never talks to the card itself: changes are posted to the card thread (Session), and every
// control is redrawn from the snapshot that comes back (CardState), so a refused write shows the card's real value.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using OpenAE5.Com;

namespace OpenAE5
{
    class SettingsForm : Form
    {
        static readonly string[] BandNames = { "31 Hz", "62 Hz", "125 Hz", "250 Hz", "500 Hz", "1 kHz", "2 kHz", "4 kHz", "8 kHz", "16 kHz" };
        static readonly string[] BandShort = { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };   // under the sliders
        const int LogPage = 6;   // navigation index of the Log page (Output 0, Equalizer 1, Effects 2, Microphone 3, Profiles 4, Automation 5)

        bool loading = true, shown, syncing;
        readonly NavHost tabs = new NavHost();
        readonly ToolTip tips = ThemedToolTip.Create();
        readonly List<Action<CardState>> appliers = new List<Action<CardState>>();   // each shows one value of a snapshot
        Panel tpEq, tpFx, tpMic;

        readonly TextBox logBox = new TextBox();
        readonly FlatRadio rbSpeakers = new FlatRadio();
        readonly FlatRadio rbHeadphones = new FlatRadio();
        readonly FlatCombo cbLineOut = new FlatCombo();
        readonly FlatCheck cbRetain = new FlatCheck();
        readonly FlatCombo cbLoad = new FlatCombo();
        readonly FlatCombo cbDac = new FlatCombo();
        readonly FlatCheck cbEqOn = new FlatCheck();
        readonly Slider tbPreamp = new Slider();
        readonly Slider[] tbBands = new Slider[EqParam.BandCount];
        readonly FlatCombo cbPreset = new FlatCombo();
        readonly EqCurve curve = new EqCurve();
        readonly FlatCheck cbDirect = new FlatCheck();
        readonly FlatCheck cbScout = new FlatCheck();
        readonly ListBox lbProfiles = new ListBox();
        readonly TextBox tbProfile = new TextBox();
        readonly FlatCheck cbStartupProfile = new FlatCheck();
        readonly FlatCheck cbAutostart = new FlatCheck();
        readonly FlatCombo cbTheme = new FlatCombo();
        readonly FlatCombo cbClick = new FlatCombo();
        readonly FlatCombo cbAutoSpeakers = new FlatCombo();
        readonly FlatCombo cbAutoHeadphones = new FlatCombo();
        readonly ListBox lbApps = new ListBox();
        readonly TextBox tbApp = new TextBox();
        readonly FlatCombo cbAppProfile = new FlatCombo();
        readonly HotkeyBox hkOutput = new HotkeyBox();
        readonly HotkeyBox hkDirect = new HotkeyBox();

        uint hpLoadShown;           // headphone gain the card last reported
        uint eqOutput = uint.MaxValue;

        public SettingsForm()
        {
            // Scale with the display's DPI instead of staying 96-dpi-sized on 125/150% displays.
            // The layout below is written in 96-dpi pixels and scaled once at the end of this constructor (DpiScaler).
            // Do not measure controls before that point: anything measured here is in real pixels and would be scaled twice.
            AutoScaleMode = AutoScaleMode.None;
            Text = "OpenAE5 settings";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }   // the icon embedded in the exe
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(760, 720);
            Font = Theme.UiFont(Theme.BodyPt);

            BuildOutputTab();
            tpEq = BuildEqTab();
            tpFx = BuildEffectsTab();
            tpMic = BuildMicTab();
            BuildProfilesTab();
            BuildAutomationTab();
            BuildLogTab();
            BuildAboutTab();
            Controls.Add(tabs);

            DpiScaler.Apply(this, Theme.Scale);
            Theme.Apply(this);
            Theme.Changed += OnTheme;
            Session.StateChanged += ShowState;
            AppLog.Added += OnLogLine;
            Shown += delegate
            {
                FitToScreen();
                shown = true;
                RefreshProfiles();
                SyncAutostart();
                if (Session.Last != null) ShowState(Session.Last);
                Session.Refresh();
            };
            // Re-read when the window regains focus, so changes made elsewhere (e.g. Sound Blaster Command) show up.
            Activated += delegate { if (shown) Session.Refresh(); };
            FormClosed += delegate { AppLog.Debug("settings window closed"); GlobalKeys.Apply(); };   // a hotkey box may still have had the keyboard
        }

        // At a high display scale the window can be taller than the screen (1080p at 150%+). Pages scroll,
        // so shrink the window to the usable area instead of letting the bottom (and the Reset buttons) fall off-screen.
        void FitToScreen()
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int w = Math.Min(Width, wa.Width), h = Math.Min(Height, wa.Height);
            if (w == Width && h == Height) return;
            Size = new Size(w, h);
            Location = new Point(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2);
        }

        void OnTheme()
        {
            Theme.Apply(this);
            syncing = true;
            try { cbTheme.SelectedIndex = (int)Theme.Mode; } finally { syncing = false; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Theme.Changed -= OnTheme;
                Session.StateChanged -= ShowState;
                AppLog.Added -= OnLogLine;
                tips.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------------- snapshot -> controls ----------------
        void ShowState(CardState s)
        {
            if (!s.Ok || IsDisposed) return;
            if (Session.Busy) return;   // newer changes are on their way; their snapshot follows
            loading = true;             // nothing set here is written back
            try
            {
                cbDirect.Checked = s.Direct;
                rbSpeakers.Checked = s.Output == Card.Speakers;
                rbHeadphones.Checked = s.Output == Card.Headphones;   // unknown values leave both unchecked
                SelectClamped(cbLineOut, s.LineOut);
                SelectClamped(cbLoad, s.HpLoad);
                hpLoadShown = s.HpLoad;
                SelectClamped(cbDac, s.Dac);
                cbRetain.Enabled = s.HasRetain;
                cbRetain.Checked = s.Retain;
                cbScout.Checked = s.Scout;
                eqOutput = s.Output;
                string eqSub = s.Output == Card.Headphones ? "Headphones equalizer (each output has its own)"
                             : s.Output == Card.Speakers ? "Speakers equalizer (each output has its own)" : "Equalizer of the active output";
                if (cbEqOn.Sub != eqSub) { cbEqOn.Sub = eqSub; cbEqOn.Invalidate(); }
                foreach (Action<CardState> a in appliers) a(s);
                ShowDspTabs(s.Direct);
                ShowAvailability(s);
                ShowPreset();
            }
            finally { loading = false; }
        }

        // ---------------- layout helpers ----------------
        // Every page is a stack of cards (see CardTable). Row heights are fixed, so a card knows its own height.
        const int RowToggle = 44, RowToggleSub = 60, RowSlider = 36, RowCombo = 52;

        CardStack NewPage(string name, string glyph, out Panel page)
        {
            page = tabs.AddPage(name, glyph);
            CardStack stack = new CardStack();
            page.Controls.Add(stack);
            return stack;
        }

        // label | slider | value, for effects and the equalizer
        CardTable SliderCard(CardStack stack, int labelWidth)
        {
            CardTable t = new CardTable();
            t.ColumnCount = 3;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            stack.AddCard(t);
            return t;
        }

        // title (with description) | control, for the output and profile pages
        CardTable PairCard(CardStack stack, int controlWidth)
        {
            CardTable t = new CardTable();
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, controlWidth));
            stack.AddCard(t);
            return t;
        }

        RowTitle Title(string title, string sub)
        {
            RowTitle l = new RowTitle();
            l.Text = title;
            l.Sub = sub;
            l.Dock = DockStyle.Fill;
            return l;
        }

        // A row that only holds a heading.
        void AddHeading(CardTable t, string title, string sub)
        {
            int r = t.NewRow(RowToggleSub);
            RowTitle l = Title(title, sub);
            t.Controls.Add(l, 0, r);
            t.SetColumnSpan(l, t.ColumnCount);
            t.Divider(r);
        }

        // A row with a title and grey description on the left and a control on the right.
        void AddPairRow(CardTable t, string title, string sub, Control c, int height)
        {
            int r = t.NewRow(height);
            t.Controls.Add(Title(title, sub), 0, r);
            c.Margin = new Padding(8, 0, 0, 0);
            c.AccessibleName = title;
            if (c is FlatCombo || c is HotkeyBox || c is InputFrame)
            {
                c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                int top = Math.Max(0, (height - 32) / 2);   // centre the 32 px box in the row (DpiScaler scales both)
                c.Margin = new Padding(8, top, 0, top);
            }
            else if (c is FlowLayoutPanel) c.Dock = DockStyle.Fill;   // fill the cell; its children are sized explicitly
            else if (c is Button || c is Swatch) c.Anchor = AnchorStyles.Right;
            t.Controls.Add(c, 1, r);
        }

        // A row of buttons spanning the card.
        void AddButtonRow(CardTable t, params Button[] buttons)
        {
            int r = t.NewRow(RowCombo);
            FlowLayoutPanel p = new FlowLayoutPanel();
            p.Dock = DockStyle.Fill;
            p.WrapContents = false;
            p.Controls.AddRange(buttons);
            t.Controls.Add(p, 0, r);
            t.SetColumnSpan(p, t.ColumnCount);
        }

        static Button NewButton(string text, int width, Action click)
        {
            Button b = new FlatButton();
            b.Text = text;
            b.Size = new Size(width, 32);
            b.Click += delegate { click(); };
            return b;
        }

        // a switch row that spans the whole card
        int AddSwitchRow(CardTable t, FlatCheck cb, string title, string sub)
        {
            int r = t.NewRow(sub == null ? RowToggle : RowToggleSub);
            cb.Text = title;
            cb.Sub = sub;
            cb.AccessibleDescription = sub;
            cb.Dock = DockStyle.Fill;
            cb.Margin = new Padding(0);
            t.Controls.Add(cb, 0, r);
            t.SetColumnSpan(cb, t.ColumnCount);
            return r;
        }

        // A list with Windows 11 selection: subtle fill and an accent bar, in a rounded frame.
        ScrollFrame AddList(CardTable t, ListBox list, string name, int height)
        {
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Theme.Px(32);   // real pixels: DpiScaler does not scale item heights
            list.AccessibleName = name;
            list.DrawItem += DrawListItem;
            list.Click += delegate { if (list.SelectedItem != null) AppLog.Action(list, "picked " + list.SelectedItem + " in"); };
            int r = t.NewRow(height);
            ScrollFrame frame = new ScrollFrame(list);
            frame.Dock = DockStyle.Fill;
            frame.Margin = new Padding(0, 8, 0, 8);
            t.Controls.Add(frame, 0, r);
            t.SetColumnSpan(frame, t.ColumnCount);
            return frame;
        }

        static void DrawListItem(object sender, DrawItemEventArgs e)
        {
            ListBox list = (ListBox)sender;
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Theme.Field)) g.FillRectangle(b, e.Bounds);
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (selected)
            {
                RectangleF r = new RectangleF(e.Bounds.X + Theme.Px(2), e.Bounds.Y + 1, e.Bounds.Width - Theme.Px(4), e.Bounds.Height - 2);
                using (GraphicsPath p = Theme.RoundRect(r, Theme.Px(4)))
                {
                    using (SolidBrush b = new SolidBrush(Theme.Hover)) g.FillPath(b, p);
                    if (Theme.HighContrast) using (Pen pen = new Pen(Theme.Accent, 1f)) g.DrawPath(pen, p);
                }
                using (GraphicsPath pill = Theme.RoundRect(new RectangleF(e.Bounds.X + Theme.Px(5), e.Bounds.Y + (e.Bounds.Height - Theme.Px(16)) / 2f, Theme.Px(3), Theme.Px(16)), Theme.Px(2)))
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, pill);
            }
            TextRenderer.DrawText(g, list.Items[e.Index].ToString(), list.Font,
                new Rectangle(e.Bounds.X + Theme.Px(16), e.Bounds.Y, e.Bounds.Width - Theme.Px(20), e.Bounds.Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        static FlatCombo FillCombo(FlatCombo cb, params object[] items)
        {
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.Items.AddRange(items);
            return cb;
        }

        static void SelectClamped(FlatCombo cb, uint v)
        {
            cb.SelectedIndex = (int)Math.Min(v, (uint)(cb.Items.Count - 1));
        }

        // ---------------- Output / headphones ----------------
        void BuildOutputTab()
        {
            Panel page;
            CardStack stack = NewPage("Output", "\uE767", out page);

            // Give the radios the form's font explicitly so layout measures them with the right
            // font from the first pass instead of inheriting it lazily afterwards.
            rbSpeakers.Font = Font;
            rbHeadphones.Font = Font;
            rbSpeakers.Text = "Speakers";
            rbHeadphones.Text = "Headphones";
            // The radios sit directly in the card as their own AutoSize columns (no nested panel:
            // a TableLayoutPanel inside an AutoSize column is under-measured by the outer layout and
            // "Headphones" overflowed its cell). Anchor = Left (no Top/Bottom) centres each radio
            // vertically in the row, and AutoSize sizes each from its text at layout time.
            rbSpeakers.AutoSize = true;
            rbHeadphones.AutoSize = true;
            rbSpeakers.Anchor = AnchorStyles.Left;
            rbHeadphones.Anchor = AnchorStyles.Left;
            rbSpeakers.Margin = new Padding(0, 0, 12, 0);
            rbHeadphones.Margin = new Padding(0);
            rbSpeakers.CheckedChanged += delegate { if (rbSpeakers.Checked) WriteOutput(Card.Speakers); };
            rbHeadphones.CheckedChanged += delegate { if (rbHeadphones.Checked) WriteOutput(Card.Headphones); };

            FillCombo(cbLineOut, "Multichannel", "Stereo / dual headphones", "Multichannel, pseudo 7.1");
            cbLineOut.SelectedIndexChanged += delegate { WriteCombo(cbLineOut, DevParam.LineOutConfig, "Line-out mode"); };
            FillCombo(cbLoad, "Low (16-31 ohm)", "Normal (32-149 ohm)", "High (150-600 ohm)");
            cbLoad.SelectedIndexChanged += delegate { WriteGain(); };
            FillCombo(cbDac, "Fast roll-off", "Slow roll-off", "Minimum phase");
            cbDac.SelectedIndexChanged += delegate { WriteCombo(cbDac, DevParam.DacFilterTypeSelect, "DAC filter"); };

            tips.SetToolTip(cbRetain, "The card keeps the gain you chose (default on). Untested on the AE-5 Plus beyond reading it.");
            cbRetain.CheckedChanged += delegate { WriteSwitch("Remember headphone gain", cbRetain.Checked, delegate(bool v) { return Card.SetBool(Feature.DeviceControl, DevParam.RetainHpLoad, v); }); };
            cbDirect.CheckedChanged += delegate { WriteDirect(); };
            cbScout.CheckedChanged += delegate { WriteSwitch("Scout Mode", cbScout.Checked, Card.SetScoutMode); };

            CardTable c1 = new CardTable();
            c1.ColumnCount = 3;
            c1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            c1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            c1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            stack.AddCard(c1);
            int outRow = c1.NewRow(RowToggleSub);
            c1.Controls.Add(Title("Output", "Which jack the card plays through"), 0, outRow);
            c1.Controls.Add(rbSpeakers, 1, outRow);
            c1.Controls.Add(rbHeadphones, 2, outRow);

            CardTable c2 = PairCard(stack, 260);
            c2.Divider(AddSwitchRow(c2, cbDirect, "Direct Mode", "Bypass all effects and the equalizer"));
            AddSwitchRow(c2, cbScout, "Scout Mode", "Brings out quiet sounds such as footsteps");

            CardTable c3 = PairCard(stack, 260);
            AddPairRow(c3, "Line-out mode", null, cbLineOut, RowCombo); c3.Divider(c3.RowCount - 1);
            AddPairRow(c3, "Headphone gain", "Level for your headphones", cbLoad, RowToggleSub); c3.Divider(c3.RowCount - 1);
            c3.Divider(AddSwitchRow(c3, cbRetain, "Remember headphone gain", null));
            AddPairRow(c3, "DAC filter", "Filter used by the converter", cbDac, RowToggleSub);
        }

        void WriteOutput(uint v)
        {
            if (loading) return;
            Session.Run("Output switch", delegate
            {
                uint back = Card.SetOutput(v);
                return (back == Card.Speakers ? "Output: speakers" : "Output: headphones") + (Card.GetDirectMode() ? " | " + SpeakerCfgText() : "");
            }, null);
        }

        void WriteSwitch(string name, bool value, Func<bool, bool> set)
        {
            if (loading) return;
            Session.Run(name, delegate { return name + (set(value) ? " on" : " off"); }, null);
        }

        void WriteCombo(FlatCombo cb, uint paramId, string what)
        {
            if (loading || cb.SelectedIndex < 0) return;
            uint v = (uint)cb.SelectedIndex;
            string label = cb.SelectedItem.ToString();
            Session.Run(what, delegate { Card.SetDword(Feature.DeviceControl, paramId, v); return what + ": " + label; }, null);
        }

        // High gain is loud on low-impedance headphones, so ask before raising it that far.
        void WriteGain()
        {
            if (loading || cbLoad.SelectedIndex < 0) return;
            int wanted = cbLoad.SelectedIndex;
            bool yes = wanted != 2 || hpLoadShown == 2 || ThemedDialog.Confirm(this,
                "Switch to high headphone gain? It is meant for 150-600 ohm headphones and can be dangerously loud on others. Turn the volume down first.");
            // A snapshot may have redrawn the box while the question was open, so set it again either way.
            loading = true;
            try { SelectClamped(cbLoad, yes ? (uint)wanted : hpLoadShown); } finally { loading = false; }
            if (!yes) return;
            hpLoadShown = (uint)wanted;
            WriteCombo(cbLoad, DevParam.HpLoadSelect, "Headphone gain");
        }

        void WriteDirect()
        {
            if (loading) return;
            bool want = cbDirect.Checked;
            ShowDspTabs(want);
            Session.Run("Direct Mode", delegate
            {
                bool direct = Card.SetDirectMode(want);
                return (direct ? "Direct Mode on" : "Direct Mode off") + " | " + SpeakerCfgText() + (Card.DirectNote.Length > 0 ? " | " + Card.DirectNote : "");
            }, null);
        }

        // Direct Mode clears every effect's enable flag on the card, so the pages have nothing to edit; grey them out.
        void ShowDspTabs(bool direct)
        {
            tpEq.Enabled = !direct;
            tpFx.Enabled = !direct;
            tpMic.Enabled = !direct;     // Command greys out Voice Clarity and Voice Morph in Direct Mode as well
            cbScout.Enabled = !direct;   // Direct Mode has priority over every other effect toggle
        }

        // Diagnostic (card thread): Command's Direct Mode also showed different speaker-config values in the dumps
        // (Direct on: 0x90000000 / 3 / 3, off: 0x80000000 / 63 / 8). Show what the card reports right now.
        static string SpeakerCfgText()
        {
            try
            {
                return "spkcfg 0x" + Card.GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig).ToString("X8")
                     + " phys " + Card.GetDword(Feature.ProcessingControl, ProcParam.PhysicalSpeakerConfig)
                     + " size " + Card.GetDword(Feature.ProcessingControl, ProcParam.SizeSpeakerConfig);
            }
            catch (Exception ex) { return "spkcfg unreadable: " + ex.Message; }
        }

        // ---------------- Effects (SBX) ----------------
        // Tab contents as data: adding an effect is one row here, not another block of control code.
        struct FxSliderDef
        {
            public string Name; public uint ParamId; public float Min, Max; public int Scale;
            public FxSliderDef(string name, uint paramId, float min, float max, int scale)
            { Name = name; ParamId = paramId; Min = min; Max = max; Scale = scale; }
        }
        struct EffectDef
        {
            public string Name; public uint Feature; public FxSliderDef[] Sliders; public bool HasMode;
            public EffectDef(string name, uint feature, FxSliderDef[] sliders, bool hasMode)
            { Name = name; Feature = feature; Sliders = sliders; HasMode = hasMode; }
        }
        static readonly EffectDef[] Effects =
        {
            new EffectDef("Surround", Feature.Cmss3d, new FxSliderDef[] { new FxSliderDef("Immersion", FxParam.Strength, 0f, 1f, 100) }, false),
            new EffectDef("Crystalizer", Feature.Crystalizer, new FxSliderDef[] { new FxSliderDef("Level", FxParam.Strength, 0f, 1f, 100) }, false),
            new EffectDef("Bass (X-Bass)", Feature.XBass, new FxSliderDef[] { new FxSliderDef("Strength", FxParam.Strength, 0f, 1f, 100), new FxSliderDef("Frequency", FxParam.XBassFreq, 10f, 1000f, 1) }, false),
            new EffectDef("Smart Volume", Feature.SmartVolume, new FxSliderDef[] { new FxSliderDef("Strength", FxParam.Strength, 0f, 1f, 100) }, true),
            new EffectDef("Dialog Plus", Feature.DialogPlus, new FxSliderDef[] { new FxSliderDef("Strength", FxParam.Strength, 0f, 1f, 100) }, false),
        };

        Panel BuildEffectsTab()
        {
            Panel page;
            CardStack stack = NewPage("Effects", "\uE945", out page);
            foreach (EffectDef def in Effects)
            {
                CardTable t = SliderCard(stack, 140);
                t.Divider(AddToggle(t, def.Name, def.Feature));   // every effect has sliders below the header
                foreach (FxSliderDef sl in def.Sliders)
                    AddFxSlider(t, def.Name, sl.Name, def.Feature, sl.ParamId, sl.Min, sl.Max, sl.Scale);
                if (def.HasMode)
                    AddFxMode(t, "Mode", def.Feature, FxParam.SmartVolMode, new string[] { "Normal", "Loud", "Night" });
            }
            page.Controls.Add(ResetBar("Reset to defaults", delegate { ResetToDefaults(Profiles.EffectItems, "Effects"); }));
            return page;
        }

        static bool IsMicFeature(uint feature)
        {
            return feature == Feature.NoiseReduction || feature == Feature.Aec
                || feature == Feature.MicSmartVolume || feature == Feature.VoiceFx;
        }

        // An effect's title row with its on/off switch. Returns the row; the caller adds a separator only when
        // rows follow it, so a header-only card (AEC has no settings of its own) gets no stray line.
        int AddToggle(CardTable t, string name, uint feature)
        {
            FlatCheck cb = new FlatCheck();
            int row = AddSwitchRow(t, cb, name, null);
            bool mic = IsMicFeature(feature);
            cb.AccessibleName = (mic ? "Microphone " : "Playback ") + name;
            cb.CheckedChanged += delegate
            {
                if (loading) return;
                bool on = cb.Checked;
                UpdateAcousticLock();
                string label = LogName(mic, name);
                Session.Run(label, delegate
                {
                    bool back = IsMicFeature(feature) ? Card.SetMicEffect(feature, on) : Card.SetBool(feature, FxParam.Enable, on);
                    return label + (back ? " on" : " off");
                }, null);
            };
            appliers.Add(delegate(CardState s) { uint raw; if (s.TryRaw(feature, FxParam.Enable, out raw)) cb.Checked = raw != 0; });
            if (IsAcousticEngine(feature)) acousticToggles[feature] = cb;
            Reg(feature, cb);
            return row;
        }

        // Playback and microphone both have a Smart Volume, so log lines say which one (and for playback, the output).
        string LogName(bool mic, string name)
        {
            if (mic) return "Microphone " + name;
            string output = eqOutput == Card.Headphones ? " (Headphones)" : eqOutput == Card.Speakers ? " (Speakers)" : "";
            return "Playback " + name + output;
        }

        // label | slider | value, the common shape of an effect parameter.
        Slider AddSliderRow(CardTable t, string name, string spoken, int height, out Lbl label, out Lbl value)
        {
            int row = t.NewRow(height);
            label = new Lbl();
            label.Text = name;
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            Slider bar = new Slider();
            bar.AccessibleName = spoken;
            bar.Height = 30;
            bar.Dock = DockStyle.Fill;
            Lbl val = new Lbl();
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            value = val;
            bar.ValueText = delegate { return val.Text; };
            t.Controls.Add(label, 0, row);
            t.Controls.Add(bar, 1, row);
            t.Controls.Add(val, 2, row);
            return bar;
        }

        // Shows a slider's value from a snapshot, unless the user is dragging it right now.
        void Bind(Slider bar, uint feature, uint paramId, Func<float, int> position)
        {
            appliers.Add(delegate(CardState s)
            {
                uint raw;
                if (!bar.Dragging && s.TryRaw(feature, paramId, out raw)) bar.Value = position(CardState.AsFloat(raw));
            });
        }

        // The card write waits for the drag to end; `value` is taken now, the write happens on the card thread.
        void Commit(Slider bar, uint feature, uint paramId, string name, Func<float> value)
        {
            bar.ValueCommitted += delegate
            {
                if (loading) return;
                float v = value();
                Session.Write(feature.ToString("X8") + "/" + paramId, name, delegate { Card.SetFloat(feature, paramId, v); });
            };
        }

        // A float parameter on a slider: bar position = value * scale (scale 100 for 0..1, 1 for Hz).
        void AddFxSlider(CardTable t, string effect, string name, uint feature, uint paramId, float min, float max, int scale)
        {
            Lbl l, val;
            Slider bar = AddSliderRow(t, name, "Playback " + effect + " " + name, RowSlider, out l, out val);
            bar.Minimum = (int)Math.Round(min * scale);
            bar.Maximum = (int)Math.Round(max * scale);
            Action showValue = delegate
            {
                float v = bar.Value / (float)scale;
                val.Text = scale == 100 ? ((int)Math.Round(v * 100)).ToString(CultureInfo.InvariantCulture) + "%"
                                        : ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture) + " Hz";
            };
            bar.ValueChanged += delegate { showValue(); };
            showValue();   // a value equal to the minimum raises no change
            Commit(bar, feature, paramId, "Playback " + effect + " " + name, delegate { return bar.Value / (float)scale; });
            Bind(bar, feature, paramId, delegate(float v) { return (int)Math.Round(v * scale); });
            if (feature == Feature.SmartVolume && paramId == FxParam.Strength) svStrength = new Control[] { l, bar, val };
            Reg(feature, l, bar, val);
        }

        void AddFxMode(CardTable t, string name, uint feature, uint paramId, string[] modes)
        {
            int row = t.NewRow(RowCombo);
            Lbl l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            FlatCombo cb = FillCombo(new FlatCombo(), modes);
            cb.AccessibleName = "Playback Smart Volume mode";
            cb.SelectedIndexChanged += delegate
            {
                UpdateSmartVolumeStrength();
                if (loading || cb.SelectedIndex < 0) return;
                uint v = (uint)cb.SelectedIndex;
                string label = cb.SelectedItem.ToString();
                string what = LogName(false, "Smart Volume mode");
                Session.Run(what, delegate { Card.SetDword(feature, paramId, v); return what + ": " + label; }, null);
            };
            svMode = cb;
            appliers.Add(delegate(CardState s) { uint raw; if (s.TryRaw(feature, paramId, out raw)) SelectClamped(cb, raw); });
            t.Controls.Add(l, 0, row);
            t.Controls.Add(new ComboHost(cb), 1, row);
            Reg(feature, l, cb);
        }

        // Controls of each effect, so they can be greyed out when the card refuses that effect (X-Bass on speakers,
        // same as in Sound Blaster Command where Bass is greyed out for speakers).
        readonly Dictionary<uint, List<Control>> fxControls = new Dictionary<uint, List<Control>>();

        void Reg(uint feature, params Control[] cs)
        {
            List<Control> l;
            if (!fxControls.TryGetValue(feature, out l)) { l = new List<Control>(); fxControls[feature] = l; }
            l.AddRange(cs);
        }

        // Acoustic Engine effects (Surround, Crystalizer, Bass, Smart Volume, Dialog+). Like Sound Blaster Command, at
        // least one must stay on: switching them all off flips the card into Direct Mode. The switch of the last
        // effect that is on is greyed out.
        static bool IsAcousticEngine(uint feature)
        {
            return feature == Feature.Cmss3d || feature == Feature.Crystalizer || feature == Feature.XBass
                || feature == Feature.SmartVolume || feature == Feature.DialogPlus;
        }

        readonly Dictionary<uint, FlatCheck> acousticToggles = new Dictionary<uint, FlatCheck>();
        readonly List<uint> refusedFx = new List<uint>();   // effects the card refuses on this output (Bass on speakers)

        // The card only accepts Smart Volume's Strength in Normal mode (Loud and Night answer "access denied"), so the
        // slider is greyed out in the other modes.
        Control[] svStrength;
        FlatCombo svMode;

        void UpdateSmartVolumeStrength()
        {
            if (svStrength == null || svMode == null) return;
            bool on = !refusedFx.Contains(Feature.SmartVolume) && svMode.SelectedIndex == 0;
            foreach (Control c in svStrength) c.Enabled = on;
        }

        void UpdateAcousticLock()
        {
            FlatCheck lastOn = null; int on = 0;
            foreach (KeyValuePair<uint, FlatCheck> kv in acousticToggles)
                if (!refusedFx.Contains(kv.Key) && kv.Value.Checked) { on++; lastOn = kv.Value; }
            foreach (KeyValuePair<uint, FlatCheck> kv in acousticToggles)
                kv.Value.Enabled = !refusedFx.Contains(kv.Key) && !(on == 1 && kv.Value == lastOn);
        }

        void ShowAvailability(CardState s)
        {
            refusedFx.Clear();
            refusedFx.AddRange(s.Refused);
            // The last-effect-on switch and Smart Volume's Strength have rules of their own below. Set every control
            // once: enabling it here and disabling it again a moment later made it blink on every refresh.
            foreach (KeyValuePair<uint, List<Control>> kv in fxControls)
                foreach (Control c in kv.Value)
                {
                    bool ruledBelow = (c is FlatCheck && acousticToggles.ContainsKey(kv.Key)) || (svStrength != null && Array.IndexOf(svStrength, c) >= 0);
                    if (!ruledBelow) c.Enabled = !refusedFx.Contains(kv.Key);
                }
            UpdateAcousticLock();
            UpdateSmartVolumeStrength();
        }

        // Bottom strip with one button.
        Panel ResetBar(string text, Action click)
        {
            Panel bar = new SmoothPanel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 48;
            Button b = NewButton(text, 160, click);
            b.SetBounds(16, 8, 160, 32);
            bar.Controls.Add(b);
            return bar;
        }

        void ResetToDefaults(List<Profiles.Item> items, string what)
        {
            Session.Run("Reset", delegate
            {
                int failed = Profiles.ResetToDefaults(items);
                return failed == 0 ? what + " reset to defaults" : what + ": " + failed + " of " + items.Count + " values could not be reset";
            }, null);
        }

        // ---------------- Microphone ----------------
        struct MicRangeDef
        {
            public string Name; public uint ParamId; public float Min, Max, Step, Display; public string NumFmt, Unit;
            public MicRangeDef(string name, uint paramId, float min, float max, float step, float display, string numFmt, string unit)
            { Name = name; ParamId = paramId; Min = min; Max = max; Step = step; Display = display; NumFmt = numFmt; Unit = unit; }
        }
        struct MicDef
        {
            public string Name; public uint Feature; public MicRangeDef[] Ranges;
            public MicDef(string name, uint feature, MicRangeDef[] ranges) { Name = name; Feature = feature; Ranges = ranges; }
        }
        static readonly MicDef[] MicEffects =
        {
            new MicDef("Noise Reduction", Feature.NoiseReduction, new MicRangeDef[] { new MicRangeDef("Strength", MicParam.Strength, 0f, 1f, 0.01f, 100f, "0", "%") }),
            new MicDef("Acoustic Echo Cancellation", Feature.Aec, new MicRangeDef[0]),
            new MicDef("Smart Volume", Feature.MicSmartVolume, new MicRangeDef[] { new MicRangeDef("Strength", MicParam.Strength, 0f, 1f, 0.01f, 100f, "0", "%") }),
            new MicDef("Voice Morph", Feature.VoiceFx, new MicRangeDef[] { new MicRangeDef("Formant 1", MicParam.Formant1, 200f, 800f, 1f, 1f, "0", " Hz"), new MicRangeDef("Formant 2", MicParam.Formant2, 800f, 1800f, 1f, 1f, "0", " Hz"), new MicRangeDef("Formant 3", MicParam.Formant3, 1600f, 2750f, 1f, 1f, "0", " Hz"), new MicRangeDef("Pitch", MicParam.PitchMod, 0.25f, 4f, 0.01f, 1f, "0.00", "x"), new MicRangeDef("Envelope", MicParam.EnvelopeMod, 0.4f, 2f, 0.01f, 1f, "0.00", "x"), new MicRangeDef("Pitch variability", MicParam.PitchVariability, -1f, 5f, 0.01f, 1f, "0.00", ""), new MicRangeDef("Quiver depth", MicParam.QuiverDepth, 0f, 0.2f, 0.005f, 1f, "0.000", ""), new MicRangeDef("Contour depth", MicParam.ContourDepth, 0f, 0.4f, 0.005f, 1f, "0.000", "") }),
        };

        Panel BuildMicTab()
        {
            Panel page;
            CardStack stack = NewPage("Microphone", "\uE720", out page);

            // Same names and order as Command's "Voice Clarity" group; contents as data (see Effects).
            foreach (MicDef def in MicEffects)
            {
                CardTable t = SliderCard(stack, 140);
                int hdr = AddToggle(t, def.Name, def.Feature);
                if (def.Ranges.Length > 0) t.Divider(hdr);   // AEC has no ranges: no separator under a lone switch
                foreach (MicRangeDef r in def.Ranges)
                    AddRangeSlider(t, def.Name, r, def.Feature);
            }
            page.Controls.Add(ResetBar("Reset to defaults", delegate { ResetToDefaults(Profiles.MicItems, "Microphone"); }));
            return page;
        }

        // The bar runs in `Step` increments from Min to Max; the label shows value * Display plus a unit.
        void AddRangeSlider(CardTable t, string effect, MicRangeDef d, uint feature)
        {
            Lbl l, val;
            Slider bar = AddSliderRow(t, d.Name, "Microphone " + effect + " " + d.Name, RowSlider, out l, out val);
            int steps = (int)Math.Round((d.Max - d.Min) / d.Step);
            bar.Minimum = 0;
            bar.Maximum = steps;
            Func<float> value = delegate { return Math.Min(d.Max, d.Min + bar.Value * d.Step); };
            bar.ValueChanged += delegate { val.Text = (value() * d.Display).ToString(d.NumFmt, CultureInfo.InvariantCulture) + d.Unit; };
            val.Text = (d.Min * d.Display).ToString(d.NumFmt, CultureInfo.InvariantCulture) + d.Unit;
            Commit(bar, feature, d.ParamId, "Microphone " + effect + " " + d.Name, value);
            Bind(bar, feature, d.ParamId, delegate(float v) { return (int)Math.Round((v - d.Min) / d.Step); });
            Reg(feature, l, bar, val);
        }

        // ---------------- Equalizer ----------------
        Panel BuildEqTab()
        {
            Panel page;
            CardStack stack = NewPage("Equalizer", "\uE9E9", out page);

            CardTable top = PairCard(stack, 220);
            List<object> presets = new List<object>();
            presets.Add("Custom");
            foreach (EqPreset p in EqPreset.All) presets.Add(p.Name);
            FillCombo(cbPreset, presets.ToArray());
            cbPreset.SelectedIndex = 0;
            cbPreset.SelectedIndexChanged += delegate { if (!loading && !syncing && cbPreset.SelectedIndex > 0) ApplyPreset(EqPreset.All[cbPreset.SelectedIndex - 1]); };
            AddPairRow(top, "Preset", null, cbPreset, RowCombo); top.Divider(top.RowCount - 1);
            // The card keeps one equalizer per output; this page always edits the active one, and says which.
            AddSwitchRow(top, cbEqOn, "Enable equalizer", "Equalizer of the active output");
            cbEqOn.CheckedChanged += delegate
            {
                curve.Active = cbEqOn.Checked;
                WriteSwitch("Equalizer", cbEqOn.Checked, delegate(bool v) { return Card.SetBool(Feature.GraphicEq, EqParam.Enable, v); });
            };
            appliers.Add(delegate(CardState s) { uint raw; if (s.TryRaw(Feature.GraphicEq, EqParam.Enable, out raw)) cbEqOn.Checked = raw != 0; curve.Active = cbEqOn.Checked; });

            // A graphic equalizer: preamp, then the bands from low to high, each an upright slider in its own column.
            CardTable t = new CardTable();
            t.ColumnCount = 1 + EqParam.BandCount;
            for (int i = 0; i < t.ColumnCount; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / t.ColumnCount));
            stack.AddCard(t);
            int curveRow = t.NewRow(96);
            curve.Dock = DockStyle.Fill;
            curve.Margin = new Padding(0);
            t.Controls.Add(curve, 1, curveRow);
            t.SetColumnSpan(curve, EqParam.BandCount);
            int values = t.NewRow(26);
            t.NewRow(240);   // the sliders
            t.NewRow(26);    // their frequencies

            AddEqSlider(t, 0, values, "Preamp", "Pre", tbPreamp, EqParam.Preamp, delegate(float db) { curve.SetPreamp(db); });
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                int k = i;
                tbBands[i] = new Slider();
                AddEqSlider(t, i + 1, values, BandNames[i], BandShort[i], tbBands[i], EqParam.Band0 + (uint)i, delegate(float db) { curve.SetBand(k, db); });
            }

            page.Controls.Add(ResetBar("Reset to flat", delegate { ApplyPreset(EqPreset.All[0]); }));   // bottom strip, always visible
            return page;
        }

        // One column: value on top (`row`), the slider under it, then the frequency.
        void AddEqSlider(CardTable t, int column, int row, string name, string caption, Slider bar, uint paramId, Action<float> show)
        {
            Lbl val = EqLabel("0.0");
            Lbl l = EqLabel(caption);
            bar.Vertical = true;
            bar.Minimum = -24; bar.Maximum = 24; bar.FillFromZero = true;   // 0.5 dB steps, +-12 dB (Command clamps at 12)
            bar.AccessibleName = "Equalizer " + name;
            bar.ValueText = delegate { return val.Text + " dB"; };
            bar.Dock = DockStyle.Fill;
            bar.Margin = new Padding(0);
            bar.ValueChanged += delegate
            {
                val.Text = (bar.Value / 2f).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
                show(bar.Value / 2f);
                if (!loading) ShowPreset();
            };
            Commit(bar, Feature.GraphicEq, paramId, "Equalizer " + name, delegate { return bar.Value / 2f; });
            Bind(bar, Feature.GraphicEq, paramId, delegate(float db) { return (int)Math.Round(db * 2f); });
            t.Controls.Add(val, column, row);
            t.Controls.Add(bar, column, row + 1);
            t.Controls.Add(l, column, row + 2);
        }

        static Lbl EqLabel(string text)
        {
            Lbl l = new Lbl();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.Margin = new Padding(0);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Font = Theme.UiFont(9f);   // eleven columns share the width
            return l;
        }

        // Names the preset the sliders currently match, else "Custom".
        void ShowPreset()
        {
            int match = 0;
            for (int p = 0; p < EqPreset.All.Length && match == 0; p++)
            {
                bool same = tbPreamp.Value == (int)Math.Round(EqPreset.All[p].Preamp * 2f);
                for (int i = 0; same && i < EqParam.BandCount; i++) same = tbBands[i].Value == (int)Math.Round(EqPreset.All[p].Bands[i] * 2f);
                if (same) match = p + 1;
            }
            syncing = true;
            try { cbPreset.SelectedIndex = match; } finally { syncing = false; }
        }

        void ApplyPreset(EqPreset preset)
        {
            // Move every bar first (no card writes), then write each value exactly once on the card thread.
            bool was = loading;
            loading = true;
            try
            {
                tbPreamp.Value = (int)Math.Round(preset.Preamp * 2f);
                for (int i = 0; i < EqParam.BandCount; i++) tbBands[i].Value = (int)Math.Round(preset.Bands[i] * 2f);
                ShowPreset();
            }
            finally { loading = was; }
            string which = eqOutput == Card.Headphones ? " (Headphones)" : eqOutput == Card.Speakers ? " (Speakers)" : "";
            bool flat = preset == EqPreset.All[0];
            Session.Run("Equalizer preset", delegate
            {
                int failed = 0;
                try { Card.SetFloat(Feature.GraphicEq, EqParam.Preamp, preset.Preamp); } catch (Exception) { failed++; }
                for (int i = 0; i < EqParam.BandCount; i++)
                    try { Card.SetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)i, preset.Bands[i]); } catch (Exception) { failed++; }
                if (!flat) Card.SetBool(Feature.GraphicEq, EqParam.Enable, true);   // a chosen preset should be heard
                string what = flat ? "EQ reset to flat" : "EQ preset \"" + preset.Name + "\"";
                return what + which + (failed == 0 ? "" : ": " + failed + " values could not be written");
            }, null);
        }

        // ---------------- Profiles ----------------
        void BuildProfilesTab()
        {
            Panel page;
            CardStack stack = NewPage("Profiles", "\uE77B", out page);

            // card 1: the profile list
            CardTable c1 = PairCard(stack, 240);
            AddHeading(c1, "Saved profiles", "EQ, effects, microphone, gain and DAC filter");
            lbProfiles.SelectedIndexChanged += delegate
            {
                if (lbProfiles.SelectedItem != null) tbProfile.Text = (string)lbProfiles.SelectedItem;
                SyncStartupCheck();
            };
            AddList(c1, lbProfiles, "Saved profiles", 160);
            tbProfile.MaxLength = 40;
            tbProfile.AccessibleName = "Profile name";
            AddPairRow(c1, "Profile name", null, new InputFrame(tbProfile), RowCombo);
            Button save = NewButton("Save current settings", 190, SaveProfile);
            save.Tag = "accent";
            AddButtonRow(c1, save, NewButton("Load", 84, LoadProfile), NewButton("Delete", 84, DeleteProfile));

            // card 2: startup
            CardTable c2 = PairCard(stack, 220);
            c2.Divider(AddSwitchRow(c2, cbStartupProfile, "Apply the selected profile at start", "Loaded every time OpenAE5 starts"));
            cbStartupProfile.CheckedChanged += delegate { SetStartupProfile(); };
            AddSwitchRow(c2, cbAutostart, "Start OpenAE5 with Windows", "Runs in the tray after you sign in");
            cbAutostart.CheckedChanged += delegate
            {
                if (syncing) return;
                try { Autostart.Enabled = cbAutostart.Checked; Say("Start with Windows " + (cbAutostart.Checked ? "on" : "off")); }
                catch (Exception ex) { Say("Autostart failed: " + ex.Message); SyncAutostart(); }
            };

            // card 3: appearance
            CardTable c3 = PairCard(stack, 220);
            FillCombo(cbTheme, "Follow Windows", "Light", "Dark");
            cbTheme.SelectedIndex = (int)Theme.Mode;
            cbTheme.SelectedIndexChanged += delegate { if (!syncing) Theme.Mode = (ThemeMode)cbTheme.SelectedIndex; };
            AddPairRow(c3, "Theme", "Light, dark or like Windows", cbTheme, RowToggleSub); c3.Divider(c3.RowCount - 1);
            FillCombo(cbClick, "Open quick panel", "Switch output");
            cbClick.SelectedIndex = (int)AppSettings.LeftClick;
            cbClick.SelectedIndexChanged += delegate { if (!syncing) AppSettings.LeftClick = (TrayClick)cbClick.SelectedIndex; };
            AddPairRow(c3, "Tray icon click", "Left click on the tray icon", cbClick, RowToggleSub); c3.Divider(c3.RowCount - 1);
            Swatch sw = new Swatch();
            sw.Size = new Size(32, 32);
            AddPairRow(c3, "Accent colour", "From your Windows settings", sw, RowToggleSub);
        }

        // ---------------- Automation ----------------
        const string Nothing = "Do nothing";

        void BuildAutomationTab()
        {
            Panel page;
            CardStack stack = NewPage("Automation", "\uE823", out page);

            CardTable c1 = PairCard(stack, 220);
            AddHeading(c1, "Profile per output", "Applied when you switch to that output");
            cbAutoSpeakers.DropDownStyle = cbAutoHeadphones.DropDownStyle = cbAppProfile.DropDownStyle = ComboBoxStyle.DropDownList;
            AddPairRow(c1, "Speakers", null, cbAutoSpeakers, RowCombo);
            AddPairRow(c1, "Headphones", null, cbAutoHeadphones, RowCombo);
            cbAutoSpeakers.SelectedIndexChanged += delegate { SaveOutputRules(); };
            cbAutoHeadphones.SelectedIndexChanged += delegate { SaveOutputRules(); };

            CardTable c2 = PairCard(stack, 220);
            AddHeading(c2, "Profile per program", "Your settings come back when the program closes");
            AddList(c2, lbApps, "Program rules", 116);
            tbApp.AccessibleName = "Program name";
            AddPairRow(c2, "Program", "For example game.exe", new InputFrame(tbApp), RowToggleSub);
            AddPairRow(c2, "Profile", null, cbAppProfile, RowCombo);
            AddButtonRow(c2, NewButton("Add rule", 100, AddRule), NewButton("Browse...", 100, BrowseProgram), NewButton("Remove", 100, RemoveRule));

            CardTable c3 = PairCard(stack, 220);
            AddHeading(c3, "Hotkeys", "Click a box, then press the keys. Backspace removes it.");
            hkOutput.Value = AppSettings.OutputKey;
            hkDirect.Value = AppSettings.DirectKey;
            AddPairRow(c3, "Switch output", null, hkOutput, RowCombo);
            AddPairRow(c3, "Direct Mode", null, hkDirect, RowCombo);
            foreach (HotkeyBox box in new HotkeyBox[] { hkOutput, hkDirect })
            {
                // While a box has the keyboard the global hotkeys are released, so they can be typed into it.
                box.GotFocus += delegate { GlobalKeys.Suspend(); };
                box.LostFocus += delegate { ReportKeys(GlobalKeys.Apply()); };
            }
            hkOutput.Changed += delegate { AppSettings.OutputKey = hkOutput.Value; Say("Hotkey for switching output: " + hkOutput.Value); };
            hkDirect.Changed += delegate { AppSettings.DirectKey = hkDirect.Value; Say("Hotkey for Direct Mode: " + hkDirect.Value); };
        }

        void ReportKeys(List<string> taken)
        {
            if (taken.Count > 0) Say("Hotkey could not be registered (already taken?): " + string.Join(", ", taken.ToArray()));
        }

        void RefreshRules()
        {
            AutoRules rules = AutoEngine.Rules;
            List<string> names = Profiles.Names();
            syncing = true;
            try
            {
                FillProfiles(cbAutoSpeakers, names, Nothing, rules.Speakers);
                FillProfiles(cbAutoHeadphones, names, Nothing, rules.Headphones);
                string keep = cbAppProfile.SelectedItem as string;
                FillProfiles(cbAppProfile, names, "Choose a profile", keep);
                lbApps.Items.Clear();
                foreach (KeyValuePair<string, string> kv in rules.Apps) lbApps.Items.Add(kv.Key + "  \u2192  " + kv.Value);
            }
            finally { syncing = false; }
        }

        static void FillProfiles(FlatCombo cb, List<string> names, string none, string selected)
        {
            cb.Items.Clear();
            List<object> items = new List<object>();
            items.Add(none);
            foreach (string n in names) items.Add(n);
            if (selected != null && selected != none && !names.Contains(selected)) items.Add(selected);   // a rule for a deleted profile stays visible
            cb.Items.AddRange(items.ToArray());
            cb.SelectedIndex = selected == null ? 0 : Math.Max(0, cb.Items.IndexOf(selected));
        }

        void SaveOutputRules()
        {
            if (syncing) return;
            AutoEngine.Rules.Speakers = cbAutoSpeakers.SelectedIndex > 0 ? (string)cbAutoSpeakers.SelectedItem : null;
            AutoEngine.Rules.Headphones = cbAutoHeadphones.SelectedIndex > 0 ? (string)cbAutoHeadphones.SelectedItem : null;
            SaveRules("Profile per output saved");
        }

        void SaveRules(string message)
        {
            try { AutoEngine.Rules.Save(); Say(message); }
            catch (Exception ex) { Say("Could not save the rules: " + ex.Message); }
        }

        void AddRule()
        {
            string program = AutoRules.ProcessName(tbApp.Text);
            if (program.Length == 0 || cbAppProfile.SelectedIndex <= 0) { ThemedDialog.Info(this, "Enter a program name and choose a profile first."); return; }
            AutoEngine.Rules.SetApp(program, (string)cbAppProfile.SelectedItem);
            SaveRules("Rule added for " + program);
            tbApp.Text = "";
            RefreshRules();
        }

        void RemoveRule()
        {
            int i = lbApps.SelectedIndex;
            if (i < 0 || i >= AutoEngine.Rules.Apps.Count) return;
            string program = AutoEngine.Rules.Apps[i].Key;
            AutoEngine.Rules.Apps.RemoveAt(i);
            SaveRules("Rule removed for " + program);
            RefreshRules();
        }

        void BrowseProgram()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "Programs (*.exe)|*.exe";
                if (d.ShowDialog(this) == DialogResult.OK) tbApp.Text = Path.GetFileName(d.FileName);
            }
        }

        // ---------------- About ----------------
        // Its own page (not a card on Profiles): the app version, who made it, and where to get the source.
        Panel BuildAboutTab()
        {
            Panel page;
            CardStack stack = NewPage("About", "\uE946", out page);

            // card 1: what this is, with the version (moved here from Profiles)
            CardTable c1 = PairCard(stack, 220);
            int r1 = c1.NewRow(RowToggleSub);
            RowTitle title = new RowTitle();
            title.Text = "OpenAE5 " + AppVersion();
            title.Sub = "Control app for the Creative Sound BlasterX AE-5 / AE-5 Plus";
            title.Dock = DockStyle.Fill;
            c1.Controls.Add(title, 0, r1);
            c1.SetColumnSpan(title, 2);

            // detected hardware
            HardwareInfo hw = Hardware.Detect(Card.ModelName);
            CardTable ch = PairCard(stack, 220);
            AddHeading(ch, "Detected hardware", null);
            int rh = ch.NewRow(RowToggleSub);
            RowTitle device = new RowTitle();
            device.Text = hw.Name;
            device.Sub = hw.Details;
            device.Dock = DockStyle.Fill;
            ch.Controls.Add(device, 0, rh);
            ch.SetColumnSpan(device, 2);
            tips.SetToolTip(device, hw.Details);

            // card 2: author and licence
            CardTable c2 = PairCard(stack, 220);
            int r2 = c2.NewRow(RowToggleSub);
            RowTitle author = new RowTitle();
            author.Text = "Made by Loki \u0394\u2207\u0394 (LokiAnomaly)";   // \u0394\u2207\u0394 = \u0394\u2207\u0394, kept as escapes so the file stays ASCII-safe
            author.Sub = "Open source (GPL-3.0-or-later). Not affiliated with Creative.";
            author.Dock = DockStyle.Fill;
            c2.Controls.Add(author, 0, r2);
            c2.SetColumnSpan(author, 2);

            // card 3: project / GitHub link
            CardTable c3 = PairCard(stack, 220);
            int r3 = c3.NewRow(48);
            RowTitle project = new RowTitle();
            project.Text = "Project";
            project.Sub = "Source code, releases and issue tracker";
            project.Dock = DockStyle.Fill;
            c3.Controls.Add(project, 0, r3);
            c3.SetColumnSpan(project, 2);
            c3.Divider(r3);

            r3 = c3.NewRow(48);
            FlowLayoutPanel linkRow = new FlowLayoutPanel();
            linkRow.Dock = DockStyle.Fill;
            linkRow.WrapContents = false;
            Button github = new FlatButton(); github.Text = "github.com/LokiAnomaly/OpenAE5"; github.Tag = "accent"; github.Size = new Size(270, 32);
            github.Click += delegate
            {
                try { Process.Start("https://github.com/LokiAnomaly/OpenAE5"); }
                catch (Exception ex) { Say("Could not open the GitHub page: " + ex.Message); }
            };
            linkRow.Controls.Add(github);
            c3.Controls.Add(linkRow, 0, r3);
            c3.SetColumnSpan(linkRow, 2);
            return page;
        }

        // The version from the exe's version resource (AssemblyInfo.cs).
        static string AppVersion()
        {
            try { return FileVersionInfo.GetVersionInfo(Application.ExecutablePath).ProductVersion; }
            catch (Exception) { return ""; }
        }

        void RefreshProfiles()
        {
            string keep = tbProfile.Text;
            lbProfiles.Items.Clear();
            foreach (string n in Profiles.Names()) lbProfiles.Items.Add(n);
            int i = lbProfiles.Items.IndexOf(keep);
            if (i >= 0) lbProfiles.SelectedIndex = i;
            SyncStartupCheck();
            RefreshRules();
        }

        void SyncStartupCheck()
        {
            syncing = true;
            try { cbStartupProfile.Checked = lbProfiles.SelectedItem != null && (string)lbProfiles.SelectedItem == Profiles.StartupProfile; }
            finally { syncing = false; }
        }

        void SyncAutostart()
        {
            syncing = true;
            try { cbAutostart.Checked = Autostart.Enabled; }
            finally { syncing = false; }
        }

        void SaveProfile()
        {
            string name = Profiles.CleanName(tbProfile.Text);
            if (name.Length > 0 && Profiles.Names().Exists(delegate(string n) { return string.Equals(n, name, StringComparison.OrdinalIgnoreCase); })
                && !ThemedDialog.Confirm(this, "Profile \"" + name + "\" already exists. Replace it with the current settings?")) return;
            Session.Run("Save profile", delegate { Profiles.Save(name); return "Saved profile \"" + name + "\""; }, delegate(bool ok, string message)
            {
                if (IsDisposed) return;
                if (ok) { tbProfile.Text = name; RefreshProfiles(); }
                else ThemedDialog.Info(this, message);
            });
        }

        void LoadProfile()
        {
            string name = lbProfiles.SelectedItem as string ?? Profiles.CleanName(tbProfile.Text);
            Session.Run("Load", delegate
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                return "Loaded profile \"" + name + "\"" + Profiles.DescribeFailures(r) + (r.RolledBack ? " (rolled back to previous settings)" : "") + Profiles.DescribeNote(r);
            }, delegate(bool ok, string message) { if (!ok && !IsDisposed) ThemedDialog.Info(this, message); });
        }

        void DeleteProfile()
        {
            string name = lbProfiles.SelectedItem as string;
            if (name == null) { Say("Select a profile to delete."); return; }
            if (!ThemedDialog.Confirm(this, "Delete profile \"" + name + "\"?")) return;
            try { Profiles.Delete(name); tbProfile.Text = ""; RefreshProfiles(); Say("Deleted profile \"" + name + "\""); }
            catch (Exception ex) { Say("Delete failed: " + ex.Message); }
        }

        void SetStartupProfile()
        {
            if (syncing) return;
            string name = lbProfiles.SelectedItem as string;
            try
            {
                if (cbStartupProfile.Checked)
                {
                    if (name == null) { Say("Select a profile first."); SyncStartupCheck(); return; }
                    Profiles.StartupProfile = name;
                    Say("\"" + name + "\" will be applied at start");
                }
                else if (name != null && Profiles.StartupProfile == name)
                {
                    Profiles.StartupProfile = null;
                    Say("No profile will be applied at start");
                }
            }
            catch (Exception ex) { Say("Could not save the setting: " + ex.Message); }
        }

        // ---------------- Log ----------------
        static void Say(string s) { AppLog.Add(s); }

        // Lines arrive on the UI thread. An error also puts a dot on the Log entry in the navigation until it is opened.
        void OnLogLine(string line)
        {
            if (IsDisposed) return;
            if (logBox.TextLength > 60000) FillLog(); else logBox.AppendText(line + "\r\n");
            if (tabs.Selected != LogPage && AppLog.LooksLikeError(line)) tabs.SetBadge(LogPage, true);
        }

        void FillLog()
        {
            string[] lines = AppLog.Lines;
            int from = Math.Max(0, lines.Length - 200);
            logBox.Text = "";
            for (int i = from; i < lines.Length; i++) logBox.AppendText(lines[i] + "\r\n");
        }

        void BuildLogTab()
        {
            Panel page = tabs.AddPage("Log", "\uE8A5");
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(16, 2, 16, 8);
            body.Tag = "page";
            logBox.Multiline = true;
            logBox.ReadOnly = true;
            logBox.ScrollBars = ScrollBars.Vertical;
            logBox.WordWrap = true;
            logBox.AccessibleName = "Log";
            try { logBox.Font = new Font("Consolas", 9.5f); } catch (Exception) { }
            ScrollFrame logFrame = new ScrollFrame(logBox);
            logFrame.Dock = DockStyle.Fill;
            body.Controls.Add(logFrame);
            page.Controls.Add(body);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 48;
            Button copy = NewButton("Copy log", 120, delegate
            {
                try { if (logBox.TextLength > 0) Clipboard.SetText(logBox.Text); }
                catch (Exception ex) { Say("Could not copy the log: " + ex.Message); }
            });
            Button clear = NewButton("Clear", 96, delegate { AppLog.Clear(); logBox.Clear(); });
            Button folder = NewButton("Open log folder", 150, delegate
            {
                try { Process.Start(AppPaths.Root()); }
                catch (Exception ex) { Say("Could not open the folder: " + ex.Message); }
            });
            copy.SetBounds(16, 8, 120, 32);
            clear.SetBounds(144, 8, 96, 32);
            folder.SetBounds(248, 8, 150, 32);
            bar.Controls.Add(copy); bar.Controls.Add(clear); bar.Controls.Add(folder);
            page.Controls.Add(bar);
            FillLog();
        }
    }
}
