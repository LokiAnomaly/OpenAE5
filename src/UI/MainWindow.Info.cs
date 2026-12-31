// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Log and About pages.

using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input.Platform;
using System.Diagnostics;

namespace OpenAE5.Desktop
{
    partial class MainWindow
    {
        TextBox logText;

        void BuildLogPage()
        {
            logIndex = pages.Count;
            StackPanel page = NewPage(L.T("nav.log"), "\uE8A5",
                NewButton(L.T("log.copy"), async () =>
                {
                    try { if (!string.IsNullOrEmpty(logText.Text)) await Clipboard.SetTextAsync(logText.Text); }
                    catch (Exception ex) { Say("Could not copy the log: " + ex.Message); }
                }),
                NewButton(L.T("log.clear"), delegate { AppLog.Clear(); logText.Text = ""; }),
                NewButton(L.T("log.folder"), delegate
                {
                    try { System.IO.Directory.CreateDirectory(AppPaths.Root()); Process.Start(new ProcessStartInfo(AppPaths.Root()) { UseShellExecute = true }); }
                    catch (Exception ex) { Say("Could not open the folder: " + ex.Message); }
                }));
            logText = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas, Cascadia Mono, monospace"), FontSize = 13,
                Height = 520, VerticalContentAlignment = VerticalAlignment.Top
            };
            AutomationProperties.SetName(logText, L.T("nav.log"));
            page.Children.Add(logText);

            // a dot on the navigation entry for an error that has not been looked at
            logBadge = new TextBlock { Text = "  \u25CF", IsVisible = false }.Brush(TextBlock.ForegroundProperty, "AccentMark");
            ((StackPanel)((ListBoxItem)Nav.Items[logIndex]).Content).Children.Add(logBadge);
            FillLog();
        }

        // The dot is invisible to a screen reader, so the entry's name says it too.
        void ShowLogBadge(bool show)
        {
            logBadge.IsVisible = show;
            string name = L.T("nav.log");
            AutomationProperties.SetName((ListBoxItem)Nav.Items[logIndex], show ? L.F("nav.new_errors", name) : name);
        }

        void FillLog()
        {
            string[] lines = AppLog.Lines;
            int from = Math.Max(0, lines.Length - 200);
            logText.Text = string.Join(Environment.NewLine, lines, from, lines.Length - from)
                         + (lines.Length > 0 ? Environment.NewLine : "");
            ScrollLogToEnd();
        }

        void ScrollLogToEnd() { logText.CaretIndex = logText.Text?.Length ?? 0; }

        // Lines arrive on the UI thread. The newest also shows in the status line.
        void OnLogLine(string line)
        {
            Status.Text = line;
            if ((logText.Text?.Length ?? 0) > 60000) FillLog();
            else { logText.Text += line + Environment.NewLine; ScrollLogToEnd(); }
            if (Nav.SelectedIndex != logIndex && AppLog.LooksLikeError(line)) ShowLogBadge(true);
        }

        void BuildAboutPage()
        {
            StackPanel page = NewPage(L.T("nav.about"), "\uE946");
            PairRow(NewCard(page), "OpenAE5 " + System.Windows.Forms.Application.ProductVersion, L.T("about.subtitle"), null);

            HardwareInfo hw = Hardware.Detect(Card.ModelName);
            string details = hw.Ids.Length > 0 ? "PCI " + hw.Ids : L.T("about.no_ids");
            if (hw.Driver.Length > 0) details = L.F("about.driver", details, hw.Driver);
            StackPanel ch = NewCard(page);
            PairRow(ch, L.T("about.hardware"), null, null);
            PairRow(ch, hw.Name == "Unknown card" ? L.T("about.unknown_card") : hw.Name, details, null);

            PairRow(NewCard(page), L.F("about.author", "Loki \u0394\u2207\u0394 (LokiAnomaly)"), null, null);

            BuildUpdateCard(page);

            StackPanel c3 = NewCard(page);
            PairRow(c3, L.T("about.project"), L.T("about.project_sub"), null);
            c3.Children.Add(ButtonRow(NewButton("github.com/LokiAnomaly/OpenAE5", delegate
            {
                try { Process.Start(new ProcessStartInfo("https://github.com/LokiAnomaly/OpenAE5") { UseShellExecute = true }); }
                catch (Exception ex) { Say("Could not open the GitHub page: " + ex.Message); }
            }, true)));

            BuildLicenceCard(page);
        }

        const string ReleasesApi = "https://api.github.com/repos/LokiAnomaly/OpenAE5/releases/latest";
        const string ReleasesTag = "https://github.com/LokiAnomaly/OpenAE5/releases/tag/";

        // Asks GitHub only when the button is pressed. Nothing is downloaded or installed.
        void BuildUpdateCard(Panel page)
        {
            StackPanel card = NewCard(page);
            PairRow(card, L.T("update.title"), L.T("update.sub"), null);
            TextBlock result = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false }
                .Brush(TextBlock.ForegroundProperty, "TextSecondary");
            AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
            string url = null;
            Button open = NewButton(L.T("update.open"), delegate
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (Exception ex) { Say("Could not open the release page: " + ex.Message); }
            }, true);
            open.IsVisible = false;
            Button check = null;
            check = NewButton(L.T("update.check"), async () =>
            {
                check.IsEnabled = false;
                open.IsVisible = false;
                result.IsVisible = true;
                result.Text = L.T("update.checking");
                try
                {
                    using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("OpenAE5");   // GitHub refuses requests without one
                    using JsonDocument json = JsonDocument.Parse(await http.GetStringAsync(ReleasesApi));
                    string tag = json.RootElement.GetProperty("tag_name").GetString();
                    Version latest = Version.Parse(tag.TrimStart('v', 'V'));
                    if (latest > Version.Parse(System.Windows.Forms.Application.ProductVersion))
                    {
                        url = ReleasesTag + Uri.EscapeDataString(tag);
                        result.Text = L.F("update.available", tag);
                        open.IsVisible = true;
                    }
                    else result.Text = L.T("update.current");
                }
                catch (Exception ex)
                {
                    result.Text = L.T("update.failed");
                    Say("Update check failed: " + ex.Message);
                }
                finally { check.IsEnabled = true; }
            });
            card.Children.Add(result);
            card.Children.Add(ButtonRow(check, open));
        }

        // The licence texts, one item per paragraph and virtualized: they are thousands of lines long.
        void BuildLicenceCard(Panel page)
        {
            StackPanel card = NewCard(page);
            PairRow(card, L.T("about.licence_title"), L.T("about.licence"), null);
            ListBox list = new ListBox
            {
                MaxHeight = 400,
                ItemTemplate = new FuncDataTemplate<string>((text, _) => new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap })
            };
            AutomationProperties.SetName(list, L.T("about.licence_title"));
            Expander expander = new Expander
            {
                Header = L.T("about.licence_read"), Content = list,
                HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8)
            };
            expander.PropertyChanged += (_, e) =>
            {
                if (e.Property == Expander.IsExpandedProperty && expander.IsExpanded && list.ItemsSource == null)
                    list.ItemsSource = (ReadText("LICENSE") + "\n\n" + ReadText("THIRD-PARTY-LICENSES.txt"))
                        .ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
            };
            card.Children.Add(expander);
        }

        static string ReadText(string name)
        {
            using StreamReader reader = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream(name));
            return reader.ReadToEnd();
        }
    }
}
