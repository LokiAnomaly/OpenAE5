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
using System.Globalization;
using System.Windows.Forms;
using OpenAE5.Com;

namespace OpenAE5
{
    class SettingsForm : Form
    {
        static readonly string[] BandNames = { "31 Hz", "62 Hz", "125 Hz", "250 Hz", "500 Hz", "1 kHz", "2 kHz", "4 kHz", "8 kHz", "16 kHz" };

        public event Action OutputChanged;

        bool loading, loaded;
        int retries;
        readonly Timer retry = new Timer();
        readonly Lbl status = new Lbl();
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
        readonly TabHost tabs = new TabHost();

        public SettingsForm()
        {
            // Scale with the display's DPI instead of staying 96-dpi-sized on 125/150% displays.
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "OpenAE5 settings";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }   // the icon embedded in the exe
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(460, 602);   // tall enough for the 10 EQ bands plus the reset strip
            Font = new Font("Segoe UI", 9f);

            BuildOutputTab();
            tpEq = BuildEqTab();
            tpFx = BuildEffectsTab();
            tpMic = BuildMicTab();
            BuildProfilesTab();
            Controls.Add(tabs);

            status.Dock = DockStyle.Bottom;
            status.Height = 44;   // two lines: card errors can be long
            status.Padding = new Padding(8, 5, 8, 3);
            status.TextAlign = ContentAlignment.TopLeft;
            Controls.Add(status);

            Theme.Apply(this);
            Theme.Changed += OnTheme;
            Shown += delegate { LoadFromCard(); RefreshProfiles(); SyncAutostart(); };
            // Re-read when the window regains focus, so changes made elsewhere (e.g. Sound Blaster Command) show up.
            Activated += delegate { if (loaded) LoadFromCard(); };
            retry.Interval = 1000;
            retry.Tick += delegate { retry.Stop(); LoadFromCard(); };
        }

        void OnTheme()
        {
            Theme.Apply(this);
            syncing = true;
            try { cbTheme.SelectedIndex = (int)Theme.Mode; } finally { syncing = false; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Theme.Changed -= OnTheme;
            base.Dispose(disposing);
        }

        // ---------------- Output / headphones ----------------
        Panel BuildOutputTab()
        {
            Panel page = tabs.AddPage("Output");
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Padding = new Padding(10);

            rbSpeakers.Text = "Speakers";
            rbHeadphones.Text = "Headphones";
            FlowLayoutPanel outPanel = new FlowLayoutPanel();
            outPanel.AutoSize = true;
            outPanel.Controls.Add(rbSpeakers);
            outPanel.Controls.Add(rbHeadphones);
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

            cbRetain.Text = "Remember headphone gain";
            cbRetain.AutoSize = true;
            tips.SetToolTip(cbRetain, "The card keeps the gain you chose (default on). Untested on the AE-5 Plus beyond reading it.");
            cbRetain.CheckedChanged += delegate { WriteDeviceBool(cbRetain, DevParam.RetainHpLoad, "Remember headphone gain"); };

            cbDirect.Text = "Direct Mode (bypass all effects and EQ)";
            cbDirect.AutoSize = true;
            cbDirect.CheckedChanged += delegate { WriteDirect(); };

            cbScout.Text = "Scout Mode";
            cbScout.AutoSize = true;
            cbScout.CheckedChanged += delegate { WriteScout(); };

            AddRow(t, "Output", outPanel);
            AddRow(t, "Direct Mode", cbDirect);
            AddRow(t, "Scout Mode", cbScout);
            AddRow(t, "Line-out mode", cbLineOut);
            AddRow(t, "Headphone gain", cbLoad);
            AddRow(t, "", cbRetain);
            AddRow(t, "DAC filter", cbDac);

            // filler row soaks up the leftover height so the fixed-height rows above stay aligned
            t.RowCount = t.RowCount + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            page.Controls.Add(t);
            return page;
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
            Panel page = tabs.AddPage("Effects");
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 3;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.Padding = new Padding(8);
            int r = 0;
            foreach (EffectDef def in Effects)
            {
                AddFxHeader(t, ref r, def.Name, def.Feature);
                foreach (FxSliderDef s in def.Sliders)
                    AddFxSlider(t, ref r, s.Name, def.Feature, s.ParamId, s.Min, s.Max, s.Scale, "");
                if (def.HasMode)
                    AddFxMode(t, ref r, "Mode", def.Feature, FxParam.SmartVolMode, new string[] { "Normal", "Loud", "Night" });
            }
            AddFiller(t);
            page.Controls.Add(t);
            page.Controls.Add(ResetBar(Profiles.EffectItems, "Effects"));
            return page;
        }

        // The mic check boxes, re-read after a click so they always show what the card really holds.
        readonly List<Action> micChecks = new List<Action>();
        void RefreshMicChecks()
        {
            bool was = loading;
            loading = true;
            try { foreach (Action a in micChecks) { try { a(); } catch (Exception) { } } }
            finally { loading = was; }
        }

        void AddFxHeader(TableLayoutPanel t, ref int row, string name, uint feature)
        {
            AddToggle(t, ref row, name, feature, FxParam.Enable, true);
        }

        static bool IsMicFeature(uint feature)
        {
            return feature == Feature.NoiseReduction || feature == Feature.Aec
                || feature == Feature.MicSmartVolume || feature == Feature.VoiceFx;
        }

        // A bool parameter shown as a check box that spans the whole row.
        void AddToggle(TableLayoutPanel t, ref int row, string name, uint feature, uint paramId, bool bold)
        {
            t.RowCount = row + 1;
            FlatCheck cb = new FlatCheck();
            cb.Text = name;
            cb.AutoSize = true;
            if (bold) cb.Font = new Font(Font, FontStyle.Bold);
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
                catch (Exception ex) { Say(name + " failed: " + ex.Message); }
            };
            fxLoaders.Add(delegate { cb.Checked = Card.GetBool(feature, paramId); });
            if (paramId == FxParam.Enable && IsMicFeature(feature))
                micChecks.Add(delegate { cb.Checked = Card.GetBool(feature, paramId); });
            t.Controls.Add(cb, 0, row);
            t.SetColumnSpan(cb, 3);
            Reg(feature, cb);
            row++;
        }

        // A float parameter shown on a trackbar: bar position = value * scale (scale 100 for 0..1, 1 for Hz).
        void AddFxSlider(TableLayoutPanel t, ref int row, string name, uint feature, uint paramId,
                         float min, float max, int scale, string fmt)
        {
            t.RowCount = row + 1;
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleRight;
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
            fxLoaders.Add(delegate
            {
                int pos = (int)Math.Round(Card.GetFloat(feature, paramId) * scale);
                bar.Value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, pos));
            });
            t.Controls.Add(l, 0, row);
            t.Controls.Add(bar, 1, row);
            t.Controls.Add(val, 2, row);
            Reg(feature, l, bar, val);
            row++;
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
        void UpdateAvailability()
        {
            foreach (KeyValuePair<uint, List<Control>> kv in fxControls)
            {
                bool refused = false;
                try { Card.GetBool(kv.Key, FxParam.Enable); }
                catch (Exception ex) { refused = Card.IsDenied(ex); }
                foreach (Control c in kv.Value) c.Enabled = !refused;
            }
        }

        // Gives every existing row its natural height and adds an empty last row that soaks up the spare space,
        // so the leftover height does not stretch the last real row.
        static void AddFiller(TableLayoutPanel t)
        {
            int rows = t.RowCount;
            for (int i = 0; i < rows; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowCount = rows + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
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
            bar.Height = 38;
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.Location = new Point(10, 6);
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
            Panel page = tabs.AddPage("Microphone");
            Panel scroll = new Panel();
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;

            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Top;
            t.AutoSize = true;
            t.ColumnCount = 3;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.Padding = new Padding(8);
            int r = 0;

            // Same names and order as Command's "Voice Clarity" group; contents as data (see Effects).
            foreach (MicDef def in MicEffects)
            {
                AddFxHeader(t, ref r, def.Name, def.Feature);
                foreach (MicRangeDef s in def.Ranges)
                    AddRangeSlider(t, ref r, s.Name, def.Feature, s.ParamId, s.Min, s.Max, s.Step, s.Display, s.NumFmt, s.Unit);
            }

            scroll.Controls.Add(t);
            page.Controls.Add(scroll);
            page.Controls.Add(ResetBar(Profiles.MicItems, "Microphone"));
            return page;
        }

        // A float parameter on a trackbar. The bar runs in `step` increments from min to max;
        // the label shows value * display (e.g. 100 for percent) in the given number format plus a unit.
        void AddRangeSlider(TableLayoutPanel t, ref int row, string name, uint feature, uint paramId,
                            float min, float max, float step, float display, string numFmt, string unit)
        {
            t.RowCount = row + 1;
            int steps = (int)Math.Round((max - min) / step);
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleRight;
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
            row++;
        }

        void AddFxMode(TableLayoutPanel t, ref int row, string name, uint feature, uint paramId, string[] modes)
        {
            t.RowCount = row + 1;
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleRight;
            ComboBox cb = new FlatCombo();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.Items.AddRange(modes);
            cb.Dock = DockStyle.Fill;
            cb.SelectedIndexChanged += delegate
            {
                if (loading || cb.SelectedIndex < 0) return;
                try { uint back = Card.SetDword(feature, paramId, (uint)cb.SelectedIndex); Say(name + " = " + back); }
                catch (Exception ex) { Say(name + " failed: " + ex.Message); }
            };
            fxLoaders.Add(delegate { SelectClamped(cb, Card.GetDword(feature, paramId)); });
            t.Controls.Add(l, 0, row);
            t.Controls.Add(cb, 1, row);
            Reg(feature, l, cb);
            row++;
        }

        static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            int r = t.RowCount;
            t.RowCount = r + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            Label l = new Lbl();
            l.Text = label;
            l.AutoSize = false;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            c.Dock = c is ComboBox ? DockStyle.Fill : DockStyle.None;
            t.Controls.Add(l, 0, r);
            t.Controls.Add(c, 1, r);
        }

        // ---------------- Equalizer ----------------
        Panel BuildEqTab()
        {
            Panel page = tabs.AddPage("Equalizer");
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 3;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.Padding = new Padding(8);

            cbEqOn.Text = "Enable equalizer";
            cbEqOn.AutoSize = true;
            cbEqOn.CheckedChanged += delegate
            {
                if (loading) return;
                try { Card.SetBool(Feature.GraphicEq, EqParam.Enable, cbEqOn.Checked); Say("EQ " + (cbEqOn.Checked ? "on" : "off")); }
                catch (Exception ex) { Say("EQ enable failed: " + ex.Message); }
            };
            t.Controls.Add(cbEqOn, 0, 0);
            t.SetColumnSpan(cbEqOn, 3);

            tbPreamp.Minimum = -24; tbPreamp.Maximum = 24; tbPreamp.FillFromZero = true; // 0.5 dB steps, +-12 dB
            AddSlider(t, 1, "Preamp", tbPreamp, lblPreamp, EqParam.Preamp);
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                tbBands[i] = new Slider();
                lblBands[i] = new Lbl();
                tbBands[i].Minimum = -24; tbBands[i].Maximum = 24; tbBands[i].FillFromZero = true; // 0.5 dB steps, +-12 dB (Command clamps at 12)
                AddSlider(t, 2 + i, BandNames[i], tbBands[i], lblBands[i], EqParam.Band0 + (uint)i);
            }

            AddFiller(t);
            page.Controls.Add(t);
            page.Controls.Add(ResetBar("Reset to flat", ResetEq));   // bottom strip, always visible
            return page;
        }

        void AddSlider(TableLayoutPanel t, int row, string name, Slider bar, Lbl val, uint paramId)
        {
            t.RowCount = Math.Max(t.RowCount, row + 1);
            Label l = new Lbl();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            bar.Dock = DockStyle.Fill;
            bar.Height = 32;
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
            Say(failed == 0 ? "EQ reset to flat" : "EQ reset to flat: " + failed + " values could not be written");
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
                rbHeadphones.Checked = (o != Card.Speakers);
                SelectClamped(cbLineOut, Card.GetDword(Feature.DeviceControl, DevParam.LineOutConfig));
                SelectClamped(cbLoad, Card.GetDword(Feature.DeviceControl, DevParam.HpLoadSelect));
                SelectClamped(cbDac, Card.GetDword(Feature.DeviceControl, DevParam.DacFilterTypeSelect));
                try { cbRetain.Checked = Card.GetBool(Feature.DeviceControl, DevParam.RetainHpLoad); } catch (Exception) { cbRetain.Enabled = false; }   // not on every card
                LoadDsp();
                loaded = true;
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

        static void SelectClamped(ComboBox cb, uint v)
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
            try { Card.SetOutput(v); UpdateAvailability();
                Say((v == Card.Speakers ? "Output: speakers" : "Output: headphones") + (cbDirect.Checked ? " | " + SpeakerCfgText() : "")); if (OutputChanged != null) OutputChanged(); }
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
        public void Reload() { if (loaded) LoadFromCard(); }

        // ---------------- Profiles ----------------
        Panel BuildProfilesTab()
        {
            Panel page = tabs.AddPage("Profiles");
            Label help = new Lbl();
            help.Text = "A profile stores the EQ, effects, headphone gain and DAC filter (not the output or Direct Mode). "
                      + "Profiles are also in the tray menu.";
            help.SetBounds(12, 10, 420, 34);

            lbProfiles.SetBounds(12, 50, 420, 150);
            lbProfiles.SelectedIndexChanged += delegate
            {
                if (lbProfiles.SelectedItem != null) tbProfile.Text = (string)lbProfiles.SelectedItem;
                SyncStartupCheck();
            };

            Label nl = new Lbl();
            nl.Text = "Name";
            nl.SetBounds(12, 214, 50, 22);
            nl.TextAlign = ContentAlignment.MiddleLeft;
            tbProfile.SetBounds(64, 214, 368, 24);
            tbProfile.MaxLength = 40;

            Button save = new Button(); save.Text = "Save current settings"; save.SetBounds(12, 248, 150, 28);
            Button load = new Button(); load.Text = "Load"; load.SetBounds(170, 248, 80, 28);
            Button del = new Button(); del.Text = "Delete"; del.SetBounds(258, 248, 80, 28);
            save.Click += delegate { SaveProfile(); };
            load.Click += delegate { LoadProfile(); };
            del.Click += delegate { DeleteProfile(); };

            cbStartupProfile.Text = "Apply the selected profile when OpenAE5 starts";
            cbStartupProfile.SetBounds(12, 294, 420, 22);
            cbStartupProfile.CheckedChanged += delegate { SetStartupProfile(); };

            cbAutostart.Text = "Start OpenAE5 with Windows";
            cbAutostart.SetBounds(12, 322, 420, 22);
            cbAutostart.CheckedChanged += delegate
            {
                if (syncing) return;
                try { Autostart.Enabled = cbAutostart.Checked; Say("Start with Windows " + (cbAutostart.Checked ? "on" : "off")); }
                catch (Exception ex) { Say("Autostart failed: " + ex.Message); SyncAutostart(); }
            };

            Lbl tl = new Lbl(); tl.Text = "Theme"; tl.SetBounds(12, 366, 110, 24); tl.TextAlign = ContentAlignment.MiddleLeft;
            cbTheme.DropDownStyle = ComboBoxStyle.DropDownList;
            cbTheme.Items.AddRange(new object[] { "Follow Windows", "Light", "Dark" });
            cbTheme.SetBounds(130, 366, 160, 24);
            cbTheme.SelectedIndex = (int)Theme.Mode;
            cbTheme.SelectedIndexChanged += delegate { if (!syncing) Theme.Mode = (ThemeMode)cbTheme.SelectedIndex; };

            Lbl cl = new Lbl(); cl.Text = "Tray icon click"; cl.SetBounds(12, 398, 110, 24); cl.TextAlign = ContentAlignment.MiddleLeft;
            cbClick.DropDownStyle = ComboBoxStyle.DropDownList;
            cbClick.Items.AddRange(new object[] { "Open quick panel", "Switch output" });
            cbClick.SetBounds(130, 398, 160, 24);
            cbClick.SelectedIndex = (int)AppSettings.LeftClick;
            cbClick.SelectedIndexChanged += delegate { if (!syncing) AppSettings.LeftClick = (TrayClick)cbClick.SelectedIndex; };

            page.Controls.AddRange(new Control[] { help, lbProfiles, nl, tbProfile, save, load, del, cbStartupProfile, cbAutostart, tl, cbTheme, cl, cbClick });
            return page;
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
                Say("Loaded profile \"" + name + "\"" + Profiles.DescribeFailures(r) + (r.RolledBack ? " (rolled back to previous settings)" : ""));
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

        void WriteCombo(ComboBox cb, uint paramId, string what)
        {
            if (loading || cb.SelectedIndex < 0) return;
            try { uint back = Card.SetDword(Feature.DeviceControl, paramId, (uint)cb.SelectedIndex); Say(what + " = " + back); }
            catch (Exception ex) { Say(what + " failed: " + ex.Message); }
        }

        void Say(string s)
        {
            s = s.Replace("(Exception from HRESULT: ", "(");   // drop the .NET boilerplate, keep the code
            status.Text = s;
            tips.SetToolTip(status, s);   // the full text stays readable on hover
        }
    }
}
