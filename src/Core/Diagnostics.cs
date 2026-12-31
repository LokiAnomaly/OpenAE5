// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// "OpenAE5.exe --dump [endpoint-id]": writes a text report (hardware ids, audio endpoints and every
// parameter the card exposes, with type, range, default and current value; the raw contents of variable-size
// parameters; every context; parameter ids the card accepts but does not list; and the driver's registry
// settings) to the desktop. It is read-only: nothing is written to the card. The report is what a contributor attaches to a
// "new card" issue, see CONTRIBUTING.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using OpenAE5.Com;

namespace OpenAE5
{
    static class Diagnostics
    {
        static readonly string[] TypeNames = { "Float", "Bool", "Dword", "LongInt", "Select", "VarSize" };

        public static int Run(string endpointArg, bool redact)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OpenAE5 dump" + (redact ? " (redacted)" : ""));
            sb.AppendLine("App version : " + Assembly.GetExecutingAssembly().GetName().Version);
            sb.AppendLine("Windows     : " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)"));
            sb.AppendLine("Time (UTC)  : " + DateTime.UtcNow.ToString("u"));
            sb.AppendLine();

            sb.AppendLine("== Creative hardware ids (registry, HKLM\\SYSTEM\\CurrentControlSet\\Enum) ==");
            AppendEnum(sb, "PCI", "VEN_1102");
            AppendEnum(sb, "HDAUDIO", "VEN_1102");
            AppendEnum(sb, "USB", "VID_041E");
            sb.AppendLine();

            sb.AppendLine("== Active audio render endpoints (name strings) ==");
            string guess = AppendEndpoints(sb);
            sb.AppendLine();

            string endpoint = endpointArg;
            if (endpoint == null) endpoint = Card.FindEndpoint();
            if (endpoint == null) endpoint = guess;
            sb.AppendLine("== Endpoint used: " + (endpoint ?? "(none found)") + " ==");

            if (endpoint == null)
            {
                sb.AppendLine("No Creative speaker endpoint found. Run again with the id of your card's 'Speakers' endpoint:");
                sb.AppendLine("  OpenAE5.exe --dump \"{0.0.0.00000000}.{GUID}\"");
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("== Feature capability probe (GetParamInfo on param 0) ==");
                try
                {
                    Card.Init(endpoint);
                    foreach (uint f in new uint[] { Feature.DeviceControl, Feature.ProcessingControl, Feature.Cmss3d, Feature.DialogPlus, Feature.SmartVolume, Feature.Crystalizer, Feature.GraphicEq, Feature.XBass, Feature.EfxMaster, Feature.SpeakerCalibrator, Feature.VoiceFx, Feature.NoiseReduction, Feature.Aec, Feature.MicSmartVolume })
                        sb.AppendLine("  " + f.ToString("X8") + " " + Card.FeatureName(f) + ": " + (Card.SupportsFeature(f) ? "supported" : "not supported"));
                }
                catch (Exception ex) { sb.AppendLine("  (probe failed: " + ex.Message + ")"); }
                try { AppendParameters(sb, endpoint); }
                catch (Exception ex) { sb.AppendLine("Could not open the card: " + ex.GetType().Name + ": " + ex.Message); }
            }

            sb.AppendLine();
            sb.AppendLine("== Driver package and firmware files ==");
            try { DriverInfo.Append(sb); }
            catch (Exception ex) { sb.AppendLine("(could not inspect the driver files: " + ex.Message + ")"); }

            sb.AppendLine();
            sb.AppendLine("== Speaker calibration values (registry keys or values named *Calib*) ==");
            AppendCalibration(sb);

            sb.AppendLine();
            sb.AppendLine("== Driver registry settings (read-only copy) ==");
            AppendRegistry(sb);

            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenAE5-dump.txt");
            string report = redact ? Redact(sb.ToString()) : sb.ToString();
            try { File.WriteAllText(path, report, Encoding.UTF8); }
            catch (Exception ex)
            {
                MessageBox.Show("Could not write " + path + ":\n" + ex.Message, "OpenAE5 dump");
                return 3;
            }
            MessageBox.Show("Saved the report to:\n" + path + "\n\nAttach it to your issue.", "OpenAE5 dump");
            return 0;
        }

        // "--watch": logs every change of the effect and mic parameters while you use another app (Sound Blaster Command),
        // so we can see exactly what that app writes. Read-only. Saved to OpenAE5-watch.txt on the desktop.
        public static int Watch(string endpointArg)
        {
            string endpoint = endpointArg ?? Card.FindEndpoint();
            if (endpoint == null) { MessageBox.Show("No Creative speaker endpoint found.", "OpenAE5 watch"); return 2; }
            Card.Init(endpoint);

            List<KeyValuePair<uint, uint>> items = new List<KeyValuePair<uint, uint>>();
            Action<uint, uint[]> add = delegate(uint f, uint[] ids) { foreach (uint i in ids) items.Add(new KeyValuePair<uint, uint>(f, i)); };
            add(Feature.EfxMaster, new uint[] { 0, 1, 2, 3, 4, 5, 6 });
            add(Feature.VoiceFx, new uint[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 258 });
            add(Feature.NoiseReduction, new uint[] { 0, 1 });
            add(Feature.Aec, new uint[] { 0, 1, 2 });
            add(Feature.MicSmartVolume, new uint[] { 0, 1 });
            add(Feature.Cmss3d, new uint[] { 0, 1 });
            add(Feature.DialogPlus, new uint[] { 0, 1 });
            add(Feature.SmartVolume, new uint[] { 0, 1, 2 });
            add(Feature.Crystalizer, new uint[] { 0, 1 });
            add(Feature.XBass, new uint[] { 0, 1, 2 });
            add(Feature.GraphicEq, new uint[] { 0, 1, 258 });
            add(Feature.DeviceControl, new uint[] { 6, 7, 15, 16, 17, 19, 21 });
            add(Feature.ProcessingControl, new uint[] { 0, 1, 2, 4 });

            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenAE5-watch.txt");
            // Stream the log instead of accumulating it in a StringBuilder and rewriting the
            // whole file on every change: a long watch session then costs O(1) RAM and O(line)
            // IO per change, not O(session) RAM and O(n^2) IO.
            try { File.WriteAllText(path, "OpenAE5 watch, started " + DateTime.UtcNow.ToString("u") + Environment.NewLine
                                            + "Format: +seconds  <feature> id=<param>  <old> -> <new>   (raw hex)" + Environment.NewLine, Encoding.UTF8); }
            catch (Exception) { }
            object gate = new object();
            System.Threading.ManualResetEvent stopEvent = new System.Threading.ManualResetEvent(false);
            Dictionary<string, uint> last = new Dictionary<string, uint>();
            DateTime t0 = DateTime.UtcNow;
            // Own caller-owned connection: this thread must not share Card's shared (UI-guarded)
            // connection. Reconnected once per read failure by TryWatchRead.
            ISoundCore watchCore = Card.Connect();

            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                while (!stopEvent.WaitOne(0))
                {
                    foreach (KeyValuePair<uint, uint> it in items)
                    {
                        uint v;
                        if (!TryWatchRead(ref watchCore, it.Key, it.Value, out v)) continue;
                        string key = it.Key.ToString("X8") + "/" + it.Value;
                        uint old;
                        bool had = last.TryGetValue(key, out old);
                        if (had && old == v) continue;
                        last[key] = v;
                        string line = had
                            ? "+" + (DateTime.UtcNow - t0).TotalSeconds.ToString("0.00") + "s  " + Card.FeatureName(it.Key) + " (" + it.Key.ToString("X8") + ") id=" + it.Value + "  " + old + " -> " + v + "   (" + old.ToString("X8") + " -> " + v.ToString("X8") + ")"
                            : "start  " + Card.FeatureName(it.Key) + " (" + it.Key.ToString("X8") + ") id=" + it.Value + " = " + v + "   (" + v.ToString("X8") + ")";
                        lock (gate)
                        {
                            try { File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8); } catch (Exception) { }
                        }
                    }
                    System.Threading.Thread.Sleep(120);
                }
            });
            th.IsBackground = true;
            th.Start();
            MessageBox.Show("Watching the card (read-only).\n\nNow change things in Sound Blaster Command, one at a time, with a pause between clicks.\n\nClick OK when you are done; the log is saved to:\n" + path, "OpenAE5 watch");
            stopEvent.Set();
            th.Join(2000);
            stopEvent.Dispose();
            try { Marshal.ReleaseComObject(watchCore); } catch (Exception) { }
            // Every line was already flushed by the watch thread; nothing left to write.
            MessageBox.Show("Saved:\n" + path + "\n\nAttach it to your issue.", "OpenAE5 watch");
            return 0;
        }

        // One read on the watch thread's own connection, reconnecting once on failure.
        static bool TryWatchRead(ref ISoundCore core, uint feature, uint id, out uint value)
        {
            try { value = Card.ReadParam(core, feature, id); return true; }
            catch (Exception)
            {
                ISoundCore old = core;
                try
                {
                    core = Card.Connect();
                    value = Card.ReadParam(core, feature, id);
                    try { if (old != null) Marshal.ReleaseComObject(old); } catch (Exception) { }   // the failed connection is done with
                    return true;
                }
                catch (Exception) { value = 0; return false; }
            }
        }

        // Masks hardware identifiers before the report is written: GUIDs anywhere, and the
        // instance serial (last backslash segment) of PCI/HDAUDIO/USB device paths. A line with only
        // "bus\device id" has no serial and keeps the id: it says which card model the report is from.
        internal static string Redact(string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}", "{GUID-REDACTED}");
            // Some card values hold endpoint ids ({0.0.x.00000000}.{GUID}), shown as UTF-16 bytes and as text that is
            // often cut off mid-GUID. Drop everything from the start of the id: "{0." in bytes, then in the text.
            text = System.Text.RegularExpressions.Regex.Replace(text, @"7b 00 30 00 2e 00[0-9a-f .]*", "<endpoint id redacted> ");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"u""\{0\.0\.[^""\r\n]*""?", "u\"<endpoint id redacted>\"");
            // Registry values can hold profile paths and device instance ids.
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(?i)([A-Z]:\\Users\\)[^\\""\r\n]+", "$1<user>");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(?i)((?:PCI|HDAUDIO|USB)\\[^\\""\r\n]*(?:VEN|VID)_[^\\""\r\n]*\\)[^\\""\r\n]+", "$1<redacted>");
            string[] lines = text.Split(new char[] { '\n' }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("PCI\\") || lines[i].StartsWith("HDAUDIO\\") || lines[i].StartsWith("USB\\"))
                {
                    int cut = lines[i].LastIndexOf('\\');
                    if (cut > lines[i].IndexOf('\\')) lines[i] = lines[i].Substring(0, cut + 1) + "<redacted>";
                }
            }
            return string.Join("\n", lines);
        }

        static void AppendEnum(StringBuilder sb, string bus, string needle)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + bus))
                {
                    if (k == null) return;
                    foreach (string name in k.GetSubKeyNames())
                        if (name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                            sb.AppendLine(bus + "\\" + name);
                }
            }
            catch (Exception ex) { sb.AppendLine(bus + ": " + ex.Message); }
        }

        // Lists active render endpoints with their name strings; returns the id of a likely Creative speaker endpoint
        // (also of a Sound Blaster model the app does not know yet).
        static string AppendEndpoints(StringBuilder sb)
        {
            List<string> creativeIds = new List<string>();
            List<int> creativeForms = new List<int>();
            try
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
                            int stateInt;
                            try { stateInt = Convert.ToInt32(state); } catch (Exception) { continue; }   // one bad endpoint must not kill the whole list
                            if (state == null || stateInt != 1) continue;
                            List<string> all = new List<string>();
                            int formFactor;
                            Card.ReadEndpoint(k, all, out formFactor);
                            List<string> strings = new List<string>();
                            foreach (string s in all)
                                if (s.Length > 0 && s.Length < 80 && s.IndexOf('{') < 0 && s.IndexOf('\\') < 0 && !strings.Contains(s)) strings.Add(s);
                            string id = "{0.0.0.00000000}." + name;
                            sb.AppendLine(id + "  " + string.Join(" | ", strings.ToArray()) + "  [form factor " + formFactor + "]");
                            foreach (string s in strings)
                                if (s.IndexOf("Sound Blaster", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    creativeIds.Add(id); creativeForms.Add(formFactor);
                                    break;
                                }
                        }
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("(could not read endpoints: " + ex.Message + ")"); }
            int pick = Card.PickSpeakers(creativeForms);
            return pick < 0 ? null : creativeIds[pick];
        }

        static string Str(byte[] a)
        {
            if (a == null) return "";
            int n = Array.IndexOf(a, (byte)0);
            if (n < 0) n = a.Length;
            return Encoding.ASCII.GetString(a, 0, n).Trim();
        }

        static string Val(uint raw, int type)
        {
            switch (type)
            {
                case ParamType.Float: return BitConverter.ToSingle(BitConverter.GetBytes(raw), 0).ToString("0.####", CultureInfo.InvariantCulture);
                case ParamType.LongInt: return ((int)raw).ToString(CultureInfo.InvariantCulture);
                default: return raw.ToString(CultureInfo.InvariantCulture);
            }
        }

        const int VarBuf = 16384;   // bytes offered to the driver for one variable-size value

        static StParam MakeParam(uint feature, uint id, int ctx)
        {
            StParam p = new StParam();
            p.featureId = feature;
            p.paramId = id;
            p.contextId = ctx;
            return p;
        }

        static string Hr(Exception ex)
        {
            return "HRESULT 0x" + Marshal.GetHRForException(ex).ToString("X8", CultureInfo.InvariantCulture);
        }

        static void AppendParameters(StringBuilder sb, string endpoint)
        {
            Card.Init(endpoint);
            ISoundCore core = Card.Connect();
            try
            {
                int cur = 0; bool haveCur = false;
                try { core.GetContext(out cur); haveCur = true; sb.AppendLine("Current context: " + cur); }
                catch (Exception) { sb.AppendLine("Current context: (not reported)"); }
                sb.AppendLine();

                sb.AppendLine("== Contexts ==");
                List<int> ctxs = new List<int>();
                for (uint ci = 0; ci < 64; ci++)
                {
                    StContextInfo info;
                    try { core.EnumContexts(ci, out info); } catch (Exception) { break; }
                    sb.AppendLine("index " + ci + ": id=" + info.contextId + " '" + Str(info.szDescription) + "'");
                    ctxs.Add(info.contextId);
                }
                if (ctxs.Count == 0) sb.AppendLine("(none reported)");
                sb.AppendLine();

                sb.AppendLine("Format: <feature id> <feature name> id=<param id> <type> range[min..max] def=<default> cur=<current> '<param name>'");
                sb.AppendLine("Lines starting with PROBE are parameter ids that the card did not list but answered to GetParamInfo.");
                sb.AppendLine("Variable-size values are shown below their line as raw bytes: size, first two dwords, hex, text found inside.");
                sb.AppendLine();

                sb.AppendLine("== Parameters, context 0 (the current one) ==");
                AppendContext(sb, core, 0, true);
                foreach (int c in ctxs)
                {
                    if (c == 0 || (haveCur && c == cur)) continue;
                    sb.AppendLine();
                    sb.AppendLine("== Parameters, context id=" + c + " ==");
                    AppendContext(sb, core, c, false);
                }
            }
            finally { try { Marshal.ReleaseComObject(core); } catch (Exception) { } }   // --dump exits right after, but release anyway
        }

        static void AppendContext(StringBuilder sb, ISoundCore core, int ctx, bool probe)
        {
            for (uint fi = 0; fi < 64; fi++)
            {
                StFeatureInfo f;
                try { core.EnumFeatures(ctx, fi, out f); } catch (Exception) { break; }
                string fname = Str(f.szDescription);
                HashSet<uint> seen = new HashSet<uint>();
                for (uint i = 0; i < 300; i++)
                {
                    StParamInfo pi;
                    try { core.EnumParams(ctx, i, f.featureId, out pi); } catch (Exception) { break; }
                    seen.Add(pi.paramId.paramId);
                    AppendParamLine(sb, core, f.featureId, fname, pi.paramId.paramId, pi, ctx, "");
                }
                if (probe) ProbeHidden(sb, core, f.featureId, fname, ctx, seen);
            }
        }

        // Asks about ids that EnumParams did not list (the driver source names parameters, e.g. a DirectMode in
        // Processing Control, that the AE-5 Plus list lacks). GetParamInfo and GetParamValue only read.
        static void ProbeHidden(StringBuilder sb, ISoundCore core, uint feature, string fname, int ctx, HashSet<uint> seen)
        {
            int found = 0;
            for (uint id = 0; id <= 336 && found < 60; id++)
            {
                if (id == 81) id = 256;   // 0..80 and 256..336 (preset-style ids)
                if (seen.Contains(id)) continue;
                StParamInfo pi;
                try { core.GetParamInfo(MakeParam(feature, id, ctx), out pi); } catch (Exception) { continue; }
                if (Str(pi.szDescription).Length == 0) continue;   // a real parameter has a name; empty answers are noise
                found++;
                AppendParamLine(sb, core, feature, fname, id, pi, ctx, "PROBE ");
            }
        }

        static void AppendParamLine(StringBuilder sb, ISoundCore core, uint feature, string fname, uint id,
                                    StParamInfo pi, int ctx, string tag)
        {
            string cur = "-";
            if (pi.paramType != ParamType.VarSize)
            {
                try { StParamValue v; core.GetParamValue(MakeParam(feature, id, ctx), out v); cur = Val(v.raw, pi.paramType); }
                catch (Exception) { cur = "ERR"; }
            }
            string tn = (pi.paramType >= 0 && pi.paramType < TypeNames.Length) ? TypeNames[pi.paramType] : pi.paramType.ToString();
            string name = Str(pi.szDescription);
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}{1:X8} {2} id={3,-4} {4,-8} range[{5}..{6}] def={7} cur={8}  '{9}'",
                tag, feature, fname, id, tn,
                Val(pi.minVal.raw, pi.paramType), Val(pi.maxVal.raw, pi.paramType), Val(pi.defaultVal.raw, pi.paramType), cur, name));
            if (pi.paramType == ParamType.VarSize) DumpVarSize(sb, core, MakeParam(feature, id, ctx), name);
        }

        // Reads a variable-size parameter as raw bytes. Names that start with "Enum" are lists: the item number goes
        // in the first dword of the buffer and items are read until the driver refuses or repeats itself.
        static void DumpVarSize(StringBuilder sb, ISoundCore core, StParam p, string name)
        {
            bool isEnum = name.StartsWith("Enum", StringComparison.OrdinalIgnoreCase);
            int maxItems = isEnum ? 48 : 1;
            IntPtr buf = Marshal.AllocHGlobal(VarBuf);
            try
            {
                byte[] previous = null;
                for (int item = 0; item < maxItems; item++)
                {
                    Marshal.Copy(new byte[VarBuf], 0, buf, VarBuf);
                    Marshal.WriteInt32(buf, 0, item);
                    ParamDataPtr d = new ParamDataPtr();
                    d.paramSize = (uint)VarBuf;
                    d.paramData = buf;
                    try { core.GetParamValueEx_unsafe(p, ref d); }
                    catch (Exception ex)
                    {
                        if (item == 0) sb.AppendLine("      (could not read: " + Hr(ex) + ")");
                        else if (isEnum) sb.AppendLine("      (" + item + " item" + (item == 1 ? "" : "s") + "; item " + item + " refused: " + Hr(ex) + ")");
                        return;
                    }
                    byte[] all = new byte[VarBuf];
                    Marshal.Copy(buf, all, 0, VarBuf);
                    int n = (d.paramSize > 0 && d.paramSize < VarBuf) ? (int)d.paramSize : Extent(all);
                    byte[] data = new byte[n];
                    Array.Copy(all, data, n);
                    if (previous != null && Same(previous, data)) { sb.AppendLine("      (item " + item + " is identical to item " + (item - 1) + ": the index is ignored, stopping)"); return; }
                    previous = data;
                    sb.AppendLine("      " + (isEnum ? "[" + item + "] " : "") + Describe(data));
                }
                if (isEnum) sb.AppendLine("      (stopped after " + maxItems + " items)");
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        static int Extent(byte[] a)
        {
            int n = a.Length;
            while (n > 0 && a[n - 1] == 0) n--;
            return n;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static string Describe(byte[] d)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("size=" + d.Length);
            if (d.Length >= 4) sb.Append(" d0=" + BitConverter.ToUInt32(d, 0));
            if (d.Length >= 8) sb.Append(" d1=" + BitConverter.ToUInt32(d, 4));
            int show = Math.Min(d.Length, 96);
            StringBuilder hex = new StringBuilder();
            for (int i = 0; i < show; i++) hex.Append(d[i].ToString("x2", CultureInfo.InvariantCulture)).Append(i + 1 < show ? " " : "");
            sb.Append(" hex=" + hex + (d.Length > show ? " ..." : ""));
            string text = TextIn(d);
            if (text.Length > 0) sb.Append(" text=" + text);
            return sb.ToString();
        }

        // Printable ASCII (4+ chars) and UTF-16 (3+ chars) runs found in the bytes.
        static string TextIn(byte[] d)
        {
            List<string> parts = new List<string>();
            StringBuilder run = new StringBuilder();
            for (int i = 0; i <= d.Length; i++)
            {
                if (i < d.Length && d[i] >= 0x20 && d[i] < 0x7F) run.Append((char)d[i]);
                else { if (run.Length >= 4) parts.Add("\"" + run + "\""); run.Length = 0; }
            }
            for (int start = 0; start < 2; start++)
            {
                for (int i = start; i + 1 <= d.Length; i += 2)
                {
                    bool ok = i + 1 < d.Length && d[i + 1] == 0 && d[i] >= 0x20 && d[i] < 0x7F;
                    if (ok) run.Append((char)d[i]);
                    else { if (run.Length >= 3) { string t = "u\"" + run + "\""; if (!parts.Contains(t)) parts.Add(t); } run.Length = 0; }
                }
                run.Length = 0;
            }
            string joined = string.Join(" | ", parts.ToArray());
            return joined.Length > 300 ? joined.Substring(0, 300) + "..." : joined;
        }

        // ---------------- registry ----------------
        const int MaxBytes = 4096, MaxLines = 20000;

        static void AppendRegistry(StringBuilder sb)
        {
            int lines = 0;
            RegDump(sb, RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Creative Tech", ref lines);
            RegDump(sb, RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Creative Tech", ref lines);
            RegDump(sb, RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Creative Tech", ref lines);
            RegDump(sb, RegistryHive.CurrentUser, RegistryView.Default, @"Software\Creative Tech", ref lines);
            if (lines == 0) sb.AppendLine("(no Creative Tech keys found)");
            foreach (string service in new string[] { "CtxHda", "CtxHdb" })
                RegDump(sb, RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\" + service, ref lines);
            AppendDeviceClass(sb, ref lines);
        }

        // The per-device driver keys of the media class, for Creative devices only.
        static void AppendDeviceClass(StringBuilder sb, ref int lines)
        {
            const string media = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}";
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey root = hklm.OpenSubKey(media))
                {
                    if (root == null) return;
                    foreach (string name in root.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey k = root.OpenSubKey(name))
                            {
                                string id = k == null ? null : k.GetValue("MatchingDeviceId") as string;
                                if (id == null || (id.IndexOf("ven_1102", StringComparison.OrdinalIgnoreCase) < 0 && id.IndexOf("vid_041e", StringComparison.OrdinalIgnoreCase) < 0)) continue;
                                RegKey(sb, k, "HKLM\\" + media + "\\" + name, 0, ref lines);
                            }
                        }
                        catch (Exception ex) { sb.AppendLine("Media class " + name + ": " + ex.Message); }
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine(media + ": " + ex.Message); }
        }

        // Listed on their own so that they can be compared between two dumps, and are not lost if the full copy is cut off.
        static void AppendCalibration(StringBuilder sb)
        {
            int found = 0;
            FindValues(sb, RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Creative Tech", "Calib", ref found);
            FindValues(sb, RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Creative Tech", "Calib", ref found);
            FindValues(sb, RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Creative Tech", "Calib", ref found);
            FindValues(sb, RegistryHive.CurrentUser, RegistryView.Default, @"Software\Creative Tech", "Calib", ref found);
            if (found == 0) sb.AppendLine("(none found)");
        }

        static void FindValues(StringBuilder sb, RegistryHive hive, RegistryView view, string path, string needle, ref int found)
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey k = root.OpenSubKey(path))
                {
                    if (k == null) return;
                    string label = (hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU") + (view == RegistryView.Registry32 ? "[32-bit view]" : "") + "\\" + path;
                    FindIn(sb, k, label, needle, ref found);
                }
            }
            catch (Exception ex) { sb.AppendLine(path + ": " + ex.Message); }
        }

        static void FindIn(StringBuilder sb, RegistryKey k, string label, string needle, ref int found)
        {
            bool whole = label.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (string vn in k.GetValueNames())
                if (whole || vn.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sb.AppendLine("[" + label + "] " + ValueLine(k, vn));
                    found++;
                }
            foreach (string sn in k.GetSubKeyNames())
            {
                try { using (RegistryKey sk = k.OpenSubKey(sn)) { if (sk != null) FindIn(sb, sk, label + "\\" + sn, needle, ref found); } }
                catch (Exception ex) { sb.AppendLine("[" + label + "\\" + sn + "] " + ex.Message); }
            }
        }

        static void RegDump(StringBuilder sb, RegistryHive hive, RegistryView view, string path, ref int lines)
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey k = root.OpenSubKey(path))
                {
                    if (k == null) return;
                    string label = (hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU") + (view == RegistryView.Registry32 ? "[32-bit view]" : "") + "\\" + path;
                    RegKey(sb, k, label, 0, ref lines);
                }
            }
            catch (Exception ex) { sb.AppendLine(path + ": " + ex.Message); }
        }

        static string ValueLine(RegistryKey k, string vn)
        {
            object v = k.GetValue(vn, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            RegistryValueKind kind = k.GetValueKind(vn);
            string text;
            if (v is byte[])
            {
                byte[] b = (byte[])v;
                StringBuilder hx = new StringBuilder();
                for (int i = 0; i < Math.Min(b.Length, MaxBytes); i++) hx.Append(b[i].ToString("x2", CultureInfo.InvariantCulture)).Append(' ');
                text = hx.ToString().TrimEnd() + (b.Length > MaxBytes ? " ..." : "") + " (" + b.Length + " bytes)";
            }
            else if (v is string[]) text = "\"" + string.Join("\", \"", (string[])v) + "\"";
            else if (v is string) text = "\"" + v + "\"";
            else text = Convert.ToString(v, CultureInfo.InvariantCulture);
            return (vn.Length == 0 ? "(default)" : vn) + " [" + kind + "] = " + text;
        }

        static void RegKey(StringBuilder sb, RegistryKey k, string label, int depth, ref int lines)
        {
            if (lines > MaxLines) { if (lines == MaxLines + 1) { sb.AppendLine("(registry output truncated)"); lines++; } return; }
            sb.AppendLine("[" + label + "]"); lines++;
            foreach (string vn in k.GetValueNames())
            {
                sb.AppendLine("  " + ValueLine(k, vn)); lines++;
            }
            foreach (string sn in k.GetSubKeyNames())
            {
                try { using (RegistryKey sk = k.OpenSubKey(sn)) { if (sk != null) RegKey(sb, sk, label + "\\" + sn, depth + 1, ref lines); } }
                catch (Exception ex) { sb.AppendLine("[" + label + "\\" + sn + "] " + ex.Message); lines++; }
            }
        }
    }
}
