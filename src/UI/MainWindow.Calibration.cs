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

        void BuildCalibrationPage()
        {
            StackPanel page = NewPage(L.T("nav.calibration"), "\uE7F5",
                NewButton(L.T("effects.reset"), delegate { ResetToDefaults(Profiles.CalibrationItems, "Speaker calibration"); }));
            calibrationBody = pages[pages.Count - 1];
            foreach (Calibration.Speaker speaker in Calibration.Speakers) AddSpeaker(NewCard(page), speaker);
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
