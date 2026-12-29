// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The settings window: navigation, shared layout helpers and the card snapshot. Each page is in its own file.
// Nothing here talks to the card directly: changes go through Session.

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenAE5.Wpf
{
    partial class MainWindow : Window
    {
        bool loading = true;     // true while controls are filled from the card: no writes then
        bool syncing;            // true while controls are filled from settings: nothing is saved then
        readonly List<Action<CardState>> appliers = new List<Action<CardState>>();   // each shows one value of a snapshot
        readonly List<FrameworkElement> pages = new List<FrameworkElement>();
        FrameworkElement equalizerBody, effectsBody, microphoneBody;
        TextBlock logBadge;
        int logIndex;

        public MainWindow()
        {
            InitializeComponent();
            Title = L.T("common.settings_title");
            ShowStatusLine(AppSettings.StatusLine);

            BuildOutputPage();
            BuildEqualizerPage();
            BuildEffectsPage();
            BuildMicrophonePage();
            BuildProfilesPage();
            BuildAutomationPage();
            BuildLogPage();
            BuildAboutPage();

            Nav.SelectionChanged += delegate { ShowPage(); };
            AutomationProperties.SetName(Nav, L.T("nav.pages"));
            Nav.SelectedIndex = 0;
            SizeChanged += delegate { FoldSidebar(ActualWidth < FoldBelow); };

            Session.StateChanged += ShowState;
            AppLog.Added += OnLogLine;
            Loaded += delegate
            {
                // Pages scroll, so shrink to the screen rather than letting the bottom fall off at high scaling.
                Height = Math.Min(Height, SystemParameters.WorkArea.Height);
                Width = Math.Min(Width, SystemParameters.WorkArea.Width);
                RefreshProfiles();
                SyncAutostart();
                if (Session.Last != null) ShowState(Session.Last);
                Session.Refresh();
            };
            // Re-read on focus, so changes made elsewhere (e.g. Sound Blaster Command) show up.
            Activated += delegate { if (IsLoaded) Session.Refresh(); };
            Closed += delegate { Session.StateChanged -= ShowState; AppLog.Added -= OnLogLine; };
        }

        public int Page { get { return Nav.SelectedIndex; } set { Nav.SelectedIndex = value; } }

        void ShowPage()
        {
            for (int i = 0; i < pages.Count; i++) pages[i].Visibility = i == Nav.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
            if (Nav.SelectedIndex == logIndex) ShowLogBadge(false);
        }

        const double FoldBelow = 800;   // window width under which the sidebar shows icons only

        // Like Windows 11: a narrow window keeps the icons, and the names move into tooltips.
        void FoldSidebar(bool fold)
        {
            Nav.Width = fold ? 40 : 200;   // folded: the icon with the same space on both sides
            foreach (ListBoxItem item in Nav.Items)
            {
                StackPanel content = (StackPanel)item.Content;
                ((TextBlock)content.Children[0]).Width = fold ? double.NaN : 28;   // the fixed width only lines the names up
                content.Children[1].Visibility = fold ? Visibility.Collapsed : Visibility.Visible;
                item.ToolTip = fold ? ((TextBlock)content.Children[1]).Text : null;
            }
            // There is no room beside the icon when folded, so the error dot sits on its corner.
            logBadge.Text = fold ? "\u25CF" : "  \u25CF";
            logBadge.FontSize = fold ? 8 : FontSize;
            logBadge.Margin = new Thickness(fold ? -4 : 0, 0, 0, 0);
            logBadge.VerticalAlignment = fold ? VerticalAlignment.Top : VerticalAlignment.Center;
        }

        void ShowState(CardState s)
        {
            if (!s.Ok) return;         // Session logs the reason, which the status line shows
            if (Session.Busy) return;  // newer changes are on their way; their snapshot follows
            loading = true;
            try
            {
                foreach (Action<CardState> a in appliers) a(s);
                equalizerBody.IsEnabled = effectsBody.IsEnabled = microphoneBody.IsEnabled = !s.Direct;
                ShowAvailability(s);
                ShowPreset();
            }
            finally { loading = false; }
        }

        // The newest log line at the bottom of the window; off unless chosen. The Log page always has all lines.
        void ShowStatusLine(bool show) { Status.Visibility = show ? Visibility.Visible : Visibility.Collapsed; }

        static void Say(string s) { AppLog.Add(s); }

        // ---------------- layout helpers ----------------
        // A page: heading, scrolling stack of cards, optional bar of buttons at the bottom.
        StackPanel NewPage(string name, string glyph, params Button[] bottom)
        {
            StackPanel nav = new StackPanel { Orientation = Orientation.Horizontal };
            nav.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Width = 28, VerticalAlignment = VerticalAlignment.Center });
            nav.Children.Add(new TextBlock { Text = name });
            ListBoxItem item = new ListBoxItem { Content = nav };
            AutomationProperties.SetName(item, name);
            Nav.Items.Add(item);

            DockPanel page = new DockPanel { Visibility = Visibility.Collapsed };
            TextBlock heading = new TextBlock { Text = name, FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(16, 8, 16, 12) };
            DockPanel.SetDock(heading, Dock.Top);
            page.Children.Add(heading);
            StackPanel stack = new StackPanel { Margin = new Thickness(16, 0, 24, 8) };
            // Page buttons follow the last card and scroll with it, instead of sitting at the foot of the window.
            StackPanel content = new StackPanel();
            content.Children.Add(stack);
            if (bottom.Length > 0)
            {
                WrapPanel bar = ButtonRow(bottom);
                bar.Margin = new Thickness(16, 0, 24, 8);
                content.Children.Add(bar);
            }
            page.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            pages.Add(page);
            Pages.Children.Add(page);
            return stack;
        }

        StackPanel NewCard(Panel page)
        {
            StackPanel rows = new StackPanel();
            page.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = rows });
            return rows;
        }

        // Adds a row to a card, with a separator above every row but the first.
        static void AddRow(Panel card, FrameworkElement row)
        {
            if (card.Children.Count > 0) card.Children.Add(new Separator());
            card.Children.Add(row);
        }

        FrameworkElement Titles(string title, string sub)
        {
            StackPanel s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 12, 6) };
            s.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
            if (sub != null) s.Children.Add(new TextBlock { Text = sub, Style = (Style)FindResource("Sub") });
            return s;
        }

        // Title (with description) on the left, a control on the right.
        DockPanel PairRow(Panel card, string title, string sub, FrameworkElement control)
        {
            DockPanel row = new DockPanel { Style = (Style)FindResource("Row") };
            if (control != null)
            {
                DockPanel.SetDock(control, Dock.Right);
                AutomationProperties.SetName(control, title);
                row.Children.Add(control);
            }
            row.Children.Add(Titles(title, sub));
            AddRow(card, row);
            return row;
        }

        CheckBox SwitchRow(Panel card, string title, string sub)
        {
            CheckBox box = new CheckBox { Style = (Style)FindResource("Switch") };
            PairRow(card, title, sub, box);
            return box;
        }

        // Runs `changed` for a change by mouse, keyboard or screen reader alike; callers check loading/syncing.
        static void OnToggle(ToggleButton box, Action changed)
        {
            box.Checked += delegate { changed(); };
            box.Unchecked += delegate { changed(); };
        }

        ComboBox Choice(params string[] items)
        {
            ComboBox box = new ComboBox { Style = (Style)FindResource("Choice") };
            foreach (string item in items) box.Items.Add(item);
            // The wheel scrolls the page; on a closed, focused box WPF would change the card setting instead.
            box.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (box.IsDropDownOpen) return;
                e.Handled = true;
                UIElement parent = VisualTreeHelper.GetParent(box) as UIElement;
                if (parent != null) parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };
            return box;
        }

        static Button NewButton(string text, Action click, bool accent = false)
        {
            Button b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), MinWidth = 96 };
            if (accent) b.SetResourceReference(StyleProperty, "AccentButtonStyle");
            b.Click += delegate { AppLog.Debug("ui (settings): pressed \"" + L.ToEnglish(text) + "\""); click(); };
            return b;
        }

        static WrapPanel ButtonRow(params Button[] buttons)
        {
            WrapPanel p = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
            foreach (Button b in buttons) p.Children.Add(b);
            return p;
        }

        static void Select(ComboBox box, uint value)
        {
            box.SelectedIndex = (int)Math.Min(value, (uint)(box.Items.Count - 1));
        }

        bool Confirm(string question)
        {
            return Dialog.Confirm(this, question);
        }

        void Info(string text) { Dialog.Info(this, text); }
    }
}
