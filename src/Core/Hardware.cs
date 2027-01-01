// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Which card and driver are installed, read from the registry (read-only). Shown on the About page and written
// to the log, so a report from another model says what it came from. No serial numbers are read.

using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace OpenAE5
{
    class HardwareInfo
    {
        public string Name = "Unknown card";   // product name
        public string Ids = "";                // PCI ids, e.g. "1102:0011, subsystem 0191"
        public string Driver = "";             // driver version, or ""

        public string Details
        {
            get
            {
                string s = Ids.Length > 0 ? "PCI " + Ids : "PCI ids not found";
                return Driver.Length > 0 ? s + ", driver " + Driver : s;
            }
        }
    }

    static class Hardware
    {
        // Creative's subsystem numbers for this card family (see DriverInfo in Hda.cs).
        public static string ProductName(string subsystem)
        {
            switch ((subsystem ?? "").ToUpperInvariant())
            {
                case "0051": return "Sound BlasterX AE-5";
                case "0191": return "Sound BlasterX AE-5 Plus";
                case "0061": return "Sound Blaster AE-3";
                case "0081": return "Sound Blaster AE-7";
                case "0071": case "0072": case "0073": case "0074": return "Sound Blaster AE-9";
                default: return null;
            }
        }

        // The product part of "...SUBSYS_xxxxxxxx...". PCI writes it product first (01911102), HD Audio vendor first (11020191).
        public static string Subsystem(string id)
        {
            int i = (id ?? "").IndexOf("SUBSYS_", StringComparison.OrdinalIgnoreCase);
            if (i < 0 || id.Length < i + 15) return "";
            string s = id.Substring(i + 7, 8).ToUpperInvariant();
            foreach (char c in s) if (!Uri.IsHexDigit(c)) return "";
            if (s.StartsWith("1102")) return s.Substring(4);
            return s.EndsWith("1102") ? s.Substring(0, 4) : "";
        }

        static string DeviceCode(string id)
        {
            int i = id.IndexOf("DEV_", StringComparison.OrdinalIgnoreCase);
            return i < 0 || id.Length < i + 8 ? "" : id.Substring(i + 4, 4).ToUpperInvariant();
        }

        // `model` is the name found on the audio endpoint; it is used when the registry says nothing more exact.
        public static HardwareInfo Detect(string model)
        {
            HardwareInfo h = new HardwareInfo();
            h.Name = "Sound Blaster " + model;
            try
            {
                string id = FindId("HDAUDIO") ?? FindId("PCI");
                if (id != null)
                {
                    string sub = Subsystem(id);
                    h.Ids = "1102:" + DeviceCode(id) + (sub.Length > 0 ? ", subsystem " + sub : "");
                    h.Name = ProductName(sub) ?? h.Name;
                }
            }
            catch (Exception) { }
            try { h.Driver = DriverVersion(); }
            catch (Exception) { }
            return h;
        }

        // The first Creative device with a known subsystem on this bus; one that is present now wins over a
        // leftover entry of a card that was removed.
        static string FindId(string bus)
        {
            string leftover = null;
            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + bus))
            {
                if (k == null) return null;
                foreach (string name in k.GetSubKeyNames())
                {
                    if (name.IndexOf("VEN_1102", StringComparison.OrdinalIgnoreCase) < 0 || ProductName(Subsystem(name)) == null) continue;
                    using (RegistryKey device = k.OpenSubKey(name))
                    {
                        if (device == null) continue;
                        foreach (string instance in device.GetSubKeyNames())
                            using (RegistryKey control = device.OpenSubKey(instance + @"\Control"))
                                if (control != null) return name;   // only present devices have this key
                    }
                    if (leftover == null) leftover = name;
                }
            }
            return leftover;
        }

        // The instance id of a card of this family that is present on the PCI bus, or null. Used by "Reset card".
        public static string PresentPciInstance()
        {
            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI"))
            {
                if (k == null) return null;
                foreach (string name in k.GetSubKeyNames())
                {
                    if (name.IndexOf("VEN_1102", StringComparison.OrdinalIgnoreCase) < 0 || ProductName(Subsystem(name)) == null) continue;
                    using (RegistryKey device = k.OpenSubKey(name))
                    {
                        if (device == null) continue;
                        foreach (string instance in device.GetSubKeyNames())
                            using (RegistryKey control = device.OpenSubKey(instance + @"\Control"))
                                if (control != null) return @"PCI\" + name + @"\" + instance;
                    }
                }
            }
            return null;
        }

        static string DriverVersion()
        {
            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey media = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}"))
            {
                if (media == null) return "";
                foreach (string name in media.GetSubKeyNames())
                {
                    int number;
                    if (!int.TryParse(name, out number)) continue;   // "Properties" is not readable
                    using (RegistryKey k = media.OpenSubKey(name))
                    {
                        if (k == null) continue;
                        string match = k.GetValue("MatchingDeviceId") as string;
                        if (match != null && match.IndexOf("ven_1102", StringComparison.OrdinalIgnoreCase) >= 0)
                            return k.GetValue("DriverVersion") as string ?? "";
                    }
                }
            }
            return "";
        }
    }
}
