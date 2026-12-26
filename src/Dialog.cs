// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Message and question boxes in the app's theme; the system MessageBox does not follow it.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenAE5.Wpf
{
    static class Dialog
    {
        public static void Info(Window owner, string text)
        {
            Button ok = NewButton(L.T("dialog.ok"));
            ok.IsDefault = ok.IsCancel = true;
            Show(owner, text, "\uE946", ok, ok);
        }

        // "No" has the focus, so Enter or Escape never confirms by accident.
        public static bool Confirm(Window owner, string question)
        {
            Button yes = NewButton(L.T("dialog.yes")), no = NewButton(L.T("dialog.no"));
            no.IsDefault = no.IsCancel = true;
            return Show(owner, question, "\uE7BA", no, yes, no);
        }

        static Button NewButton(string text)
        {
            return new Button { Content = text, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
        }

        // True if the dialog was closed with a button other than the one that cancels.
        static bool Show(Window owner, string text, string glyph, Button focused, params Button[] buttons)
        {
            // A plain Window, not a subclass, so that it gets the theme's window style like the settings window.
            Window window = new Window
            {
                Title = "OpenAE5", Owner = owner, Width = 420, SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            TextBlock icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 28, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top };
            icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentFillColorDefaultBrush");
            DockPanel message = new DockPanel { Margin = new Thickness(24, 16, 24, 24) };
            DockPanel.SetDock(icon, Dock.Left);
            message.Children.Add(icon);
            message.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });

            StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 16) };
            foreach (Button b in buttons)
            {
                Button button = b;
                button.Click += delegate
                {
                    AppLog.Debug("ui (dialog): pressed \"" + L.ToEnglish((string)button.Content) + "\"");
                    window.DialogResult = !button.IsCancel;
                };
                bar.Children.Add(button);
            }
            focused.SetResourceReference(FrameworkElement.StyleProperty, "AccentButtonStyle");

            StackPanel root = new StackPanel();
            root.Children.Add(message);
            root.Children.Add(bar);
            window.Content = root;
            window.Loaded += delegate { focused.Focus(); };
            return window.ShowDialog() == true;
        }
    }
}
