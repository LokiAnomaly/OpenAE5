// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Output page.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using OpenAE5.Com;

namespace OpenAE5.Desktop
{
    partial class MainWindow
    {
        int gainShown = -1;                 // headphone gain the card last reported
        uint activeOutput = uint.MaxValue;
        bool asking;                        // the high-gain question is open
        RadioButton speakers, headphones;
        ToggleSwitch direct, scout, retain;
        ComboBox lineOut, gain, dac;

        void BuildOutputPage()
        {
            StackPanel page = NewPage(L.T("nav.output"), "\uE767");

            speakers = new RadioButton { Content = L.T("common.speakers"), GroupName = "output", Margin = new Thickness(0, 0, 16, 0) };
            headphones = new RadioButton { Content = L.T("common.headphones"), GroupName = "output" };
            StackPanel radios = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            radios.Children.Add(speakers);
            radios.Children.Add(headphones);
            PairRow(NewCard(page), L.T("output.sub"), null, radios);

            StackPanel note = NewCard(page);
            note.Children.Add(new TextBlock { Text = L.T("msg.digital_only"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12) });
            Control digitalNote = (Control)note.Parent;   // the whole card
            digitalNote.IsVisible = Card.DigitalOnly;

            StackPanel modes = NewCard(page);
            direct = SwitchRow(modes, L.T("common.direct_mode"), L.T("output.direct_sub"));
            scout = SwitchRow(modes, L.T("common.scout_mode"), L.T("output.scout_sub"));

            StackPanel c = NewCard(page);
            lineOut = Choice(L.T("output.line_multi"), L.T("output.line_stereo"), L.T("output.line_pseudo"));
            PairRow(c, L.T("output.line_out"), null, lineOut);
            gain = Choice(L.T("output.gain_low"), L.T("output.gain_normal"), L.T("output.gain_high"));
            PairRow(c, L.T("output.gain"), L.T("output.gain_sub"), gain);
            retain = SwitchRow(c, L.T("output.gain_remember"), null);
            ToolTip.SetTip(retain, L.T("output.gain_remember_tip"));
            dac = Choice(L.T("output.dac_fast"), L.T("output.dac_slow"), L.T("output.dac_min"));
            PairRow(c, L.T("output.dac"), L.T("output.dac_sub"), dac);

            speakers.IsCheckedChanged += delegate { if (speakers.IsChecked == true) WriteOutput(Card.Speakers); };
            headphones.IsCheckedChanged += delegate { if (headphones.IsChecked == true) WriteOutput(Card.Headphones); };
            Ui.OnToggle(direct, WriteDirect);
            Ui.OnToggle(scout, delegate { WriteSwitch("Scout Mode", scout.IsChecked == true, Card.SetScoutMode); });
            Ui.OnToggle(retain, delegate { WriteSwitch("Remember headphone gain", retain.IsChecked == true, delegate(bool v) { return Card.SetBool(Feature.DeviceControl, DevParam.RetainHpLoad, v); }); });
            lineOut.SelectionChanged += delegate { WriteChoice(lineOut, DevParam.LineOutConfig, "Line-out mode"); };
            gain.SelectionChanged += delegate { WriteGain(); };
            dac.SelectionChanged += delegate { WriteChoice(dac, DevParam.DacFilterTypeSelect, "DAC filter"); };

            appliers.Add(delegate(CardState s)
            {
                activeOutput = s.Output;
                speakers.IsChecked = s.Output == Card.Speakers;
                headphones.IsChecked = s.Output == Card.Headphones;   // unknown values leave both unchecked
                bool analog = !Card.DigitalOnly;   // can change while the app runs
                digitalNote.IsVisible = Card.DigitalOnly;
                speakers.IsEnabled = headphones.IsEnabled = direct.IsEnabled = gain.IsEnabled = dac.IsEnabled = analog;
                direct.IsChecked = s.Direct;
                scout.IsChecked = s.Scout;
                scout.IsEnabled = !s.Direct;
                Select(lineOut, s.LineOut);
                Select(gain, s.HpLoad);
                gainShown = gain.SelectedIndex;
                retain.IsEnabled = analog && s.HasRetain;
                retain.IsChecked = s.Retain;
                Select(dac, s.Dac);
            });
        }

        void WriteOutput(uint value)
        {
            if (loading) return;
            Session.Run("Output switch", delegate
            {
                uint back = Card.SetOutput(value);
                return (back == Card.Speakers ? "Output: speakers" : "Output: headphones") + (Card.GetDirectMode() ? " | " + SpeakerCfgText() : "");
            }, null);
        }

        void WriteDirect()
        {
            if (loading) return;
            bool want = direct.IsChecked == true;
            equalizerBody.IsEnabled = effectsBody.IsEnabled = microphoneBody.IsEnabled = !want;
            if (want) calibrationBody.IsEnabled = false;   // switched on again by the next snapshot
            scout.IsEnabled = !want;
            Session.Run("Direct Mode", delegate
            {
                bool on = Card.SetDirectMode(want);
                return (on ? "Direct Mode on" : "Direct Mode off") + " | " + SpeakerCfgText() + (Card.DirectNote.Length > 0 ? " | " + Card.DirectNote : "");
            }, null);
        }

        // Diagnostic (card thread): what the card reports as speaker configuration right now.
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

        void WriteSwitch(string name, bool value, Func<bool, bool> set)
        {
            if (loading) return;
            Session.Run(name, delegate { return name + (set(value) ? " on" : " off"); }, null);
        }

        void WriteChoice(ComboBox box, uint paramId, string what)
        {
            if (loading || box.SelectedIndex < 0) return;
            uint value = (uint)box.SelectedIndex;
            string label = L.ToEnglish((string)box.SelectedItem);
            Session.Run(what, delegate { Card.SetDword(Feature.DeviceControl, paramId, value); return what + ": " + label; }, null);
        }

        // High gain is loud on low-impedance headphones, so ask before raising it that far. "No" is the default.
        async void WriteGain()
        {
            if (loading || asking || gain.SelectedIndex < 0) return;
            int wanted = gain.SelectedIndex;
            bool yes = wanted != 2 || gainShown == 2;
            if (!yes)
            {
                asking = true;
                try { yes = await Confirm(L.T("output.high_gain_question")); }
                finally { asking = false; }
            }
            // A snapshot may have redrawn the box while the question was open, so set it again either way.
            loading = true;
            try { gain.SelectedIndex = yes ? wanted : gainShown; }
            finally { loading = false; }
            if (!yes) return;
            gainShown = wanted;
            WriteChoice(gain, DevParam.HpLoadSelect, "Headphone gain");
        }
    }
}
