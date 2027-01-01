// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Thin wrapper around ISoundCore for one bound audio endpoint.
// Keeps one COM connection open; if a call fails it reconnects once and retries.
// The shared connection is guarded by `gate`: every raw read/write runs under it, so callers on
// different threads (UI, hotkey, timers) can never race on the connection or release it
// underneath another call. Higher-level operations (SetDirectMode, SetMicEffect) compose the
// locked primitives but are not themselves atomic against each other - call them from the UI thread.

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
        // Guards `core` and `endpoint`. Held only around a single COM call (plus one reconnect),
        // never across Retry's sleeps, so a denied-and-retrying caller cannot block others for a second.
        static readonly object gate = new object();

        public static void Init(string endpointId)
        {
            lock (gate)
            {
                if (endpoint != endpointId) { DropCoreLocked(); endpoint = endpointId; }
            }
        }

        // Opens the card afresh on another output (or the same one, after it was gone). Card thread.
        public static void Rebind(string endpointId, bool digitalOnly)
        {
            lock (gate) { DropCoreLocked(); endpoint = endpointId; }
            DigitalOnly = digitalOnly;
            ForgetDenied();   // what was refused on the old output says nothing about this one
        }

        // A separate, caller-owned connection (used by "--dump" and "--watch"); the caller owns it,
        // must release it, and must not share it with the shared `core` used by the raw accessors.
        internal static ISoundCore Connect()
        {
            string ep;
            lock (gate) ep = endpoint;
            return Open(ep);
        }

        static ISoundCore Open(string endpointId)
        {
            Type t = Type.GetTypeFromCLSID(Clsid.HdaMgr, true);
            ISoundCore c = (ISoundCore)Activator.CreateInstance(t);
            StHardwareInfo hw = new StHardwareInfo();
            hw.infoType = 0; // endpoint id
            hw.info.endpointId = new ushort[260];
            for (int i = 0; i < endpointId.Length && i < 259; i++)
                hw.info.endpointId[i] = endpointId[i];
            c.BindHardware(ref hw);
            return c;
        }

        // Drops the shared connection. Caller must hold `gate`.
        static void DropCoreLocked()
        {
            if (core != null)
            {
                try { Marshal.ReleaseComObject(core); } catch (Exception) { }
                core = null;
            }
        }

        // Releases the shared connection (e.g. on exit). Safe to call repeatedly.
        public static void Close() { lock (gate) DropCoreLocked(); }

        // Reads one parameter through a caller-owned connection (used by --watch, which runs off
        // the UI thread and therefore must not touch the shared `core`).
        internal static uint ReadParam(ISoundCore c, uint feature, uint id) { return ReadRaw(c, feature, id); }

        // True when the exception chain contains a COM E_ACCESSDENIED (0x80070005). Retry wraps
        // failures in a plain Exception, so callers must walk InnerException - never match on
        // Message text, which is a display string, not a contract. The one place this check lives.
        public static bool IsDenied(Exception ex)
        {
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                // The runtime turns E_ACCESSDENIED from a COM call into UnauthorizedAccessException, not COMException, so check
                // for both (and the HRESULT itself). Missing this made every denial look like an unknown error: no retry,
                // no "deferred" X-Bass handling in Direct Mode, and the effect was never greyed out.
                if (e is UnauthorizedAccessException) return true;
                COMException ce = e as COMException;
                if (ce != null && ce.ErrorCode == unchecked((int)0x80070005)) return true;
                if (e.HResult == unchecked((int)0x80070005)) return true;
            }
            return false;
        }

        // The driver answers E_ACCESSDENIED for a moment while it reconfigures (e.g. right after the speaker layout
        // changes). Reads and writes are retried a few times on that one error; everything else passes straight through.
        static T Retry<T>(string what, uint feature, uint id, Func<T> op)
        {
            // Reads and writes are remembered apart: a refused write must not stop the read that shows what the card holds.
            Dictionary<uint, int> cache = what.StartsWith("read", StringComparison.Ordinal) ? denied : deniedWrites;
            lock (denied)
            {
                int t;
                if (cache.TryGetValue(feature, out t) && Environment.TickCount - t < 4000)
                    // Wrap a COMException so IsDenied() still recognises this fast-path throw (a plain
                    // Exception would look like a different failure and abort callers that defer denied features).
                    throw new Exception("Access is denied. (0x80070005) [" + what + " " + FeatureName(feature) + " param " + id + "]",
                        new System.Runtime.InteropServices.COMException("Access is denied.", unchecked((int)0x80070005)));
            }
            for (int i = 0; ; i++)
            {
                try { return op(); }
                catch (Exception ex)
                {
                    if (!IsDenied(ex)) throw;
                    if (i >= 3)
                    {
                        lock (denied) cache[feature] = Environment.TickCount;
                        throw new Exception(ex.Message + " [" + what + " " + FeatureName(feature) + " param " + id + "]", ex);
                    }
                    // Short first pause (the driver usually clears the denial quickly), then longer ones.
                    System.Threading.Thread.Sleep(i == 0 ? 100 : 250);
                }
            }
        }

        // Features the card refused with "access denied" lately (feature id -> Environment.TickCount). The card does this
        // per feature (X-Bass on speakers in a multichannel layout, for example), so later calls fail at once instead of
        // waiting through the retries again. Cleared when the output or Direct Mode changes.
        static readonly Dictionary<uint, int> denied = new Dictionary<uint, int>();

        static readonly Dictionary<uint, int> deniedWrites = new Dictionary<uint, int>();

        public static void ForgetDenied() { lock (denied) { denied.Clear(); deniedWrites.Clear(); } lock (capsGate) caps.Clear(); }

        // Capability probe: does the card answer GetParamInfo for this feature's Enable parameter?
        // Name matching (FindEndpoint) only says the model string matched; this says the firmware
        // actually exposes the feature, which is what decides whether a control should be offered.
        // Results are cached until ForgetDenied() (output / Direct Mode change) clears them.
        static readonly Dictionary<uint, bool> caps = new Dictionary<uint, bool>();
        static readonly object capsGate = new object();
        public static bool SupportsFeature(uint feature)
        {
            lock (capsGate) { bool v; if (caps.TryGetValue(feature, out v)) return v; }
            uint min, max;
            bool ok = TryGetRangeRaw(feature, FxParam.Enable, out min, out max);
            lock (capsGate) caps[feature] = ok;
            return ok;
        }

        public static string FeatureName(uint f)
        {
            if (f == Feature.Cmss3d) return "Surround";
            if (f == Feature.Crystalizer) return "Crystalizer";
            if (f == Feature.XBass) return "X-Bass";
            if (f == Feature.SmartVolume) return "Smart Volume";
            if (f == Feature.DialogPlus) return "Dialog Plus";
            if (f == Feature.GraphicEq) return "Equalizer";
            if (f == Feature.SpeakerCalibrator) return "Speaker calibration";
            if (f == Feature.BassManagement) return "Bass redirection";
            if (f == Feature.MicSmartVolume) return "Microphone Smart Volume";
            if (f == Feature.NoiseReduction) return "Microphone Noise Reduction";
            if (f == Feature.Aec) return "Microphone Echo Cancellation";
            if (f == Feature.VoiceFx) return "Microphone Voice Morph";
            if (f == Feature.DeviceControl) return "Device";
            if (f == Feature.EfxMaster) return "Effects master";
            if (f == Feature.ProcessingControl) return "Processing";
            return "feature 0x" + f.ToString("X8");
        }

        // Names of the features the card is currently refusing.
        public static List<string> DeniedFeatureNames()
        {
            List<string> r = new List<string>();
            lock (denied)
                foreach (Dictionary<uint, int> cache in new Dictionary<uint, int>[] { denied, deniedWrites })
                    foreach (KeyValuePair<uint, int> kv in cache)
                        if (Environment.TickCount - kv.Value < 4000 && !r.Contains(FeatureName(kv.Key))) r.Add(FeatureName(kv.Key));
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

        // One read attempt on the shared connection, reconnecting once on failure. Caller must hold `gate`.
        static uint ReadOnce(uint feature, uint id)
        {
            if (core == null) core = Open(endpoint);
            try { return ReadRaw(core, feature, id); }
            catch (Exception) { DropCoreLocked(); core = Open(endpoint); return ReadRaw(core, feature, id); }
        }

        public static uint GetRaw(uint feature, uint id)
        {
            return Retry<uint>("read", feature, id, delegate { lock (gate) { return ReadOnce(feature, id); } });
        }

        static uint ReadDefault(ISoundCore c, uint feature, uint id)
        {
            StParamInfo info;
            c.GetParamInfo(P(feature, id), out info);
            return info.defaultVal.raw;
        }

        // One default-value read on the shared connection, reconnecting once on failure. Caller must hold `gate`.
        static uint DefaultOnce(uint feature, uint id)
        {
            if (core == null) core = Open(endpoint);
            try { return ReadDefault(core, feature, id); }
            catch (Exception) { DropCoreLocked(); core = Open(endpoint); return ReadDefault(core, feature, id); }
        }

        // The default value the card reports for a parameter (same raw encoding as GetRaw).
        // Routed through Retry like the other accessors, so a transient "access denied" is retried too.
        public static uint GetDefaultRaw(uint feature, uint id)
        {
            return Retry<uint>("read default", feature, id, delegate { lock (gate) { return DefaultOnce(feature, id); } });
        }

        static void ReadRange(ISoundCore c, uint feature, uint id, out uint min, out uint max)
        {
            StParamInfo info;
            c.GetParamInfo(P(feature, id), out info);
            min = info.minVal.raw;
            max = info.maxVal.raw;
        }

        struct RangeResult { public bool Ok; public uint Min; public uint Max; }

        // One range read on the shared connection, reconnecting once on failure. Throws if both
        // attempts fail (unlike before: swallowing here hid denied errors from Retry). Caller must hold `gate`.
        static RangeResult RangeOnce(uint feature, uint id)
        {
            if (core == null) core = Open(endpoint);
            try
            {
                uint mn, mx;
                ReadRange(core, feature, id, out mn, out mx);
                return new RangeResult { Ok = true, Min = mn, Max = mx };
            }
            catch (Exception)
            {
                DropCoreLocked(); core = Open(endpoint);
                uint mn, mx;
                ReadRange(core, feature, id, out mn, out mx);
                return new RangeResult { Ok = true, Min = mn, Max = mx };
            }
        }

        // The range the card reports for a parameter (raw encoding as in GetRaw: floats are IEEE bits).
        // Returns false if the card cannot tell. Goes through Retry like the other accessors, so a
        // transient "access denied" is retried instead of silently rejecting a valid profile line.
        public static bool TryGetRangeRaw(uint feature, uint id, out uint min, out uint max)
        {
            RangeResult r = new RangeResult();
            try { Retry<bool>("read range", feature, id, delegate { lock (gate) { r = RangeOnce(feature, id); return r.Ok; } }); }
            catch (Exception) { min = 0; max = 0; return false; }
            min = r.Min; max = r.Max;
            return r.Ok;
        }

        static uint WriteRaw(ISoundCore c, uint feature, uint id, int type, uint raw)
        {
            StParamValue v = new StParamValue();
            v.paramType = type;
            v.raw = raw;
            c.SetParamValue(P(feature, id), v);
            return ReadRaw(c, feature, id); // read back what the card actually holds
        }

        // One write attempt on the shared connection, reconnecting once on failure. Caller must hold `gate`.
        static uint WriteOnce(uint feature, uint id, int type, uint raw)
        {
            if (core == null) core = Open(endpoint);
            try { return WriteRaw(core, feature, id, type, raw); }
            catch (Exception) { DropCoreLocked(); core = Open(endpoint); return WriteRaw(core, feature, id, type, raw); }
        }

        public static uint SetRaw(uint feature, uint id, int type, uint raw)
        {
            try
            {
                uint back = Retry<uint>("write", feature, id, delegate { lock (gate) { return WriteOnce(feature, id, type, raw); } });
                if (AppLog.Debugging) AppLog.Debug("card write: " + Describe(feature, id, type, raw) + " -> ok, card holds " + Show(type, back));
                return back;
            }
            catch (Exception ex)
            {
                if (AppLog.Debugging) AppLog.Debug("card write: " + Describe(feature, id, type, raw) + " -> failed: " + ex.Message);
                throw;
            }
        }

        static string Describe(uint feature, uint id, int type, uint raw)
        {
            return FeatureName(feature) + " (" + feature.ToString("X8") + ") param " + id + " = " + Show(type, raw);
        }

        static string Show(int type, uint raw)
        {
            if (type != ParamType.Float) return raw.ToString();
            return BitConverter.ToSingle(BitConverter.GetBytes(raw), 0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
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
            RequireAnalog();
            ForgetDenied();
            bool wasDirect = false;
            try { wasDirect = GetDirectMode(); } catch (Exception) { }
            uint back = SetDword(Feature.DeviceControl, DevParam.SelectOutput, v);
            // In Direct Mode the speaker layout is the output's Direct variant, so it has to follow the output.
            try { if (wasDirect) ApplyDirectConfig(back); } catch (Exception) { }
            return back;
        }

        // Direct Mode is read from the speaker layout's Direct flag. The effects master switch (THXEfx Master OnOff)
        // is NOT an indicator: it is also 0 when processing is merely switched off outside Direct Mode.
        // Scout Mode master switch (EfxMaster id 6). Direct Mode has priority over it: while Direct Mode is on,
        // Scout Mode is forced off and cannot be changed (SetDirectMode saves and restores it).
        public static bool GetScoutMode() { return GetBool(Feature.EfxMaster, EfxParam.ScoutMode); }
        public static bool SetScoutMode(bool on)
        {
            if (on && GetDirectMode()) throw new LocalizedException(L.M("msg.scout_in_direct"));
            return SetBool(Feature.EfxMaster, EfxParam.ScoutMode, on);
        }

        // SBX Profile: the effects master on its own. It bypasses processing without touching the speaker layout (so it
        // is not Direct Mode) or the individual effect switches. Direct Mode holds the master off, so it cannot be
        // changed from here while that is on.
        public static bool SetSbx(bool on)
        {
            RequireAnalog();
            if (GetDirectMode()) throw new LocalizedException(L.M("msg.sbx_in_direct"));
            SetMaster(on);
            return GetBool(Feature.EfxMaster, EfxParam.ThxMaster);
        }

        public static bool GetDirectMode() { return IsDirectConfig(GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig)); }
        public static bool IsDirectConfig(uint config) { return (config & DirectFlag) != 0; }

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
            if ((have & 15u) == want) return;   // 15, not 14: bit 1 is Voice Morph, which `want` includes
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
            lock (gate)
            {
                try { if (core == null) core = Open(endpoint); return ReadSpeakerConfigs(core); }
                catch (Exception) { DropCoreLocked(); core = Open(endpoint); return ReadSpeakerConfigs(core); }
            }
        }

        // Switches the speaker layout (a mask from Calibration.Layouts). Only with Speakers as the output: the same
        // parameter holds the headphone configuration. A refused write puts the previous values back.
        public static void SetSpeakerLayout(uint layout)
        {
            if (Array.IndexOf(Calibration.Layouts, layout) < 0) throw new ArgumentException("unknown speaker layout " + layout);
            if (GetOutput() != Speakers || GetDirectMode()) throw new InvalidOperationException("the speaker layout can only be changed on Speakers, with Direct Mode off");
            uint[] ids = { ProcParam.SpeakerConfig, ProcParam.SizeSpeakerConfig, ProcParam.PhysicalSpeakerConfig };
            uint[] wanted = { Calibration.SpeakerConfigFor(layout), Calibration.SizeConfigFor(layout), layout };
            uint[] before = new uint[ids.Length];
            for (int i = 0; i < ids.Length; i++) before[i] = GetDword(Feature.ProcessingControl, ids[i]);
            try
            {
                for (int i = 0; i < ids.Length; i++) SetDword(Feature.ProcessingControl, ids[i], wanted[i]);
            }
            catch (Exception)
            {
                for (int i = 0; i < ids.Length; i++)
                    try { SetDword(Feature.ProcessingControl, ids[i], before[i]); } catch (Exception) { }
                throw;
            }
            finally { ForgetDenied(); }   // what the card accepts depends on the layout
        }

        static bool CanApplyDirect(List<uint> listed, uint target)
        {
            return listed.Count > 0 ? listed.Contains(target) : target == DirectHeadphoneConfig;
        }

        // Writes the Direct variant of the layout for this output, but only one the card lists. If the list cannot be
        // read, only the headphone value (verified on the AE-5 Plus) is written.
        static void ApplyDirectConfig(uint output)
        {
            uint target = DirectConfigFor(output);
            List<uint> ok = GetSpeakerConfigs();
            if (!CanApplyDirect(ok, target)) throw new LocalizedException(L.M("msg.direct_unsupported"));
            SetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig, target);
        }

        static uint SpeakersDefaultConfig()
        {
            try { return GetDefaultRaw(Feature.ProcessingControl, ProcParam.SpeakerConfig); }
            catch (Exception) { return MultichannelConfig; }
        }

        static string SavedPath() { return AppPaths.FileInRoot("direct-saved.txt"); }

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

        // State saved when Direct Mode is entered, to restore when it is left. Parsed strictly:
        // every line must be "<hex feature>=0|1" for a known effect, or "spk"/"out"/"scout" with a
        // decimal value in range. Malformed lines land in Problems instead of being silently dropped
        // or crashing the restore with an unchecked hex conversion.
        public class DirectSavedState
        {
            public bool HasConfig; public uint Config;
            public bool HasOutput; public uint Output;
            public bool HasScout; public bool Scout;
            public bool HasMaster; public bool Master;
            public readonly List<KeyValuePair<uint, bool>> Effects = new List<KeyValuePair<uint, bool>>();
            public readonly List<string> Problems = new List<string>();
        }

        public static DirectSavedState ParseDirectSavedState(IEnumerable<string> lines)
        {
            DirectSavedState s = new DirectSavedState();
            if (lines == null) return s;
            foreach (string rawLine in lines)
            {
                string line = (rawLine ?? "").Trim();
                if (line.Length == 0) continue;
                string[] kv = line.Split('=');
                uint val;
                if (kv.Length != 2 || !uint.TryParse(kv[1].Trim(), out val))
                {
                    s.Problems.Add(line);
                    continue;
                }
                string key = kv[0].Trim();
                if (key == "spk") { s.HasConfig = true; s.Config = val; }
                else if (key == "out")
                {
                    if (val == Headphones || val == Speakers) { s.HasOutput = true; s.Output = val; }
                    else s.Problems.Add(line);
                }
                else if (key == "master")
                {
                    if (val <= 1) { s.HasMaster = true; s.Master = val != 0; }
                    else s.Problems.Add(line);
                }
                else if (key == "scout")
                {
                    if (val <= 1) { s.HasScout = true; s.Scout = val != 0; }
                    else s.Problems.Add(line);
                }
                else
                {
                    uint feature;
                    if (val <= 1 && uint.TryParse(key, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out feature)
                        && Array.IndexOf(FxFeatures, feature) >= 0)
                    {
                        // Last write wins, preserving file order for first appearance.
                        int existing = -1;
                        for (int i = 0; i < s.Effects.Count; i++) if (s.Effects[i].Key == feature) existing = i;
                        KeyValuePair<uint, bool> entry = new KeyValuePair<uint, bool>(feature, val != 0);
                        if (existing >= 0) s.Effects[existing] = entry; else s.Effects.Add(entry);
                    }
                    else s.Problems.Add(line);
                }
            }
            return s;
        }

        static void AddDirectNote(string note)
        {
            DirectNote = DirectNote.Length > 0 ? DirectNote + "; " + note : note;
        }

        public static bool SetDirectMode(bool direct)
        {
            RequireAnalog();
            DirectNote = "";
            ForgetDenied();
            bool isDirect = Step<bool>("checking Direct Mode", GetDirectMode);
            if (direct)
            {
                // Without a Direct layout the mode could not be read back, so refuse before changing anything.
                if (!CanApplyDirect(GetSpeakerConfigs(), DirectConfigFor(GetOutput())))
                    throw new LocalizedException(L.M("msg.direct_unsupported"));
                if (!isDirect)   // remember what to restore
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
                    // Must be known: it is put back exactly as it was.
                    Step("reading effects master", delegate { lines.Add("master=" + (GetBool(Feature.EfxMaster, EfxParam.ThxMaster) ? 1 : 0)); });
                    if (unreadable.Count > 0) DirectNote = "could not save " + string.Join(", ", unreadable.ToArray()) + " for restoring";
                    Step("saving state", delegate { AtomicFile.WriteAllLines(SavedPath(), lines); });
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
                // Command's Direct Mode has the master off. Written only if it is on.
                Step("master off", delegate { SetMaster(false); });
                try { Step("speaker layout", delegate { ApplyDirectConfig(GetOutput()); }); }
                catch (Exception)
                {
                    try { LeaveDirectMode(); } catch (Exception) { }   // do not leave it half on
                    throw;
                }
                ForgetDenied();
                foreach (uint ff in later)   // the layout change may have made them writable; if not, they are not in use anyway
                {
                    try { SetBool(ff, FxParam.Enable, false); } catch (Exception) { }
                } // may be read-only on some firmware; the status bar shows what the card holds
            }
            else if (isDirect) LeaveDirectMode();   // nothing to do, and nothing to touch, if it is already off
            return Step<bool>("reading Direct Mode", GetDirectMode);
        }

        // Writes the effects master only when it differs, so an unchanged switch is never touched.
        static void SetMaster(bool on)
        {
            if (GetBool(Feature.EfxMaster, EfxParam.ThxMaster) != on) SetBool(Feature.EfxMaster, EfxParam.ThxMaster, on);
        }

        static void LeaveDirectMode()
        {
                // Parse and validate the saved state BEFORE touching the card, so a damaged file
                // cannot half-restore. Well-formed entries are still applied; bad lines are reported
                // in DirectNote instead of being silently ignored.
                string path = SavedPath();
                DirectSavedState saved = null;
                if (File.Exists(path))
                {
                    saved = ParseDirectSavedState(File.ReadAllLines(path));
                    if (saved.Problems.Count > 0)
                        AddDirectNote("saved Direct Mode state had " + saved.Problems.Count + " bad line(s): " + string.Join(" | ", saved.Problems.ToArray()));
                }
                // The master goes back to what it was. A file from an older version has no entry and was only written
                // with the master on. With no file at all (Direct Mode set elsewhere) the master is left alone.
                bool? master = saved == null ? (bool?)null : saved.HasMaster ? saved.Master : true;
                if (master == true) Step("master on", delegate { SetMaster(true); });
                List<string> failures = new List<string>();
                bool attempted = false;
                try
                {
                    uint output = GetOutput();
                    attempted = true;
                    if (saved != null)
                    {
                        foreach (KeyValuePair<uint, bool> kv in saved.Effects)
                        {
                            uint ff = kv.Key;
                            try { SetBool(ff, FxParam.Enable, kv.Value); }
                            catch (Exception ex) { failures.Add(FeatureName(ff) + " (" + ex.Message + ")"); }
                        }
                        if (saved.HasScout)
                        {
                            try { SetBool(Feature.EfxMaster, EfxParam.ScoutMode, saved.Scout); }
                            catch (Exception ex) { failures.Add("Scout Mode (" + ex.Message + ")"); }
                        }
                    }
                    // Speaker layout last, and read back: a write that "succeeded" but did not stick
                    // is reported instead of silently leaving the Direct layout in place.
                    try
                    {
                        uint dflt = SpeakersDefaultConfig();
                        uint target = saved != null && saved.HasConfig
                            ? ConfigToRestore(output, saved.HasOutput ? saved.Output : output, saved.Config, dflt)
                            : ConfigWithoutDirect(GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig), output, dflt);
                        SetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig, target);
                        uint back = GetDword(Feature.ProcessingControl, ProcParam.SpeakerConfig);
                        if (back != target) failures.Add("speaker layout read back 0x" + back.ToString("X8") + ", expected 0x" + target.ToString("X8"));
                    }
                    catch (Exception ex) { failures.Add("speaker layout (" + ex.Message + ")"); }
                    // Checked last, in case restoring the effects or the layout moved it.
                    if (master.HasValue)
                        try { SetMaster(master.Value); }
                        catch (Exception ex) { failures.Add("effects master (" + ex.Message + ")"); }
                }
                finally
                {
                    // The restore has been attempted (successfully or not); do not resurrect stale
                    // state on a later toggle. If "master on" or the first read threw, we never
                    // get past that and the file survives for a retry.
                    if (attempted) try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
                }
                if (failures.Count > 0) AddDirectNote("could not restore: " + string.Join("; ", failures.ToArray()));
        }

        // Cards the driver package covers. Only the AE-5 Plus is tested; the rest are matched by name so owners can send a --dump.
        static readonly string[] Models = { "AE-5", "AE-7", "AE-9", "AE-3" };
        public static string ModelName = "AE-5";

        // The speaker output is told apart by its form factor (PKEY_AudioEndpoint_FormFactor), never by its name: Windows
        // translates "Speakers" ("Głośniki" in Polish, "Lautsprecher" in German). Model names are not translated.
        const string FormFactorValue = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},0";
        public const int SpeakersFormFactor = 1;
        const int DigitalPassthroughFormFactor = 7, SpdifFormFactor = 8;

        // The model of a card we know, from the string values of an endpoint's properties; null for any other device.
        public static string ModelOf(IEnumerable<string> strings)
        {
            foreach (string s in strings)
            {
                // Device paths and property keys are full of GUIDs, where "AE-9" and the like can appear by chance.
                if (s.IndexOf('{') >= 0 || s.IndexOf('\\') >= 0) continue;
                foreach (string m in Models)
                    if (s.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) return m;
            }
            return null;
        }

        // Which of the card's active outputs is the speaker output, given their form factors (-1 = unknown): the first
        // one that says "speakers", else the only one that is not digital. Returns -1 if that does not settle it.
        public static int PickSpeakers(IList<int> formFactors)
        {
            int only = -1, others = 0;
            for (int i = 0; i < formFactors.Count; i++)
            {
                if (formFactors[i] == SpeakersFormFactor) return i;
                if (formFactors[i] == SpdifFormFactor || formFactors[i] == DigitalPassthroughFormFactor) continue;
                only = i; others++;
            }
            return others == 1 ? only : -1;
        }

        // The string values and form factor of one MMDevices endpoint key. False if it has no properties.
        internal static bool ReadEndpoint(RegistryKey endpointKey, List<string> strings, out int formFactor)
        {
            formFactor = -1;
            using (RegistryKey props = endpointKey.OpenSubKey("Properties"))
            {
                if (props == null) return false;
                foreach (string vn in props.GetValueNames())
                {
                    object v = props.GetValue(vn);
                    string s = v as string;
                    if (s != null) strings.Add(s);
                    else if (v is int && vn.Equals(FormFactorValue, StringComparison.OrdinalIgnoreCase)) formFactor = (int)v;
                }
            }
            return true;
        }

        public enum CardStatus { Speakers, DigitalOnly, SpeakersDisabled, NotFound }

        // Set when only the card's S/PDIF output is active: the analog settings are not offered then.
        public static bool DigitalOnly { get; set; }

        static void RequireAnalog()
        {
            if (DigitalOnly) throw new LocalizedException(L.M("msg.digital_only"));
        }

        // Which endpoint to use, from every endpoint of the card: form factors and Windows' device states.
        public static CardStatus Classify(IList<int> formFactors, IList<int> states, out int pick)
        {
            List<int> active = new List<int>(), forms = new List<int>();
            for (int i = 0; i < formFactors.Count; i++)
                if (states[i] == 1) { active.Add(i); forms.Add(formFactors[i]); }
            int p = PickSpeakers(forms);
            if (p >= 0) { pick = active[p]; return CardStatus.Speakers; }
            pick = -1;
            bool allDigital = forms.TrueForAll(delegate(int f) { return f == SpdifFormFactor || f == DigitalPassthroughFormFactor; });
            if (active.Count > 0 && allDigital) { pick = active[0]; return CardStatus.DigitalOnly; }
            for (int i = 0; i < formFactors.Count; i++)
                if (formFactors[i] == SpeakersFormFactor && IsDisabled(states[i])) return CardStatus.SpeakersDisabled;
            return CardStatus.NotFound;
        }

        // The registry marks a disabled endpoint with state 2 or with the 0x10000000 bit.
        static bool IsDisabled(int state) { return (state & 0xF) == 2 || (state & 0x10000000) != 0; }

        // Finds the card's render endpoint via the MMDevices registry key. The id is like {0.0.0.00000000}.{GUID},
        // or null when there is nothing to bind to.
        public static string FindEndpoint(out CardStatus status)
        {
            status = CardStatus.NotFound;
            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey render = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
            {
                if (render == null) return null;
                List<string> ids = new List<string>(), models = new List<string>();
                List<int> formFactors = new List<int>(), states = new List<int>();
                foreach (string name in render.GetSubKeyNames())
                {
                    using (RegistryKey k = render.OpenSubKey(name))
                    {
                        if (k == null) continue;
                        object state = k.GetValue("DeviceState");
                        int stateInt;
                        try { stateInt = Convert.ToInt32(state); } catch (Exception) { continue; }
                        if (state == null) continue;
                        List<string> strings = new List<string>();
                        int formFactor;
                        if (!ReadEndpoint(k, strings, out formFactor)) continue;
                        string model = ModelOf(strings);
                        if (model == null) continue;
                        ids.Add("{0.0.0.00000000}." + name); models.Add(model); formFactors.Add(formFactor); states.Add(stateInt);
                    }
                }
                int pick;
                status = Classify(formFactors, states, out pick);
                if (pick < 0) return null;
                ModelName = models[pick];
                return ids[pick];
            }
        }

        public static string FindEndpoint() { CardStatus ignored; return FindEndpoint(out ignored); }
    }
}
