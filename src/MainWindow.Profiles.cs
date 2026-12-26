// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Profiles and Automation pages.

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace OpenAE5.Wpf
{
    partial class MainWindow
    {
        ListBox profileList, ruleList;
        TextBox profileName, programName;
        CheckBox startupProfile, autostart;
        ComboBox autoSpeakers, autoHeadphones, appProfile;

        void Heading(Panel card, string title, string sub) { PairRow(card, title, sub, null); }

        // ---------------- Profiles ----------------
        void BuildProfilesPage()
        {
            StackPanel page = NewPage(L.T("common.profiles"), "\uE77B");

            StackPanel c1 = NewCard(page);
            Heading(c1, L.T("profiles.saved"), L.T("profiles.saved_sub"));
            profileList = new ListBox { Height = 160, Margin = new Thickness(0, 8, 0, 8), ItemContainerStyle = (Style)FindResource("Entry") };
            AutomationProperties.SetName(profileList, L.T("profiles.saved"));
            c1.Children.Add(profileList);
            profileName = new TextBox { MaxLength = 40, Width = 240, VerticalAlignment = VerticalAlignment.Center };
            PairRow(c1, L.T("profiles.name"), null, profileName);
            c1.Children.Add(ButtonRow(NewButton(L.T("profiles.save"), SaveProfile, true), NewButton(L.T("common.load"), LoadProfile), NewButton(L.T("common.delete"), DeleteProfile)));
            profileList.SelectionChanged += delegate
            {
                if (profileList.SelectedItem != null) profileName.Text = (string)profileList.SelectedItem;
                SyncStartupCheck();
            };

            StackPanel c2 = NewCard(page);
            startupProfile = SwitchRow(c2, L.T("profiles.at_start"), L.T("profiles.at_start_sub"));
            OnToggle(startupProfile, SetStartupProfile);
            autostart = SwitchRow(c2, L.T("profiles.autostart"), L.T("profiles.autostart_sub"));
            OnToggle(autostart, delegate
            {
                if (syncing) return;
                bool on = autostart.IsChecked == true;
                try { Autostart.Enabled = on; Say("Start with Windows " + (on ? "on" : "off")); }
                catch (Exception ex) { Say("Autostart failed: " + ex.Message); SyncAutostart(); }
            });

            StackPanel c3 = NewCard(page);
            ComboBox theme = Choice(L.T("profiles.theme_system"), L.T("profiles.theme_light"), L.T("profiles.theme_dark"));
            theme.SelectedIndex = (int)AppSettings.Mode;
            theme.SelectionChanged += delegate
            {
                AppSettings.Mode = (OpenAE5.ThemeMode)theme.SelectedIndex;
                Program.ApplyTheme((OpenAE5.ThemeMode)theme.SelectedIndex);
            };
            PairRow(c3, L.T("profiles.theme"), L.T("profiles.theme_sub"), theme);
            ComboBox click = Choice(L.T("profiles.click_panel"), L.T("profiles.click_switch"));
            click.SelectedIndex = (int)AppSettings.LeftClick;
            click.SelectionChanged += delegate { AppSettings.LeftClick = (TrayClick)click.SelectedIndex; };
            PairRow(c3, L.T("profiles.tray_click"), L.T("profiles.tray_click_sub"), click);
            Border swatch = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center };
            swatch.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
            PairRow(c3, L.T("profiles.accent"), L.T("profiles.accent_sub"), swatch);
            CheckBox statusLine = SwitchRow(c3, L.T("profiles.status_line"), L.T("profiles.status_line_sub"));
            statusLine.IsChecked = AppSettings.StatusLine;
            OnToggle(statusLine, delegate
            {
                bool show = statusLine.IsChecked == true;
                AppSettings.StatusLine = show;
                ShowStatusLine(show);
            });
            if (L.Available.Count > 1) AddLanguageRow(c3);
        }

        void AddLanguageRow(Panel card)
        {
            List<Language> languages = L.Available;
            List<string> names = new List<string>();
            names.Add(L.T("profiles.language_system"));
            foreach (Language language in languages) names.Add(language.Name);
            ComboBox box = Choice(names.ToArray());
            box.SelectedIndex = 1 + languages.FindIndex(delegate(Language l) { return string.Equals(l.Code, AppSettings.Language, StringComparison.OrdinalIgnoreCase); });
            box.SelectionChanged += delegate
            {
                string code = box.SelectedIndex > 0 ? languages[box.SelectedIndex - 1].Code : "";
                AppSettings.Language = code;
                Say("Language: " + (code.Length == 0 ? "follow Windows" : code));
                // This window is replaced when the language changes, so let the combo box finish first.
                Dispatcher.BeginInvoke(new Action(delegate { L.Use(code); }));
            };
            PairRow(card, L.T("profiles.language"), L.T("profiles.language_sub"), box);
        }

        void RefreshProfiles()
        {
            string keep = profileName.Text;
            profileList.Items.Clear();
            foreach (string n in Profiles.Names()) profileList.Items.Add(n);
            profileList.SelectedIndex = profileList.Items.IndexOf(keep);
            profileName.Text = keep;
            SyncStartupCheck();
            RefreshRules();
        }

        void SyncStartupCheck()
        {
            syncing = true;
            try { startupProfile.IsChecked = profileList.SelectedItem != null && (string)profileList.SelectedItem == Profiles.StartupProfile; }
            finally { syncing = false; }
        }

        void SyncAutostart()
        {
            syncing = true;
            try { autostart.IsChecked = Autostart.Enabled; }
            finally { syncing = false; }
        }

        void SaveProfile()
        {
            string name = Profiles.CleanName(profileName.Text);
            if (name.Length > 0 && Profiles.Names().Exists(delegate(string n) { return string.Equals(n, name, StringComparison.OrdinalIgnoreCase); })
                && !Confirm(L.F("profiles.replace_question", name))) return;
            Session.Run(L.M("task.save"), delegate { Profiles.Save(name); return L.M("msg.saved", name); }, delegate(bool ok, Msg message)
            {
                if (!IsLoaded) return;
                if (ok) { profileName.Text = name; RefreshProfiles(); }
                else Info(message.Text);
            });
        }

        void LoadProfile()
        {
            string name = profileList.SelectedItem as string ?? Profiles.CleanName(profileName.Text);
            if (name.Length == 0) { Info(L.T("profiles.select_first")); return; }
            Session.Run(L.M("task.load"), delegate
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                return L.M("msg.profile_loaded", name) + Profiles.Describe(r);
            }, delegate(bool ok, Msg message) { if (!ok && IsLoaded) Info(message.Text); });
        }

        void DeleteProfile()
        {
            string name = profileList.SelectedItem as string;
            if (name == null) { Info(L.T("profiles.select_first")); return; }
            if (!Confirm(L.F("profiles.delete_question", name))) return;
            try { Profiles.Delete(name); profileName.Text = ""; RefreshProfiles(); Say("Deleted profile \"" + name + "\""); }
            catch (Exception ex) { Say("Delete failed: " + ex.Message); }
        }

        void SetStartupProfile()
        {
            if (syncing) return;
            string name = profileList.SelectedItem as string;
            try
            {
                if (startupProfile.IsChecked == true)
                {
                    if (name == null) { Info(L.T("profiles.select_first")); SyncStartupCheck(); return; }
                    Profiles.StartupProfile = name;
                    Say("\"" + name + "\" will be applied at start");
                }
                else if (name != null && Profiles.StartupProfile == name)
                {
                    Profiles.StartupProfile = null;
                    Say("No profile will be applied at start");
                }
            }
            catch (Exception ex) { Say("Could not save the setting: " + ex.Message); }
        }

        // ---------------- Automation ----------------
        void BuildAutomationPage()
        {
            StackPanel page = NewPage(L.T("nav.automation"), "\uE823");

            StackPanel c1 = NewCard(page);
            Heading(c1, L.T("auto.per_output"), L.T("auto.per_output_sub"));
            autoSpeakers = Choice();
            autoHeadphones = Choice();
            PairRow(c1, L.T("common.speakers"), null, autoSpeakers);
            PairRow(c1, L.T("common.headphones"), null, autoHeadphones);
            autoSpeakers.SelectionChanged += delegate { SaveOutputRules(); };
            autoHeadphones.SelectionChanged += delegate { SaveOutputRules(); };

            StackPanel c2 = NewCard(page);
            Heading(c2, L.T("auto.per_program"), L.T("auto.per_program_sub"));
            ruleList = new ListBox { Height = 116, Margin = new Thickness(0, 8, 0, 8), ItemContainerStyle = (Style)FindResource("Entry") };
            AutomationProperties.SetName(ruleList, L.T("auto.rules"));
            c2.Children.Add(ruleList);
            programName = new TextBox { Width = 240, VerticalAlignment = VerticalAlignment.Center };
            PairRow(c2, L.T("auto.program"), L.T("auto.program_sub"), programName);
            AutomationProperties.SetName(programName, L.T("auto.program_name"));
            appProfile = Choice();
            PairRow(c2, L.T("auto.profile"), null, appProfile);
            c2.Children.Add(ButtonRow(NewButton(L.T("auto.add"), AddRule), NewButton(L.T("auto.browse"), BrowseProgram), NewButton(L.T("auto.remove"), RemoveRule)));

            StackPanel c3 = NewCard(page);
            Heading(c3, L.T("auto.hotkeys"), L.T("auto.hotkeys_sub"));
            HotkeyBox output = new HotkeyBox { Value = AppSettings.OutputKey };
            HotkeyBox directKey = new HotkeyBox { Value = AppSettings.DirectKey };
            PairRow(c3, L.T("auto.switch_output"), null, output);
            PairRow(c3, L.T("common.direct_mode"), null, directKey);
            foreach (HotkeyBox box in new[] { output, directKey })
            {
                // While a box has the keyboard the global hotkeys are released, so they can be typed into it.
                box.GotKeyboardFocus += delegate { GlobalKeys.Suspend(); };
                box.LostKeyboardFocus += delegate { ReportKeys(GlobalKeys.Apply()); };
            }
            output.Changed += delegate { AppSettings.OutputKey = output.Value; Say("Hotkey for switching output: " + output.Value); };
            directKey.Changed += delegate { AppSettings.DirectKey = directKey.Value; Say("Hotkey for Direct Mode: " + directKey.Value); };
            c3.Children.Add(ButtonRow(NewButton(L.T("auto.reset_keys"), delegate
            {
                output.Value = AppSettings.OutputKey = AppSettings.DefaultOutputKey;
                directKey.Value = AppSettings.DirectKey = AppSettings.DefaultDirectKey;
                Say("Hotkeys reset to " + output.Value + " and " + directKey.Value);
                ReportKeys(GlobalKeys.Apply());
            })));
            // Leaving the window with a box focused must give the hotkeys back.
            Deactivated += delegate { if (output.IsKeyboardFocused || directKey.IsKeyboardFocused) System.Windows.Input.Keyboard.ClearFocus(); };
        }

        void ReportKeys(List<string> taken)
        {
            if (taken.Count > 0) Say("Hotkey could not be registered (already taken?): " + string.Join(", ", taken.ToArray()));
        }

        void RefreshRules()
        {
            AutoRules rules = AutoEngine.Rules;
            List<string> names = Profiles.Names();
            syncing = true;
            try
            {
                string keep = appProfile.SelectedItem as string;
                FillProfiles(autoSpeakers, names, L.T("auto.nothing"), rules.Speakers);
                FillProfiles(autoHeadphones, names, L.T("auto.nothing"), rules.Headphones);
                FillProfiles(appProfile, names, L.T("auto.choose_profile"), keep);
                ruleList.Items.Clear();
                foreach (KeyValuePair<string, string> kv in rules.Apps) ruleList.Items.Add(kv.Key + "  \u2192  " + kv.Value);
            }
            finally { syncing = false; }
        }

        static void FillProfiles(ComboBox box, List<string> names, string none, string selected)
        {
            box.Items.Clear();
            box.Items.Add(none);
            foreach (string n in names) box.Items.Add(n);
            if (selected != null && selected != none && !names.Contains(selected)) box.Items.Add(selected);   // a rule for a deleted profile stays visible
            box.SelectedIndex = selected == null ? 0 : Math.Max(0, box.Items.IndexOf(selected));
        }

        void SaveOutputRules()
        {
            if (syncing) return;
            AutoEngine.Rules.Speakers = autoSpeakers.SelectedIndex > 0 ? (string)autoSpeakers.SelectedItem : null;
            AutoEngine.Rules.Headphones = autoHeadphones.SelectedIndex > 0 ? (string)autoHeadphones.SelectedItem : null;
            SaveRules("Profile per output saved");
        }

        void SaveRules(string message)
        {
            try { AutoEngine.Rules.Save(); Say(message); }
            catch (Exception ex) { Say("Could not save the rules: " + ex.Message); }
        }

        void AddRule()
        {
            string program = AutoRules.ProcessName(programName.Text);
            if (program.Length == 0 || appProfile.SelectedIndex <= 0) { Info(L.T("auto.need_both")); return; }
            AutoEngine.Rules.SetApp(program, (string)appProfile.SelectedItem);
            SaveRules("Rule added for " + program);
            programName.Text = "";
            RefreshRules();
        }

        void RemoveRule()
        {
            int i = ruleList.SelectedIndex;
            if (i < 0 || i >= AutoEngine.Rules.Apps.Count) return;
            string program = AutoEngine.Rules.Apps[i].Key;
            AutoEngine.Rules.Apps.RemoveAt(i);
            SaveRules("Rule removed for " + program);
            RefreshRules();
        }

        void BrowseProgram()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("auto.filter_programs") + " (*.exe)|*.exe" };
            if (d.ShowDialog(this) == true) programName.Text = Path.GetFileName(d.FileName);
        }
    }
}
