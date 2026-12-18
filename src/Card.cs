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

        static bool IsDenied(Exception ex)
        {
            COMException ce = ex as COMException;
            return (ce != null && ce.ErrorCode == unchecked((int)0x80070005)) || ex.Message.Contains("0x80070005");
        }

        // The driver answers E_ACCESSDENIED for a moment while it reconfigures (e.g. right after the speaker layout
        // changes). Reads and writes are retried a few times on that one error; everything else passes straight through.
        static T Retry<T>(string what, uint feature, uint id, Func<T> op)
        {
            lock (denied)
            {
                int t;
                if (denied.TryGetValue(feature, out t) && Environment.TickCount - t < 4000)
                    throw new Exception("Access is denied. (0x80070005) [" + what + " " + FeatureName(feature) + " param " + id + "]");
            }
            for (int i = 0; ; i++)
            {
                try { return op(); }
                catch (Exception ex)
                {
                    if (!IsDenied(ex)) throw;
                    if (i >= 3)
                    {
                        lock (denied) denied[feature] = Environment.TickCount;
                        throw new Exception(ex.Message + " [" + what + " " + FeatureName(feature) + " param " + id + "]", ex);
                    }
                    System.Threading.Thread.Sleep(250);
                }
            }
        }

        // Features the card refused with "access denied" lately (feature id -> Environment.TickCount). The card does this
        // per feature (X-Bass on speakers in a multichannel layout, for example), so later calls fail at once instead of
        // waiting through the retries again. Cleared when the output or Direct Mode changes.
        static readonly Dictionary<uint, int> denied = new Dictionary<uint, int>();

        public static void ForgetDenied() { lock (denied) denied.Clear(); }

        public static string FeatureName(uint f)
        {
            if (f == Feature.Cmss3d) return "Surround";
            if (f == Feature.Crystalizer) return "Crystalizer";
            if (f == Feature.XBass) return "X-Bass";
            if (f == Feature.SmartVolume) return "Smart Volume";
            if (f == Feature.DialogPlus) return "Dialog Plus";
            if (f == Feature.GraphicEq) return "Equalizer";
            return "feature 0x" + f.ToString("X8");
        }

        // Names of the features the card is currently refusing.
        public static List<string> DeniedFeatureNames()
        {
            List<string> r = new List<string>();
            lock (denied)
                foreach (KeyValuePair<uint, int> kv in denied)
                    if (Environment.TickCount - kv.Value < 4000) r.Add(FeatureName(kv.Key));
            return r;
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
            return Retry<uint>("read", feature, id, delegate
            {
                try { if (core == null) core = Open(); return ReadRaw(core, feature, id); }
                catch (Exception) { Reset(); core = Open(); return ReadRaw(core, feature, id); }
            });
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
            return Retry<uint>("write", feature, id, delegate
            {
                try { if (core == null) core = Open(); return WriteRaw(core, feature, id, type, raw); }
                catch (Exception) { Reset(); core = Open(); return WriteRaw(core, feature, id, type, raw); }
            });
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
        public static uint SetOutput(uint v)
        {
            ForgetDenied();
            uint back = SetDword(Feature.DeviceControl, DevParam.SelectOutput, v);
            // In Direct Mode the speaker layout is the output's Direct variant, so it has to follow the output.
            try { if (GetDirectMode()) ApplyDirectConfig(back); } catch (Exception) { }
            return back;
        }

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

        // Microphone effects. A --watch log of Command shows that ticking one effect writes the mic master
        // (EfxMaster id 5) first and then the effect's Enable. The bitmask Command reads its check boxes from
        // (EfxMaster id 4, "VIP LastState": 2 = Noise Reduction, 4 = Echo Cancellation, 8 = Smart Volume)
        // is kept by the driver itself: writing it from here fails with E_FAIL. It only follows an Enable write
        // while the master is already on, so the master has to be switched on first.
        static readonly uint[] MicFeatures = { Feature.NoiseReduction, Feature.Aec, Feature.MicSmartVolume, Feature.VoiceFx };

        static uint MicBit(uint feature)
        {
            if (feature == Feature.NoiseReduction) return 2;
            if (feature == Feature.Aec) return 4;
            if (feature == Feature.MicSmartVolume) return 8;
            if (feature == Feature.VoiceFx) return 1;
            return 0;
        }

        public static bool SetMicEffect(uint feature, bool on)
        {
            if (on)
            {
                // The driver sometimes switches other mic effects on by itself (ticking Echo Cancellation also
                // turned Noise Reduction on, with Command closed). Remember what was off and put it back.
                List<uint> wasOff = new List<uint>();
                foreach (uint f in MicFeatures)
                    if (f != feature) { try { if (!GetBool(f, FxParam.Enable)) wasOff.Add(f); } catch (Exception) { } }
                Step("mic master on", delegate { SetBool(Feature.EfxMaster, EfxParam.VipMaster, true); });
                bool res = Step<bool>("effect enable", delegate { return SetBool(feature, FxParam.Enable, true); });
                foreach (uint f in wasOff)
                {
                    uint g = f;
                    try { if (GetBool(g, FxParam.Enable)) SetBool(g, FxParam.Enable, false); } catch (Exception) { }
                }
                return res;
            }
            bool back = Step<bool>("effect disable", delegate { return SetBool(feature, FxParam.Enable, false); });
            bool any = false;
            foreach (uint f in MicFeatures)
                if (f != feature) { try { if (GetBool(f, FxParam.Enable)) any = true; } catch (Exception) { } }
            if (!any) Step("mic master off", delegate { SetBool(Feature.EfxMaster, EfxParam.VipMaster, false); });
            return back;
        }

        // After a profile load or a reset: master follows the effects, and the driver's bitmask is refreshed
        // by switching each effect that is on off and on again while the master is on.
        public static void SyncMicState()
        {
            uint want = 0; bool any = false;
            List<uint> on = new List<uint>();
            foreach (uint f in MicFeatures)
            {
                bool e;
                try { e = GetBool(f, FxParam.Enable); } catch (Exception) { continue; }
                if (e) { any = true; want |= MicBit(f); on.Add(f); }
            }
            Step("mic master", delegate { SetBool(Feature.EfxMaster, EfxParam.VipMaster, any); });
            if (!any) return;
            uint have = GetRaw(Feature.EfxMaster, EfxParam.VipLastState);
            if ((have & 14u) == want) return;
            foreach (uint f in on)
            {
                uint g = f;
                Step("refreshing mic state", delegate { SetBool(g, FxParam.Enable, false); SetBool(g, FxParam.Enable, true); });
            }
        }

        // The master switch alone leaves each effect's own Enable flag and the speaker config untouched
        // (confirmed on hardware), so Command's Direct Mode must do more. Dumps show that in Direct Mode
        // every effect Enable reads 0 and SpeakerConfig is 0x90000000 (stereo). We do the same, and remember
        // the previous values in %APPDATA%\OpenAE5\direct-saved.txt so leaving Direct Mode restores them.
        static readonly uint[] FxFeatures = { Feature.Cmss3d, Feature.DialogPlus, Feature.SmartVolume,
                                              Feature.Crystalizer, Feature.GraphicEq, Feature.XBass };

        // Speaker layouts seen in the card's EnumSpeakerConfig list (AE-5 Plus). Direct Mode adds the flag 0x10000000:
        //   headphones 0x80000000 -> 0x90000000 (dump of Command's Direct Mode),
        //   stereo speakers 0x3003 -> 0x10003003 (Command shows "Direct Stereo"; same pair in the list).
        public const uint HeadphoneConfig = 0x80000000;
        public const uint DirectHeadphoneConfig = 0x90000000;
        public const uint DirectStereoConfig = 0x10003003;
        public const uint DirectFlag = 0x10000000;
        public const uint MultichannelConfig = 0x0003F03F;   // the card's default for speakers

        public static uint DirectConfigFor(uint output)
        {
            return output == Speakers ? DirectStereoConfig : DirectHeadphoneConfig;
        }

        // What to write when leaving Direct Mode. If the output is still the one Direct Mode was entered on, the saved
        // layout goes back. After an output switch the saved layout belongs to the other output, so use that output's normal one.
        public static uint ConfigToRestore(uint output, uint savedOutput, uint savedConfig, uint speakersDefault)
        {
            if (output == savedOutput) return savedConfig;
            return output == Speakers ? speakersDefault : HeadphoneConfig;
        }

        // Fallback when no saved layout exists (Direct Mode was switched on elsewhere): just drop the Direct flag.
        public static uint ConfigWithoutDirect(uint config, uint output, uint speakersDefault)
        {
            if ((config & DirectFlag) == 0) return config;
            return output == Speakers ? speakersDefault : HeadphoneConfig;
        }

        static List<uint> ReadSpeakerConfigs(ISoundCore c)
        {
            List<uint> list = new List<uint>();
            const int size = 4096;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < 32; i++)
                {
                    Marshal.Copy(new byte[size], 0, buf, size);
                    Marshal.WriteInt32(buf, 0, i);   // item number goes in the first dword; the value comes back in the second
                    ParamDataPtr d = new ParamDataPtr();
                    d.paramSize = size;
                    d.paramData = buf;
                    try { c.GetParamValueEx_unsafe(P(Feature.ProcessingControl, ProcParam.EnumSpeakerConfig), ref d); }
                    catch (Exception) { break; }
                    uint v = (uint)Marshal.ReadInt32(buf, 4);
                    if (list.Contains(v)) break;
                    list.Add(v);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            return list;
        }

        // The speaker layouts the card says it supports (empty if the list cannot be read).
        public static List<uint> GetSpeakerConfigs()
        {
            try { if (core == null) core = Open(); return ReadSpeakerConfigs(core); }
            catch (Exception) { Reset(); core = Open(); return ReadSpeakerConfigs(core); }
        }

        // Writes the Direct variant of the layout for this output, but only one the card lists. If the list cannot be
        // read, only the headphone value (verified on the AE-5 Plus) is written.
        static void ApplyDirectConfig(uint output)
        {
            uint target = DirectConfigFor(output);
            List<uint> ok = GetSpeakerConfigs();
            if (ok.Count > 0 ? !ok.Contains(target) : target != DirectHeadphoneConfig) return;
            SetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig, target);
        }

        static uint SpeakersDefaultConfig()
        {
            try { return GetDefaultRaw(Feature.ProcessingControl, ProcParam.SpeakerConfig); }
            catch (Exception) { return MultichannelConfig; }
        }

        static string SavedPath()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenAE5"), "direct-saved.txt");
        }

        // Set when the last Direct Mode switch could not write the speaker layout (the effects part still worked).
        public static string DirectNote = "";

        // Runs one card operation and names the step in any error, so the status bar says what failed.
        static T Step<T>(string what, Func<T> op)
        {
            {
                try { return op(); }
                catch (Exception ex)
                {
                    throw new Exception(what + " - " + ex.Message, ex);
                }
            }
        }
        static void Step(string what, Action op) { Step<int>(what, delegate { op(); return 0; }); }

        public static bool SetDirectMode(bool direct)
        {
            DirectNote = "";
            ForgetDenied();
            if (direct)
            {
                if (!Step<bool>("checking Direct Mode", GetDirectMode))   // not already in Direct Mode: remember what to restore
                {
                    List<string> lines = new List<string>();
                    List<string> unreadable = new List<string>();
                    foreach (uint f in FxFeatures)
                    {
                        uint ff = f;
                        try { lines.Add(ff.ToString("X8") + "=" + (GetBool(ff, FxParam.Enable) ? 1 : 0)); }
                        catch (Exception) { unreadable.Add(ff.ToString("X8")); }   // saving is best effort: skip what the card will not tell
                    }
                    try { lines.Add("spk=" + GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig)); } catch (Exception) { unreadable.Add("spk"); }
                    try { lines.Add("out=" + GetOutput()); } catch (Exception) { unreadable.Add("out"); }
                    try { lines.Add("scout=" + (GetBool(Feature.EfxMaster, EfxParam.ScoutMode) ? 1 : 0)); } catch (Exception) { unreadable.Add("scout"); }
                    if (unreadable.Count > 0) DirectNote = "could not save " + string.Join(", ", unreadable.ToArray()) + " for restoring";
                    Step("saving state", delegate
                    {
                        string path = SavedPath();
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllLines(path, lines.ToArray());
                    });
                }
                // A feature the card refuses (X-Bass on speakers with a multichannel layout) is retried after the layout change.
                List<uint> later = new List<uint>();
                foreach (uint f in FxFeatures)
                {
                    uint ff = f;
                    try { Step("clearing " + FeatureName(ff), delegate { SetBool(ff, FxParam.Enable, false); }); }
                    catch (Exception ex) { if (IsDenied(ex)) later.Add(ff); else throw; }
                }
                Step("Scout off", delegate { SetBool(Feature.EfxMaster, EfxParam.ScoutMode, false); });
                Step("master off", delegate { SetBool(Feature.EfxMaster, EfxParam.ThxMaster, false); });
                try { Step("speaker layout", delegate { ApplyDirectConfig(GetOutput()); }); }
                catch (Exception ex) { DirectNote = (DirectNote.Length > 0 ? DirectNote + "; " : "") + "speaker layout not applied (" + ex.Message + ")"; }
                ForgetDenied();
                foreach (uint ff in later)   // the layout change may have made them writable; if not, they are not in use anyway
                {
                    try { SetBool(ff, FxParam.Enable, false); } catch (Exception) { }
                } // may be read-only on some firmware; the status bar shows what the card holds
            }
            else
            {
                Step("master on", delegate { SetBool(Feature.EfxMaster, EfxParam.ThxMaster, true); });
                string path = SavedPath();
                uint output = GetOutput();
                uint? savedConfig = null; uint savedOutput = output;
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
                            if (kv[0] == "spk") savedConfig = val;
                            else if (kv[0] == "out") savedOutput = val;
                            else if (kv[0] == "scout") SetBool(Feature.EfxMaster, EfxParam.ScoutMode, val != 0);
                            else SetBool(Convert.ToUInt32(kv[0], 16), FxParam.Enable, val != 0);
                        }
                        catch (Exception) { }
                    }
                    File.Delete(path);
                }
                try
                {
                    uint dflt = SpeakersDefaultConfig();
                    uint target = savedConfig.HasValue
                        ? ConfigToRestore(output, savedOutput, savedConfig.Value, dflt)
                        : ConfigWithoutDirect(GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig), output, dflt);
                    SetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig, target);
                }
                catch (Exception) { }
            }
            return Step<bool>("reading Direct Mode", GetDirectMode);
        }

        // Finds the active render endpoint called "Speakers (... AE-5 ...)" via the MMDevices registry key.
        // Returns an id like {0.0.0.00000000}.{GUID}, or null.
        // Cards the driver package covers. Only the AE-5 Plus is tested; the rest are matched by name so owners can send a --dump.
        static readonly string[] Models = { "AE-5", "AE-7", "AE-9", "AE-3" };
        public static string ModelName = "AE-5";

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
                            string model = null; bool isSpeakers = false;
                            foreach (string vn in props.GetValueNames())
                            {
                                string s = props.GetValue(vn) as string;
                                if (s == null) continue;
                                foreach (string m in Models)
                                    if (model == null && s.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) model = m;
                                if (s.Equals("Speakers", StringComparison.OrdinalIgnoreCase)) isSpeakers = true;
                            }
                            if (model != null && isSpeakers) { ModelName = model; return "{0.0.0.00000000}." + name; }
                        }
                    }
                }
            }
            return null;
        }
    }
}
