// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Profiles (named snapshots of EQ, effects, headphone gain and DAC filter), the startup-profile setting
// and "start with Windows". Everything lives under %APPDATA%\OpenAE5 and HKCU, no admin rights needed.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;
using OpenAE5.Com;

namespace OpenAE5
{
    // Thrown when a profile file is damaged or contains something the app never writes.
    // Nothing has been applied to the card when this is thrown.
    class ProfileInvalidException : Exception, ILocalized
    {
        public Msg Said { get; private set; }
        public ProfileInvalidException(Msg said) : base(said.English) { Said = said; }
    }

    class ProfileMissingException : FileNotFoundException, ILocalized
    {
        public Msg Said { get; private set; }
        public ProfileMissingException(Msg said) : base(said.English) { Said = said; }
    }

    static class Profiles
    {
        const int MaxProfileBytes = 64 * 1024;
        const int MaxProfileLines = 200;

        public struct Item
        {
            public uint Feature, Id; public int Type;
            public Item(uint f, uint id, int type) { Feature = f; Id = id; Type = type; }
        }

        // Parameter groups, one per settings tab (used by the profiles and by the tabs' "Reset to defaults" buttons).
        public static readonly List<Item> EffectItems = BuildEffectItems();
        public static readonly List<Item> MicItems = BuildMicItems();
        public static readonly List<Item> CalibrationItems = BuildCalibrationItems();
        public static readonly List<Item> BassItems = new List<Item>
        {
            new Item(Feature.BassManagement, BassParam.Enable, ParamType.Bool),
            new Item(Feature.BassManagement, BassParam.Crossover, ParamType.Float),
            new Item(Feature.BassManagement, BassParam.SubwooferBoost, ParamType.Bool),
        };

        // Not on every card or speaker layout: left out when it cannot be read.
        static bool IsOptional(uint feature) { return feature == Feature.SpeakerCalibrator || feature == Feature.BassManagement; }

        // What a profile stores (EQ, SBX effects, microphone effects, speaker calibration, bass redirection, gain, DAC filter).
        // Output (speakers/headphones), line-out mode and Direct Mode are deliberately left out.
        static readonly List<Item> Items = BuildItems();

        static List<Item> BuildEffectItems()
        {
            List<Item> l = new List<Item>();
            foreach (uint f in new uint[] { Feature.Cmss3d, Feature.Crystalizer, Feature.XBass, Feature.SmartVolume, Feature.DialogPlus })
            {
                l.Add(new Item(f, FxParam.Enable, ParamType.Bool));
                l.Add(new Item(f, FxParam.Strength, ParamType.Float));
            }
            l.Add(new Item(Feature.XBass, FxParam.XBassFreq, ParamType.Float));
            l.Add(new Item(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword));
            return l;
        }

        static List<Item> BuildMicItems()
        {
            List<Item> l = new List<Item>();
            l.Add(new Item(Feature.EfxMaster, EfxParam.VipMaster, ParamType.Bool));
            l.Add(new Item(Feature.NoiseReduction, FxParam.Enable, ParamType.Bool));
            l.Add(new Item(Feature.NoiseReduction, MicParam.Strength, ParamType.Float));
            l.Add(new Item(Feature.MicSmartVolume, FxParam.Enable, ParamType.Bool));
            l.Add(new Item(Feature.MicSmartVolume, MicParam.Strength, ParamType.Float));
            l.Add(new Item(Feature.Aec, FxParam.Enable, ParamType.Bool));
            l.Add(new Item(Feature.VoiceFx, FxParam.Enable, ParamType.Bool));
            for (uint i = MicParam.Formant1; i <= MicParam.ContourDepth; i++) l.Add(new Item(Feature.VoiceFx, i, ParamType.Float));
            return l;
        }

        static List<Item> BuildCalibrationItems()
        {
            List<Item> l = new List<Item>();
            foreach (Calibration.Speaker s in Calibration.Speakers)
            {
                l.Add(new Item(Feature.SpeakerCalibrator, s.LevelId, ParamType.Float));
                if (s.DelayId != 0) l.Add(new Item(Feature.SpeakerCalibrator, s.DelayId, ParamType.Float));
            }
            return l;
        }

        static List<Item> BuildItems()
        {
            List<Item> l = new List<Item>();
            l.Add(new Item(Feature.GraphicEq, EqParam.Enable, ParamType.Bool));
            l.Add(new Item(Feature.GraphicEq, EqParam.Preamp, ParamType.Float));
            for (uint i = 0; i < EqParam.BandCount; i++) l.Add(new Item(Feature.GraphicEq, EqParam.Band0 + i, ParamType.Float));
            l.AddRange(EffectItems);
            l.AddRange(MicItems);
            l.AddRange(CalibrationItems);
            l.AddRange(BassItems);
            l.Add(new Item(Feature.DeviceControl, DevParam.HpLoadSelect, ParamType.Dword));
            l.Add(new Item(Feature.DeviceControl, DevParam.DacFilterTypeSelect, ParamType.Dword));
            return l;
        }

        // Writes the card's own default value into each parameter. Returns how many could not be reset.
        public static int ResetToDefaults(List<Item> items)
        {
            int failed = 0;
            // Smart Volume only takes its Strength in Normal mode, so the mode has to be reset first.
            List<Item> ordered = new List<Item>(items);
            int mode = ordered.FindIndex(delegate(Item i) { return i.Feature == Feature.SmartVolume && i.Id == FxParam.SmartVolMode; });
            if (mode > 0) { Item m = ordered[mode]; ordered.RemoveAt(mode); ordered.Insert(0, m); }
            foreach (Item it in ordered)
            {
                try { Card.SetRaw(it.Feature, it.Id, it.Type, Card.GetDefaultRaw(it.Feature, it.Id)); }
                catch (Exception ex) { if (!(it.Feature == Feature.XBass && Card.IsDenied(ex))) failed++; }   // Bass is refused on speakers
            }
            try { if (items == MicItems) Card.SyncMicState(); } catch (Exception) { failed++; }
            return failed;
        }

        static string Root() { return AppPaths.Root(); }
        static string Dir() { return AppPaths.ProfilesDir(); }
        static string FileOf(string name)
        {
            // A shared or hand-copied file may be named with characters Save would replace; open it as listed.
            if (name != null && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.IndexOf('/') < 0 && name.IndexOf('\\') < 0)
            {
                string exact = Path.Combine(Dir(), name + ".txt");
                if (File.Exists(exact)) return exact;
            }
            return Path.Combine(Dir(), CleanName(name) + ".txt");
        }

        // Letters, digits, space and . _ - only (profile names become file names).
        public static string CleanName(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (name ?? "").Trim())
                sb.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '_' || c == '-' ? c : '-');
            string s = sb.ToString().Trim().TrimEnd('.').TrimStart('.');   // a leading dot would make a hidden file on Windows
            s = s.Length > 40 ? s.Substring(0, 40).Trim() : s;
            // "con", "nul", "com1"... are Windows device names, even with an extension ("con.txt" is the console, not a file).
            // Saving such a profile would fail or hang, so keep the name usable by adding an underscore.
            if (IsReservedDeviceName(s)) s += "_";
            return s;
        }

        static readonly string[] DeviceNames = { "CON", "PRN", "AUX", "NUL", "CLOCK$" };

        static bool IsReservedDeviceName(string name)
        {
            int dot = name.IndexOf('.');
            string stem = (dot >= 0 ? name.Substring(0, dot) : name).Trim().ToUpperInvariant();
            if (Array.IndexOf(DeviceNames, stem) >= 0) return true;
            return stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9';
        }

        public static List<string> Names()
        {
            List<string> l = new List<string>();
            if (Directory.Exists(Dir()))
                foreach (string f in Directory.GetFiles(Dir(), "*.txt")) l.Add(Path.GetFileNameWithoutExtension(f));
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }

        // The card keeps one equalizer per output (Sound Blaster Command shows a separate curve for headphones and
        // for speakers), and EQ reads and writes always address the output that is active right now. A profile therefore
        // tags its EQ lines with the output they were read from ("o0" headphones, "o1" speakers) and loads only the
        // ones for the active output. Saving on one output keeps the other output's EQ that is already in the file.
        public static Msg OutputName(int output) { return L.M(output == 0 ? L.K("common.headphones") : output == 1 ? L.K("common.speakers") : L.K("msg.this_output")); }

        // 0 = headphones, 1 = speakers, -1 = the card reported something else (then EQ lines are written untagged).
        static int ActiveOutput()
        {
            try { uint o = Card.GetOutput(); return o == Card.Headphones ? 0 : o == Card.Speakers ? 1 : -1; }
            catch (Exception) { return -1; }
        }

        public static void Save(string name) { Save(name, Card.GetRaw, Card.GetDirectMode(), null, ActiveOutput()); }

        // The current settings, written outside the profile list (restored when a program with its own profile exits).
        public static void SaveSnapshot(string dir, string name) { Save(name, Card.GetRaw, Card.GetDirectMode(), dir, ActiveOutput()); }

        // Adds the active output's equalizer to a snapshot that does not have it yet.
        public static void AddOutputEq(string path)
        {
            int output = ActiveOutput();
            if (output < 0 || !File.Exists(path)) return;
            List<string> lines = new List<string>(File.ReadAllLines(path));
            if (lines.Exists(delegate(string l) { return l.EndsWith(" o" + output); })) return;
            foreach (Item it in Items)
                if (it.Feature == Feature.GraphicEq)
                    lines.Add(it.Feature.ToString("X8") + " " + it.Id + " " + it.Type + " " + Card.GetRaw(it.Feature, it.Id) + " o" + output);
            AtomicFile.WriteAllLines(path, lines);
        }

        // Testable core: `getRaw` reads one parameter (the real card, or a fake in tests) and
        // `directMode` reports whether a snapshot would read "everything off".
        internal static void Save(string name, Func<uint, uint, uint> getRaw, bool directMode) { Save(name, getRaw, directMode, null); }

        // `dir` overrides the profiles folder (tests write to a temp dir instead of %APPDATA%).
        internal static void Save(string name, Func<uint, uint, uint> getRaw, bool directMode, string dir) { Save(name, getRaw, directMode, dir, -1); }

        // `output` is the output the EQ values are read from (0 headphones, 1 speakers); -1 writes untagged EQ lines (old format).
        internal static void Save(string name, Func<uint, uint, uint> getRaw, bool directMode, string dir, int output)
        {
            name = CleanName(name);
            if (name.Length == 0) throw new LocalizedException(L.M("error.name_first"));
            // In Direct Mode every effect enable reads 0, so a snapshot now would store "everything off".
            if (directMode) throw new LocalizedException(L.M("error.direct_save"));
            // Read everything first and report EVERY unreadable parameter, not just the first:
            // writing an incomplete snapshot would silently store "everything off" for the rest.
            List<string> lines = new List<string>();
            List<string> unreadable = new List<string>();
            foreach (Item it in Items)
            {
                try { lines.Add(it.Feature.ToString("X8") + " " + it.Id + " " + it.Type + " " + getRaw(it.Feature, it.Id) + (output >= 0 && it.Feature == Feature.GraphicEq ? " o" + output : "")); }
                catch (Exception ex)
                {
                    if (it.Feature == Feature.XBass && Card.IsDenied(ex)) continue;   // X-Bass is refused on speakers: leave it out of the profile
                    if (IsOptional(it.Feature)) continue;
                    unreadable.Add(it.Feature.ToString("X8") + "/" + it.Id + " (" + ex.Message + ")");
                }
            }
            if (unreadable.Count > 0)
                throw new LocalizedException(L.M("error.unreadable_save", string.Join("; ", unreadable.ToArray())));
            string path = dir == null ? FileOf(name) : Path.Combine(dir, name + ".txt");
            if (output >= 0)
            {
                // Keep the other output's equalizer from the profile being replaced. A damaged or unreadable old file just loses it.
                try
                {
                    FileInfo old = new FileInfo(path);
                    if (old.Exists && old.Length <= MaxProfileBytes) lines.AddRange(OtherOutputEqLines(File.ReadAllLines(path), output));
                }
                catch (Exception) { }
            }
            lines.Insert(0, "# OpenAE5 profile: <feature hex> <param id> <type> <raw value> [o0|o1: equalizer of headphones|speakers]");
            AtomicFile.WriteAllLines(path, lines);
        }

        // The equalizer lines of `existing` that belong to the other output than `output`, normalised to single spaces.
        internal static List<string> OtherOutputEqLines(IEnumerable<string> existing, int output)
        {
            List<string> keep = new List<string>();
            foreach (string raw in existing)
            {
                string[] p = (raw ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                uint f;
                if (p.Length != 5 || p[0].StartsWith("#")) continue;
                if (!uint.TryParse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out f) || f != Feature.GraphicEq) continue;
                if ((p[4] == "o0" || p[4] == "o1") && p[4] != "o" + output) keep.Add(string.Join(" ", p));
            }
            return keep;
        }

        // Drops the equalizer lines saved for the other output. Lines without a tag (profiles from before 1.0.1) and
        // every non-EQ line apply as before. `note` says so when the profile holds an EQ, but none for this output.
        internal static List<Checked> FilterForOutput(List<Checked> verified, int output, out Msg note)
        {
            note = null;
            List<Checked> keep = new List<Checked>();
            bool taggedOther = false, forThis = false;
            foreach (Checked c in verified)
            {
                if (c.Item.Feature == Feature.GraphicEq && c.Output >= 0)
                {
                    if (c.Output == output) { forThis = true; keep.Add(c); } else taggedOther = true;
                }
                else keep.Add(c);
            }
            if (taggedOther && !forThis)
                note = L.M("msg.no_eq_for_output", OutputName(output));
            return keep;
        }

        // Smart Volume's Strength is only accepted in Normal mode (Loud and Night answer "access denied"),
        // but a saved profile stores Strength before its mode (see BuildEffectItems), so applying the file
        // as-is writes Strength while the card may still be in Loud/Night, fails on that one value and rolls
        // the whole profile back. Set the mode first instead, and drop Strength when the profile's mode is
        // not Normal: in Loud/Night the stored strength is not writable and has no effect there. With no
        // mode line the card's mode is left alone, so Strength is kept as before. (Mic Smart Volume has its
        // own strength and no mode, so it is not affected.)
        internal static List<Checked> OrderForLoad(List<Checked> verified)
        {
            bool haveMode = false; uint mode = 0;
            foreach (Checked c in verified)
                if (c.Item.Feature == Feature.SmartVolume && c.Item.Id == FxParam.SmartVolMode) { haveMode = true; mode = c.Raw; } // last one wins, as in the apply loop
            List<Checked> ordered = new List<Checked>(verified.Count);
            foreach (Checked c in verified)
                if (c.Item.Feature == Feature.SmartVolume && c.Item.Id == FxParam.SmartVolMode) ordered.Add(c);
            foreach (Checked c in verified)
            {
                if (c.Item.Feature == Feature.SmartVolume && c.Item.Id == FxParam.SmartVolMode) continue;
                if (haveMode && mode != 0 && c.Item.Feature == Feature.SmartVolume && c.Item.Id == FxParam.Strength) continue; // 0 = Normal
                ordered.Add(c);
            }
            return ordered;
        }

        // ---- verification ----
        // A profile is plain text, so it can be hand-edited, shared or damaged. Before anything is written to
        // the card, every line is checked: it must name a parameter that profiles store (the Items list), carry
        // the type we expect, and hold a value inside the allowed range. Any problem rejects the whole profile.

        static Dictionary<ulong, Item> index;
        static ulong Key(uint feature, uint id) { return ((ulong)feature << 32) | id; }
        static Dictionary<ulong, Item> Index()
        {
            if (index == null)
            {
                Dictionary<ulong, Item> d = new Dictionary<ulong, Item>();
                foreach (Item it in Items) d[Key(it.Feature, it.Id)] = it;
                index = d;
            }
            return index;
        }

        // Asks the card for a parameter's min/max (raw encoding). Replaceable so the checks can be unit-tested.
        public delegate bool RangeFn(uint feature, uint id, out uint min, out uint max);

        public struct Checked
        {
            public bool Skip;      // valid but intentionally ignored (legacy line)
            public string Error;   // null when the line is fine
            public Item Item;
            public uint Raw;       // value to write (floats may have been clamped)
            public int Output;     // equalizer lines only: 0 headphones, 1 speakers; -1 = not tied to an output
        }

        // Limits the app enforces itself, tighter than (or independent of) what the card reports.
        static bool AppDwordMax(Item it, out uint max)
        {
            max = 0;
            if (it.Feature == Feature.DeviceControl && (it.Id == DevParam.HpLoadSelect || it.Id == DevParam.DacFilterTypeSelect)) { max = 2; return true; } // 3, 4 crash Command
            if (it.Feature == Feature.SmartVolume && it.Id == FxParam.SmartVolMode) { max = 2; return true; }
            return false;
        }
        static bool AppFloatRange(Item it, out float lo, out float hi)
        {
            lo = hi = 0;
            if (it.Feature == Feature.GraphicEq && it.Id >= EqParam.Preamp && it.Id < EqParam.Band0 + (uint)EqParam.BandCount) { lo = -12f; hi = 12f; return true; } // like Command
            if (it.Feature == Feature.SpeakerCalibrator)
            {
                if (Calibration.IsDelay(it.Id)) { lo = 0f; hi = Calibration.MaxDelay; }   // like Command
                else { lo = -Calibration.MaxLevel; hi = Calibration.MaxLevel; }
                return true;
            }
            if (it.Feature == Feature.BassManagement && it.Id == BassParam.Crossover) { lo = Calibration.MinCrossover; hi = Calibration.MaxCrossover; return true; }
            return false;
        }

        internal static Checked CheckLine(string line, RangeFn range)
        {
            Checked r = new Checked();
            r.Output = -1;
            string[] p = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            uint f, id, raw; int type;
            if ((p.Length != 4 && p.Length != 5)
                || !uint.TryParse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out f)
                || !uint.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out id)
                || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out type)
                || !uint.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out raw))
            { r.Error = "not a valid profile line"; return r; }
            int output = -1;
            if (p.Length == 5)
            {
                if (p[4] == "o0") output = 0;
                else if (p[4] == "o1") output = 1;
                else { r.Error = "not a valid profile line"; return r; }
            }

            if (f == Feature.Aec && id != FxParam.Enable) { r.Skip = true; return r; } // old profiles: the card rejects these writes

            Item it;
            if (!Index().TryGetValue(Key(f, id), out it)) { r.Error = "parameter " + f.ToString("X8") + "/" + id + " is not stored in profiles"; return r; }
            if (type != it.Type) { r.Error = "wrong type for " + f.ToString("X8") + "/" + id; return r; }
            if (output >= 0 && f != Feature.GraphicEq) { r.Error = "output tag on a line that is not an equalizer value: " + f.ToString("X8") + "/" + id; return r; }
            r.Output = output;
            r.Item = it;
            r.Raw = raw;

            uint cmin = 0, cmax = 0;
            bool haveRange = false;
            if (range != null) haveRange = range(f, id, out cmin, out cmax);
            if (!haveRange) { cmin = 0; cmax = 0; }

            if (it.Type == ParamType.Bool)
            {
                if (raw > 1) r.Error = "boolean out of range for " + f.ToString("X8") + "/" + id;
            }
            else if (it.Type == ParamType.Dword)
            {
                uint max;
                if (AppDwordMax(it, out max)) { if (raw > max) r.Error = "value " + raw + " not allowed for " + f.ToString("X8") + "/" + id; }
                else if (!haveRange) r.Error = "cannot check the range of " + f.ToString("X8") + "/" + id;
                else if (raw < cmin || raw > cmax) r.Error = "value " + raw + " outside " + cmin + ".." + cmax + " for " + f.ToString("X8") + "/" + id;
            }
            else if (it.Type == ParamType.Float)
            {
                float v = BitConverter.ToSingle(BitConverter.GetBytes(raw), 0);
                float lo, hi;
                if (float.IsNaN(v) || float.IsInfinity(v)) r.Error = "not a number for " + f.ToString("X8") + "/" + id;
                else if (AppFloatRange(it, out lo, out hi) || (haveRange && RangeFloats(cmin, cmax, out lo, out hi)))
                    r.Raw = BitConverter.ToUInt32(BitConverter.GetBytes(Math.Max(lo, Math.Min(hi, v))), 0); // clamp, don't reject
                else r.Error = "cannot check the range of " + f.ToString("X8") + "/" + id;
            }
            else r.Error = "unsupported type";
            return r;
        }

        static bool RangeFloats(uint cmin, uint cmax, out float lo, out float hi)
        {
            lo = BitConverter.ToSingle(BitConverter.GetBytes(cmin), 0);
            hi = BitConverter.ToSingle(BitConverter.GetBytes(cmax), 0);
            return !float.IsNaN(lo) && !float.IsNaN(hi) && !float.IsInfinity(lo) && !float.IsInfinity(hi) && lo <= hi;
        }

        // Wraps a range lookup so each (feature, id) is asked at most once per file verification.
        // Without this, every profile line paid a GetParamInfo round-trip (and a reconnect if it failed).
        static RangeFn CacheRange(RangeFn range)
        {
            if (range == null) return null;
            Dictionary<ulong, RangeResult> seen = new Dictionary<ulong, RangeResult>();
            return delegate(uint f, uint id, out uint min, out uint max)
            {
                ulong k = Key(f, id);
                RangeResult r;
                if (seen.TryGetValue(k, out r)) { min = r.Min; max = r.Max; return r.Ok; }
                bool ok = range(f, id, out min, out max);
                seen[k] = new RangeResult { Ok = ok, Min = min, Max = max };
                return ok;
            };
        }

        struct RangeResult { public bool Ok; public uint Min; public uint Max; }

        // Reads and fully verifies a profile file. Throws ProfileInvalidException and touches nothing on any problem.
        internal static List<Checked> ReadVerified(string path, RangeFn range)
        {
            range = CacheRange(range);
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) throw new ProfileMissingException(L.M("error.not_found", Path.GetFileNameWithoutExtension(path)));
            if (fi.Length > MaxProfileBytes) throw new ProfileInvalidException(L.M("error.too_large"));
            string[] lines = File.ReadAllLines(path);
            if (lines.Length > MaxProfileLines) throw new ProfileInvalidException(L.M("error.too_many_lines"));

            List<Checked> good = new List<Checked>();
            List<string> errors = new List<string>();
            int n = 0;
            foreach (string raw in lines)
            {
                n++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                Checked c = CheckLine(line, range);   // range is the cached wrapper above
                if (c.Error != null) { errors.Add("line " + n + ": " + c.Error); continue; }
                if (!c.Skip) good.Add(c);
            }
            if (errors.Count > 0)
            {
                int show = Math.Min(3, errors.Count);
                throw new ProfileInvalidException(L.M("error.rejected", errors.Count,
                    string.Join("; ", errors.GetRange(0, show).ToArray()) + (errors.Count > show ? "; ..." : "")));
            }
            if (good.Count == 0) throw new ProfileInvalidException(L.M("error.empty"));
            return good;
        }

        // Outcome of LoadDetailed: how many values did not end up as intended, which ones, and
        // whether a failed load was rolled back to the pre-load snapshot.
        public struct LoadResult
        {
            public int Failed;
            public List<string> Failures;
            public bool RolledBack;
            public bool Undone;    // a write failed, so the card is back where it was
            public Msg Note;       // something the user should know that is not a failure (e.g. no EQ for this output in the profile)
        }

        // What follows "Profile ... loaded": failures, whether they were rolled back, and the note.
        public static Msg Describe(LoadResult r)
        {
            Msg m = DescribeFailures(r);
            if (r.RolledBack) m += (Msg)" " + L.M("msg.rolled_back");
            if (r.Note != null) m += (Msg)" | " + r.Note;
            return m;
        }

        public static Msg DescribeFailures(LoadResult r)
        {
            if (r.Failed == 0 || r.Failures == null || r.Failures.Count == 0) return "";
            int show = Math.Min(3, r.Failures.Count);
            return (Msg)" " + L.M("msg.values_failed", r.Failed, string.Join("; ", r.Failures.GetRange(0, show).ToArray()) + (r.Failures.Count > show ? "; ..." : ""));
        }

        // Returns the number of values the card refused. Throws ProfileInvalidException (before changing anything)
        // if the file does not pass verification.
        public static int Load(string name) { return LoadDetailed(name).Failed; }

        public static LoadResult LoadDetailed(string name) { return LoadFile(FileOf(name)); }

        public static LoadResult LoadFile(string path)
        {
            List<Checked> verified = ReadVerified(path, Card.TryGetRangeRaw);
            // The equalizer is per output: only the lines saved for the active output are applied.
            Msg note;
            uint outNow = Card.GetOutput();
            verified = FilterForOutput(verified, outNow == Card.Headphones ? 0 : outNow == Card.Speakers ? 1 : -2, out note);
            // Smart Volume: mode first, and no Strength outside Normal (see OrderForLoad). Done before the
            // snapshot below, so a dropped Strength is neither written nor rolled back.
            verified = OrderForLoad(verified);
            // Profile values are only meaningful with the effects active; this also restores the pre-Direct state first.
            bool wasDirect = Card.GetDirectMode();
            if (wasDirect) Card.SetDirectMode(false);
            bool keep = false;
            try
            {
                LoadResult done = Apply(verified, note);
                keep = !done.Undone;
                return done;
            }
            finally
            {
                // Nothing was applied (or it was rolled back): go back to Direct Mode too.
                if (wasDirect && !keep) try { Card.SetDirectMode(true); } catch (Exception) { }
            }
        }

        static LoadResult Apply(List<Checked> verified, Msg note)
        {
            // Snapshot the current values BEFORE writing anything, so a load that fails part-way
            // through can be rolled back instead of leaving the card half-configured.
            List<uint> previous = new List<uint>();
            List<string> unreadable = new List<string>();
            List<bool> skip = new List<bool>();   // X-Bass lines the card refuses on this output (speakers): not applied, not an error
            foreach (Checked c in verified)
            {
                try { previous.Add(Card.GetRaw(c.Item.Feature, c.Item.Id)); skip.Add(false); }
                catch (Exception ex)
                {
                    previous.Add(0);
                    if ((c.Item.Feature == Feature.XBass && Card.IsDenied(ex)) || IsOptional(c.Item.Feature)) { skip.Add(true); continue; }
                    skip.Add(false);
                    unreadable.Add(c.Item.Feature.ToString("X8") + "/" + c.Item.Id + " (" + ex.Message + ")");
                }
            }
            if (unreadable.Count > 0)
                throw new LocalizedException(L.M("error.unreadable_load", string.Join("; ", unreadable.ToArray())));
            LoadResult result = new LoadResult();
            result.Note = note;
            result.Failures = new List<string>();
            List<int> applied = new List<int>(); // indexes into verified/previous, in write order
            for (int i = 0; i < verified.Count; i++)
            {
                Checked c = verified[i];
                if (skip[i]) continue;
                try { Card.SetRaw(c.Item.Feature, c.Item.Id, c.Item.Type, c.Raw); applied.Add(i); }
                catch (Exception ex)
                {
                    if (c.Item.Feature == Feature.XBass && Card.IsDenied(ex)) continue;   // refused on speakers: skip, do not roll the whole profile back
                    result.Failed++; result.Failures.Add(c.Item.Feature.ToString("X8") + "/" + c.Item.Id + " (" + ex.Message + ")"); }
            }
            if (result.Failed > 0)
            {
                // Roll back every value that did change, newest first, to the pre-load snapshot.
                // (A SyncMicState-only failure below deliberately does NOT roll back: the profile
                // itself applied cleanly, so undoing it would be worse than reporting the failure.)
                result.RolledBack = applied.Count > 0;
                result.Undone = true;
                for (int k = applied.Count - 1; k >= 0; k--)
                {
                    Checked c = verified[applied[k]];
                    try { Card.SetRaw(c.Item.Feature, c.Item.Id, c.Item.Type, previous[applied[k]]); }
                    catch (Exception ex) { result.Failed++; result.Failures.Add("rollback " + c.Item.Feature.ToString("X8") + "/" + c.Item.Id + " (" + ex.Message + ")"); }
                }
                try { Card.SyncMicState(); } catch (Exception) { /* reported via the apply failures above */ }
                return result;
            }
            try { Card.SyncMicState(); }
            catch (Exception ex) { result.Failed++; result.Failures.Add("mic state (" + ex.Message + ")"); }
            return result;
        }

        public static void Delete(string name)
        {
            string path = FileOf(name);
            if (File.Exists(path)) File.Delete(path);
            if (StartupProfile == name || StartupProfile == CleanName(name)) StartupProfile = null;
        }

        // ---- startup profile (settings.txt: "startupProfile=<name>") ----
        static string SettingsPath() { return AppPaths.FileInRoot("settings.txt"); }

        public static string StartupProfile
        {
            get
            {
                try
                {
                    if (!File.Exists(SettingsPath())) return null;
                    foreach (string line in File.ReadAllLines(SettingsPath()))
                        if (line.StartsWith("startupProfile=")) { string n = line.Substring(15).Trim(); return n.Length == 0 ? null : n; }
                }
                catch (Exception) { }
                return null;
            }
            set { AtomicFile.WriteAllText(SettingsPath(), "startupProfile=" + (value ?? "") + "\r\n"); }
        }
    }

    // "Start with Windows": a per-user Run key entry pointing at this exe.
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "OpenAE5";

        public static bool Enabled
        {
            get
            {
                try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(ValueName) != null; }
                catch (Exception) { return false; }
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(ValueName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                    else k.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
