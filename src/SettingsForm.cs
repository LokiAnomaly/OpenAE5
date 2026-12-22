// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Settings window: output, Direct Mode, headphone/DAC options, the 10-band graphic EQ and the SBX effects.
// Every control writes straight to the card; values are read back from the card when the window opens.

using System;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms;
using OpenAE5.Com;

namespace OpenAE5
{
    class SettingsForm : Form
    {
        static readonly string[] BandNames = { "31 Hz", "62 Hz", "125 Hz", "250 Hz", "500 Hz", "1 kHz", "2 kHz", "4 kHz", "8 kHz", "16 kHz" };

        public event Action OutputChanged;

        bool loading, shown;
        int retries;
        readonly Timer retry = new Timer();
        readonly Timer settle = new Timer();   // re-reads the EQ for a few seconds after an output switch (see StartSettle)
        int settleTicks;
        readonly TextBox logBox = new TextBox();
        const int LogPage = 5;   // navigation index of the Log page (Output 0, Equalizer 1, Effects 2, Microphone 3, Profiles 4)
        const int AboutPage = 6; // navigation index of the About page, built last so LogPage stays valid
        readonly FlatRadio rbSpeakers = new FlatRadio();
        readonly FlatRadio rbHeadphones = new FlatRadio();
        readonly FlatCombo cbLineOut = new FlatCombo();
        readonly FlatCheck cbRetain = new FlatCheck();
        readonly FlatCombo cbLoad = new FlatCombo();
        readonly FlatCombo cbDac = new FlatCombo();
        readonly FlatCheck cbEqOn = new FlatCheck();
        readonly Slider tbPreamp = new Slider();
        readonly Lbl lblPreamp = new Lbl();
        readonly Slider[] tbBands = new Slider[EqParam.BandCount];
        readonly Lbl[] lblBands = new Lbl[EqParam.BandCount];
        readonly FlatCheck cbDirect = new FlatCheck();
        readonly FlatCheck cbScout = new FlatCheck();
        readonly ListBox lbProfiles = new ListBox();
        readonly TextBox tbProfile = new TextBox();
        readonly FlatCheck cbStartupProfile = new FlatCheck();
        readonly FlatCheck cbAutostart = new FlatCheck();
        bool syncing;
        readonly ToolTip tips = new ToolTip();
        readonly FlatCombo cbTheme = new FlatCombo();
        readonly FlatCombo cbClick = new FlatCombo();
        readonly List<Action> fxLoaders = new List<Action>();   // each re-reads one effect control from the card
        Panel tpEq, tpFx, tpMic;
        readonly NavHost tabs = new NavHost();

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
            ClientSize = new Size(724, 640);   // left navigation + cards; the EQ page fits without scrolling
            Font = Theme.UiFont(9.5f);

            BuildOutputTab();
            tpEq = BuildEqTab();
            tpFx = BuildEffectsTab();
            tpMic = BuildMicTab();
            BuildProfilesTab();
            BuildLogTab();
            BuildAboutTab();
            Controls.Add(tabs);

            DpiScaler.Apply(this, Theme.Scale);
            Theme.Apply(this);
            Theme.Changed += OnTheme;
            Shown += delegate { FitToScreen(); shown = true; LoadFromCard(); RefreshProfiles(); SyncAutostart(); };
            // Re-read when the window regains focus, so changes made elsewhere (e.g. Sound Blaster Command) show up.
            Activated += delegate { if (shown && !retry.Enabled) LoadFromCard(); };   // also after a failed first load, so the window can recover
            settle.Interval = 200;
            settle.Tick += delegate { SettleTick(); };
            retry.Interval = 1000;
            retry.Tick += delegate { retry.Stop(); LoadFromCard(); };
        }

        // At a high display scale the 640 px tall window can be taller than the screen (1080p at 175%+). Pages scroll,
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
            if (disposing) { Theme.Changed -= OnTheme; retry.Dispose(); settle.Dispose(); tips.Dispose(); }
            base.Dispose(disposing);
        }

        // ---------------- card helpers ----------------
        // Every page is a stack of cards (see CardTable). Row heights are fixed, so a card knows its own height.
        const int RowToggle = 44, RowToggleSub = 56, RowSlider = 36, RowCombo = 48;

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
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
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

        // A row with a title and grey description on the left and a control on the right.
        void AddPairRow(CardTable t, string title, string sub, Control c, int height)
        {
            int r = t.NewRow(height);
            RowTitle l = new RowTitle();
            l.Text = title;
            l.Sub = sub;
            l.Dock = DockStyle.Fill;
            t.Controls.Add(l, 0, r);
            c.Margin = new Padding(8, 0, 0, 0);
            if (c is FlatCombo)
            {
                c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                int top = Math.Max(0, (height - 32) / 2);   // centre the 32 px combo in the row (DpiScaler scales both)
                c.Margin = new Padding(8, top, 0, top);
            }
            else if (c is TextBox) c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            else if (c is FlowLayoutPanel) c.Dock = DockStyle.Fill;   // fill the cell; its children are sized explicitly
            else if (c is Button || c is Swatch) c.Anchor = AnchorStyles.Right;
            t.Controls.Add(c, 1, r);
        }

        // a switch row that spans the whole card
        FlatCheck AddSwitchRow(CardTable t, FlatCheck cb, string title, string sub)
        {
            int r = t.NewRow(sub == null ? RowToggle : RowToggleSub);
            cb.Text = title;
            cb.Sub = sub;
            cb.Dock = DockStyle.Fill;
            cb.Margin = new Padding(0);
            t.Controls.Add(cb, 0, r);
            t.SetColumnSpan(cb, t.ColumnCount);
            return cb;
        }

        // ---------------- Output / headphones ----------------
        Panel BuildOutputTab()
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

            cbLineOut.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLineOut.Items.AddRange(new object[] { "Multichannel", "Stereo / dual headphones", "Multichannel, pseudo 7.1" });
            cbLineOut.SelectedIndexChanged += delegate { WriteCombo(cbLineOut, DevParam.LineOutConfig, "Line-out mode"); };

            cbLoad.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLoad.Items.AddRange(new object[] { "Low (16-31 ohm)", "Normal (32-149 ohm)", "High (150-600 ohm)" });
            cbLoad.SelectedIndexChanged += delegate { WriteCombo(cbLoad, DevParam.HpLoadSelect, "Headphone gain"); };

            cbDac.DropDownStyle = ComboBoxStyle.DropDownList;
            cbDac.Items.AddRange(new object[] { "Fast roll-off", "Slow roll-off", "Minimum phase" });
            cbDac.SelectedIndexChanged += delegate { WriteCombo(cbDac, DevParam.DacFilterTypeSelect, "DAC filter"); };

            tips.SetToolTip(cbRetain, "The card keeps the gain you chose (default on). Untested on the AE-5 Plus beyond reading it.");
            cbRetain.CheckedChanged += delegate { WriteDeviceBool(cbRetain, DevParam.RetainHpLoad, "Remember headphone gain"); };
            cbDirect.CheckedChanged += delegate { WriteDirect(); };
            cbScout.CheckedChanged += delegate { WriteScout(); };

            CardTable c1 = new CardTable();
            c1.ColumnCount = 3;
            c1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            c1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            c1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            stack.AddCard(c1);
            int outRow = c1.NewRow(RowCombo);
            RowTitle outTitle = new RowTitle();
            outTitle.Text = "Output";
            outTitle.Sub = "Which jack the card plays through";
            outTitle.Dock = DockStyle.Fill;
            c1.Controls.Add(outTitle, 0, outRow);
            c1.Controls.Add(rbSpeakers, 1, outRow);
            c1.Controls.Add(rbHeadphones, 2, outRow);

            CardTable c2 = PairCard(stack, 260);
            c2.Divider(AddSwitchRowIndex(c2, cbDirect, "Direct Mode", "Bypass all effects and the equalizer"));
            AddSwitchRowIndex(c2, cbScout, "Scout Mode", "Brings out quiet sounds such as footsteps");

            CardTable c3 = PairCard(stack, 260);
            AddPairRow(c3, "Line-out mode", null, cbLineOut, RowCombo); c3.Divider(0);
            AddPairRow(c3, "Headphone gain", "Level for your headphones", cbLoad, RowCombo); c3.Divider(1);
            c3.Divider(AddSwitchRowIndex(c3, cbRetain, "Remember headphone gain", null));
            AddPairRow(c3, "DAC filter", "Filter used by the converter", cbDac, RowCombo);
            return page;
        }

        int AddSwitchRowIndex(CardTable t, FlatCheck cb, string title, string sub)
        {
            AddSwitchRow(t, cb, title, sub);
            return t.RowCount - 1;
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
                CardTable t = SliderCard(stack, 120);
                t.Divider(AddFxHeader(t, def.Name, def.Feature));   // every effect has sliders below the header
                foreach (FxSliderDef sl in def.Sliders)
                    AddFxSlider(t, sl.Name, def.Feature, sl.ParamId, sl.Min, sl.Max, sl.Scale);
                if (def.HasMode)
                    AddFxMode(t, "Mode", def.Feature, FxParam.SmartVolMode, new string[] { "Normal", "Loud", "Night" });
            }
            page.Controls.Add(ResetBar(Profiles.EffectItems, "Effects"));
            return page;
        }

        // The mic switches, re-read after a click so they always show what the card really holds.
        readonly List<Action> micChecks = new List<Action>();
        void RefreshMicChecks()
        {
            bool was = loading;
            loading = true;
            try { foreach (Action a in micChecks) { try { a(); } catch (Exception) { } } }
            finally { loading = was; }
        }

        // The title row of an effect: its name and an on/off switch. Returns the row; the caller adds
        // a separator only when rows follow it, so a header-only card (e.g. AEC, which has no
        // settings of its own) gets no stray line under its single row.
        int AddFxHeader(CardTable t, string name, uint feature)
        {
            return AddToggle(t, name, null, feature, FxParam.Enable);
        }

        static bool IsMicFeature(uint feature)
        {
            return feature == Feature.NoiseReduction || feature == Feature.Aec
                || feature == Feature.MicSmartVolume || feature == Feature.VoiceFx;
        }

        // A bool parameter shown as a switch that spans the whole card. Returns its row.
        int AddToggle(CardTable t, string name, string sub, uint feature, uint paramId)
        {
            FlatCheck cb = new FlatCheck();
            int row = AddSwitchRowIndex(t, cb, name, sub);
            cb.CheckedChanged += delegate
            {
                if (loading) return;
                try
                {
                    bool mic = paramId == FxParam.Enable && IsMicFeature(feature);
                    bool back = mic ? Card.SetMicEffect(feature, cb.Checked) : Card.SetBool(feature, paramId, cb.Checked);
                    if (mic) RefreshMicChecks();
                    Say(name + (back ? " on" : " off"));
                }
                catch (Exception ex)
                {
                    Say(name + " failed: " + ex.Message);
                    // The switch moved but the card did not: show what the card really holds instead of
                    // leaving the UI claiming the opposite. loading suppresses the re-entrant write.
                    bool was = loading; loading = true;
                    try { cb.Checked = Card.GetBool(feature, paramId); } catch (Exception) { }
                    finally { loading = was; }
                }
                UpdateAcousticLock();
            };
            fxLoaders.Add(delegate { cb.Checked = Card.GetBool(feature, paramId); });
            if (paramId == FxParam.Enable && IsAcousticEngine(feature)) acousticToggles[feature] = cb;
            if (paramId == FxParam.Enable && IsMicFeature(feature))
                micChecks.Add(delegate { cb.Checked = Card.GetBool(feature, paramId); });
            Reg(feature, cb);
            return row;
        }

        // A float parameter shown on a slider: bar position = value * scale (scale 100 for 0..1, 1 for Hz).
        void AddFxSlider(CardTable t, string name, uint feature, uint paramId, float min, float max, int scale)
        {
            int row = t.NewRow(RowSlider);
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            Slider bar = new Slider();
            bar.Minimum = (int)Math.Round(min * scale);
            bar.Maximum = (int)Math.Round(max * scale);
            bar.Height = 30;
            bar.Dock = DockStyle.Fill;
            Label val = new Lbl();
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            bar.ValueChanged += delegate   // label only; the card write waits for the drag to end
            {
                float v = bar.Value / (float)scale;
                val.Text = scale == 100 ? ((int)Math.Round(v * 100)).ToString(CultureInfo.InvariantCulture) + "%"
                                        : ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture) + " Hz";
            };
            bar.ValueCommitted += delegate
            {
                if (loading) return;
                try { Card.SetFloat(feature, paramId, bar.Value / (float)scale); }
                catch (Exception ex) { Say(name + " write failed: " + ex.Message); }
            };
            if (feature == Feature.SmartVolume && paramId == FxParam.Strength) svStrength = new Control[] { l, bar, val };
            fxLoaders.Add(delegate
            {
                int pos = (int)Math.Round(Card.GetFloat(feature, paramId) * scale);
                bar.Value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, pos));
            });
            t.Controls.Add(l, 0, row);
            t.Controls.Add(bar, 1, row);
            t.Controls.Add(val, 2, row);
            Reg(feature, l, bar, val);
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

        // Probes each effect once; the ones the card refuses get their controls disabled.
        // Acoustic Engine effects (Surround, Crystalizer, Bass, Smart Volume, Dialog+). Like Sound Blaster Command, at
        // least one must stay on: switching them all off flips the card into Direct Mode. The switch of the last
        // effect that is on is greyed out.
        static bool IsAcousticEngine(uint feature)
        {
            return feature == Feature.Cmss3d || feature == Feature.Crystalizer || feature == Feature.XBass
                || feature == Feature.SmartVolume || feature == Feature.DialogPlus;
        }

        readonly Dictionary<uint, FlatCheck> acousticToggles = new Dictionary<uint, FlatCheck>();
        readonly Dictionary<uint, bool> refusedFx = new Dictionary<uint, bool>();   // effects the card refuses on this output (Bass on speakers)

        // The card only accepts Smart Volume's Strength in Normal mode (Loud and Night answer "access denied"), so the
        // slider is greyed out in the other modes.
        Control[] svStrength;
        FlatCombo svMode;

        void UpdateSmartVolumeStrength()
        {
            if (svStrength == null || svMode == null) return;
            bool refused; refusedFx.TryGetValue(Feature.SmartVolume, out refused);
            bool on = !refused && svMode.SelectedIndex == 0;
            foreach (Control c in svStrength) c.Enabled = on;
        }

        void UpdateAcousticLock()
        {
            FlatCheck lastOn = null; int on = 0;
            foreach (KeyValuePair<uint, FlatCheck> kv in acousticToggles)
            {
                bool refused; refusedFx.TryGetValue(kv.Key, out refused);
                if (!refused && kv.Value.Checked) { on++; lastOn = kv.Value; }
            }
            foreach (KeyValuePair<uint, FlatCheck> kv in acousticToggles)
            {
                bool refused; refusedFx.TryGetValue(kv.Key, out refused);
                kv.Value.Enabled = !refused && !(on == 1 && kv.Value == lastOn);
            }
        }

        void UpdateAvailability()
        {
            bool speakers = false;
            try { speakers = Card.GetOutput() == Card.Speakers; } catch (Exception) { }
            foreach (KeyValuePair<uint, List<Control>> kv in fxControls)
            {
                bool refused = false;
                // Bass (X-Bass) does not work on speakers: Sound Blaster Command greys it out and the card refuses it. Grey it out
                // here by the output instead of waiting for the card to say no.
                if (kv.Key == Feature.XBass && speakers) refused = true;
                else
                {
                    try { Card.GetBool(kv.Key, FxParam.Enable); }
                    catch (Exception ex) { refused = Card.IsDenied(ex); }
                }
                refusedFx[kv.Key] = refused;
                foreach (Control c in kv.Value) c.Enabled = !refused;
            }
            UpdateAcousticLock();
            UpdateSmartVolumeStrength();
        }

        // Bottom strip with a "Reset to defaults" button for one tab's parameters.
        Panel ResetBar(List<Profiles.Item> items, string what)
        {
            return ResetBar("Reset to defaults", delegate { ResetToDefaults(items, what); });
        }

        Panel ResetBar(string text, Action click)
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 48;
            Button b = new FlatButton();
            b.Text = text;
            b.SetBounds(16, 8, 140, 32);
            b.Click += delegate { click(); };
            bar.Controls.Add(b);
            return bar;
        }

        void ResetToDefaults(List<Profiles.Item> items, string what)
        {
            int failed = 0;
            try
            {
                failed = Profiles.ResetToDefaults(items);
                loading = true;            // re-read the values without writing them back
                try { LoadDsp(); } finally { loading = false; }
                Say(failed == 0 ? what + " reset to defaults"
                                : what + ": " + failed + " of " + items.Count + " values could not be reset");
            }
            catch (Exception ex) { Say("Reset failed: " + ex.Message); }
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
                CardTable t = SliderCard(stack, 130);
                int hdr = AddFxHeader(t, def.Name, def.Feature);
                if (def.Ranges.Length > 0) t.Divider(hdr);   // AEC has no ranges: no separator under a lone switch
                foreach (MicRangeDef r in def.Ranges)
                    AddRangeSlider(t, r.Name, def.Feature, r.ParamId, r.Min, r.Max, r.Step, r.Display, r.NumFmt, r.Unit);
            }
            page.Controls.Add(ResetBar(Profiles.MicItems, "Microphone"));
            return page;
        }

        // A float parameter on a trackbar. The bar runs in `step` increments from min to max;
        // the label shows value * display (e.g. 100 for percent) in the given number format plus a unit.
        void AddRangeSlider(CardTable t, string name, uint feature, uint paramId,
                            float min, float max, float step, float display, string numFmt, string unit)
        {
            int row = t.NewRow(RowSlider);
            int steps = (int)Math.Round((max - min) / step);
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            Slider bar = new Slider();
            bar.Minimum = 0;
            bar.Maximum = steps;
            bar.Height = 30;
            bar.Dock = DockStyle.Fill;
            Label val = new Lbl();
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            bar.ValueChanged += delegate   // label only; the card write waits for the drag to end
            {
                float v = Math.Min(max, min + bar.Value * step);
                val.Text = (v * display).ToString(numFmt, CultureInfo.InvariantCulture) + unit;
            };
            bar.ValueCommitted += delegate
            {
                if (loading) return;
                try { Card.SetFloat(feature, paramId, Math.Min(max, min + bar.Value * step)); }
                catch (Exception ex) { Say(name + " write failed: " + ex.Message); }
            };
            fxLoaders.Add(delegate
            {
                float v = Card.GetFloat(feature, paramId);
                int pos = (int)Math.Round((v - min) / step);
                bar.Value = Math.Max(0, Math.Min(steps, pos));
            });
            t.Controls.Add(l, 0, row);
            t.Controls.Add(bar, 1, row);
            t.Controls.Add(val, 2, row);
            Reg(feature, l, bar, val);
        }

        void AddFxMode(CardTable t, string name, uint feature, uint paramId, string[] modes)
        {
            int row = t.NewRow(RowCombo);
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            FlatCombo cb = new FlatCombo();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.Items.AddRange(modes);
            // Same anchoring as the combos that work on every page, with the width capped instead of fixed: a combo that was
            // anchored to the left only with a hard-coded Width collapsed to a hairline after scaling.
            cb.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            cb.Margin = new Padding(3, (RowCombo - 32) / 2, 3, (RowCombo - 32) / 2);   // centre the 32 px combo in the row
            cb.MaximumSize = new Size(200, 0);
            cb.SelectedIndexChanged += delegate
            {
                if (loading || cb.SelectedIndex < 0) return;
                try { uint back = Card.SetDword(feature, paramId, (uint)cb.SelectedIndex); Say(name + " = " + back); }
                catch (Exception ex)
                {
                    Say(name + " failed: " + ex.Message);
                    // The combo moved but the card did not: show what the card really holds instead.
                    bool was = loading; loading = true;
                    try { SelectClamped(cb, Card.GetDword(feature, paramId)); } catch (Exception) { }
                    finally { loading = was; }
                }
                UpdateSmartVolumeStrength();
            };
            if (feature == Feature.SmartVolume && paramId == FxParam.SmartVolMode) svMode = cb;
            fxLoaders.Add(delegate { SelectClamped(cb, Card.GetDword(feature, paramId)); });
            t.Controls.Add(l, 0, row);
            t.Controls.Add(cb, 1, row);
            Reg(feature, l, cb);
        }

        // ---------------- Equalizer ----------------
        Panel BuildEqTab()
        {
            Panel page;
            CardStack stack = NewPage("Equalizer", "\uE9E9", out page);
            CardTable t = SliderCard(stack, 70);

            // The card keeps one equalizer per output; this page always edits the active one, and says which.
            int hdr = AddSwitchRowIndex(t, cbEqOn, "Enable equalizer", EqSub(-1));
            t.Divider(hdr);
            cbEqOn.CheckedChanged += delegate
            {
                if (loading) return;
                try { Card.SetBool(Feature.GraphicEq, EqParam.Enable, cbEqOn.Checked); Say("EQ " + (cbEqOn.Checked ? "on" : "off")); }
                catch (Exception ex) { Say("EQ enable failed: " + ex.Message); }
            };

            tbPreamp.Minimum = -24; tbPreamp.Maximum = 24; tbPreamp.FillFromZero = true; // 0.5 dB steps, +-12 dB
            AddSlider(t, "Preamp", tbPreamp, lblPreamp, EqParam.Preamp);
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                tbBands[i] = new Slider();
                lblBands[i] = new Lbl();
                tbBands[i].Minimum = -24; tbBands[i].Maximum = 24; tbBands[i].FillFromZero = true; // 0.5 dB steps, +-12 dB (Command clamps at 12)
                AddSlider(t, BandNames[i], tbBands[i], lblBands[i], EqParam.Band0 + (uint)i);
            }

            page.Controls.Add(ResetBar("Reset to flat", ResetEq));   // bottom strip, always visible
            return page;
        }

        static string EqSub(int output)
        {
            return output < 0 ? "Equalizer of the active output" : Profiles.OutputName(output) + " equalizer (each output has its own)";
        }

        int eqOutput = -1;   // output whose equalizer the sliders show: 0 headphones, 1 speakers, -1 unknown

        // Shows which output's equalizer the controls on this page belong to.
        void ShowEqOutput()
        {
            int o = -1;
            try { uint v = Card.GetOutput(); o = v == Card.Headphones ? 0 : v == Card.Speakers ? 1 : -1; } catch (Exception) { }
            eqOutput = o;
            cbEqOn.Sub = EqSub(o);
            cbEqOn.Invalidate();
        }

        void AddSlider(CardTable t, string name, Slider bar, Lbl val, uint paramId)
        {
            int row = t.NewRow(32);
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            bar.Dock = DockStyle.Fill;
            bar.Height = 30;
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            val.Text = "0.0 dB";
            bar.ValueChanged += delegate   // label only; the card write waits for the drag to end
            {
                val.Text = FormatDb(bar.Value / 2f);
            };
            bar.ValueCommitted += delegate
            {
                if (loading) return;
                try { Card.SetFloat(Feature.GraphicEq, paramId, bar.Value / 2f); }
                catch (Exception ex) { Say("EQ write failed: " + ex.Message); }
            };
            t.Controls.Add(l, 0, row);
            t.Controls.Add(bar, 1, row);
            t.Controls.Add(val, 2, row);
        }

        static string FormatDb(float db)
        {
            return db.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB";
        }

        void ResetEq()
        {
            // Move every bar first (labels only, no card writes), then write each value exactly once.
            loading = true;
            try
            {
                tbPreamp.Value = 0;
                for (int i = 0; i < EqParam.BandCount; i++) tbBands[i].Value = 0;
            }
            finally { loading = false; }
            int failed = 0;
            try { Card.SetFloat(Feature.GraphicEq, EqParam.Preamp, 0f); } catch (Exception) { failed++; }
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                try { Card.SetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)i, 0f); } catch (Exception) { failed++; }
            }
            string which = eqOutput >= 0 ? " (" + Profiles.OutputName(eqOutput) + ")" : "";
            Say(failed == 0 ? "EQ reset to flat" + which : "EQ reset to flat" + which + ": " + failed + " values could not be written");
        }

        // ---------------- load / write ----------------
        void LoadFromCard()
        {
            // Card reads can block briefly on a denied retry; show it instead of freezing silently.
            // (Full background-thread I/O was deferred: the COM interface and control updates are
            // both STA/UI-affine, so this is a busy indicator, not a thread move.)
            Cursor prevCursor = Cursor;
            Cursor = Cursors.WaitCursor;
            loading = true;
            try
            {
                // Direct Mode first and on its own: it decides which tabs are usable, so a failure in the
                // less important reads below must not leave it showing a stale state.
                bool direct = Card.GetDirectMode();
                cbDirect.Checked = direct;
                ShowDspTabs(direct);

                uint o = Card.GetOutput();
                rbSpeakers.Checked = (o == Card.Speakers);
                rbHeadphones.Checked = (o == Card.Headphones);   // unknown values leave both unchecked instead of claiming Headphones
                SelectClamped(cbLineOut, Card.GetDword(Feature.DeviceControl, DevParam.LineOutConfig));
                SelectClamped(cbLoad, Card.GetDword(Feature.DeviceControl, DevParam.HpLoadSelect));
                SelectClamped(cbDac, Card.GetDword(Feature.DeviceControl, DevParam.DacFilterTypeSelect));
                cbRetain.Enabled = true;   // re-enable first: a transient failure must not leave it disabled for the rest of the session
                try { cbRetain.Checked = Card.GetBool(Feature.DeviceControl, DevParam.RetainHpLoad); } catch (Exception) { cbRetain.Enabled = false; }   // not on every card
                LoadDsp();
                retries = 0;
                Say("Loaded current card settings" + (cbDirect.Checked ? " (Direct Mode on)" : "") + loadIssues);
            }
            catch (Exception ex)
            {
                // The card can still be busy right after Windows/the driver starts; try again a few times.
                Say("Could not read the card: " + ex.Message + (retries < 3 ? " (retrying)" : ""));
                if (retries++ < 3) retry.Start();
            }
            finally { loading = false; Cursor = prevCursor; }
        }

        // EQ and effect values, re-read from the card. Call with `loading` already set.
        void LoadDsp()
        {
            // Each value is read on its own: one parameter the card refuses must not hide the others. When the card
            // answers "access denied" the remaining reads are skipped (they would only wait and fail the same way).
            List<string> bad = new List<string>();
            Action<Action> rd = delegate(Action a)
            {
                try { a(); }
                catch (Exception ex)
                {
                    if (Card.IsDenied(ex)) return;   // refused per feature; listed below by name
                    if (!bad.Contains(ex.Message)) bad.Add(ex.Message);
                }
            };
            rd(delegate { cbScout.Checked = Card.GetScoutMode(); });
            rd(delegate { cbEqOn.Checked = Card.GetBool(Feature.GraphicEq, EqParam.Enable); });
            rd(delegate { SetBar(tbPreamp, Card.GetFloat(Feature.GraphicEq, EqParam.Preamp)); });
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                int k = i;
                rd(delegate { SetBar(tbBands[k], Card.GetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)k)); });
            }
            foreach (Action load in fxLoaders) { Action l = load; rd(l); }
            ShowEqOutput();
            List<string> na = Card.DeniedFeatureNames();
            UpdateAvailability();
            loadIssues = (na.Count == 0 ? "" : " | not available on this output right now: " + string.Join(", ", na.ToArray()))
                       + (bad.Count == 0 ? "" : " | could not read: " + string.Join("; ", bad.ToArray()));
        }

        string loadIssues = "";

        // Direct Mode clears every effect's enable flag on the card, so the tabs have nothing to edit; grey them out.
        void ShowDspTabs(bool direct)
        {
            tpEq.Enabled = !direct;
            tpFx.Enabled = !direct;
            tpMic.Enabled = !direct;     // Command greys out Voice Clarity and Voice Morph in Direct Mode as well
            cbScout.Enabled = !direct;   // Direct Mode has priority over every other effect toggle
        }

        static void SelectClamped(FlatCombo cb, uint v)
        {
            cb.SelectedIndex = (int)Math.Min(v, (uint)(cb.Items.Count - 1));
        }

        static void SetBar(Slider bar, float db)
        {
            int v = (int)Math.Round(db * 2f);
            bar.Value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, v));
        }

        void WriteOutput(uint v)
        {
            if (loading) return;
            try
            {
                Card.SetOutput(v);
                // Equalizer and effect values belong to the output, so the sliders must show the new output's. Re-read them
                // without writing them back (`loading`), otherwise the old output's EQ would be copied onto the new one.
                loading = true;
                try { LoadDsp(); } finally { loading = false; }
                StartSettle();
                Say((v == Card.Speakers ? "Output: speakers" : "Output: headphones") + (cbDirect.Checked ? " | " + SpeakerCfgText() : "") + loadIssues);
                if (OutputChanged != null) OutputChanged();
            }
            catch (Exception ex) { Say("Output switch failed: " + ex.Message); }
        }

        void WriteScout()
        {
            if (loading) return;
            try
            {
                bool on = Card.SetScoutMode(cbScout.Checked);
                Say("Scout Mode " + (on ? "on" : "off"));
                if (OutputChanged != null) OutputChanged();
            }
            catch (Exception ex) { Say("Scout Mode failed: " + ex.Message); }
        }

        // Re-reads everything from the card (used by the tray after it changed something).
        public void Reload() { if (shown) LoadFromCard(); }

        // The tray / hotkey / quick panel switched the output.
        public void OutputSwitched() { if (shown) { LoadFromCard(); StartSettle(); } }

        // The driver swaps the equalizer to the new output's a moment AFTER the output switch has returned, so a read
        // straight afterwards can still return the old output's values. For a few seconds the card is polled and the
        // sliders are refreshed as soon as its values differ from what is shown.
        void StartSettle() { settleTicks = 0; settle.Start(); }

        void SettleTick()
        {
            if (++settleTicks > 25 || !shown) { settle.Stop(); return; }   // 25 x 200 ms
            if (loading || MouseButtons != MouseButtons.None) return;      // not while loading or while a slider is being dragged
            if (!EqDiffersFromCard()) return;
            loading = true;
            try { LoadDsp(); } finally { loading = false; }
        }

        // True when the card's equalizer values differ from the sliders. Unreadable (card busy / denied) counts as "same".
        bool EqDiffersFromCard()
        {
            try
            {
                if (Card.GetBool(Feature.GraphicEq, EqParam.Enable) != cbEqOn.Checked) return true;
                if (BarOf(Card.GetFloat(Feature.GraphicEq, EqParam.Preamp), tbPreamp) != tbPreamp.Value) return true;
                for (int i = 0; i < EqParam.BandCount; i++)
                    if (BarOf(Card.GetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)i), tbBands[i]) != tbBands[i].Value) return true;
            }
            catch (Exception) { }
            return false;
        }

        static int BarOf(float db, Slider bar)
        {
            return Math.Max(bar.Minimum, Math.Min(bar.Maximum, (int)Math.Round(db * 2f)));   // same mapping as SetBar
        }

        // ---------------- Profiles ----------------
        Panel BuildProfilesTab()
        {
            Panel page;
            CardStack stack = NewPage("Profiles", "\uE77B", out page);

            // card 1: the profile list
            CardTable c1 = PairCard(stack, 220);
            int r = c1.NewRow(48);
            RowTitle help = new RowTitle();
            help.Text = "Saved profiles";
            help.Sub = "EQ (per output), effects, microphone, gain and DAC filter. Also in the tray menu.";
            help.Dock = DockStyle.Fill;
            c1.Controls.Add(help, 0, r);
            c1.SetColumnSpan(help, 2);
            c1.Divider(r);

            r = c1.NewRow(140);
            lbProfiles.SelectedIndexChanged += delegate
            {
                if (lbProfiles.SelectedItem != null) tbProfile.Text = (string)lbProfiles.SelectedItem;
                SyncStartupCheck();
            };
            ScrollFrame listFrame = new ScrollFrame(lbProfiles);
            listFrame.Dock = DockStyle.Fill;
            listFrame.Margin = new Padding(0, 8, 0, 8);
            c1.Controls.Add(listFrame, 0, r);
            c1.SetColumnSpan(listFrame, 2);

            tbProfile.MaxLength = 40;
            AddPairRow(c1, "Profile name", null, tbProfile, 44);

            r = c1.NewRow(48);
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.WrapContents = false;
            Button save = new FlatButton(); save.Text = "Save current settings"; save.Tag = "accent"; save.Size = new Size(170, 32);
            Button load = new FlatButton(); load.Text = "Load"; load.Size = new Size(84, 32);
            Button del = new FlatButton(); del.Text = "Delete"; del.Size = new Size(84, 32);
            save.Click += delegate { SaveProfile(); };
            load.Click += delegate { LoadProfile(); };
            del.Click += delegate { DeleteProfile(); };
            buttons.Controls.Add(save); buttons.Controls.Add(load); buttons.Controls.Add(del);
            c1.Controls.Add(buttons, 0, r);
            c1.SetColumnSpan(buttons, 2);

            // card 2: startup
            CardTable c2 = PairCard(stack, 220);
            c2.Divider(AddSwitchRowIndex(c2, cbStartupProfile, "Apply the selected profile at start", "Loaded every time OpenAE5 starts"));
            cbStartupProfile.CheckedChanged += delegate { SetStartupProfile(); };
            AddSwitchRowIndex(c2, cbAutostart, "Start OpenAE5 with Windows", "Runs in the tray after you sign in");
            cbAutostart.CheckedChanged += delegate
            {
                if (syncing) return;
                try { Autostart.Enabled = cbAutostart.Checked; Say("Start with Windows " + (cbAutostart.Checked ? "on" : "off")); }
                catch (Exception ex) { Say("Autostart failed: " + ex.Message); SyncAutostart(); }
            };

            // card 3: appearance
            CardTable c3 = PairCard(stack, 220);
            cbTheme.DropDownStyle = ComboBoxStyle.DropDownList;
            cbTheme.Items.AddRange(new object[] { "Follow Windows", "Light", "Dark" });
            cbTheme.SelectedIndex = (int)Theme.Mode;
            cbTheme.SelectedIndexChanged += delegate { if (!syncing) Theme.Mode = (ThemeMode)cbTheme.SelectedIndex; };
            AddPairRow(c3, "Theme", "Light, dark or like Windows", cbTheme, RowCombo); c3.Divider(0);

            cbClick.DropDownStyle = ComboBoxStyle.DropDownList;
            cbClick.Items.AddRange(new object[] { "Open quick panel", "Switch output" });
            cbClick.SelectedIndex = (int)AppSettings.LeftClick;
            cbClick.SelectedIndexChanged += delegate { if (!syncing) AppSettings.LeftClick = (TrayClick)cbClick.SelectedIndex; };
            AddPairRow(c3, "Tray icon click", "Left click on the tray icon", cbClick, RowCombo); c3.Divider(1);

            Swatch sw = new Swatch();
            sw.Size = new Size(32, 32);
            AddPairRow(c3, "Accent colour", "From your Windows settings", sw, RowCombo);

            return page;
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
            try
            {
                string name = Profiles.CleanName(tbProfile.Text);
                if (name.Length > 0 && Profiles.Names().Exists(delegate(string n) { return string.Equals(n, name, StringComparison.OrdinalIgnoreCase); }) && !ThemedDialog.Confirm(this, "Profile \"" + name + "\" already exists. Replace it with the current settings?")) return;
                Profiles.Save(name);
                tbProfile.Text = name;
                RefreshProfiles();
                Say("Saved profile \"" + name + "\"");
            }
            catch (Exception ex) { Say(ex.Message); }
        }

        void LoadProfile()
        {
            string name = lbProfiles.SelectedItem as string ?? Profiles.CleanName(tbProfile.Text);
            try
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                LoadFromCard();
                if (OutputChanged != null) OutputChanged();
                Say("Loaded profile \"" + name + "\"" + Profiles.DescribeFailures(r) + (r.RolledBack ? " (rolled back to previous settings)" : "") + Profiles.DescribeNote(r));
            }
            catch (Exception ex) { Say("Load failed: " + ex.Message); }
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

        void WriteDirect()
        {
            if (loading) return;
            Cursor prevCursor = Cursor;
            Cursor = Cursors.WaitCursor;
            loading = true; // the card may change effect values along with the master switch; re-read them without writing back
            try
            {
                bool direct = Card.SetDirectMode(cbDirect.Checked);
                cbDirect.Checked = direct;
                ShowDspTabs(direct);
                LoadDsp();
                string reread = loadIssues;   // the switch itself worked; values the card refuses are listed
                Say((direct ? "Direct Mode on" : "Direct Mode off") + " | " + SpeakerCfgText()
                    + (Card.DirectNote.Length > 0 ? " | " + Card.DirectNote : "") + reread);
                if (OutputChanged != null) OutputChanged();   // lets the tray refresh its checkmark
            }
            catch (Exception ex)
            {
                Say("Direct Mode failed: " + ex.Message);
                // part of the switch may have gone through; show what the card really holds (loading is still set, so nothing is written)
                try { bool now = Card.GetDirectMode(); cbDirect.Checked = now; ShowDspTabs(now); LoadDsp(); } catch (Exception) { }
            }
            finally { loading = false; Cursor = prevCursor; }
        }

        // Diagnostic: Command's Direct Mode also showed different speaker-config values in the dumps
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

        void WriteDeviceBool(CheckBox cb, uint paramId, string what)
        {
            if (loading) return;
            try
            {
                bool back = Card.SetBool(Feature.DeviceControl, paramId, cb.Checked);
                Say(what + (back ? " on" : " off"));
            }
            catch (Exception ex) { Say(what + " failed: " + ex.Message); }
        }

        void WriteCombo(FlatCombo cb, uint paramId, string what)
        {
            if (loading || cb.SelectedIndex < 0) return;
            try { uint back = Card.SetDword(Feature.DeviceControl, paramId, (uint)cb.SelectedIndex); Say(what + " = " + back); }
            catch (Exception ex)
            {
                Say(what + " failed: " + ex.Message);
                // The combo moved but the card did not: show what the card really holds instead.
                bool was = loading; loading = true;
                try { SelectClamped(cb, Card.GetDword(Feature.DeviceControl, paramId)); } catch (Exception) { }
                finally { loading = was; }
            }
        }

        // Every message goes to the Log page (newest at the bottom). A message that looks like an error also
        // puts a dot on the Log entry in the navigation until you open it.
        string lastLogged = "";
        void Say(string s)
        {
            s = s.Replace("(Exception from HRESULT: ", "(");   // drop the .NET boilerplate, keep the code
            if (s == lastLogged) return;   // the window re-reads the card whenever it is activated; don't repeat the same line
            lastLogged = s;
            if (logBox.TextLength > 60000)
            {
                string tail = logBox.Text.Substring(logBox.TextLength - 30000);
                int nl = tail.IndexOf('\n');
                logBox.Text = nl >= 0 ? tail.Substring(nl + 1) : tail;   // start on a whole line
            }
            logBox.AppendText(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + s + "\r\n");
            string l = s.ToLowerInvariant();
            if (tabs.Selected != LogPage && (l.Contains("fail") || l.Contains("could not") || l.Contains("denied") || l.Contains("error") || l.Contains("refused")))
                tabs.SetBadge(LogPage, true);
        }

        // ---------------- Log ----------------
        Panel BuildLogTab()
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
            try { logBox.Font = new Font("Consolas", 9f); } catch (Exception) { }
            ScrollFrame logFrame = new ScrollFrame(logBox);
            logFrame.Dock = DockStyle.Fill;
            body.Controls.Add(logFrame);
            page.Controls.Add(body);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 48;
            Button copy = new FlatButton(); copy.Text = "Copy log"; copy.SetBounds(16, 8, 120, 32);
            Button clear = new FlatButton(); clear.Text = "Clear"; clear.SetBounds(144, 8, 96, 32);
            copy.Click += delegate
            {
                try { if (logBox.TextLength > 0) Clipboard.SetText(logBox.Text); }
                catch (Exception ex) { Say("Could not copy the log: " + ex.Message); }
            };
            clear.Click += delegate { logBox.Clear(); };
            bar.Controls.Add(copy); bar.Controls.Add(clear);
            page.Controls.Add(bar);
            Say("OpenAE5 " + AppVersion());   // first line of every log, handy in bug reports
            return page;
        }
    }
}
