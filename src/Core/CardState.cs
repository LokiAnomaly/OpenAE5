// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// One snapshot of everything the windows show. It is read on the card thread and handed to the UI, so no
// window ever talks to the card while painting, and every control shows what the card really holds (a failed
// write is undone on screen by the next snapshot).

using System;
using System.Collections.Generic;
using OpenAE5.Com;

namespace OpenAE5
{
    class CardState
    {
        public bool Ok;                 // false: the card could not be read at all, see Error
        public string Error = "";
        public bool Direct, Scout, Retain, HasRetain;
        public bool Sbx, HasSbx;
        public bool HasCalibration;
        public uint SpeakerLayout;      // PhysicalSpeakerConfig, 0 if the card did not say
        public bool HasBass;
        public uint Output = uint.MaxValue, LineOut, HpLoad, Dac;
        public readonly Dictionary<ulong, uint> Values = new Dictionary<ulong, uint>();
        public readonly List<uint> Refused = new List<uint>();   // effects the card does not accept on this output
        public string Issues = "";

        public static ulong Key(uint feature, uint id) { return ((ulong)feature << 32) | id; }
        public bool TryRaw(uint feature, uint id, out uint raw) { return Values.TryGetValue(Key(feature, id), out raw); }
        public static float AsFloat(uint raw) { return BitConverter.ToSingle(BitConverter.GetBytes(raw), 0); }

        static readonly uint[] Effects = { Feature.Cmss3d, Feature.Crystalizer, Feature.XBass, Feature.SmartVolume, Feature.DialogPlus,
                                           Feature.NoiseReduction, Feature.Aec, Feature.MicSmartVolume, Feature.VoiceFx };

        public static CardState Read()
        {
            CardState s = new CardState();
            try
            {
                s.Direct = Card.GetDirectMode();
                s.Output = Card.GetOutput();
            }
            catch (Exception ex) { s.Error = ex.Message; return s; }
            s.Ok = true;

            List<string> bad = new List<string>();
            Action<Action> read = delegate(Action a)
            {
                try { a(); }
                catch (Exception ex)
                {
                    if (!Card.IsDenied(ex) && !bad.Contains(ex.Message)) bad.Add(ex.Message);   // denials are listed by name below
                }
            };
            read(delegate { s.LineOut = Card.GetDword(Feature.DeviceControl, DevParam.LineOutConfig); });
            read(delegate { s.HpLoad = Card.GetDword(Feature.DeviceControl, DevParam.HpLoadSelect); });
            read(delegate { s.Dac = Card.GetDword(Feature.DeviceControl, DevParam.DacFilterTypeSelect); });
            try { s.Retain = Card.GetBool(Feature.DeviceControl, DevParam.RetainHpLoad); s.HasRetain = true; } catch (Exception) { }   // not on every card
            read(delegate { s.Scout = Card.GetScoutMode(); });
            try { s.Sbx = Card.GetBool(Feature.EfxMaster, EfxParam.ThxMaster); s.HasSbx = true; } catch (Exception) { }

            Action<uint, uint> value = delegate(uint f, uint id) { read(delegate { s.Values[Key(f, id)] = Card.GetRaw(f, id); }); };
            for (uint id = EqParam.Enable; id < EqParam.Band0 + (uint)EqParam.BandCount; id++) value(Feature.GraphicEq, id);
            foreach (Profiles.Item it in Profiles.EffectItems) value(it.Feature, it.Id);
            foreach (Profiles.Item it in Profiles.MicItems) value(it.Feature, it.Id);

            // Not on every card, so a failed read is not reported: the page is greyed out instead.
            foreach (Profiles.Item it in Profiles.CalibrationItems)
                try { s.Values[Key(it.Feature, it.Id)] = Card.GetRaw(it.Feature, it.Id); s.HasCalibration = true; }
                catch (Exception) { break; }

            try { s.SpeakerLayout = Card.GetDword(Feature.ProcessingControl, ProcParam.PhysicalSpeakerConfig); } catch (Exception) { }
            // Bass redirection is refused without a subwoofer, so it is only asked for when there is one.
            if (Calibration.HasSubwoofer(s.SpeakerLayout))
                foreach (Profiles.Item it in Profiles.BassItems)
                    try { s.Values[Key(it.Feature, it.Id)] = Card.GetRaw(it.Feature, it.Id); s.HasBass = true; }
                    catch (Exception) { break; }

            List<string> denied = Card.DeniedFeatureNames();
            foreach (uint f in Effects)
            {
                // On speakers, X-Bass works in stereo only (Sound Blaster Command greys it out otherwise).
                bool refused = f == Feature.XBass && !Calibration.XBassAvailable(s.Output == Card.Speakers, s.SpeakerLayout);
                if (!refused)
                    try { Card.GetBool(f, FxParam.Enable); } catch (Exception ex) { refused = Card.IsDenied(ex); }
                if (refused) s.Refused.Add(f);
            }
            s.Issues = (denied.Count == 0 ? "" : "Not available on this output right now: " + string.Join(", ", denied.ToArray()))
                     + (bad.Count == 0 ? "" : (denied.Count == 0 ? "" : " | ") + "Could not read: " + string.Join("; ", bad.ToArray()));
            return s;
        }
    }
}
