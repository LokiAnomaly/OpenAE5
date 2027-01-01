// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The notification icon, its menu, the quick panel, hotkeys and automation.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;
using Brushes = System.Drawing.Brushes;

namespace OpenAE5.Desktop
{
    class TrayController : IDisposable
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);

        readonly Forms.Control marshal = new Forms.Control();   // lets other threads call into the UI thread
        readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        readonly Forms.Timer startupTimer = new Forms.Timer();
        readonly HotkeyWindow hotkey;
        readonly Icon iconSpeakers, iconHeadphones;
        readonly AutoEngine automation;
        readonly EndpointWatcher watcher;   // null when the endpoint was given on the command line
        readonly IClassicDesktopStyleApplicationLifetime desktop;
        MainWindow window;
        QuickPanel panel;
        int startupTries;
        bool resetting;

        public TrayController(IClassicDesktopStyleApplicationLifetime desktop, EndpointState outputs)
        {
            this.desktop = desktop;
            IntPtr unused = marshal.Handle;
            AppLog.Marshal = marshal;
            Session.Start(marshal);
            AppLog.Add("OpenAE5 " + Forms.Application.ProductVersion);
            HardwareInfo hw = Hardware.Detect(Card.ModelName);
            AppLog.Add("Detected hardware: " + hw.Name + " (" + hw.Details + ")");

            iconSpeakers = MakeIcon(Color.FromArgb(46, 160, 67), false);
            iconHeadphones = MakeIcon(Color.FromArgb(56, 132, 244), true);
            tray.Icon = iconSpeakers;
            tray.Text = Card.ModelName;
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e)
            {
                AppLog.Debug("tray icon: " + e.Button + " click");
                if (e.Button == Forms.MouseButtons.Middle) Toggle();
                else if (e.Button == Forms.MouseButtons.Right) OpenMenu();
                else if (e.Button == Forms.MouseButtons.Left)
                {
                    if (AppSettings.LeftClick == TrayClick.Toggle) Toggle(); else TogglePanel();
                }
            };
            tray.Visible = true;
            Session.StateChanged += ShowState;
            L.Changed += OnLanguage;

            hotkey = new HotkeyWindow();
            GlobalKeys.Start(hotkey, Toggle, ToggleDirect);
            List<string> taken = GlobalKeys.Apply();
            if (taken.Count > 0)
            {
                Msg text = L.M("tray.hotkey_taken", string.Join(", ", taken.ToArray()));
                AppLog.Add(text.English);
                tray.ShowBalloonTip(3000, "OpenAE5", text.Text, Forms.ToolTipIcon.Warning);
            }

            Session.Refresh();
            // Apply the startup profile. Right after login the card may not be ready, so retry a few times.
            startupTimer.Interval = 3000;
            startupTimer.Tick += delegate { ApplyStartupProfile(); };
            if (Profiles.StartupProfile != null) ApplyStartupProfile();
            automation = new AutoEngine(Notify);
            if (outputs != null) watcher = new EndpointWatcher(outputs, Notify);
            MemoryTrim.Schedule();
        }

        public void Dispose()
        {
            AppLog.Debug("exiting");
            Session.StateChanged -= ShowState;
            L.Changed -= OnLanguage;
            GlobalKeys.Stop();
            if (watcher != null) watcher.Dispose();
            if (panel != null) panel.Close();
            if (window != null) window.Close();
            TrayMenu.Close();
            automation.RestoreNow();   // after the windows: it logs from the card thread
            automation.Dispose();
            AppLog.Marshal = null;
            Session.Stop();
            tray.Visible = false;
            tray.Dispose();
            foreach (Icon icon in new[] { iconSpeakers, iconHeadphones })
            {
                IntPtr h = icon.Handle;
                icon.Dispose();
                DestroyIcon(h);
            }
            hotkey.Dispose();
            startupTimer.Dispose();
            marshal.Dispose();
        }

        // Called from the thread pool when a second copy of the exe is started.
        public void RequestSettings()
        {
            try { marshal.BeginInvoke(new Action(OpenSettings)); } catch (Exception) { }
        }

        void OpenSettings()
        {
            AppLog.Debug("settings window opened");
            if (window == null)
            {
                window = new MainWindow();
                window.Closed += delegate { window = null; AppLog.Debug("settings window closed"); GlobalKeys.Apply(); MemoryTrim.Schedule(); };
                window.Show();
            }
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        // The menu is built each time it opens; the windows are built again, the settings window where it was.
        void OnLanguage()
        {
            if (panel != null) { panel.Close(); panel = null; }
            if (Session.Last != null) ShowState(Session.Last);
            if (window == null) return;
            int page = window.Page;
            PixelPoint position = window.Position;
            window.Close();
            OpenSettings();
            window.Position = position;
            window.Page = page;
        }

        // ---------------- menu ----------------
        void OpenMenu()
        {
            Session.Refresh();
            CardState s = Session.Last;
            bool ok = s != null && s.Ok;

            ContextMenu menu = new ContextMenu();
            AppLog.Debug("tray menu opened");
            menu.Items.Add(Item(L.T("common.speakers"), ok && s.Output == Card.Speakers, delegate { Apply(Card.Speakers); }));
            menu.Items.Add(Item(L.T("common.headphones"), ok && s.Output == Card.Headphones, delegate { Apply(Card.Headphones); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(L.T("common.direct_mode"), ok && s.Direct, ToggleDirect));
            MenuItem scout = Item(L.T("common.scout_mode"), ok && s.Scout, ToggleScout);
            scout.IsEnabled = !(ok && s.Direct);
            menu.Items.Add(scout);

            MenuItem profiles = Item(L.T("common.profiles"), false, null);
            string startup = Profiles.StartupProfile;
            foreach (string n in Profiles.Names())
            {
                string name = n;
                profiles.Items.Add(Item(name == startup ? L.F("tray.at_start", name) : name, false, delegate { LoadProfile(name); }));
            }
            if (profiles.Items.Count == 0)
            {
                MenuItem none = Item(L.T("tray.profiles_none"), false, null);
                none.IsEnabled = false;
                profiles.Items.Add(none);
            }
            menu.Items.Add(profiles);
            MenuItem reset = Item(L.T("tray.reset"), false, delegate { marshal.BeginInvoke(new Action(ResetCard)); });   // after the menu has closed
            reset.IsEnabled = !resetting;
            menu.Items.Add(reset);
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(L.T("tray.autostart"), Autostart.Enabled, ToggleAutostart));
            menu.Items.Add(Item(L.T("common.settings_button"), false, OpenSettings));
            menu.Items.Add(Item(L.T("tray.exit"), false, delegate { desktop.Shutdown(); }));

            TrayMenu.Show(menu, Cursor());
        }

        static PixelPoint Cursor() => new PixelPoint(Forms.Cursor.Position.X, Forms.Cursor.Position.Y);

        static MenuItem Item(string text, bool check, Action click)
        {
            // A TextBlock, so that "_" in a profile name is not taken as an access key.
            MenuItem item = new MenuItem { Header = new TextBlock { Text = text } };
            // The tick is drawn as the icon. Unchecked entries get an empty one of the same width, which keeps the
            // names lined up.
            item.Icon = new TextBlock { Text = check ? "\uE73E" : "", FontFamily = Ui.Icons, Width = 16 };
            Avalonia.Automation.AutomationProperties.SetName(item, text);
            if (click != null) item.Click += delegate { AppLog.Debug("tray menu: " + L.ToEnglish(text)); click(); };
            return item;
        }

        // ---------------- actions ----------------
        void TogglePanel()
        {
            if (panel != null && panel.IsVisible) { panel.HidePanel(); return; }
            TrayMenu.Close();
            // the click that closes the panel first deactivates it; do not reopen it straight away
            if (panel != null && Environment.TickCount - panel.LastHidden < 300) return;
            if (panel == null)
            {
                panel = new QuickPanel(Apply, ToggleDirect, ToggleScout, LoadProfile, OpenSettings);
                panel.PropertyChanged += (s, e) => { if (e.Property == Visual.IsVisibleProperty && e.NewValue is false) MemoryTrim.Schedule(); };
            }
            AppLog.Debug("quick panel opened");
            panel.Popup(Cursor(), Session.Last);
            Session.Refresh();
        }

        void ApplyStartupProfile()
        {
            startupTimer.Stop();
            string name = Profiles.StartupProfile;
            if (name == null) return;
            bool retry = false;
            Session.Run(L.M("task.startup"), delegate
            {
                try
                {
                    Profiles.LoadResult r = Profiles.LoadDetailed(name);
                    return L.M("msg.profile_applied", name) + Profiles.Describe(r);
                }
                catch (ProfileInvalidException) { throw; }               // damaged profile: retrying won't help
                catch (System.IO.FileNotFoundException) { throw; }       // deleted or renamed: retrying won't help either
                catch (Exception) { retry = true; throw; }
            }, delegate(bool ok, Msg message)
            {
                if (!ok && retry && ++startupTries < 5) startupTimer.Start();
                else Notify(message);
            });
        }

        // Runs a card operation started from the tray, the quick panel or a hotkey, and reports the result.
        void Do(Msg what, Func<Msg> op)
        {
            Session.Run(what, op, delegate(bool ok, Msg message)
            {
                if (ok) Notify(message);
                else
                {
                    if (panel != null && panel.IsVisible) panel.SetStatus(message.Text);
                    tray.ShowBalloonTip(4000, L.T("tray.error_title"), message.Text, Forms.ToolTipIcon.Error);
                }
            });
        }

        void Toggle() { Do(L.M("task.output"), delegate { return Switch(Card.GetOutput() == Card.Speakers ? Card.Headphones : Card.Speakers); }); }

        void Apply(uint target) { Do(L.M("task.output"), delegate { return Switch(target); }); }

        static Msg Switch(uint target) { return L.M(Card.SetOutput(target) == Card.Speakers ? L.K("msg.output_speakers") : L.K("msg.output_headphones")); }

        void ToggleDirect()
        {
            Do(L.M("common.direct_mode"), delegate { return L.M(Card.SetDirectMode(!Card.GetDirectMode()) ? L.K("msg.direct_on") : L.K("msg.direct_off")); });
        }

        void ToggleScout()
        {
            Do(L.M("common.scout_mode"), delegate
            {
                if (Card.GetDirectMode()) return L.M("msg.scout_in_direct");
                return L.M(Card.SetScoutMode(!Card.GetScoutMode()) ? L.K("msg.scout_on") : L.K("msg.scout_off"));
            });
        }

        // For a driver or DSP that got stuck. The work needs administrator rights, so a second, elevated copy of the exe
        // does it. This job holds the card thread meanwhile, which keeps everything else off the card.
        void ResetCard()
        {
            if (resetting) return;
            resetting = true;
            // With no owner given, the box would belong to the menu's invisible window and be destroyed along with it.
            SetForegroundWindow(marshal.Handle);
            if (Forms.MessageBox.Show(marshal, L.T("reset.confirm"), "OpenAE5", Forms.MessageBoxButtons.YesNo, Forms.MessageBoxIcon.Warning,
                                      Forms.MessageBoxDefaultButton.Button2) != Forms.DialogResult.Yes)
            {
                resetting = false;
                return;
            }
            Session.Run(L.M("task.reset"), RunReset, delegate(bool ok, Msg message)
            {
                resetting = false;
                Session.FollowUp();
                if (ok) Notify(message);
                else
                {
                    if (panel != null && panel.IsVisible) panel.SetStatus(message.Text);
                    tray.ShowBalloonTip(8000, L.T("tray.error_title"), message.Text, Forms.ToolTipIcon.Error);
                }
            });
        }

        // Card thread.
        static Msg RunReset()
        {
            Card.Close();   // let go of the driver before its device restarts
            ResetResult result;
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(Environment.ProcessPath, "--reset-card") { UseShellExecute = true, Verb = "runas" };
                using (Process p = Process.Start(start))
                {
                    if (!p.WaitForExit(300000)) throw new LocalizedException(L.M("msg.reset_timeout"));
                    result = (ResetResult)p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)   // "No" at the UAC prompt
            {
                return L.M("msg.reset_cancelled");
            }
            AppLog.Debug("reset card: result " + result);

            // The outputs can take a while to come back.
            bool found = false;
            for (int i = 0; i < 30 && !found; i++)
            {
                Card.CardStatus status;
                string id = Card.FindEndpoint(out status);
                if (id != null)
                {
                    Card.Rebind(id, status == Card.CardStatus.DigitalOnly);
                    found = true;
                }
                else Thread.Sleep(500);
            }

            switch (result)
            {
                case ResetResult.Done:
                    if (!found) throw new LocalizedException(L.M("msg.reset_not_back"));
                    return L.M("msg.reset_done");
                case ResetResult.NoDevice: throw new LocalizedException(L.M("msg.reset_no_device"));
                case ResetResult.StopFailed: throw new LocalizedException(L.M("msg.reset_stop_failed"));
                case ResetResult.RebootRequired: throw new LocalizedException(L.M("msg.reset_reboot"));
                case ResetResult.StartFailed: throw new LocalizedException(L.M("msg.reset_start_failed"));
                default: throw new LocalizedException(L.M("msg.reset_device_failed"));
            }
        }

        void ToggleAutostart()
        {
            try { Autostart.Enabled = !Autostart.Enabled; }
            catch (Exception ex) { tray.ShowBalloonTip(4000, L.T("tray.error_title"), ex.Message, Forms.ToolTipIcon.Error); }
        }

        void LoadProfile(string name)
        {
            Do(L.M("task.load"), delegate
            {
                Profiles.LoadResult r = Profiles.LoadDetailed(name);
                return L.M("msg.profile_loaded", name) + Profiles.Describe(r);
            });
        }

        void Notify(Msg text)
        {
            if (panel != null && panel.IsVisible) panel.SetStatus(text.Text);   // the open panel shows it instead of a balloon
            else tray.ShowBalloonTip(1500, "OpenAE5", text.Text, Forms.ToolTipIcon.Info);
        }

        void ShowState(CardState s)
        {
            if (!s.Ok) return;
            bool sp = s.Output == Card.Speakers;
            tray.Icon = sp ? iconSpeakers : iconHeadphones;
            if (panel != null && panel.IsVisible) panel.SyncState(s);
            string now = Card.ModelName + ": " + L.T(sp ? L.K("common.speakers") : s.Output == Card.Headphones ? L.K("common.headphones") : L.K("tray.unknown_output")) + (s.Direct ? " " + L.T("tray.direct_suffix") : "");
            tray.Text = now.Length > 63 ? now.Substring(0, 63) : now;
        }

        static Icon MakeIcon(Color c, bool headphones)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (System.Drawing.Brush b = new SolidBrush(c)) g.FillEllipse(b, 1, 1, 30, 30);
                using (Pen p = new Pen(Color.White, 3f))
                {
                    if (headphones)
                    {
                        g.DrawArc(p, 8, 7, 16, 16, 180, 180);
                        g.FillRectangle(Brushes.White, 6, 15, 4, 9);
                        g.FillRectangle(Brushes.White, 22, 15, 4, 9);
                    }
                    else
                    {
                        g.FillRectangle(Brushes.White, 9, 12, 6, 8);
                        g.FillPolygon(Brushes.White, new Point[] { new Point(15, 12), new Point(22, 7), new Point(22, 25), new Point(15, 20) });
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
