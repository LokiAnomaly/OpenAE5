// Flyout opened from the tray icon: output, Direct Mode, Scout Mode and profiles.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace OpenAE5.Desktop
{
    class QuickPanel : Window
    {
        readonly Action<uint> setOutput;
        readonly Action toggleDirect, toggleScout, openSettings;
        readonly Action<string> loadProfile;
        ToggleButton speakers, headphones;
        ToggleSwitch direct, scout;
        TextBlock scoutLabel, status;
        CardState last;
        bool syncing, closing;
        PixelPoint anchor;

        public int LastHidden;   // Environment.TickCount of the last hide

        public QuickPanel(Action<uint> setOutput, Action toggleDirect, Action toggleScout, Action<string> loadProfile, Action openSettings)
        {
            this.setOutput = setOutput; this.toggleDirect = toggleDirect; this.toggleScout = toggleScout;
            this.loadProfile = loadProfile; this.openSettings = openSettings;
            Title = "OpenAE5";
            WindowDecorations = WindowDecorations.None;
            CanResize = false;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 320;
            SizeToContent = SizeToContent.Height;
            Backdrop.Prepare(this);
            Deactivated += delegate { HidePanel(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; HidePanel(); } };
            Closing += delegate { closing = true; };
            // A status line or a long profile list changes the height; stay against the taskbar.
            SizeChanged += delegate { if (IsVisible) Place(); };
        }

        public void HidePanel()
        {
            if (closing || !IsVisible) return;
            Hide();
            LastHidden = Environment.TickCount;
        }

        // Opens the panel next to the cursor (the tray icon was just clicked).
        public void Popup(PixelPoint cursor, CardState state)
        {
            Build();
            last = null;
            if (state != null && state.Ok) SyncState(state);

            anchor = cursor;
            Show();
            Backdrop.RoundCorners(this);
            UpdateLayout();
            Place();
            Activate();
        }

        void Place()
        {
            Screen screen = Screens.ScreenFromPoint(anchor) ?? Screens.Primary;
            if (screen == null) return;
            PixelRect area = screen.WorkingArea;
            int width = (int)Math.Ceiling(Bounds.Width * screen.Scaling), height = (int)Math.Ceiling(Bounds.Height * screen.Scaling);
            int gap = (int)Math.Round(8 * screen.Scaling);
            int x = Math.Max(area.X + gap, Math.Min(anchor.X - width / 2, area.Right - width - gap));
            int y = anchor.Y < area.Y + area.Height / 2 ? area.Y + gap : area.Bottom - height - gap;   // taskbar at top or bottom
            Position = new PixelPoint(x, y);
        }

        void Build()
        {
            StackPanel root = new StackPanel { Margin = new Thickness(14) };

            DockPanel head = new DockPanel();
            Button settings = new Button { Content = L.T("common.settings_button") };
            settings.Click += delegate { HidePanel(); openSettings(); };
            DockPanel.SetDock(settings, Dock.Right);
            head.Children.Add(settings);
            head.Children.Add(new TextBlock { Text = "OpenAE5", FontSize = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            root.Children.Add(head);

            UniformGrid outputs = new UniformGrid { Columns = 2, Margin = new Thickness(-2, 10, -2, 8) };
            speakers = Segment(L.T("common.speakers"), Card.Speakers);
            headphones = Segment(L.T("common.headphones"), Card.Headphones);
            outputs.Children.Add(speakers);
            outputs.Children.Add(headphones);
            root.Children.Add(outputs);

            // Click, not IsCheckedChanged: the state shown afterwards comes from the card.
            StackPanel modes = NewCard(root);
            TextBlock directLabel;
            direct = SwitchRow(modes, L.T("common.direct_mode"), out directLabel);
            direct.Click += delegate { toggleDirect(); };
            modes.Children.Add(Ui.Separator());
            scout = SwitchRow(modes, L.T("common.scout_mode"), out scoutLabel);
            scout.Click += delegate { toggleScout(); };

            StackPanel saved = NewCard(root);
            saved.Children.Add(new TextBlock { Text = L.T("common.profiles"), Opacity = 0.7, Margin = new Thickness(0, 4) });
            List<string> names = Profiles.Names();
            if (names.Count == 0) saved.Children.Add(new TextBlock { Text = L.T("panel.no_profiles"), Opacity = 0.7, Margin = new Thickness(0, 6, 0, 4), TextWrapping = TextWrapping.Wrap });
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
                saved.Children.Add(new ScrollViewer { Content = list, MaxHeight = 220 });
            }
            status = new TextBlock { Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            root.Children.Add(status);

            // With Mica, Windows draws the rounded edge itself.
            Content = new Border { Child = root, BorderThickness = new Thickness(Backdrop.Supported ? 0 : 1) }
                .Brush(Border.BorderBrushProperty, "CardStroke");
        }

        static StackPanel NewCard(Panel parent)
        {
            StackPanel rows = new StackPanel();
            parent.Children.Add(Ui.Card(rows, new Thickness(12, 4)));
            return rows;
        }

        static ToggleSwitch SwitchRow(Panel card, string text, out TextBlock label)
        {
            DockPanel row = new DockPanel { MinHeight = 40 };
            ToggleSwitch box = Ui.Switch();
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
            ToggleButton b = new ToggleButton { Content = text, Margin = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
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
