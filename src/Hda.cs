// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Driver-package and card-firmware file inspection, used by --dump.
// See docs/DRIVER-NOTES.md for the full reverse-engineered format:
//   * CtxRFX64.hda / CtxMLX64.hda are PKCS#7-signed (Authenticode-style) firmware containers.
//     The blob is the innermost OCTET STRING: uint32 zero, 20-byte header, then N 24-byte
//     records { big-endian firmware address, 20-byte chunk }. RFX: 525 records, MLX: 108.
//   * CtxHda.sys embeds the version-specific card DSP firmware in its .rdata (~216 KB
//     around +0x8000); that is what actually changes between driver releases, not the .hda files.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenAE5
{
    // Parses one .hda firmware file (CtxRFX64.hda, CtxMLX64.hda, ...).
    sealed class HdaFile
    {
        public string Path;
        public int FileSize;
        public string Md5;
        public string Sha256;
        public int PayloadOffset;      // file offset of the inner OCTET STRING tag
        public int RecordCount;
        public uint MinAddress, MaxAddress;
        public string Header20;        // 20-byte payload header, hex
        public string Known;           // fingerprint-db entry, or null

        public static HdaFile Parse(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            HdaFile f = new HdaFile();
            f.Path = path; f.FileSize = b.Length;
            f.Md5 = Hash(b, "MD5"); f.Sha256 = Hash(b, "SHA256");
            f.FindPayload(b);
            return f;
        }

        // Walk the DER structure looking for an OCTET STRING whose content starts with
        // four zero bytes and whose remainder divides into 24-byte records. Both known
        // files put it at offset 0x1D9; the scan keeps it robust against wrapper changes.
        void FindPayload(byte[] b)
        {
            FindPayload(b, 0, b.Length, 0);
        }

        void FindPayload(byte[] b, int i, int end, int depth)
        {
            while (i + 2 <= end)
            {
                int t = b[i], n = b[i + 1], s = i + 2, ln;
                if ((n & 0x80) != 0)
                {
                    int k = n & 0x7F;
                    if (k == 0 || k > 4 || s + k > end) return;
                    ln = 0;
                    for (int j = 0; j < k; j++) ln = (ln << 8) | b[s + j];
                    s += k;
                }
                else ln = n;
                if (ln < 0 || s + ln > end) return;

                if (t == 0x04 && ln >= 48 && (ln - 24) % 24 == 0 &&
                    b[s] == 0 && b[s + 1] == 0 && b[s + 2] == 0 && b[s + 3] == 0)
                {
                    PayloadOffset = i;
                    RecordCount = (ln - 24) / 24;
                    uint min = uint.MaxValue, max = 0;
                    for (int r = 0; r < RecordCount; r++)
                    {
                        uint addr = (uint)((b[s + 24 + r * 24] << 24) | (b[s + 25 + r * 24] << 16) |
                                           (b[s + 26 + r * 24] << 8) | b[s + 27 + r * 24]);
                        if (addr < min) min = addr;
                        if (addr > max) max = addr;
                    }
                    MinAddress = min; MaxAddress = max;
                    StringBuilder hx = new StringBuilder();
                    for (int j = 4; j < 24; j++) hx.Append(b[s + j].ToString("x2", CultureInfo.InvariantCulture));
                    Header20 = hx.ToString();
                    return;
                }
                // The signed content nests the firmware blob inside an outer OCTET STRING whose content is again DER
                // (a SET/SEQUENCE), so OCTET STRINGs that start with a constructed tag are descended into as well.
                bool nestedOctet = t == 0x04 && depth < 32 && ln >= 2 && (b[s] == 0x30 || b[s] == 0x31);
                if (t == 0x30 || t == 0x31 || (t >= 0xA0 && t <= 0xAF) || nestedOctet)
                    FindPayload(b, s, s + ln, depth + 1);
                if (RecordCount > 0) return;
                i = s + ln;
            }
        }

        public void Append(StringBuilder sb)
        {
            sb.AppendLine("  " + System.IO.Path.GetFileName(Path));
            sb.AppendLine("    size " + FileSize + " B, md5 " + Md5);
            sb.AppendLine("    sha256 " + Sha256);
            if (RecordCount > 0)
            {
                sb.AppendLine("    firmware payload: OCTET @0x" + PayloadOffset.ToString("x", CultureInfo.InvariantCulture) +
                              ", " + RecordCount + " records, addresses 0x" + MinAddress.ToString("x6", CultureInfo.InvariantCulture) +
                              "..0x" + MaxAddress.ToString("x6", CultureInfo.InvariantCulture));
                sb.AppendLine("    payload header: " + Header20);
            }
            else sb.AppendLine("    (firmware payload not located - wrapper format changed?)");
            if (Known != null) sb.AppendLine("    known fingerprint: " + Known);
        }

        static string Hash(byte[] b, string algo)
        {
            using (HashAlgorithm h = algo == "MD5" ? (HashAlgorithm)MD5.Create() : SHA256.Create())
            {
                byte[] d = h.ComputeHash(b);
                StringBuilder hx = new StringBuilder();
                foreach (byte x in d) hx.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                return hx.ToString();
            }
        }
    }

    // Scans the DriverStore for installed Creative HDA packages and reports them.
    static class DriverInfo
    {
        // Known fingerprints (105.55 orphan + 105.65 active, shipped with SB Command 3.5.10).
        public static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "0ed13c09bbc4a4416051d5101656f6ed", "CtxHda.sys 6.0.105.55 2020-09-07" },
            { "386dc6a96a0bcf6b1d2f47a5ca597ef6", "CtxHda.sys 6.0.105.65 2022-11-24" },
            { "a7129b0291d0575c50b1a02bc33933ff", "CtxRFX64.hda (identical in both packages and SysWOW64)" },
            { "b454ecdf6013f7c90e40870264b372f1", "CtxMLX64.hda (identical in both packages and SysWOW64)" },
        };

        public static void Append(StringBuilder sb)
        {
            // System32\DriverStore is exempt from WOW64 redirection, so this 32-bit process reads the real folder.
            string repo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "DriverStore", "FileRepository");
            // .NET has no code page 1252 (used by the INF files) until its provider is registered.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            try
            {
                foreach (string dir in Directory.GetDirectories(repo))
                {
                    // Creative packages have an AMD64 folder and the firmware files; skip the rest without opening their INFs.
                    if (!Directory.Exists(Path.Combine(dir, "AMD64")) && !File.Exists(Path.Combine(dir, "CtxRFX64.hda"))) continue;
                    string[] infs;
                    try { infs = Directory.GetFiles(dir, "*.inf", SearchOption.TopDirectoryOnly); }
                    catch (Exception) { continue; }
                    foreach (string inf in infs)
                    {
                        string txt;
                        try { txt = File.ReadAllText(inf, Encoding.GetEncoding(1252)); }
                        catch (Exception) { continue; }
                        if (txt.IndexOf("CtxHda.sys", StringComparison.OrdinalIgnoreCase) < 0) continue;

                        string dv = Regex.Match(txt, @"^DriverVer\s*=\s*(.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();
                        sb.AppendLine("package: " + Path.GetFileName(dir));
                        sb.AppendLine("  inf: " + Path.GetFileName(inf) + ", DriverVer = " + dv);

                        string amd64 = Path.Combine(dir, "AMD64");
                        if (Directory.Exists(amd64))
                            AppendFile(sb, Path.Combine(amd64, "CtxHda.sys"), false);
                        AppendFile(sb, Path.Combine(dir, "CtxRFX64.hda"), true);
                        AppendFile(sb, Path.Combine(dir, "CtxMLX64.hda"), true);
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("DriverStore scan failed: " + ex.GetType().Name + ": " + ex.Message);
                sb.AppendLine("(scanning " + repo + " may require elevation)");
            }
            sb.AppendLine();
            sb.AppendLine("Product table: SUBSYS_0051 AE-5, 0061 AE-3, 0071 AE-9, 0072 AE-9 DB, 0073 AE-9 PE,");
            sb.AppendLine("  0074 AE-9 PE DB, 0081 AE-7, 0191 AE-5 Plus (all VEN_1102 DEV_0011; 0191/DEV_0015 newer)");
            sb.AppendLine("CtFxP feature groups: 0x01000001..0x04020003; AE-5 Plus answers on 0x01000001 \"CtxFxP\"");
            sb.AppendLine("DRS contexts: 0x40000000..0x40010000 (0x40000000 = \"Standard\", id=1)");
        }

        static void AppendFile(StringBuilder sb, string path, bool hda)
        {
            if (!File.Exists(path)) { sb.AppendLine("  " + Path.GetFileName(path) + ": (not present)"); return; }
            try
            {
                if (hda)
                {
                    HdaFile f = HdaFile.Parse(path);
                    if (Known.ContainsKey(f.Md5)) f.Known = Known[f.Md5];
                    f.Append(sb);
                }
                else
                {
                    byte[] b = File.ReadAllBytes(path);
                    string md5 = HdaHash(b);
                    string kn = Known.ContainsKey(md5) ? Known[md5] : null;
                    sb.AppendLine("  CtxHda.sys: " + new FileInfo(path).Length + " B, md5 " + md5 + (kn != null ? "  [" + kn + "]" : ""));
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("  " + Path.GetFileName(path) + ": " + ex.Message);
            }
        }

        static string HdaHash(byte[] b)
        {
            using (MD5 h = MD5.Create())
            {
                byte[] d = h.ComputeHash(b);
                StringBuilder hx = new StringBuilder();
                foreach (byte x in d) hx.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                return hx.ToString();
            }
        }
    }
}
