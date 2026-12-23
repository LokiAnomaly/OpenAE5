// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Built-in equalizer presets. The preamp is lowered by the largest boost so a preset does not clip.

namespace OpenAE5
{
    class EqPreset
    {
        public readonly string Name;     // language key
        public readonly float[] Bands;   // 31 Hz .. 16 kHz, dB
        EqPreset(string name, params float[] bands) { Name = name; Bands = bands; }

        public float Preamp
        {
            get
            {
                float max = 0;
                foreach (float b in Bands) if (b > max) max = b;
                return max == 0 ? 0 : -max;
            }
        }

        public static readonly EqPreset[] All =
        {
            new EqPreset(L.K("eq.flat"),          0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            new EqPreset(L.K("eq.bass_boost"),    6, 5, 4, 2, 0, 0, 0, 0, 0, 0),
            new EqPreset(L.K("eq.treble_boost"),  0, 0, 0, 0, 0, 1, 2, 4, 5, 5),
            new EqPreset(L.K("eq.voice_clarity"), -3, -2, -1, 0, 2, 4, 4, 2, 0, -1),
            new EqPreset(L.K("eq.v_shape"),       5, 4, 2, 0, -2, -2, 0, 2, 4, 5),
            new EqPreset(L.K("eq.footsteps"),     -4, -3, -1, 0, 0, 1, 3, 5, 3, 1),
        };
    }
}
