// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Thin wrapper around ISoundCore for one bound audio endpoint.
// Keeps one COM connection open; if a call fails it reconnects once and retries.
// Must be used from a single STA thread (the UI thread).

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using OpenAE5.Com;

namespace OpenAE5
{
    static class Card
    {
        public const uint Headphones = 0;
        public const uint Speakers = 1;

        static string endpoint;
        static ISoundCore core;

        public static void Init(string endpointId) { endpoint = endpointId; }

        // A separate, caller-owned connection (used by "--dump"); the caller must not share it across threads.
        internal static ISoundCore Connect() { return Open(); }

        static ISoundCore Open()
        {
            Type t = Type.GetTypeFromCLSID(Clsid.HdaMgr, true);
            ISoundCore c = (ISoundCore)Activator.CreateInstance(t);
            StHardwareInfo hw = new StHardwareInfo();
            hw.infoType = 0; // endpoint id
            hw.info.endpointId = new ushort[260];
            for (int i = 0; i < endpoint.Length && i < 259; i++)
                hw.info.endpointId[i] = endpoint[i];
            c.BindHardware(ref hw);
            return c;
        }

        static void Reset()
        {
            if (core != null)
            {
                try { Marshal.ReleaseComObject(core); } catch (Exception) { }
                core = null;
            }
        }

        static StParam P(uint feature, uint id)
        {
            StParam p = new StParam();
            p.featureId = feature;
            p.paramId = id;
            p.contextId = 0; // current context
            return p;
        }

        static uint ReadRaw(ISoundCore c, uint feature, uint id)
        {
            StParamValue v;
            c.GetParamValue(P(feature, id), out v);
            return v.raw;
        }

        public static uint GetRaw(uint feature, uint id)
        {
            try { if (core == null) core = Open(); return ReadRaw(core, feature, id); }
            catch (Exception) { Reset(); core = Open(); return ReadRaw(core, feature, id); }
        }

        static uint ReadDefault(ISoundCore c, uint feature, uint id)
        {
            StParamInfo info;
            c.GetParamInfo(P(feature, id), out info);
            return info.defaultVal.raw;
        }

        // The default value the card reports for a parameter (same raw encoding as GetRaw).
        public static uint GetDefaultRaw(uint feature, uint id)
        {
            try { if (core == null) core = Open(); return ReadDefault(core, feature, id); }
            catch (Exception) { Reset(); core = Open(); return ReadDefault(core, feature, id); }
        }

        static void ReadRange(ISoundCore c, uint feature, uint id, out uint min, out uint max)
        {
            StParamInfo info;
            c.GetParamInfo(P(feature, id), out info);
            min = info.minVal.raw;
            max = info.maxVal.raw;
        }

        // The range the card reports for a parameter (raw encoding as in GetRaw: floats are IEEE bits).
        // Returns false if the card cannot tell.
        public static bool TryGetRangeRaw(uint feature, uint id, out uint min, out uint max)
        {
            try
            {
                try { if (core == null) core = Open(); ReadRange(core, feature, id, out min, out max); }
                catch (Exception) { Reset(); core = Open(); ReadRange(core, feature, id, out min, out max); }
                return true;
            }
            catch (Exception) { min = 0; max = 0; return false; }
        }

        static uint WriteRaw(ISoundCore c, uint feature, uint id, int type, uint raw)
        {
            StParamValue v = new StParamValue();
            v.paramType = type;
            v.raw = raw;
            c.SetParamValue(P(feature, id), v);
            return ReadRaw(c, feature, id); // read back what the card actually holds
        }

        public static uint SetRaw(uint feature, uint id, int type, uint raw)
        {
            try { if (core == null) core = Open(); return WriteRaw(core, feature, id, type, raw); }
            catch (Exception) { Reset(); core = Open(); return WriteRaw(core, feature, id, type, raw); }
        }

        // ---- typed helpers ----
        public static uint GetDword(uint feature, uint id) { return GetRaw(feature, id); }
        public static uint SetDword(uint feature, uint id, uint v) { return SetRaw(feature, id, ParamType.Dword, v); }
        public static bool GetBool(uint feature, uint id) { return GetRaw(feature, id) != 0; }
        public static bool SetBool(uint feature, uint id, bool v) { return SetRaw(feature, id, ParamType.Bool, v ? 1u : 0u) != 0; }
        public static float GetFloat(uint feature, uint id) { return BitConverter.ToSingle(BitConverter.GetBytes(GetRaw(feature, id)), 0); }
        public static float SetFloat(uint feature, uint id, float v)
        {
            uint raw = BitConverter.ToUInt32(BitConverter.GetBytes(v), 0);
            return BitConverter.ToSingle(BitConverter.GetBytes(SetRaw(feature, id, ParamType.Float, raw)), 0);
        }

        public static uint GetOutput() { return GetDword(Feature.DeviceControl, DevParam.SelectOutput); }
        public static uint SetOutput(uint v) { return SetDword(Feature.DeviceControl, DevParam.SelectOutput, v); }

        // Direct Mode (Command's name) is the inverse of the effects master switch:
        // Direct ON == THXEfx Master OnOff 0 (all DSP effects bypassed), Direct OFF == 1.
        // Scout Mode master switch (EfxMaster id 6). Direct Mode has priority over it: while Direct Mode is on,
        // Scout Mode is forced off and cannot be changed (SetDirectMode saves and restores it).
        public static bool GetScoutMode() { return GetBool(Feature.EfxMaster, EfxParam.ScoutMode); }
        public static bool SetScoutMode(bool on)
        {
            if (on && GetDirectMode()) throw new InvalidOperationException("Scout Mode is not available in Direct Mode.");
            return SetBool(Feature.EfxMaster, EfxParam.ScoutMode, on);
        }

        public static bool GetDirectMode() { return !GetBool(Feature.EfxMaster, EfxParam.ThxMaster); }

        // The master switch alone leaves each effect's own Enable flag and the speaker config untouched
        // (confirmed on hardware), so Command's Direct Mode must do more. Dumps show that in Direct Mode
        // every effect Enable reads 0 and SpeakerConfig is 0x90000000 (stereo). We do the same, and remember
        // the previous values in %APPDATA%\OpenAE5\direct-saved.txt so leaving Direct Mode restores them.
        static readonly uint[] FxFeatures = { Feature.Cmss3d, Feature.DialogPlus, Feature.SmartVolume,
                                              Feature.Crystalizer, Feature.GraphicEq, Feature.XBass };
        const uint DirectSpeakerConfig = 0x90000000;

        static string SavedPath()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenAE5"), "direct-saved.txt");
        }

        public static bool SetDirectMode(bool direct)
        {
            if (direct)
            {
                if (!GetDirectMode())   // not already in Direct Mode: remember what to restore
                {
                    List<string> lines = new List<string>();
                    foreach (uint f in FxFeatures)
                        lines.Add(f.ToString("X8") + "=" + (GetBool(f, FxParam.Enable) ? 1 : 0));
                    lines.Add("spk=" + GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig));
                    lines.Add("scout=" + (GetBool(Feature.EfxMaster, EfxParam.ScoutMode) ? 1 : 0));
                    string path = SavedPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllLines(path, lines.ToArray());
                }
                foreach (uint f in FxFeatures) SetBool(f, FxParam.Enable, false);
                SetBool(Feature.EfxMaster, EfxParam.ScoutMode, false);
                SetBool(Feature.EfxMaster, EfxParam.ThxMaster, false);
                try { SetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig, DirectSpeakerConfig); }
                catch (Exception) { } // may be read-only on some firmware; the status bar shows what the card holds
            }
            else
            {
                SetBool(Feature.EfxMaster, EfxParam.ThxMaster, true);
                string path = SavedPath();
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path))
                    {
                        string[] kv = line.Split('=');
                        if (kv.Length != 2) continue;
                        uint val;
                        if (!uint.TryParse(kv[1], out val)) continue;
                        try
                        {
                            if (kv[0] == "spk") SetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig, val);
                            else if (kv[0] == "scout") SetBool(Feature.EfxMaster, EfxParam.ScoutMode, val != 0);
                            else SetBool(Convert.ToUInt32(kv[0], 16), FxParam.Enable, val != 0);
                        }
                        catch (Exception) { }
                    }
                    File.Delete(path);
                }
            }
            return GetDirectMode();
        }

        // Finds the active render endpoint called "Speakers (... AE-5 ...)" via the MMDevices registry key.
        // Returns an id like {0.0.0.00000000}.{GUID}, or null.
        public static string FindEndpoint()
        {
            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey render = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
            {
                if (render == null) return null;
                foreach (string name in render.GetSubKeyNames())
                {
                    using (RegistryKey k = render.OpenSubKey(name))
                    {
                        if (k == null) continue;
                        object state = k.GetValue("DeviceState");
                        if (state == null || Convert.ToInt32(state) != 1) continue; // 1 = active
                        using (RegistryKey props = k.OpenSubKey("Properties"))
                        {
                            if (props == null) continue;
                            bool isAe5 = false, isSpeakers = false;
                            foreach (string vn in props.GetValueNames())
                            {
                                string s = props.GetValue(vn) as string;
                                if (s == null) continue;
                                if (s.IndexOf("AE-5", StringComparison.OrdinalIgnoreCase) >= 0) isAe5 = true;
                                if (s.Equals("Speakers", StringComparison.OrdinalIgnoreCase)) isSpeakers = true;
                            }
                            if (isAe5 && isSpeakers) return "{0.0.0.00000000}." + name;
                        }
                    }
                }
            }
            return null;
        }
    }
}
