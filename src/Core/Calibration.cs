// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Speaker calibration, as Sound Blaster Command offers it. The card stores a level in dB and a delay in
// seconds per speaker; Command's distance is that delay, counted from 2 metres.

using System;
using OpenAE5.Com;

namespace OpenAE5
{
    static class Calibration
    {
        public const float MaxLevel = 20f;               // dB, both ways
        public const int MinDecimetres = 3, MaxDecimetres = 20;   // 0.3 m .. 2.0 m, in steps of 0.1 m
        const float SpeedOfSound = 340f;                 // m/s, matches the delays Command writes
        public const float MaxDelay = (MaxDecimetres - MinDecimetres) / 10f / SpeedOfSound;

        public struct Speaker
        {
            public readonly string Name;                 // language key
            public readonly uint LevelId, DelayId;       // DelayId 0: no distance setting (subwoofer)
            public Speaker(string name, uint levelId, uint delayId) { Name = name; LevelId = levelId; DelayId = delayId; }
        }

        // The six speakers Command shows. The card also lists side speakers and polarity switches.
        public static readonly Speaker[] Speakers =
        {
            new Speaker(L.K("calibration.front_left"), 1, 17),
            new Speaker(L.K("calibration.front_right"), 2, 18),
            new Speaker(L.K("calibration.center"), 3, 19),
            new Speaker(L.K("calibration.subwoofer"), 4, 0),
            new Speaker(L.K("calibration.rear_left"), 5, 21),
            new Speaker(L.K("calibration.rear_right"), 6, 22),
        };

        // The layouts Command offers. Bit n of the mask is Speakers[n] (also the Windows channel order).
        public static readonly uint[] Layouts = { 0x03, 0x0B, 0x33, 0x3B, 0x3F };   // stereo, 2.1, 4.0, 4.1, 5.1
        public const uint AllSpeakers = 0x3F;

        // Which speakers to show for the card's PhysicalSpeakerConfig; all of them if it is none of the layouts.
        public static uint MaskFor(uint physical) { return Array.IndexOf(Layouts, physical) >= 0 ? physical : AllSpeakers; }

        // Like Command, X-Bass on speakers is for the stereo layout only. Headphones are not affected.
        public static bool XBassAvailable(bool onSpeakers, uint physical) { return !onSpeakers || physical == 0x03; }

        public static bool HasSubwoofer(uint physical) { return (MaskFor(physical) & 0x08) != 0; }

        // What Command writes for a layout: stereo has its own speaker configuration, every other layout uses the
        // multichannel one and differs only in PhysicalSpeakerConfig (which is the mask itself).
        public static uint SpeakerConfigFor(uint layout) { return layout == 0x03 ? 0x3003u : 0x0003F03Fu; }
        public static uint SizeConfigFor(uint layout) { return layout == 0x03 ? 0x03u : AllSpeakers; }

        public const float MinCrossover = 10f, MaxCrossover = 1000f;     // Hz, bass redirection

        public static float DelayOf(int decimetres)
        {
            int d = Math.Max(MinDecimetres, Math.Min(MaxDecimetres, decimetres));
            return (MaxDecimetres - d) / 10f / SpeedOfSound;
        }

        public static int DecimetresOf(float delay)
        {
            int d = (int)Math.Round(MaxDecimetres - delay * SpeedOfSound * 10f);
            return Math.Max(MinDecimetres, Math.Min(MaxDecimetres, d));
        }

        public static bool IsDelay(uint id) { foreach (Speaker s in Speakers) if (s.DelayId != 0 && s.DelayId == id) return true; return false; }
    }
}
