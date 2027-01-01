// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Speaker calibration page.

using System;
using System.Globalization;
using Avalonia.Controls;
using OpenAE5.Com;

namespace OpenAE5.Desktop
{
    partial class MainWindow
    {
        Control calibrationBody;
        readonly Control[] speakerCards = new Control[Calibration.Speakers.Length];
        uint speakerLayout;   // as the card last reported it
        Control bassCard;

        void BuildCalibrationPage()
        {
            StackPanel page = NewPage(L.T("nav.calibration"), "\uE7F5",
                NewButton(L.T("effects.reset"), delegate { ResetToDefaults(Profiles.CalibrationItems, "Speaker calibration"); }));
            calibrationBody = pages[pages.Count - 1];

            ComboBox layout = Choice(L.T("calibration.layout_stereo"), "2.1", "4.0", "4.1", "5.1");
            layout.SelectionChanged += delegate
            {
                if (loading || layout.SelectedIndex < 0) return;
                uint wanted = Calibration.Layouts[layout.SelectedIndex];
                string what = "Speaker layout: " + L.ToEnglish((string)layout.SelectedItem);
                Session.Run("Speaker layout", delegate { Card.SetSpeakerLayout(wanted); return what; },
                    delegate(bool ok, Msg message) { Session.FollowUp(); });
            };
            PairRow(NewCard(page), L.T("calibration.layout"), L.T("calibration.layout_sub"), layout);
            appliers.Add(delegate(CardState s)
            {
                speakerLayout = s.SpeakerLayout;
                layout.SelectedIndex = Array.IndexOf(Calibration.Layouts, s.SpeakerLayout);
                layout.IsEnabled = s.Output == Card.Speakers && !Card.DigitalOnly;
                ShowSpeakers(s.HasBass);
            });

            AddBassCard(NewCard(page));
            for (int i = 0; i < Calibration.Speakers.Length; i++)
            {
                StackPanel card = NewCard(page);
                speakerCards[i] = (Control)card.Parent;
                AddSpeaker(card, Calibration.Speakers[i]);
            }
        }

        void AddBassCard(StackPanel card)
        {
            bassCard = (Control)card.Parent;
            ToggleSwitch redirect = SwitchRow(card, L.T("calibration.bass"), L.T("calibration.bass_sub"));
            Ui.OnToggle(redirect, delegate
            {
                WriteSwitch("Bass redirection", redirect.IsChecked == true, delegate(bool v) { return Card.SetBool(Feature.BassManagement, BassParam.Enable, v); });
            });
            Control[] parts;
            Slider crossover = AddSliderRow(card, L.T("calibration.crossover"), L.F("spoken.playback", L.T("calibration.crossover")),
                (int)(Calibration.MinCrossover / 10), (int)(Calibration.MaxCrossover / 10),
                delegate(int p) { return (p * 10).ToString(CultureInfo.InvariantCulture) + " Hz"; },
                delegate(int p) { WriteFloat(Feature.BassManagement, BassParam.Crossover, "Bass redirection crossover", p * 10); },
                out parts);
            Bind(crossover, Feature.BassManagement, BassParam.Crossover, delegate(float v) { return (int)Math.Round(v / 10f); });
            ToggleSwitch boost = SwitchRow(card, L.T("calibration.sub_boost"), null);
            Ui.OnToggle(boost, delegate
            {
                WriteSwitch("Subwoofer gain", boost.IsChecked == true, delegate(bool v) { return Card.SetBool(Feature.BassManagement, BassParam.SubwooferBoost, v); });
            });
            appliers.Add(delegate(CardState s)
            {
                uint raw;
                if (s.TryRaw(Feature.BassManagement, BassParam.Enable, out raw)) redirect.IsChecked = raw != 0;
                if (s.TryRaw(Feature.BassManagement, BassParam.SubwooferBoost, out raw)) boost.IsChecked = raw != 0;
            });
        }

        void ShowSpeakers(bool hasBass)
        {
            uint mask = Calibration.MaskFor(speakerLayout);
            for (int i = 0; i < speakerCards.Length; i++) speakerCards[i].IsVisible = (mask & (1u << i)) != 0;
            bassCard.IsVisible = Calibration.HasSubwoofer(speakerLayout);
            bassCard.IsEnabled = hasBass;
        }

        void AddSpeaker(Panel card, Calibration.Speaker speaker)
        {
            string name = L.T(speaker.Name), english = L.En(speaker.Name);
            AddRow(card, new TextBlock { Text = name, Margin = new Avalonia.Thickness(0, 8) });

            Control[] parts;
            int max = (int)Calibration.MaxLevel;
            Slider level = AddSliderRow(card, L.T("calibration.level"), L.F("spoken.playback", L.F("spoken.pair", name, L.T("calibration.level"))),
                -max, max,
                delegate(int p) { return (p > 0 ? "+" : "") + p.ToString(CultureInfo.InvariantCulture) + " dB"; },
                delegate(int p) { WriteFloat(Feature.SpeakerCalibrator, speaker.LevelId, english + " level", p); },
                out parts);
            Bind(level, Feature.SpeakerCalibrator, speaker.LevelId, delegate(float v) { return (int)Math.Round(v); });

            if (speaker.DelayId == 0) return;
            Slider distance = AddSliderRow(card, L.T("calibration.distance"), L.F("spoken.playback", L.F("spoken.pair", name, L.T("calibration.distance"))),
                Calibration.MinDecimetres, Calibration.MaxDecimetres,
                delegate(int p) { return (p / 10f).ToString("0.0", CultureInfo.CurrentCulture) + " m"; },
                delegate(int p) { WriteFloat(Feature.SpeakerCalibrator, speaker.DelayId, english + " distance", Calibration.DelayOf(p)); },
                out parts);
            Bind(distance, Feature.SpeakerCalibrator, speaker.DelayId, Calibration.DecimetresOf);
        }
    }
}
