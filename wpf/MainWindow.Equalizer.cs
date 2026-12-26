// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Equalizer page. Mirrors BuildEqTab in src\SettingsForm.cs.

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenAE5.Com;

namespace OpenAE5.Wpf
{
    partial class MainWindow
    {
        static readonly string[] BandNames = { "31 Hz", "62 Hz", "125 Hz", "250 Hz", "500 Hz", "1 kHz", "2 kHz", "4 kHz", "8 kHz", "16 kHz" };
        static readonly string[] BandShort = { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };

        readonly Slider[] eqBars = new Slider[1 + EqParam.BandCount];   // preamp, then the bands; steps of 0.5 dB
        ComboBox preset;
        CheckBox eqOn;
        EqCurve curve;

        void BuildEqualizerPage()
        {
            StackPanel page = NewPage(L.T("common.equalizer"), "\uE9E9",
                NewButton(L.T("eq.reset"), delegate { ApplyPreset(EqPreset.All[0]); }));
            equalizerBody = pages[pages.Count - 1];   // the whole page, Reset button included

            StackPanel top = NewCard(page);
            string[] names = new string[1 + EqPreset.All.Length];
            names[0] = L.T("eq.custom");
            for (int i = 0; i < EqPreset.All.Length; i++) names[i + 1] = L.T(EqPreset.All[i].Name);
            preset = Choice(names);
            preset.SelectedIndex = 0;
            preset.SelectionChanged += delegate { if (!loading && !syncing && preset.SelectedIndex > 0) ApplyPreset(EqPreset.All[preset.SelectedIndex - 1]); };
            PairRow(top, L.T("eq.preset"), null, preset);

            // The card keeps one equalizer per output; this page edits the active one, and says which.
            eqOn = new CheckBox { Style = (Style)FindResource("Switch") };
            TextBlock eqSub = new TextBlock { Text = L.T("eq.sub_active"), Style = (Style)FindResource("Sub") };
            DockPanel row = new DockPanel { Style = (Style)FindResource("Row") };
            DockPanel.SetDock(eqOn, Dock.Right);
            System.Windows.Automation.AutomationProperties.SetName(eqOn, L.T("eq.enable"));
            StackPanel titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = L.T("eq.enable") });
            titles.Children.Add(eqSub);
            row.Children.Add(eqOn);
            row.Children.Add(titles);
            AddRow(top, row);

            Grid grid = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            for (int i = 0; i < 1 + EqParam.BandCount; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (double height in new[] { 96.0, 26.0, 240.0, 24.0 }) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height) });
            curve = new EqCurve();
            Grid.SetColumn(curve, 1);
            Grid.SetColumnSpan(curve, EqParam.BandCount);
            grid.Children.Add(curve);
            NewCard(page).Children.Add(grid);

            OnToggle(eqOn, delegate
            {
                curve.Active = eqOn.IsChecked == true;
                WriteSwitch("Equalizer", eqOn.IsChecked == true, delegate(bool v) { return Card.SetBool(Feature.GraphicEq, EqParam.Enable, v); });
            });
            appliers.Add(delegate(CardState s)
            {
                eqSub.Text = L.T(s.Output == Card.Headphones ? L.K("eq.sub_headphones") : s.Output == Card.Speakers ? L.K("eq.sub_speakers") : L.K("eq.sub_active"));
                uint raw;
                if (s.TryRaw(Feature.GraphicEq, EqParam.Enable, out raw)) eqOn.IsChecked = raw != 0;
                curve.Active = eqOn.IsChecked == true;
            });

            AddEqSlider(grid, 0, L.T("eq.preamp"), L.T("eq.preamp_short"), EqParam.Preamp, delegate(float db) { curve.SetPreamp(db); });
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                int k = i;
                AddEqSlider(grid, i + 1, BandNames[i], BandShort[i], EqParam.Band0 + (uint)i, delegate(float db) { curve.SetBand(k, db); });
            }
        }

        // One column: value on top, the slider under it, then the frequency.
        void AddEqSlider(Grid grid, int column, string name, string caption, uint paramId, Action<float> show)
        {
            TextBlock value = new TextBlock { Text = "0.0", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            TextBlock label = new TextBlock { Text = caption, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Slider bar = NewSlider(-24, 24, L.F("spoken.equalizer", name));   // +-12 dB (Command clamps at 12)
            bar.Orientation = Orientation.Vertical;
            bar.HorizontalAlignment = HorizontalAlignment.Center;
            eqBars[column] = bar;
            bar.ValueChanged += delegate
            {
                float db = (float)bar.Value / 2f;
                value.Text = db.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
                show(db);
                if (!loading) ShowPreset();
            };
            string english = "Equalizer " + L.ToEnglish(name);
            OnCommit(bar, delegate { WriteFloat(Feature.GraphicEq, paramId, english, (float)bar.Value / 2f); });
            Bind(bar, Feature.GraphicEq, paramId, delegate(float db) { return (int)Math.Round(db * 2f); });

            Grid.SetColumn(value, column);
            Grid.SetRow(value, 1);
            Grid.SetColumn(bar, column);
            Grid.SetRow(bar, 2);
            Grid.SetColumn(label, column);
            Grid.SetRow(label, 3);
            grid.Children.Add(value);
            grid.Children.Add(bar);
            grid.Children.Add(label);
        }

        // Names the preset the sliders currently match, else "Custom".
        void ShowPreset()
        {
            if (preset == null || eqBars[EqParam.BandCount] == null) return;
            int match = 0;
            for (int p = 0; p < EqPreset.All.Length && match == 0; p++)
            {
                bool same = (int)eqBars[0].Value == (int)Math.Round(EqPreset.All[p].Preamp * 2f);
                for (int i = 0; same && i < EqParam.BandCount; i++) same = (int)eqBars[i + 1].Value == (int)Math.Round(EqPreset.All[p].Bands[i] * 2f);
                if (same) match = p + 1;
            }
            syncing = true;
            try { preset.SelectedIndex = match; }
            finally { syncing = false; }
        }

        void ApplyPreset(EqPreset chosen)
        {
            // Move every bar first (no card writes), then write each value exactly once on the card thread.
            bool was = loading;
            loading = true;
            try
            {
                eqBars[0].Value = (int)Math.Round(chosen.Preamp * 2f);
                for (int i = 0; i < EqParam.BandCount; i++) eqBars[i + 1].Value = (int)Math.Round(chosen.Bands[i] * 2f);
                ShowPreset();
            }
            finally { loading = was; }
            string which = OutputSuffix();
            bool flat = chosen == EqPreset.All[0];
            Session.Run("Equalizer preset", delegate
            {
                int failed = 0;
                try { Card.SetFloat(Feature.GraphicEq, EqParam.Preamp, chosen.Preamp); } catch (Exception) { failed++; }
                for (int i = 0; i < EqParam.BandCount; i++)
                    try { Card.SetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)i, chosen.Bands[i]); } catch (Exception) { failed++; }
                if (!flat) Card.SetBool(Feature.GraphicEq, EqParam.Enable, true);   // a chosen preset should be heard
                string what = flat ? "EQ reset to flat" : "EQ preset \"" + L.En(chosen.Name) + "\"";
                return what + which + (failed == 0 ? "" : ": " + failed + " values could not be written");
            }, null);
        }
    }
}
