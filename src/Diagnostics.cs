// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// "OpenAE5.exe --dump [endpoint-id]": writes a text report (hardware ids, audio endpoints and every
// parameter the card exposes, with type, range, default and current value) to the desktop.
// It is read-only: nothing is written to the card. The report is what a contributor attaches to a
// "new card" issue, see CONTRIBUTING.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using OpenAE5.Com;

namespace OpenAE5
{
    static class Diagnostics
    {
        static readonly string[] TypeNames = { "Float", "Bool", "Dword", "LongInt", "Select", "VarSize" };

        public static int Run(string endpointArg)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OpenAE5 dump");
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
                try { AppendParameters(sb, endpoint); }
                catch (Exception ex) { sb.AppendLine("Could not open the card: " + ex.GetType().Name + ": " + ex.Message); }
            }

            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenAE5-dump.txt");
            try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); }
            catch (Exception ex)
            {
                MessageBox.Show("Could not write " + path + ":\n" + ex.Message, "OpenAE5 dump");
                return 3;
            }
            MessageBox.Show("Saved the report to:\n" + path + "\n\nAttach it to your issue.", "OpenAE5 dump");
            return 0;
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

        // Lists active render endpoints with their name strings; returns the id of a likely Creative "Speakers" endpoint.
        static string AppendEndpoints(StringBuilder sb)
        {
            string guess = null;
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
                            if (state == null || Convert.ToInt32(state) != 1) continue;
                            List<string> strings = new List<string>();
                            using (RegistryKey props = k.OpenSubKey("Properties"))
                            {
                                if (props != null)
                                    foreach (string vn in props.GetValueNames())
                                    {
                                        string s = props.GetValue(vn) as string;
                                        if (s != null && s.Length > 0 && s.Length < 80 && s.IndexOf('{') < 0 && s.IndexOf('\\') < 0 && !strings.Contains(s)) strings.Add(s);
                                    }
                            }
                            string id = "{0.0.0.00000000}." + name;
                            sb.AppendLine(id + "  " + string.Join(" | ", strings.ToArray()));
                            bool creative = false, speakers = false;
                            foreach (string s in strings)
                            {
                                if (s.IndexOf("Sound Blaster", StringComparison.OrdinalIgnoreCase) >= 0) creative = true;
                                if (s.Equals("Speakers", StringComparison.OrdinalIgnoreCase)) speakers = true;
                            }
                            if (creative && speakers && guess == null) guess = id;
                        }
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("(could not read endpoints: " + ex.Message + ")"); }
            return guess;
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

        static void AppendParameters(StringBuilder sb, string endpoint)
        {
            Card.Init(endpoint);
            ISoundCore core = Card.Connect();
            int ctx;
            try { core.GetContext(out ctx); sb.AppendLine("Current context: " + ctx); } catch (Exception) { }
            sb.AppendLine("Format: <feature id> <feature name> id=<param id> <type> range[min..max] def=<default> cur=<current> '<param name>'");
            sb.AppendLine();
            for (uint fi = 0; fi < 64; fi++)
            {
                StFeatureInfo f;
                try { core.EnumFeatures(0, fi, out f); } catch (Exception) { break; }
                string fname = Str(f.szDescription);
                for (uint i = 0; i < 300; i++)
                {
                    StParamInfo pi;
                    try { core.EnumParams(0, i, f.featureId, out pi); } catch (Exception) { break; }
                    string cur = "-";
                    if (pi.paramType != ParamType.VarSize)
                    {
                        try { StParamValue v; core.GetParamValue(pi.paramId, out v); cur = Val(v.raw, pi.paramType); }
                        catch (Exception) { cur = "ERR"; }
                    }
                    string tn = (pi.paramType >= 0 && pi.paramType < TypeNames.Length) ? TypeNames[pi.paramType] : pi.paramType.ToString();
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:X8} {1} id={2,-4} {3,-8} range[{4}..{5}] def={6} cur={7}  '{8}'",
                        f.featureId, fname, pi.paramId.paramId, tn,
                        Val(pi.minVal.raw, pi.paramType), Val(pi.maxVal.raw, pi.paramType), Val(pi.defaultVal.raw, pi.paramType), cur, Str(pi.szDescription)));
                }
            }
        }
    }
}
