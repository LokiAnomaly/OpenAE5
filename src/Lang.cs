// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Interface text. No wording lives in the source: the code names a key, and the text comes from lang\<code>.lang.
// build.cmd embeds every one of those files in the exe (after tools\LangCheck.cs has checked them), and a "lang"
// folder next to the exe can add or override translations without rebuilding. English is the fallback.
// The log is always English, so that a bug report can be read by whoever receives it: see Msg.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenAE5
{
    // Reading and checking language files. Shared with tools\LangCheck.cs, so the build and the app agree on the format.
    static class LangFile
    {
        public const string Reference = "en";
        public const string NameKey = "language.name";

        static readonly Regex Code = new Regex("^[a-z]{2,3}(-[A-Za-z0-9]{2,8})?$");
        static readonly Regex Key = new Regex("^[a-z0-9_]+(\\.[a-z0-9_]+)+$");
        static readonly Regex Hole = new Regex("\\{(\\d+)\\}");

        public static bool IsCode(string code) { return Code.IsMatch(code); }

        // "key = text" per line, '#' starts a comment line, \n and \\ are the only escapes.
        public static Dictionary<string, string> Parse(string content, List<string> problems)
        {
            Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] lines = content.TrimStart('\uFEFF').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string where = "line " + (i + 1) + ": ";
                int eq = line.IndexOf('=');
                if (eq < 0) { problems.Add(where + "no '=' in this line"); continue; }
                string key = line.Substring(0, eq).Trim();
                string value = Unescape(line.Substring(eq + 1).Trim());
                if (!Key.IsMatch(key)) { problems.Add(where + "'" + key + "' is not a valid key"); continue; }
                if (texts.ContainsKey(key)) { problems.Add(where + "'" + key + "' is defined twice"); continue; }
                if (value.Length == 0) { problems.Add(where + "'" + key + "' has no text"); continue; }
                texts[key] = value;
            }
            return texts;
        }

        static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length && (s[i + 1] == 'n' || s[i + 1] == '\\')) b.Append(s[++i] == 'n' ? '\n' : '\\');
                else b.Append(s[i]);
            }
            return b.ToString();
        }

        static string Holes(string s)
        {
            List<string> found = new List<string>();
            foreach (Match m in Hole.Matches(s)) if (!found.Contains(m.Groups[1].Value)) found.Add(m.Groups[1].Value);
            found.Sort(StringComparer.Ordinal);
            return string.Join(",", found.ToArray());
        }

        // Braces may only appear as {0}, {1}, ...: anything else would make string.Format throw.
        static bool Formats(string s) { string rest = Hole.Replace(s, ""); return rest.IndexOf('{') < 0 && rest.IndexOf('}') < 0; }

        // What makes a single text unusable next to the English one, or null.
        public static string Fault(string key, string text, Dictionary<string, string> english)
        {
            string en;
            if (!english.TryGetValue(key, out en)) return "'" + key + "' does not exist in en.lang";
            if (Holes(text) != Holes(en)) return "'" + key + "' must use the same placeholders as English: \"" + en + "\"";
            if (Holes(en).Length > 0 && !Formats(text)) return "'" + key + "' has a stray { or }";
            return null;
        }
    }

    class Language
    {
        public string Code, Name;
        public Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    static class L
    {
        static readonly Dictionary<string, Language> languages = new Dictionary<string, Language>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> toEnglish = new Dictionary<string, string>(StringComparer.Ordinal);   // for the log
        static Language english, current;

        public static event Action Changed;   // the windows rebuild their text

        static L()
        {
            Assembly exe = typeof(L).Assembly;
            foreach (string resource in exe.GetManifestResourceNames())
            {
                if (!resource.StartsWith("lang.", StringComparison.Ordinal) || !resource.EndsWith(".lang", StringComparison.Ordinal)) continue;
                using (StreamReader r = new StreamReader(exe.GetManifestResourceStream(resource), Encoding.UTF8))
                    Add(resource.Substring(5, resource.Length - 10), r.ReadToEnd());
            }
            if (!languages.TryGetValue(LangFile.Reference, out english))
                languages[LangFile.Reference] = english = new Language { Code = LangFile.Reference, Name = "English" };
            current = english;
        }

        // Adds a language, or overrides lines of one that is already there. Unusable lines are left out.
        public static void Add(string code, string content)
        {
            if (!LangFile.IsCode(code)) return;
            List<string> problems = new List<string>();
            Dictionary<string, string> texts = LangFile.Parse(content, problems);
            Language language;
            bool known = languages.TryGetValue(code, out language);
            if (!known) language = new Language { Code = code, Name = code };
            Language reference;
            languages.TryGetValue(LangFile.Reference, out reference);
            foreach (KeyValuePair<string, string> kv in texts)
                if (string.Equals(code, LangFile.Reference, StringComparison.OrdinalIgnoreCase) || reference == null || LangFile.Fault(kv.Key, kv.Value, reference.Texts) == null)
                    language.Texts[kv.Key] = kv.Value;
            string name;
            if (language.Texts.TryGetValue(LangFile.NameKey, out name)) language.Name = name;
            if (language.Texts.Count > 0) languages[code] = language;
        }

        // Translations placed next to the exe, for trying one out without rebuilding.
        public static void LoadFolder(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string file in Directory.GetFiles(dir, "*.lang"))
                {
                    try { if (new FileInfo(file).Length <= 256 * 1024) Add(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file, Encoding.UTF8)); }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        // English first, then the others by their own name.
        public static List<Language> Available
        {
            get
            {
                List<Language> list = new List<Language>(languages.Values);
                list.Sort(delegate(Language a, Language b)
                {
                    if (a == b) return 0;
                    return a == english ? -1 : b == english ? 1 : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
                return list;
            }
        }

        public static string CurrentCode { get { return current.Code; } }

        // `choice` is a language code, or "" to follow the Windows display language.
        public static void Use(string choice) { Use(choice, CultureInfo.CurrentUICulture.Name); }

        internal static void Use(string choice, string windows)
        {
            Language next;
            if (string.IsNullOrEmpty(choice) || !languages.TryGetValue(choice, out next))
            {
                if (!languages.TryGetValue(windows, out next))
                {
                    int dash = windows.IndexOf('-');
                    if (dash < 0 || !languages.TryGetValue(windows.Substring(0, dash), out next)) next = english;
                }
            }
            if (next == current) return;
            current = next;
            Action h = Changed;
            if (h != null) h();
        }

        // Marks a key that is stored in a table and translated later, so that the build check sees it.
        public static string K(string key) { return key; }

        public static string En(string key) { string s; return english.Texts.TryGetValue(key, out s) ? s : key; }
        static string Raw(string key) { string s; return current.Texts.TryGetValue(key, out s) ? s : En(key); }

        // The text of `key` in the chosen language.
        public static string T(string key)
        {
            string s = Raw(key);
            Remember(s, En(key));
            return s;
        }

        public static string F(string key, params object[] args) { return new Msg(key, args).Text; }
        public static Msg M(string key, params object[] args) { return new Msg(key, args); }

        internal static string Template(string key, bool translated) { return translated ? Raw(key) : En(key); }

        internal static void Remember(string shown, string inEnglish)
        {
            if (shown == inEnglish) return;
            lock (toEnglish) toEnglish[shown] = inEnglish;
        }

        // The English behind a translated label, for the debug log.
        public static string ToEnglish(string shown)
        {
            string s;
            lock (toEnglish) return shown != null && toEnglish.TryGetValue(shown, out s) ? s : shown;
        }

        // What an error says to the user: translated when it is one of ours, otherwise as the system worded it.
        public static Msg Reason(Exception ex)
        {
            ILocalized l = ex as ILocalized;
            return l != null ? l.Said : (Msg)ex.Message;
        }
    }

    // A line that is shown in the user's language and logged in English: a key with arguments, plain text, or both joined.
    sealed class Msg
    {
        readonly string key, literal;
        readonly object[] args;
        readonly Msg first, second;

        public Msg(string key, params object[] args) { this.key = key; this.args = args; }
        Msg(string literal, bool unused) { this.literal = literal ?? ""; }
        Msg(Msg first, Msg second) { this.first = first; this.second = second; }

        public static implicit operator Msg(string s) { return new Msg(s, false); }
        public static Msg operator +(Msg a, Msg b) { return new Msg(a, b); }

        public string English { get { return Render(false); } }
        public string Text
        {
            get
            {
                string s = Render(true);
                L.Remember(s, Render(false));
                return s;
            }
        }
        public override string ToString() { return Text; }

        string Render(bool translated)
        {
            if (first != null) return first.Render(translated) + second.Render(translated);
            if (key == null) return literal;
            string template = L.Template(key, translated);
            if (args == null || args.Length == 0) return template;
            object[] filled = new object[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                Msg m = args[i] as Msg;
                filled[i] = m != null ? m.Render(translated) : args[i];
            }
            try { return string.Format(CultureInfo.InvariantCulture, template, filled); }
            catch (FormatException) { return template; }
        }
    }

    // Errors of our own: Message stays English for logs, Said is what the user reads.
    interface ILocalized { Msg Said { get; } }

    class LocalizedException : InvalidOperationException, ILocalized
    {
        public Msg Said { get; private set; }
        public LocalizedException(Msg said) : base(said.English) { Said = said; }
    }
}
