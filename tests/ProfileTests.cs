using System; using System.IO; using System.Runtime.InteropServices; using System.Collections.Generic;
using OpenAE5; using OpenAE5.Com;
using Tr = OpenAE5.L;   // L() below builds profile lines

static class T {
  static int pass, fail;
  static uint F(float f) { return BitConverter.ToUInt32(BitConverter.GetBytes(f), 0); }
  static string L(uint feat, uint id, int type, uint raw) { return feat.ToString("X8") + " " + id + " " + type + " " + raw; }

  // fake card: ranges as seen in the AE-5 Plus dump
  static bool Range(uint f, uint id, out uint min, out uint max) {
    min = 0; max = 0;
    if (f == Feature.XBass && id == 2) { min = F(10f); max = F(1000f); return true; }
    if (f == Feature.XBass && id == 1) { min = F(0f); max = F(1f); return true; }
    if (f == Feature.Cmss3d && id == 1) { min = F(0f); max = F(1f); return true; }
    if (f == Feature.Aec && id == 0) { min = 0; max = 1; return true; }
    if (f == Feature.VoiceFx && id == 1) { min = F(200f); max = F(800f); return true; }
    if (f == Feature.VoiceFx && id == 6) { min = F(-1f); max = F(5f); return true; }
    if (f == Feature.SmartVolume && id == 2) { min = 0; max = 2; return true; }
    if (f == Feature.DeviceControl && id == 16) { min = 0; max = 4; return true; } // card says 0..4, app must still limit to 2
    if (f == Feature.DeviceControl && id == 21) { min = 0; max = 10; return true; }
    return false;                                                                       // anything else: card can't tell
  }
  static Profiles.RangeFn R = Range;

  static Profiles.Checked Check(string line) { return Profiles.CheckLine(line, R); }

  static void Ok(bool cond, string name) { if (cond) pass++; else { fail++; Console.WriteLine("FAIL: " + name); } }
  static void Accept(string name, string line) { var c = Check(line); Ok(c.Error == null && !c.Skip, name + " (error: " + c.Error + ")"); }
  static void Reject(string name, string line) { var c = Check(line); Ok(c.Error != null, name + " (was accepted)"); }
  static float Val(string line) { return BitConverter.ToSingle(BitConverter.GetBytes(Check(line).Raw), 0); }

  static Profiles.Checked Ck(uint f, uint id, int type, uint raw) { Profiles.Checked c = new Profiles.Checked(); c.Item = new Profiles.Item(f, id, type); c.Raw = raw; return c; }
  static bool HasSvStrength(List<Profiles.Checked> l) { foreach (Profiles.Checked c in l) if (c.Item.Feature == Feature.SmartVolume && c.Item.Id == FxParam.Strength) return true; return false; }
  static bool IsMode(Profiles.Checked c) { return c.Item.Feature == Feature.SmartVolume && c.Item.Id == FxParam.SmartVolMode; }

  static string TmpFile(string[] lines) { string p = Path.GetTempFileName(); File.WriteAllLines(p, lines); return p; }
  static string ReadErr(string[] lines, out int count) {
    string p = TmpFile(lines);
    try { var l = Profiles.ReadVerified(p, R); count = l.Count; return null; }
    catch (Exception ex) { count = -1; return ex.GetType().Name + ": " + ex.Message; }
    finally { File.Delete(p); }
  }

  static void Main() {
    // --- accepted ---
    Accept("EQ enable on", L(Feature.GraphicEq, 0, ParamType.Bool, 1));
    Accept("EQ enable off", L(Feature.GraphicEq, 0, ParamType.Bool, 0));
    Accept("gain 0", L(Feature.DeviceControl, 16, ParamType.Dword, 0));
    Accept("gain 2", L(Feature.DeviceControl, 16, ParamType.Dword, 2));
    Accept("dac 2", L(Feature.DeviceControl, 21, ParamType.Dword, 2));
    Accept("smart volume mode 2", L(Feature.SmartVolume, 2, ParamType.Dword, 2));
    Accept("EQ band 5.5 dB", L(Feature.GraphicEq, 5, ParamType.Float, F(5.5f)));
    Accept("surround 0.67", L(Feature.Cmss3d, 1, ParamType.Float, F(0.67f)));
    Accept("lowercase-free hex feature", "10000010 0 1 1");
    Accept("extra spaces", "  10000010   0  1   1 ");
    // --- rejected ---
    Reject("gain 3 (crashes Command)", L(Feature.DeviceControl, 16, ParamType.Dword, 3));
    Reject("gain 4", L(Feature.DeviceControl, 16, ParamType.Dword, 4));
    Reject("dac 3", L(Feature.DeviceControl, 21, ParamType.Dword, 3));
    Reject("dac 10 (card allows it, app doesn't)", L(Feature.DeviceControl, 21, ParamType.Dword, 10));
    Reject("smart volume mode 3", L(Feature.SmartVolume, 2, ParamType.Dword, 3));
    Reject("bool = 2", L(Feature.GraphicEq, 0, ParamType.Bool, 2));
    Reject("bool = max uint", L(Feature.GraphicEq, 0, ParamType.Bool, uint.MaxValue));
    Reject("NaN float", L(Feature.GraphicEq, 3, ParamType.Float, F(float.NaN)));
    Reject("+Inf float", L(Feature.Cmss3d, 1, ParamType.Float, F(float.PositiveInfinity)));
    Reject("-Inf float", L(Feature.Cmss3d, 1, ParamType.Float, F(float.NegativeInfinity)));
    Reject("SelectOutput not stored in profiles", L(Feature.DeviceControl, 15, ParamType.Dword, 0));
    Reject("LineOutConfig not stored", L(Feature.DeviceControl, 0, ParamType.Dword, 1));
    Reject("Direct Mode master not stored", L(Feature.EfxMaster, 2, ParamType.Bool, 0));
    Reject("Scout Mode not stored", L(Feature.EfxMaster, 6, ParamType.Bool, 1));
    Reject("unknown feature", L(0xDEADBEEF, 0, ParamType.Dword, 1));
    Reject("unknown param id", L(Feature.GraphicEq, 999, ParamType.Float, F(0f)));
    Reject("type mismatch (bool as dword)", L(Feature.GraphicEq, 0, ParamType.Dword, 1));
    Reject("type mismatch (float as bool)", L(Feature.GraphicEq, 3, ParamType.Bool, 1));
    Reject("type VarSize", L(Feature.GraphicEq, 0, ParamType.VarSize, 1));
    Reject("garbage", "garbage");
    Reject("3 tokens", "10000010 0 1");
    Reject("5 tokens", "10000010 0 1 1 1");
    Reject("negative id", "10000010 -1 1 1");
    Reject("negative value", "10000010 0 1 -1");
    Reject("value overflow", "10000010 0 1 99999999999");
    Reject("non-hex feature", "ZZZZ 0 1 1");
    Reject("empty-ish", "x");
    Reject("float written as decimal text for dword", "01000001 16 2 1.5");
    // --- clamping / skipping ---
    Ok(Val(L(Feature.GraphicEq, 3, ParamType.Float, F(21f))) == 12f, "EQ +21 dB clamped to +12");
    Ok(Val(L(Feature.GraphicEq, 3, ParamType.Float, F(-24f))) == -12f, "EQ -24 dB clamped to -12");
    Ok(Val(L(Feature.GraphicEq, 1, ParamType.Float, F(20f))) == 12f, "preamp clamped to +12");
    Ok(Val(L(Feature.GraphicEq, 11, ParamType.Float, F(-12f))) == -12f, "EQ top band -12 kept");
    Ok(Val(L(Feature.XBass, 2, ParamType.Float, F(5000f))) == 1000f, "bass freq clamped to card max");
    Ok(Val(L(Feature.XBass, 2, ParamType.Float, F(80f))) == 80f, "bass freq in range kept");
    Ok(Val(L(Feature.XBass, 1, ParamType.Float, F(-3f))) == 0f, "bass strength clamped to 0");
    Ok(Val(L(Feature.Cmss3d, 1, ParamType.Float, F(0.67f))) == 0.67f, "in-range float unchanged");
    Ok(Val(L(Feature.VoiceFx, 6, ParamType.Float, F(-1f))) == -1f, "negative card minimum honoured");
    Reject("float with unknown card range (e.g. mic strength when card can't say)", L(Feature.NoiseReduction, 1, ParamType.Float, F(0.5f)));
    Ok(Check(L(Feature.Aec, 1, ParamType.Float, F(0.7f))).Skip, "legacy AEC delay skipped");
    Ok(Check(L(Feature.Aec, 2, ParamType.Bool, 1)).Skip, "legacy AEC auto-delay skipped");
    Ok(Check(L(Feature.Aec, 0, ParamType.Bool, 1)).Error == null && !Check(L(Feature.Aec, 0, ParamType.Bool, 1)).Skip, "AEC enable applied");

    // --- whole-file behaviour (all or nothing) ---
    int n;
    string e = ReadErr(new[] { "# header", "", L(Feature.GraphicEq, 0, ParamType.Bool, 1), L(Feature.GraphicEq, 3, ParamType.Float, F(2f)) }, out n);
    Ok(e == null && n == 2, "valid file with comment and blank line: 2 entries (got " + n + " / " + e + ")");
    e = ReadErr(new[] { L(Feature.GraphicEq, 0, ParamType.Bool, 1), L(Feature.DeviceControl, 16, ParamType.Dword, 4), L(Feature.GraphicEq, 3, ParamType.Float, F(2f)) }, out n);
    Ok(e != null && e.StartsWith("ProfileInvalidException") && e.Contains("line 2") && e.Contains("nothing was changed"), "one bad line rejects whole file: " + e);
    e = ReadErr(new[] { "bad", "worse", "worst", "terrible", L(Feature.GraphicEq, 0, ParamType.Bool, 1) }, out n);
    Ok(e != null && e.Contains("problems: 4") && e.Contains("..."), "many problems summarised: " + e);
    e = ReadErr(new string[0], out n);
    Ok(e != null && e.Contains("empty"), "empty file rejected: " + e);
    e = ReadErr(new[] { "# only a comment" }, out n);
    Ok(e != null && e.Contains("empty"), "comment-only file rejected: " + e);
    var many = new List<string>(); for (int i = 0; i < 201; i++) many.Add(L(Feature.GraphicEq, 0, ParamType.Bool, 1));
    e = ReadErr(many.ToArray(), out n);
    Ok(e != null && e.Contains("too many lines"), "201 lines rejected: " + e);
    var big = new List<string>(); big.Add("# " + new string('x', 70000));
    e = ReadErr(big.ToArray(), out n);
    Ok(e != null && e.Contains("too large"), "70 KB file rejected: " + e);
    string missing = Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid() + ".txt");
    try { Profiles.ReadVerified(missing, R); Ok(false, "missing file should throw"); }
    catch (FileNotFoundException) { Ok(true, "missing file -> FileNotFoundException"); }
    catch (Exception ex) { Ok(false, "missing file threw " + ex.GetType().Name + " instead of FileNotFoundException"); }
    // a profile in the format Save() writes today (every Items line) must pass when the card can state ranges
    var all = new List<string>(); all.Add("# OpenAE5 profile");
    all.Add(L(Feature.GraphicEq, 0, ParamType.Bool, 1)); all.Add(L(Feature.GraphicEq, 1, ParamType.Float, F(4.5f)));
    for (uint i = 0; i < 10; i++) all.Add(L(Feature.GraphicEq, 2 + i, ParamType.Float, F(i - 5f)));
    all.Add(L(Feature.Cmss3d, 0, ParamType.Bool, 1)); all.Add(L(Feature.Cmss3d, 1, ParamType.Float, F(0.67f)));
    all.Add(L(Feature.XBass, 0, ParamType.Bool, 0)); all.Add(L(Feature.XBass, 1, ParamType.Float, F(0.1f))); all.Add(L(Feature.XBass, 2, ParamType.Float, F(80f)));
    all.Add(L(Feature.SmartVolume, 2, ParamType.Dword, 0));
    all.Add(L(Feature.DeviceControl, 16, ParamType.Dword, 1)); all.Add(L(Feature.DeviceControl, 21, ParamType.Dword, 0));
    e = ReadErr(all.ToArray(), out n);
    Ok(e == null && n == all.Count - 1, "realistic profile passes (" + n + " / " + e + ")");

    // --- Direct Mode speaker layouts (pure helpers in Card) ---
    Ok(Card.DirectConfigFor(Card.Headphones) == 0x90000000u, "direct layout, headphones");
    Ok(Card.DirectConfigFor(Card.Speakers) == 0x10003003u, "direct layout, speakers");
    Ok(Card.ConfigToRestore(Card.Headphones, Card.Headphones, 0x80000000u, 258111u) == 0x80000000u, "restore: same output, headphones");
    Ok(Card.ConfigToRestore(Card.Speakers, Card.Speakers, 0x3003u, 258111u) == 0x3003u, "restore: same output keeps the saved layout");
    Ok(Card.ConfigToRestore(Card.Speakers, Card.Headphones, 0x80000000u, 258111u) == 258111u, "restore: entered on headphones, left on speakers");
    Ok(Card.ConfigToRestore(Card.Headphones, Card.Speakers, 258111u, 258111u) == 0x80000000u, "restore: entered on speakers, left on headphones");
    Ok(Card.ConfigWithoutDirect(0x90000000u, Card.Headphones, 258111u) == 0x80000000u, "drop direct flag, headphones");
    Ok(Card.ConfigWithoutDirect(0x10003003u, Card.Speakers, 258111u) == 258111u, "drop direct flag, speakers");
    Ok(Card.ConfigWithoutDirect(258111u, Card.Speakers, 258111u) == 258111u, "no direct flag: unchanged");

    // --- Direct Mode saved-state parsing (strict: bad lines are reported, not applied) ---
    var good = Card.ParseDirectSavedState(new[] { "10000001=1", "10000020=0", "spk=258111", "out=1", "scout=1" });
    Ok(good.Problems.Count == 0 && good.Effects.Count == 2 && good.Effects[0].Key == Feature.Cmss3d && good.Effects[0].Value
       && good.HasConfig && good.Config == 258111u && good.HasOutput && good.Output == Card.Speakers && good.HasScout && good.Scout,
       "saved state: well-formed file parses fully");
    var bad = Card.ParseDirectSavedState(new[] { "10000001=1", "ZZZZ=1", "10000001=2", "10000001", "out=9", "scout=2", "10000009=1", "spk=abc" });
    Ok(bad.Effects.Count == 1 && bad.Effects[0].Value && bad.Problems.Count == 7 && !bad.HasOutput && !bad.HasScout && !bad.HasConfig,
       "saved state: malformed/unknown/out-of-range lines are problems, not applied (got " + bad.Problems.Count + " problems, " + bad.Effects.Count + " effects)");
    var dup = Card.ParseDirectSavedState(new[] { "10000001=0", "10000001=1" });
    Ok(dup.Effects.Count == 1 && dup.Effects[0].Value && dup.Problems.Count == 0, "saved state: duplicate effect, last wins");

    // --- AtomicFile: overwrite leaves exactly the new content and no temp files ---
    string ap = Path.Combine(Path.GetTempPath(), "openae5-atomic-" + Guid.NewGuid().ToString("N") + ".txt");
    try {
      AtomicFile.WriteAllLines(ap, new[] { "one", "two" });
      Ok(File.ReadAllLines(ap).Length == 2 && File.ReadAllLines(ap)[1] == "two", "atomic write: initial content");
      AtomicFile.WriteAllLines(ap, new[] { "replaced" });
      Ok(File.ReadAllLines(ap).Length == 1 && File.ReadAllLines(ap)[0] == "replaced", "atomic write: overwrite replaces, not appends");
      Ok(Directory.GetFiles(Path.GetDirectoryName(ap), "openae5-atomic-*tmp*").Length == 0, "atomic write: no temp files left behind");
    } finally { try { File.Delete(ap); } catch (Exception) { } }

    // --- CleanName: invalid chars become '-', so distinct names stay distinct ---
    Ok(Profiles.CleanName("My Profile!") == "My Profile-" && Profiles.CleanName("My Profile!") != Profiles.CleanName("My Profile"), "CleanName: 'My Profile!' does not collide with 'My Profile'");
    Ok(Profiles.CleanName("a/b\\c") == "a-b-c", "CleanName: separators replaced, not dropped");
    Ok(Profiles.CleanName("  spaced  ") == "spaced" && Profiles.CleanName("...") == "", "CleanName: trims, dots-only becomes empty");
    Ok(Profiles.CleanName("con") == "con_" && Profiles.CleanName("NUL") == "NUL_" && Profiles.CleanName("com1") == "com1_" && Profiles.CleanName("LPT9.x") == "LPT9.x_", "CleanName: Windows device names get an underscore");
    Ok(Profiles.CleanName("console") == "console" && Profiles.CleanName("com10") == "com10" && Profiles.CleanName("com0") == "com0" && Profiles.CleanName("Gaming") == "Gaming", "CleanName: ordinary names that merely start like a device name are untouched");

    // --- ReadVerified caches ranges: one lookup per distinct (feature, id), not per line ---
    int[] rangeCalls = new int[1];
    Profiles.RangeFn counting = delegate(uint f, uint id, out uint min, out uint max) { rangeCalls[0]++; return Range(f, id, out min, out max); };
    string cp = TmpFile(new[] { L(Feature.Cmss3d, 1, ParamType.Float, F(0.5f)), L(Feature.Cmss3d, 1, ParamType.Float, F(0.6f)), L(Feature.SmartVolume, 2, ParamType.Dword, 1) });
    try {
      var verified = Profiles.ReadVerified(cp, counting);
      Ok(verified.Count == 3 && rangeCalls[0] == 2, "range cache: 3 lines, 2 distinct params, " + rangeCalls[0] + " range lookups (expected 2)");
    } catch (Exception ex) { Ok(false, "range cache: threw " + ex); }
    finally { File.Delete(cp); }

    // --- Save (fake card): writes one line per stored parameter, refuses Direct Mode / unreadable cards ---
    string saveName = "P2Test" + Guid.NewGuid().ToString("N").Substring(0, 8);
    string saveDir = Path.Combine(Path.GetTempPath(), "openae5-save-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(saveDir);
    Func<uint, uint, uint> fakeCard = delegate(uint f, uint id) { return 0; }; // every value 0: valid for every type
    try {
      Profiles.Save(saveName, fakeCard, false, saveDir);
      string[] savedLines = File.ReadAllLines(Path.Combine(saveDir, saveName + ".txt"));
      Ok(savedLines.Length == 56 && savedLines[0].StartsWith("# OpenAE5 profile"), "Save: header + 55 parameter lines (got " + savedLines.Length + ")");
      Ok(savedLines[1] == L(Feature.GraphicEq, 0, ParamType.Bool, 0), "Save: first line is EQ enable from the fake card");
    } catch (Exception ex) { Ok(false, "Save round-trip threw " + ex); }
    try { Profiles.Save(saveName, fakeCard, true, saveDir); Ok(false, "Save in Direct Mode should throw"); }
    catch (InvalidOperationException) { Ok(true, "Save in Direct Mode refused"); }
    Func<uint, uint, uint> brokenCard = delegate(uint f, uint id) { throw new Exception("card busy"); };
    try { Profiles.Save(saveName, brokenCard, false, saveDir); Ok(false, "Save with unreadable card should throw"); }
    catch (InvalidOperationException) { Ok(true, "Save with unreadable card refused, nothing written"); }
    Ok(Directory.GetFiles(saveDir).Length == 1, "Save: refused saves leave no extra file behind");
    // X-Bass refused by the card (speakers): the profile is saved without those lines instead of failing
    Func<uint, uint, uint> speakersCard = delegate(uint f, uint id) { if (f == Feature.XBass) throw new UnauthorizedAccessException("Access is denied."); return 0; };
    try {
      Profiles.Save(saveName, speakersCard, false, saveDir);
      string[] spk = File.ReadAllLines(Path.Combine(saveDir, saveName + ".txt"));
      Ok(spk.Length == 53, "Save on speakers: X-Bass lines (3) are left out, got " + spk.Length + " lines");
    } catch (Exception ex) { Ok(false, "Save on speakers threw " + ex); }
    Func<uint, uint, uint> otherDenied = delegate(uint f, uint id) { if (f == Feature.GraphicEq) throw new UnauthorizedAccessException("Access is denied."); return 0; };
    try { Profiles.Save(saveName, otherDenied, false, saveDir); Ok(false, "denied EQ read must still fail the save"); }
    catch (InvalidOperationException) { Ok(true, "Save: a denied read of anything but X-Bass still refuses the save"); }
    try { Directory.Delete(saveDir, true); } catch (Exception) { }

    // --- per-output equalizer: the card keeps one EQ per output, so profiles tag EQ lines with the output ---
    Accept("EQ line tagged o1 (speakers)", L(Feature.GraphicEq, 3, ParamType.Float, F(1f)) + " o1");
    Accept("EQ line tagged o0 (headphones)", L(Feature.GraphicEq, 0, ParamType.Bool, 1) + " o0");
    Ok(Check(L(Feature.GraphicEq, 3, ParamType.Float, F(1f)) + " o1").Output == 1, "tag o1 -> Output 1");
    Ok(Check(L(Feature.GraphicEq, 3, ParamType.Float, F(1f)) + " o0").Output == 0, "tag o0 -> Output 0");
    Ok(Check(L(Feature.GraphicEq, 3, ParamType.Float, F(1f))).Output == -1, "no tag -> Output -1 (profiles from before 1.0.1)");
    Reject("unknown output tag", L(Feature.GraphicEq, 3, ParamType.Float, F(1f)) + " o2");
    Reject("tag without o", L(Feature.GraphicEq, 3, ParamType.Float, F(1f)) + " 1");
    Reject("output tag on a non-EQ line", L(Feature.Cmss3d, 1, ParamType.Float, F(0.5f)) + " o1");
    Reject("six tokens", L(Feature.GraphicEq, 3, ParamType.Float, F(1f)) + " o1 o1");

    string eqName = "EqTest" + Guid.NewGuid().ToString("N").Substring(0, 8);
    string eqDir = Path.Combine(Path.GetTempPath(), "openae5-eq-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(eqDir);
    string eqFile = Path.Combine(eqDir, eqName + ".txt");
    Func<uint, uint, uint> eqCard = delegate(uint f, uint id) { return 0; };
    Profiles.RangeFn wide = delegate(uint f, uint id, out uint min, out uint max) { min = F(-1000f); max = F(1000f); return true; };
    Func<string, string, int> countEnds = delegate(string file, string tag) {
      int n2 = 0; foreach (string ln in File.ReadAllLines(file)) if (ln.StartsWith("10000010 ") && ln.EndsWith(" " + tag)) n2++; return n2; };
    try {
      Profiles.Save(eqName, eqCard, false, eqDir, 1);
      Ok(countEnds(eqFile, "o1") == 12 && countEnds(eqFile, "o0") == 0 && File.ReadAllLines(eqFile).Length == 56, "Save on speakers: 12 EQ lines tagged o1, nothing else tagged");
      Profiles.Save(eqName, eqCard, false, eqDir, 0);
      Ok(countEnds(eqFile, "o0") == 12 && countEnds(eqFile, "o1") == 12 && File.ReadAllLines(eqFile).Length == 68, "Save on headphones keeps the speakers EQ already in the file");
      Profiles.Save(eqName, eqCard, false, eqDir, 1);
      Ok(countEnds(eqFile, "o0") == 12 && countEnds(eqFile, "o1") == 12 && File.ReadAllLines(eqFile).Length == 68, "Saving again on speakers replaces, not duplicates, its EQ");
      var all2 = Profiles.ReadVerified(eqFile, wide);
      Ok(all2.Count == 67, "file with both EQs passes verification (" + all2.Count + " lines)");
      Msg nt;
      var forSpk = Profiles.FilterForOutput(all2, 1, out nt);
      Ok(forSpk.Count == 55 && nt == null, "load on speakers: 12 speakers EQ + 43 others, headphones EQ dropped (" + forSpk.Count + ")");
      var forHp = Profiles.FilterForOutput(all2, 0, out nt);
      Ok(forHp.Count == 55 && nt == null, "load on headphones: same count, from the o0 lines (" + forHp.Count + ")");
    } catch (Exception ex) { Ok(false, "per-output save/load threw " + ex); }
    try {
      // a profile saved on headphones only: loading it on speakers leaves the EQ alone and says so
      File.Delete(eqFile);
      Profiles.Save(eqName, eqCard, false, eqDir, 0);
      Msg nt2;
      var onlyHp = Profiles.FilterForOutput(Profiles.ReadVerified(eqFile, wide), 1, out nt2);
      Ok(onlyHp.Count == 43 && nt2 != null && nt2.English.Contains("Speakers"), "headphones-only profile on speakers: no EQ applied, note given (" + onlyHp.Count + ", '" + (nt2 == null ? "" : nt2.English) + "')");
      // old untagged profile: EQ applies on either output, no note
      File.Delete(eqFile);
      Profiles.Save(eqName, eqCard, false, eqDir);
      var legacy = Profiles.ReadVerified(eqFile, wide);
      Msg nt3;
      Ok(Profiles.FilterForOutput(legacy, 1, out nt3).Count == 55 && nt3 == null && Profiles.FilterForOutput(legacy, 0, out nt3).Count == 55, "untagged (old) profile applies its EQ on both outputs");
      // OtherOutputEqLines ignores comments, junk and other features
      var other = Profiles.OtherOutputEqLines(new[] { "# c", "junk", L(Feature.Cmss3d, 1, ParamType.Float, 0) + " o0", L(Feature.GraphicEq, 2, ParamType.Float, 5) + " o0", L(Feature.GraphicEq, 2, ParamType.Float, 6) + " o1" }, 1);
      Ok(other.Count == 1 && other[0] == L(Feature.GraphicEq, 2, ParamType.Float, 5) + " o0", "OtherOutputEqLines keeps only EQ lines of the other output");
    } catch (Exception ex) { Ok(false, "per-output edge cases threw " + ex); }
    try { Directory.Delete(eqDir, true); } catch (Exception) { }

    // --- OrderForLoad: Smart Volume mode before Strength, Strength dropped outside Normal ---
    // In the order Save() writes it: Strength before the mode, which sits at the end of the effects.
    var svNormal = new List<Profiles.Checked> { Ck(Feature.Cmss3d, FxParam.Enable, ParamType.Bool, 1), Ck(Feature.SmartVolume, FxParam.Enable, ParamType.Bool, 1), Ck(Feature.SmartVolume, FxParam.Strength, ParamType.Float, F(0.8f)), Ck(Feature.DialogPlus, FxParam.Strength, ParamType.Float, F(0.3f)), Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 0) };
    var ordered = Profiles.OrderForLoad(svNormal);
    Ok(ordered.Count == 5 && IsMode(ordered[0]) && ordered[0].Raw == 0 && HasSvStrength(ordered) && ordered[1].Item.Feature == Feature.Cmss3d && ordered[4].Item.Feature == Feature.DialogPlus, "OrderForLoad Normal: mode first, Strength kept, rest in file order");
    var svLoud = new List<Profiles.Checked>(svNormal); svLoud[4] = Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 1);
    ordered = Profiles.OrderForLoad(svLoud);
    Ok(ordered.Count == 4 && IsMode(ordered[0]) && ordered[0].Raw == 1 && !HasSvStrength(ordered) && ordered[3].Item.Feature == Feature.DialogPlus, "OrderForLoad Loud: mode first, Strength dropped");
    var svNight = new List<Profiles.Checked>(svNormal); svNight[4] = Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 2);
    ordered = Profiles.OrderForLoad(svNight);
    Ok(ordered.Count == 4 && IsMode(ordered[0]) && ordered[0].Raw == 2 && !HasSvStrength(ordered), "OrderForLoad Night: mode first, Strength dropped");
    var svNoMode = new List<Profiles.Checked>(svNormal); svNoMode.RemoveAt(4);
    ordered = Profiles.OrderForLoad(svNoMode);
    Ok(ordered.Count == 4 && HasSvStrength(ordered) && ordered[2].Item.Feature == Feature.SmartVolume && ordered[2].Item.Id == FxParam.Strength, "OrderForLoad no mode line: order and Strength unchanged");
    // Duplicate mode lines: the last one decides, as it would in the apply loop.
    var svDup = new List<Profiles.Checked> { Ck(Feature.SmartVolume, FxParam.Strength, ParamType.Float, F(0.8f)), Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 1), Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 0) };
    Ok(HasSvStrength(Profiles.OrderForLoad(svDup)), "OrderForLoad duplicate modes Loud then Normal: Strength kept");
    svDup[1] = Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 0); svDup[2] = Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 1);
    Ok(!HasSvStrength(Profiles.OrderForLoad(svDup)), "OrderForLoad duplicate modes Normal then Loud: Strength dropped");
    // Mic Smart Volume has its own strength and no mode: a Loud Smart Volume must not drop it.
    var svMic = new List<Profiles.Checked> { Ck(Feature.MicSmartVolume, MicParam.Strength, ParamType.Float, F(0.5f)), Ck(Feature.SmartVolume, FxParam.Strength, ParamType.Float, F(0.8f)), Ck(Feature.SmartVolume, FxParam.SmartVolMode, ParamType.Dword, 1) };
    ordered = Profiles.OrderForLoad(svMic);
    Ok(ordered.Count == 2 && IsMode(ordered[0]) && ordered[1].Item.Feature == Feature.MicSmartVolume && ordered[1].Item.Id == MicParam.Strength, "OrderForLoad Loud: mic Smart Volume Strength kept, only the Smart Volume one dropped");

    // --- Card.IsDenied: COM E_ACCESSDENIED, including wrapped in a plain Exception ---
    Ok(Card.IsDenied(new COMException("Access is denied.", unchecked((int)0x80070005))), "IsDenied: direct E_ACCESSDENIED");
    Ok(Card.IsDenied(new Exception("wrapped", new COMException("Access is denied.", unchecked((int)0x80070005)))), "IsDenied: denied wrapped as inner exception");
    Ok(Card.IsDenied(new UnauthorizedAccessException("Access is denied. (Exception from HRESULT: 0x80070005 (E_ACCESSDENIED))")), "IsDenied: the runtime maps E_ACCESSDENIED to UnauthorizedAccessException");
    Ok(Card.IsDenied(new Exception("wrapped", new UnauthorizedAccessException("denied"))), "IsDenied: UnauthorizedAccessException wrapped as inner exception");
    Ok(!Card.IsDenied(new COMException("fail", unchecked((int)0x80004005))) && !Card.IsDenied(new Exception("plain")), "IsDenied: other errors are not denied");

    // --- HdaFile.Parse: synthetic OCTET STRING with 2 firmware records ---
    string hp = Path.Combine(Path.GetTempPath(), "openae5-hda-" + Guid.NewGuid().ToString("N") + ".hda");
    try {
      List<byte> bytes = new List<byte>(); bytes.Add(0x04); bytes.Add(72); // OCTET STRING, 4 + 20 + 2*24 bytes
      bytes.AddRange(new byte[4]); for (int i = 0; i < 20; i++) bytes.Add(0xAA);
      bytes.AddRange(new byte[] { 0x00, 0x10, 0x00, 0x00 }); for (int i = 0; i < 20; i++) bytes.Add(0x11);
      bytes.AddRange(new byte[] { 0x00, 0x20, 0x00, 0x00 }); for (int i = 0; i < 20; i++) bytes.Add(0x22);
      File.WriteAllBytes(hp, bytes.ToArray());
      HdaFile hf = HdaFile.Parse(hp);
      Ok(hf.RecordCount == 2 && hf.MinAddress == 0x100000u && hf.MaxAddress == 0x200000u && hf.PayloadOffset == 0 && hf.Header20.Length == 40,
         "HdaFile.Parse: 2 records, addresses and header decoded");
    } catch (Exception ex) { Ok(false, "HdaFile.Parse threw " + ex); }
    finally { try { File.Delete(hp); } catch (Exception) { } }
    // --- automatic profiles: rule file ---
    Ok(AutoRules.ProcessName("\"C:\\Games\\Game.EXE\"") == "Game" && AutoRules.ProcessName(" game ") == "game" && AutoRules.ProcessName(null) == "", "ProcessName strips path, quotes and .exe");
    var rules = AutoRules.Parse(new[] { "speakers=Loud", "headphones=", "app=game.exe|Shooter", "app=GAME|Racing", "app=broken", "junk" });
    Ok(rules.Speakers == "Loud" && rules.Headphones == null && rules.Apps.Count == 1 && rules.Apps[0].Value == "Racing", "rules: parsed, later rule for a program wins");
    var again = AutoRules.Parse(rules.ToLines());
    Ok(again.Speakers == "Loud" && again.Apps.Count == 1 && again.Apps[0].Key == "GAME", "rules: written and read back");

    // --- automatic profiles: decisions ---
    var running = new List<string>();
    Predicate<string> isRunning = delegate(string program) { return running.Contains(program); };
    var plan = AutoRules.Parse(new[] { "speakers=Spk", "headphones=Hp", "app=game|G", "app=chat|C" });
    var planner = new AutoPlanner();
    var act = planner.Step(plan, 1, isRunning, false);
    Ok(act.Kind == AutoKind.ApplyOutput && act.Profile == "Spk", "first look: output profile applied");
    Ok(planner.Step(plan, 1, isRunning, false).Kind == AutoKind.None, "nothing changed: nothing done");
    act = planner.Step(plan, 0, isRunning, false);
    Ok(act.Kind == AutoKind.ApplyOutput && act.Profile == "Hp", "output switched: its profile applied");
    running.Add("chat");
    act = planner.Step(plan, 0, isRunning, false);
    Ok(act.Kind == AutoKind.EnterApp && act.Profile == "C", "program started: its profile applied");
    running.Add("game");
    Ok(planner.Step(plan, 0, isRunning, false).Kind == AutoKind.None, "a second program does not take over");
    act = planner.Step(plan, 1, isRunning, false);
    Ok(act.Kind == AutoKind.ReapplyApp && act.Profile == "C", "output switched while a program rules: its profile again");
    running.Remove("chat");
    act = planner.Step(plan, 1, isRunning, false);
    Ok(act.Kind == AutoKind.SwitchApp && act.Profile == "G", "first program closed: the other takes over");
    running.Clear();
    act = planner.Step(plan, 1, isRunning, false);
    Ok(act.Kind == AutoKind.LeaveApp && act.Program == "game" && planner.ActiveProgram == null, "last program closed: leave");
    Ok(new AutoPlanner().Step(plan, 1, isRunning, true).Kind == AutoKind.None, "the startup profile wins over the output rule at launch");

    // --- hotkeys ---
    var f10 = new Hotkey(Hotkey.Control | Hotkey.Alt, System.Windows.Forms.Keys.F10);
    Ok(f10.ToString() == "Ctrl+Alt+F10" && Hotkey.Parse("Ctrl+Alt+F10", new Hotkey()).Equals(f10), "hotkey text round trip");
    Ok(Hotkey.Parse("Ctrl+5", new Hotkey()).Key == System.Windows.Forms.Keys.D5, "hotkey with a digit");
    Ok(Hotkey.Parse("None", f10).IsNone, "hotkey can be removed");
    Ok(Hotkey.Parse("A", f10).Equals(f10) && Hotkey.Parse("Shift+A", f10).Equals(f10), "a key without Ctrl, Alt or Win is refused");
    Ok(Hotkey.Parse("Ctrl+Nonsense", f10).Equals(f10) && Hotkey.Parse("Ctrl+123", f10).Equals(f10) && Hotkey.Parse(null, f10).Equals(f10), "unreadable hotkey text falls back");

    // --- equalizer presets stay inside the card's range and cannot clip ---
    bool presetsOk = true;
    foreach (EqPreset preset in EqPreset.All)
    {
      presetsOk &= preset.Bands.Length == 10 && preset.Preamp >= -12f;
      foreach (float b in preset.Bands) presetsOk &= b >= -12f && b <= 12f && b + preset.Preamp <= 0f;
    }
    Ok(presetsOk && Tr.En(EqPreset.All[0].Name) == "Flat" && EqPreset.All[0].Preamp == 0f, "presets: 10 bands, within 12 dB, preamp covers the largest boost");

    // --- detected hardware ---
    Ok(Hardware.Subsystem(@"VEN_1102&DEV_0011&SUBSYS_01911102&REV_01") == "0191" && Hardware.Subsystem("FUNC_01&VEN_1102&DEV_0011&SUBSYS_11020051") == "0051", "subsystem read from PCI and HD Audio ids");
    Ok(Hardware.Subsystem("VEN_1102&DEV_0011") == "" && Hardware.Subsystem("SUBSYS_zzzz1102") == "" && Hardware.Subsystem(null) == "", "no subsystem in a short or odd id");
    Ok(Hardware.ProductName("0051") == "Sound BlasterX AE-5" && Hardware.ProductName("0191") == "Sound BlasterX AE-5 Plus" && Hardware.ProductName("9999") == null, "AE-5 and AE-5 Plus told apart");

    // --- finding the card's speaker output ---
    // the strings of a real AE-7 dump from a Polish Windows
    var ae7 = new[] { "Głośniki", "Sound Blaster AE-7", "oem153.inf", "SoundCore3D.NTAMD64", "HDAUDIO" };
    Ok(Card.ModelOf(ae7) == "AE-7" && Card.ModelOf(new[] { "Sound BlasterX AE-5 Plus" }) == "AE-5", "card found by model name");
    Ok(Card.ModelOf(new[] { "Speakers", "Realtek Audio", "{1}.ROOT\\X\\{0000AE-9000}" }) == null, "another device, or a model name inside a GUID or path, does not count");
    Ok(Card.PickSpeakers(new[] { 8, 1 }) == 1 && Card.PickSpeakers(new[] { 3, 1 }) == 1, "the speakers form factor wins");
    Ok(Card.PickSpeakers(new[] { -1 }) == 0 && Card.PickSpeakers(new[] { 8, 2 }) == 1, "else the only output that is not digital");
    Ok(Card.PickSpeakers(new int[0]) == -1 && Card.PickSpeakers(new[] { 8 }) == -1 && Card.PickSpeakers(new[] { 2, 3 }) == -1, "S/PDIF alone or two unclear outputs: no guess");

    // --- Direct Mode and endpoint detection ---
    Ok(!Card.IsDirectConfig(Card.HeadphoneConfig) && !Card.IsDirectConfig(Card.MultichannelConfig), "normal layouts are not Direct Mode");
    Ok(Card.IsDirectConfig(Card.DirectHeadphoneConfig) && Card.IsDirectConfig(Card.DirectStereoConfig), "Direct layouts are Direct Mode");
    var kept = Card.ParseDirectSavedState(new[] { "master=0" });
    Ok(kept.HasMaster && !kept.Master && kept.Problems.Count == 0, "the effects master is remembered");
    int pick;
    Ok(Card.Classify(new[] { 8, 1 }, new[] { 1, 1 }, out pick) == Card.CardStatus.Speakers && pick == 1, "speakers active");
    Ok(Card.Classify(new[] { 8, 1 }, new[] { 1, 0x10000001 }, out pick) == Card.CardStatus.DigitalOnly && pick == 0, "only S/PDIF active");
    Ok(Card.Classify(new[] { 1 }, new[] { 0x10000001 }, out pick) == Card.CardStatus.SpeakersDisabled && pick == -1, "speakers disabled");
    Ok(Card.Classify(new int[0], new int[0], out pick) == Card.CardStatus.NotFound, "no card");

    // --- outputs that change while the app runs ---
    var st = new EndpointState("spdif", Card.CardStatus.DigitalOnly);
    Ok(!st.Update("spdif", Card.CardStatus.DigitalOnly), "nothing changed: stay");
    Ok(!st.Update("spk", Card.CardStatus.Speakers) && st.Update("spk", Card.CardStatus.Speakers), "speakers enabled: move on the second look");
    Ok(!st.Update("spk", Card.CardStatus.Speakers), "and only once");
    Ok(!st.Update("spdif", Card.CardStatus.DigitalOnly) && !st.Update("spk", Card.CardStatus.Speakers), "a change that does not last is ignored");
    Ok(!st.Update(null, Card.CardStatus.SpeakersDisabled) && !st.Update(null, Card.CardStatus.SpeakersDisabled) && st.Lost, "no output: keep the connection");
    Ok(!st.Update("spk", Card.CardStatus.Speakers) && st.Update("spk", Card.CardStatus.Speakers) && !st.Lost, "the same output is opened again after a loss");

    // --- redacted dumps ---
    string red = Diagnostics.Redact("PCI\\VEN_1102&DEV_0011&SUBSYS_00811102\nHDAUDIO\\FUNC_01&VEN_1102&SUBSYS_11020081\\4&abc&0&0001\nUSB\\VID_041E&PID_0001");
    Ok(red == "PCI\\VEN_1102&DEV_0011&SUBSYS_00811102\nHDAUDIO\\FUNC_01&VEN_1102&SUBSYS_11020081\\<redacted>\nUSB\\VID_041E&PID_0001", "redaction keeps the card's ids and hides only instance serials: " + red);

    // a variable-size value as in the AE-7 dump: the id is in the bytes and, cut off, in the text
    string val = Diagnostics.Redact("  [0] size=177 hex=41 00 00 00 7b 00 30 00 2e 00 30 00 2e 00 31 00 ... text=u\"mic1\" | u\"{0.0.1.00000000}.{f922e47a-58e2\nnext line");
    Ok(val == "  [0] size=177 hex=41 00 00 00 <endpoint id redacted> text=u\"mic1\" | u\"<endpoint id redacted>\"\nnext line", "redaction removes endpoint ids inside card values: " + val);

    // --- language files ---
    var problems = new List<string>();
    var parsed = LangFile.Parse("\uFEFF# c\r\nlanguage.name = X\r\na.b = one\\ntwo \r\na.c = %APPDATA%\\\\x\r\n", problems);
    Ok(problems.Count == 0 && parsed.Count == 3 && parsed["a.b"] == "one\ntwo" && parsed["a.c"] == "%APPDATA%\\x", "language file: BOM, comments, CRLF and the two escapes");
    LangFile.Parse("no equals\nBad Key = x\na.b = 1\na.b = 2\na.c =", problems);
    Ok(problems.Count == 4, "language file: bad lines reported (" + problems.Count + ")");
    var reference = new Dictionary<string, string> { { "a.one", "Hello {0}" }, { "a.two", "Path {GUID}" } };
    Ok(LangFile.Fault("a.one", "Hallo {0}", reference) == null && LangFile.Fault("a.two", "Pfad {GUID}", reference) == null, "translation with the right placeholders is accepted");
    Ok(LangFile.Fault("a.one", "Hallo", reference) != null && LangFile.Fault("a.one", "Hallo {1}", reference) != null
       && LangFile.Fault("a.one", "Hallo {0} {", reference) != null && LangFile.Fault("a.nope", "x", reference) != null, "missing, wrong or stray placeholders and unknown keys are refused");
    Ok(LangFile.IsCode("de") && LangFile.IsCode("pt-BR") && !LangFile.IsCode("german") && !LangFile.IsCode("de copy"), "language codes");

    var de = Tr.Available.Find(delegate(Language l) { return l.Code == "de"; });
    var en = Tr.Available[0];
    Ok(en.Code == "en" && de != null && de.Name == "Deutsch", "built-in languages: English first, German by its own name");
    var untranslated = new List<string>(); foreach (var key in en.Texts.Keys) if (!de.Texts.ContainsKey(key)) untranslated.Add(key);
    Ok(de.Texts.Count > 0 && untranslated.Count < en.Texts.Count, "German is loaded (" + untranslated.Count + " text(s) fall back to English)");
    Tr.Use("", "de-AT");
    Msg line = Tr.M("msg.profile_loaded", "A") + Tr.M("msg.values_failed", 2, "x");
    Ok(Tr.CurrentCode == "de" && line.Text.StartsWith("Profil") && line.Text.Contains("geladen") && line.English.StartsWith("Profile \"A\" loaded"), "follows Windows; the log stays English");
    Ok(Tr.ToEnglish(Tr.T("common.headphones")) == "Headphones" && Tr.ToEnglish(line.Text) == line.English, "translated labels map back to English for the log");
    Msg nested = Tr.M("msg.failed", Tr.M("task.load"), Tr.Reason(new ProfileInvalidException(Tr.M("error.empty"))));
    Ok(nested.English == "Load failed: Profile is empty." && nested.Text == "Laden fehlgeschlagen: Das Profil ist leer.", "errors: translated on screen, English in the log: " + nested.Text);
    Tr.Use("en", "de-DE");
    Ok(Tr.CurrentCode == "en" && Tr.T("common.load") == "Load", "an explicit choice wins over Windows");
    Tr.Use("", "fr-FR");
    Ok(Tr.CurrentCode == "en", "a Windows language without a translation shows English");
    Tr.Add("xx", "language.name = Test\ncommon.load = L\nmsg.saved = no placeholder\nnot.a.key = y");
    var xx = Tr.Available.Find(delegate(Language l) { return l.Code == "xx"; });
    Ok(xx != null && xx.Texts.Count == 2, "a translation added at run time keeps only its usable lines");
    Tr.Use("xx", "en-US");
    Ok(Tr.T("common.load") == "L" && Tr.T("common.delete") == "Delete", "missing texts fall back to English");
    Tr.Use("en", "en-US");

    // --- speaker calibration ---
    Ok(Calibration.DelayOf(20) == 0f && Calibration.DelayOf(3) == Calibration.MaxDelay, "2.0 m is no delay, 0.3 m the largest");
    foreach (var pair in new[] { new[] { 26, 11 }, new[] { 21, 13 }, new[] { 15, 15 }, new[] { 12, 16 }, new[] { 3, 19 }, new[] { 29, 10 } })
      Ok(Calibration.DecimetresOf(pair[0] / 10000f) == pair[1], "delay from a real dump reads as " + pair[1] + " dm");
    for (int d = 3; d <= 20; d++) Ok(Calibration.DecimetresOf(Calibration.DelayOf(d)) == d, "distance round trip " + d);
    Ok(Val(L(Feature.SpeakerCalibrator, 1, ParamType.Float, F(99f))) == 20f, "level clamped to +20 dB");
    Ok(Val(L(Feature.SpeakerCalibrator, 17, ParamType.Float, F(0.015f))) == Calibration.MaxDelay, "delay clamped to 0.3 m");
    Reject("side speaker not stored", L(Feature.SpeakerCalibrator, 7, ParamType.Float, F(0f)));

    foreach (uint m in new uint[] { 3, 11, 51, 59, 63 }) Ok(Calibration.MaskFor(m) == m, "layout from a real dump: " + m);
    Ok(Calibration.SpeakerConfigFor(3) == 0x3003 && Calibration.SizeConfigFor(3) == 3 && Calibration.SpeakerConfigFor(0x33) == 0x3F03F && Calibration.SizeConfigFor(0x33) == 63, "values Command writes");
    Ok(Calibration.MaskFor(0) == 0x3F, "unknown: all speakers");
    Ok(Calibration.HasSubwoofer(11) && Calibration.HasSubwoofer(59) && !Calibration.HasSubwoofer(3) && !Calibration.HasSubwoofer(51), "which layouts have a subwoofer");
    Ok(Val(L(Feature.BassManagement, 1, ParamType.Float, F(5000f))) == 1000f, "crossover clamped");

    Ok(Calibration.XBassAvailable(true, 3) && Calibration.XBassAvailable(false, 63), "X-Bass: stereo speakers and headphones");
    foreach (uint m in new uint[] { 0, 11, 51, 59, 63 }) Ok(!Calibration.XBassAvailable(true, m), "X-Bass off on speaker layout " + m);

    // --- reset card ---
    var rs = new FakeReset();
    Ok(CardReset.Run(rs) == ResetResult.Done, "reset succeeds");
    Ok(rs.Trace == "-CtxSvc32 -CTAudSvcService -Audiosrv -Dependent -AudioEndpointBuilder restart +AudioEndpointBuilder +Dependent +Audiosrv +CTAudSvcService +CtxSvc32", "reset order: " + rs.Trace);
    rs = new FakeReset { Code = 3010 };
    Ok(CardReset.Run(rs) == ResetResult.RebootRequired && rs.Trace.EndsWith("+CtxSvc32"), "reboot required, services back");
    rs = new FakeReset { FailStop = "Audiosrv" };
    Ok(CardReset.Run(rs) == ResetResult.StopFailed && rs.Trace == "-CtxSvc32 -CTAudSvcService -Audiosrv +Audiosrv +CTAudSvcService +CtxSvc32", "stop failure leaves the card alone: " + rs.Trace);
    rs = new FakeReset { FailStart = "AudioEndpointBuilder" };
    Ok(CardReset.Run(rs) == ResetResult.StartFailed && rs.Trace.EndsWith("+CtxSvc32"), "one failed start does not stop the others");
    rs = new FakeReset { Device = null };
    Ok(CardReset.Run(rs) == ResetResult.NoDevice && rs.Trace == "", "no card: nothing is stopped");
    rs = new FakeReset { Missing = "CtxSvc32" };
    Ok(CardReset.Run(rs) == ResetResult.Done && !rs.Trace.Contains("CtxSvc32"), "a service that is not there is skipped");

    Console.WriteLine("passed " + pass + ", failed " + fail);
    Environment.Exit(fail == 0 ? 0 : 1);
  }
}

class FakeReset : IResetSystem {
  public string Device = "PCI\\X", Missing, FailStop, FailStart, Trace = "";
  public int Code;
  void Note(string s) { Trace += (Trace.Length > 0 ? " " : "") + s; }
  public string FindDevice() { return Device; }
  public bool IsActive(string s) { return s != Missing; }
  public IList<string> ActiveDependents(string s) { return s == "AudioEndpointBuilder" ? new[] { "Audiosrv", "Dependent" } : new string[0]; }
  public void Stop(string s) { Note("-" + s); if (s == FailStop) throw new Exception(); }
  public void Start(string s) { Note("+" + s); if (s == FailStart) throw new Exception(); }
  public int RestartDevice(string id) { Note("restart"); return Code; }
}
