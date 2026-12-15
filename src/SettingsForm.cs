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
        readonly Label status = new Label();
        readonly RadioButton rbSpeakers = new RadioButton();
        readonly RadioButton rbHeadphones = new RadioButton();
        readonly ComboBox cbLineOut = new ComboBox();
        readonly ComboBox cbLoad = new ComboBox();
        readonly ComboBox cbDac = new ComboBox();
        readonly CheckBox cbEqOn = new CheckBox();
        readonly TrackBar tbPreamp = new TrackBar();
        readonly Label lblPreamp = new Label();
        readonly TrackBar[] tbBands = new TrackBar[EqParam.BandCount];
        readonly Label[] lblBands = new Label[EqParam.BandCount];
        readonly CheckBox cbDirect = new CheckBox();
        readonly CheckBox cbScout = new CheckBox();
        readonly ListBox lbProfiles = new ListBox();
        readonly TextBox tbProfile = new TextBox();
        readonly CheckBox cbStartupProfile = new CheckBox();
        readonly CheckBox cbAutostart = new CheckBox();
        bool syncing;
        readonly List<Action> fxLoaders = new List<Action>();   // each re-reads one effect control from the card
        TabPage tpEq, tpFx;

        public SettingsForm()
        {
            Text = "OpenAE5 settings";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(460, 500);
            Font = new Font("Segoe UI", 9f);

            TabControl tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.TabPages.Add(BuildOutputTab());
            tpEq = BuildEqTab();
            tpFx = BuildEffectsTab();
            tabs.TabPages.Add(tpEq);
            tabs.TabPages.Add(tpFx);
            tabs.TabPages.Add(BuildProfilesTab());
            Controls.Add(tabs);

            status.Dock = DockStyle.Bottom;
            status.Height = 22;
            status.Padding = new Padding(6, 3, 0, 0);
            Controls.Add(status);

            Shown += delegate { LoadFromCard(); RefreshProfiles(); SyncAutostart(); };
            // Re-read when the window regains focus, so changes made elsewhere (e.g. Sound Blaster Command) show up.
            Activated += delegate { if (loaded) LoadFromCard(); };
            retry.Interval = 1000;
            retry.Tick += delegate { retry.Stop(); LoadFromCard(); };
        }

        // ---------------- Output / headphones ----------------
        TabPage BuildOutputTab()
        {
            TabPage page = new TabPage("Output");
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
            AddRow(t, "DAC filter", cbDac);

            // filler row soaks up the leftover height so the fixed-height rows above stay aligned
            t.RowCount = t.RowCount + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            page.Controls.Add(t);
            return page;
        }

        // ---------------- Effects (SBX) ----------------
        TabPage BuildEffectsTab()
        {
            TabPage page = new TabPage("Effects");
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 3;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.Padding = new Padding(8);
            int r = 0;

            AddFxHeader(t, ref r, "Surround", Feature.Cmss3d);
            AddFxSlider(t, ref r, "Immersion", Feature.Cmss3d, FxParam.Strength, 0f, 1f, 100, "0%");

            AddFxHeader(t, ref r, "Crystalizer", Feature.Crystalizer);
            AddFxSlider(t, ref r, "Level", Feature.Crystalizer, FxParam.Strength, 0f, 1f, 100, "0%");

            AddFxHeader(t, ref r, "Bass (X-Bass)", Feature.XBass);
            AddFxSlider(t, ref r, "Strength", Feature.XBass, FxParam.Strength, 0f, 1f, 100, "0%");
            AddFxSlider(t, ref r, "Frequency", Feature.XBass, FxParam.XBassFreq, 10f, 1000f, 1, "0 Hz");

            AddFxHeader(t, ref r, "Smart Volume", Feature.SmartVolume);
            AddFxSlider(t, ref r, "Strength", Feature.SmartVolume, FxParam.Strength, 0f, 1f, 100, "0%");
            AddFxMode(t, ref r, "Mode", Feature.SmartVolume, FxParam.SmartVolMode, new string[] { "Normal", "Loud", "Night" });

            AddFxHeader(t, ref r, "Dialog Plus", Feature.DialogPlus);
            AddFxSlider(t, ref r, "Strength", Feature.DialogPlus, FxParam.Strength, 0f, 1f, 100, "0%");

            page.Controls.Add(t);
            return page;
        }

        void AddFxHeader(TableLayoutPanel t, ref int row, string name, uint feature)
        {
            t.RowCount = row + 1;
            CheckBox cb = new CheckBox();
            cb.Text = name;
            cb.AutoSize = true;
            cb.Font = new Font(Font, FontStyle.Bold);
            cb.CheckedChanged += delegate
            {
                if (loading) return;
                try { bool back = Card.SetBool(feature, FxParam.Enable, cb.Checked); Say(name + (back ? " on" : " off")); }
                catch (Exception ex) { Say(name + " failed: " + ex.Message); }
            };
            fxLoaders.Add(delegate { cb.Checked = Card.GetBool(feature, FxParam.Enable); });
            t.Controls.Add(cb, 0, row);
            t.SetColumnSpan(cb, 3);
            row++;
        }

        // A float parameter shown on a trackbar: bar position = value * scale (scale 100 for 0..1, 1 for Hz).
        void AddFxSlider(TableLayoutPanel t, ref int row, string name, uint feature, uint paramId,
                         float min, float max, int scale, string fmt)
        {
            t.RowCount = row + 1;
            Label l = new Label();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleRight;
            TrackBar bar = new TrackBar();
            bar.Minimum = (int)Math.Round(min * scale);
            bar.Maximum = (int)Math.Round(max * scale);
            bar.TickStyle = TickStyle.None;
            bar.AutoSize = false;
            bar.Height = 30;
            bar.Dock = DockStyle.Fill;
            Label val = new Label();
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            bar.ValueChanged += delegate
            {
                float v = bar.Value / (float)scale;
                val.Text = scale == 100 ? ((int)Math.Round(v * 100)).ToString(CultureInfo.InvariantCulture) + "%"
                                        : ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture) + " Hz";
                if (loading) return;
                try { Card.SetFloat(feature, paramId, v); }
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
            row++;
        }

        void AddFxMode(TableLayoutPanel t, ref int row, string name, uint feature, uint paramId, string[] modes)
        {
            t.RowCount = row + 1;
            Label l = new Label();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleRight;
            ComboBox cb = new ComboBox();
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
            row++;
        }

        static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            int r = t.RowCount;
            t.RowCount = r + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            Label l = new Label();
            l.Text = label;
            l.AutoSize = false;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            c.Dock = c is ComboBox ? DockStyle.Fill : DockStyle.None;
            t.Controls.Add(l, 0, r);
            t.Controls.Add(c, 1, r);
        }

        // ---------------- Equalizer ----------------
        TabPage BuildEqTab()
        {
            TabPage page = new TabPage("Equalizer");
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

            tbPreamp.Minimum = -24; tbPreamp.Maximum = 24; tbPreamp.TickFrequency = 4; // 0.5 dB steps, +-12 dB
            AddSlider(t, 1, "Preamp", tbPreamp, lblPreamp, EqParam.Preamp);
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                tbBands[i] = new TrackBar();
                lblBands[i] = new Label();
                tbBands[i].Minimum = -24; tbBands[i].Maximum = 24; tbBands[i].TickFrequency = 4; // 0.5 dB steps, +-12 dB (Command clamps at 12)
                AddSlider(t, 2 + i, BandNames[i], tbBands[i], lblBands[i], EqParam.Band0 + (uint)i);
            }

            Button reset = new Button();
            reset.Text = "Reset to flat";
            reset.AutoSize = true;
            reset.Click += delegate { ResetEq(); };
            t.Controls.Add(reset, 1, 2 + EqParam.BandCount);

            page.Controls.Add(t);
            return page;
        }

        void AddSlider(TableLayoutPanel t, int row, string name, TrackBar bar, Label val, uint paramId)
        {
            t.RowCount = Math.Max(t.RowCount, row + 1);
            Label l = new Label();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            bar.Dock = DockStyle.Fill;
            bar.AutoSize = false;
            bar.Height = 32;
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            val.Text = "0.0 dB";
            bar.ValueChanged += delegate
            {
                float db = bar.Value / 2f;
                val.Text = FormatDb(db);
                if (loading) return;
                try { Card.SetFloat(Feature.GraphicEq, paramId, db); }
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
            tbPreamp.Value = 0;                                   // each ValueChanged writes to the card
            for (int i = 0; i < EqParam.BandCount; i++) tbBands[i].Value = 0;
            Say("EQ reset to flat");
        }

        // ---------------- load / write ----------------
        void LoadFromCard()
        {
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
                LoadDsp();
                loaded = true;
                retries = 0;
                Say("Loaded current card settings" + (cbDirect.Checked ? " (Direct Mode on)" : ""));
            }
            catch (Exception ex)
            {
                // The card can still be busy right after Windows/the driver starts; try again a few times.
                Say("Could not read the card: " + ex.Message + (retries < 3 ? " (retrying)" : ""));
                if (retries++ < 3) retry.Start();
            }
            finally { loading = false; }
        }

        // EQ and effect values, re-read from the card. Call with `loading` already set.
        void LoadDsp()
        {
            try { cbScout.Checked = Card.GetScoutMode(); } catch (Exception) { }
            cbEqOn.Checked = Card.GetBool(Feature.GraphicEq, EqParam.Enable);
            SetBar(tbPreamp, Card.GetFloat(Feature.GraphicEq, EqParam.Preamp));
            for (int i = 0; i < EqParam.BandCount; i++)
                SetBar(tbBands[i], Card.GetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)i));
            foreach (Action load in fxLoaders) load();
        }

        // Direct Mode clears every effect's enable flag on the card, so the tabs have nothing to edit; grey them out.
        void ShowDspTabs(bool direct)
        {
            tpEq.Enabled = !direct;
            tpFx.Enabled = !direct;
            cbScout.Enabled = !direct;   // Direct Mode has priority over every other effect toggle
        }

        static void SelectClamped(ComboBox cb, uint v)
        {
            cb.SelectedIndex = (int)Math.Min(v, (uint)(cb.Items.Count - 1));
        }

        static void SetBar(TrackBar bar, float db)
        {
            int v = (int)Math.Round(db * 2f);
            bar.Value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, v));
        }

        void WriteOutput(uint v)
        {
            if (loading) return;
            try { Card.SetOutput(v); Say(v == Card.Speakers ? "Output: speakers" : "Output: headphones"); if (OutputChanged != null) OutputChanged(); }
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
        TabPage BuildProfilesTab()
        {
            TabPage page = new TabPage("Profiles");
            Label help = new Label();
            help.Text = "A profile stores the EQ, effects, headphone gain and DAC filter (not the output or Direct Mode). "
                      + "Profiles are also in the tray menu.";
            help.SetBounds(12, 10, 420, 34);

            lbProfiles.SetBounds(12, 50, 420, 150);
            lbProfiles.SelectedIndexChanged += delegate
            {
                if (lbProfiles.SelectedItem != null) tbProfile.Text = (string)lbProfiles.SelectedItem;
                SyncStartupCheck();
            };

            Label nl = new Label();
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

            page.Controls.AddRange(new Control[] { help, lbProfiles, nl, tbProfile, save, load, del, cbStartupProfile, cbAutostart });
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
                int failed = Profiles.Load(name);
                LoadFromCard();
                if (OutputChanged != null) OutputChanged();
                Say("Loaded profile \"" + name + "\"" + (failed > 0 ? " (" + failed + " values failed)" : ""));
            }
            catch (Exception ex) { Say("Load failed: " + ex.Message); }
        }

        void DeleteProfile()
        {
            string name = lbProfiles.SelectedItem as string;
            if (name == null) { Say("Select a profile to delete."); return; }
            if (MessageBox.Show("Delete profile \"" + name + "\"?", "OpenAE5", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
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
            loading = true; // the card may change effect values along with the master switch; re-read them without writing back
            try
            {
                bool direct = Card.SetDirectMode(cbDirect.Checked);
                cbDirect.Checked = direct;
                ShowDspTabs(direct);
                LoadDsp();
                Say((direct ? "Direct Mode on" : "Direct Mode off") + " | " + SpeakerCfgText());
                if (OutputChanged != null) OutputChanged();   // lets the tray refresh its checkmark
            }
            catch (Exception ex) { Say("Direct Mode failed: " + ex.Message); }
            finally { loading = false; }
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

        void WriteCombo(ComboBox cb, uint paramId, string what)
        {
            if (loading || cb.SelectedIndex < 0) return;
            try { uint back = Card.SetDword(Feature.DeviceControl, paramId, (uint)cb.SelectedIndex); Say(what + " = " + back); }
            catch (Exception ex) { Say(what + " failed: " + ex.Message); }
        }

        void Say(string s) { status.Text = s; }
    }
}
