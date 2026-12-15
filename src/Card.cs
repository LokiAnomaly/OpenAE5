// Thin wrapper around ISoundCore for one bound audio endpoint.
// Keeps one COM connection open; if a call fails it reconnects once and retries.
// Must be used from a single STA thread (the UI thread).

using System;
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
