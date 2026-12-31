// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Build step: checks the language files against the source and against English, then lists them for the compiler.
//   LangCheck <lang folder> <source folder> <response file>
// Errors stop the build. A missing translation is only a warning, because the app shows the English text for it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenAE5
{
    static class LangCheck
    {
        static int errors, warnings;

        static void Error(string file, string what) { errors++; Console.WriteLine(file + ": error: " + what); }
        static void Warn(string file, string what) { warnings++; Console.WriteLine(file + ": warning: " + what); }

        static Dictionary<string, string> Read(string path)
        {
            string name = Path.GetFileName(path);
            List<string> problems = new List<string>();
            Dictionary<string, string> texts = new Dictionary<string, string>();
            try { texts = LangFile.Parse(File.ReadAllText(path, new UTF8Encoding(false, true)), problems); }
            catch (DecoderFallbackException) { problems.Add("the file is not saved as UTF-8"); }
            foreach (string p in problems) Error(name, p);
            if (problems.Count == 0 && !texts.ContainsKey(LangFile.NameKey)) Error(name, "'" + LangFile.NameKey + "' is missing (the name shown in the language list)");
            return texts;
        }

        // Every key the code asks for: L.T("..."), L.F("...", L.M("...", L.K("..."), L.En("...") and new Msg("...").
        static Dictionary<string, string> Used(string sourceDir)
        {
            Regex call = new Regex("\\b(?:L\\.(?:T|F|M|K|En)|new Msg)\\(\\s*\"([^\"]+)\"");
            Dictionary<string, string> used = new Dictionary<string, string>();
            foreach (string file in Directory.GetFiles(sourceDir, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "Lang.cs") continue;
                foreach (Match m in call.Matches(File.ReadAllText(file))) used[m.Groups[1].Value] = Path.GetFileName(file);
            }
            return used;
        }

        static int Main(string[] args)
        {
            if (args.Length != 3) { Console.WriteLine("usage: LangCheck <lang folder> <source folder> <response file>"); return 2; }
            string reference = Path.Combine(args[0], LangFile.Reference + ".lang");
            if (!File.Exists(reference)) { Console.WriteLine("error: " + reference + " is missing"); return 1; }
            Dictionary<string, string> english = Read(reference);

            Dictionary<string, string> used = Used(args[1]);
            foreach (KeyValuePair<string, string> kv in used)
                if (!english.ContainsKey(kv.Key)) Error(kv.Value, "uses '" + kv.Key + "', which is not in en.lang");
            foreach (string key in english.Keys)
                if (key != LangFile.NameKey && !used.ContainsKey(key)) Warn("en.lang", "'" + key + "' is not used by the code");

            string[] files = Directory.GetFiles(args[0], "*.lang");
            Array.Sort(files, StringComparer.Ordinal);
            StringBuilder resources = new StringBuilder();
            List<string> names = new List<string>();
            foreach (string file in files)
            {
                string name = Path.GetFileName(file), code = Path.GetFileNameWithoutExtension(file);
                if (!LangFile.IsCode(code)) { Error(name, "name the file after its language code, such as de.lang or pt-BR.lang"); continue; }
                resources.AppendLine("/resource:\"" + file + "\",lang." + code + ".lang");
                names.Add(code);
                if (code == LangFile.Reference) continue;
                Dictionary<string, string> texts = Read(file);
                foreach (KeyValuePair<string, string> kv in texts)
                {
                    string fault = LangFile.Fault(kv.Key, kv.Value, english);
                    if (fault != null) Error(name, fault);
                }
                List<string> missing = new List<string>();
                foreach (string key in english.Keys) if (!texts.ContainsKey(key)) missing.Add(key);
                if (missing.Count > 0) Warn(name, missing.Count + " text(s) not translated, English is shown: " + string.Join(", ", missing.ToArray()));
            }

            if (errors > 0) { Console.WriteLine("Language check failed: " + errors + " error(s)."); return 1; }
            File.WriteAllText(args[2], resources.ToString());
            Console.WriteLine("Language check passed: " + string.Join(", ", names.ToArray()) + " (" + warnings + " warning(s)).");
            return 0;
        }
    }
}
