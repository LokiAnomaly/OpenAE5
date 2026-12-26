// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Flyout opened from the tray icon: output, Direct Mode, Scout Mode and profiles.

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace OpenAE5.Wpf
{
    class QuickPanel : Window
    {
        readonly Action<uint> setOutput;
        readonly Action toggleDirect, toggleScout, openSettings;
        readonly Action<string> loadProfile;
        ToggleButton speakers, headphones;
        CheckBox direct, scout;
        TextBlock scoutLabel, status;
        CardState last;
        readonly bool mica = Backdrop.Supported;
        bool syncing, closing;

        public int LastHidden;   // Environment.TickCount of the last hide

        public QuickPanel(Action<uint> setOutput, Action toggleDirect, Action toggleScout, Action<string> loadProfile, Action openSettings)
        {
            this.setOutput = setOutput; this.toggleDirect = toggleDirect; this.toggleScout = toggleScout;
            this.loadProfile = loadProfile; this.openSettings = openSettings;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 320;
            SizeToContent = SizeToContent.Height;
            Resources.MergedDictionaries.Add(new Styles());
            if (mica) Backdrop.Prepare(this);
            else SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
            Deactivated += delegate { HidePanel(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; HidePanel(); } };
            Closing += delegate { closing = true; };
        }

        public void HidePanel()
        {
            if (closing || !IsVisible) return;
            Hide();
            LastHidden = Environment.TickCount;
        }

        // Opens the panel next to the cursor (the tray icon was just clicked).
        public void Popup(System.Drawing.Point cursor, CardState state)
        {
            Build();
            last = null;
            if (state != null && state.Ok) SyncState(state);

            IntPtr handle = new WindowInteropHelper(this).EnsureHandle();
            if (mica) Backdrop.Apply(this);
            Matrix toDip = HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
            System.Drawing.Rectangle wa = Forms.Screen.FromPoint(cursor).WorkingArea;
            Point topLeft = toDip.Transform(new Point(wa.Left, wa.Top));
            Point bottomRight = toDip.Transform(new Point(wa.Right, wa.Bottom));
            Point at = toDip.Transform(new Point(cursor.X, cursor.Y));

            Show();
            UpdateLayout();
            Left = Math.Max(topLeft.X + 8, Math.Min(at.X - ActualWidth / 2, bottomRight.X - ActualWidth - 8));
            Top = at.Y < (topLeft.Y + bottomRight.Y) / 2 ? topLeft.Y + 8 : bottomRight.Y - ActualHeight - 8;   // taskbar at top or bottom
            Activate();
        }

        void Build()
        {
            StackPanel root = new StackPanel { Margin = new Thickness(14) };

            DockPanel head = new DockPanel();
            Button settings = new Button { Content = L.T("common.settings_button") };
            settings.Click += delegate { HidePanel(); openSettings(); };
            DockPanel.SetDock(settings, Dock.Right);
            head.Children.Add(settings);
            head.Children.Add(new TextBlock { Text = "OpenAE5", FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            root.Children.Add(head);

            UniformGrid outputs = new UniformGrid { Columns = 2, Margin = new Thickness(-2, 10, -2, 8) };
            speakers = Segment(L.T("common.speakers"), Card.Speakers);
            headphones = Segment(L.T("common.headphones"), Card.Headphones);
            outputs.Children.Add(speakers);
            outputs.Children.Add(headphones);
            root.Children.Add(outputs);

            // Click, not Checked: the state shown afterwards comes from the card.
            StackPanel modes = NewCard(root);
            TextBlock directLabel;
            direct = SwitchRow(modes, L.T("common.direct_mode"), out directLabel);
            direct.Click += delegate { toggleDirect(); };
            modes.Children.Add(new Separator());
            scout = SwitchRow(modes, L.T("common.scout_mode"), out scoutLabel);
            scout.Click += delegate { toggleScout(); };

            StackPanel saved = NewCard(root);
            saved.Margin = new Thickness(0, 8, 0, 8);
            saved.Children.Add(new TextBlock { Text = L.T("common.profiles"), Opacity = 0.7 });
            List<string> names = Profiles.Names();
            if (names.Count == 0) saved.Children.Add(new TextBlock { Text = L.T("panel.no_profiles"), Opacity = 0.7, Margin = new Thickness(0, 6, 0, 0) });
            else
            {
                StackPanel list = new StackPanel();
                foreach (string n in names)
                {
                    string name = n;
                    Button b = new Button { Content = new TextBlock { Text = name }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
                    b.Click += delegate { loadProfile(name); };
                    list.Children.Add(b);
                }
                saved.Children.Add(new ScrollViewer { Content = list, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            }
            status = new TextBlock { Margin = new Thickness(0, 0, 0, 0), Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            root.Children.Add(status);

            // With Mica, Windows draws the rounded edge itself.
            Border border = new Border { Child = root, BorderThickness = new Thickness(mica ? 0 : 1) };
            border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
            Content = border;
        }

        StackPanel NewCard(Panel parent)
        {
            StackPanel rows = new StackPanel();
            parent.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(12, 4, 12, 4), Child = rows });
            return rows;
        }

        CheckBox SwitchRow(Panel card, string text, out TextBlock label)
        {
            DockPanel row = new DockPanel { MinHeight = 40 };
            CheckBox box = new CheckBox { Style = (Style)FindResource("Switch") };
            AutomationProperties.SetName(box, text);
            DockPanel.SetDock(box, Dock.Right);
            label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(box);
            row.Children.Add(label);
            card.Children.Add(row);
            return box;
        }

        ToggleButton Segment(string text, uint output)
        {
            ToggleButton b = new ToggleButton { Content = text, Margin = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Stretch };
            b.Click += delegate
            {
                if (syncing) return;
                Restore();   // the highlight moves when the card confirms
                setOutput(output);
            };
            return b;
        }

        // Puts the controls back to the card's last known state.
        void Restore()
        {
            if (last != null) { SyncState(last); return; }
            speakers.IsChecked = headphones.IsChecked = false;
        }

        public void SyncState(CardState s)
        {
            last = s;
            if (speakers == null) return;
            syncing = true;
            try
            {
                speakers.IsChecked = s.Output == Card.Speakers;
                headphones.IsChecked = s.Output == Card.Headphones;
                direct.IsChecked = s.Direct;
                scout.IsChecked = s.Scout;
                scout.IsEnabled = !s.Direct;
                scoutLabel.Opacity = s.Direct ? 0.4 : 1;
            }
            finally { syncing = false; }
        }

        public void SetStatus(string text) { if (status != null) status.Text = text; }
    }
}
