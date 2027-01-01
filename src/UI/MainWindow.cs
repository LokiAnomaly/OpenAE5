// The settings window: navigation, shared layout helpers and the card snapshot. Each page is in its own file.
// Nothing here talks to the card directly: changes go through Session.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace OpenAE5.Desktop
{
    partial class MainWindow : Window
    {
        bool loading = true;     // true while controls are filled from the card: no writes then
        bool syncing;            // true while controls are filled from settings: nothing is saved then
        readonly List<Action<CardState>> appliers = new List<Action<CardState>>();   // each shows one value of a snapshot
        readonly List<Control> pages = new List<Control>();
        readonly ListBox Nav = new ListBox { Width = 200, Margin = new Thickness(8), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        readonly Grid Pages = new Grid();
        readonly TextBlock Status = new TextBlock { Margin = new Thickness(16, 6), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
        Control equalizerBody, effectsBody, microphoneBody;
        TextBlock logBadge;
        int logIndex;

        public MainWindow()
        {
            Title = L.T("common.settings_title");
            Width = 960; Height = 760; MinWidth = 560; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("app.ico"))
                Icon = new WindowIcon(stream);
            Backdrop.Prepare(this);

            DockPanel root = new DockPanel();
            Status.Brush(TextBlock.ForegroundProperty, "TextSecondary");
            DockPanel.SetDock(Status, Dock.Bottom);
            DockPanel.SetDock(Nav, Dock.Left);
            ScrollViewer.SetHorizontalScrollBarVisibility(Nav, ScrollBarVisibility.Disabled);
            root.Children.Add(Status);
            root.Children.Add(Nav);
            root.Children.Add(Pages);
            Content = root;
            ShowStatusLine(AppSettings.StatusLine);

            BuildOutputPage();
            BuildEqualizerPage();
            BuildEffectsPage();
            BuildMicrophonePage();
            BuildCalibrationPage();
            BuildProfilesPage();
            BuildAutomationPage();
            BuildLogPage();
            BuildAboutPage();

            Nav.SelectionChanged += delegate { ShowPage(); };
            AutomationProperties.SetName(Nav, L.T("nav.pages"));
            Nav.SelectedIndex = 0;
            SizeChanged += delegate { FoldSidebar(Bounds.Width < FoldBelow); };

            Session.StateChanged += ShowState;
            AppLog.Added += OnLogLine;
            Opened += delegate
            {
                ShrinkToScreen();
                RefreshProfiles();
                SyncAutostart();
                if (Session.Last != null) ShowState(Session.Last);
                Session.Refresh();
                ScrollLogToEnd();
            };
            // Re-read on focus, so changes made elsewhere (e.g. Sound Blaster Command) show up.
            Activated += delegate { if (IsVisible) Session.Refresh(); };
            Closed += delegate { Session.StateChanged -= ShowState; AppLog.Added -= OnLogLine; };
        }

        public int Page { get { return Nav.SelectedIndex; } set { Nav.SelectedIndex = value; } }

        // Pages scroll, so shrink to the screen rather than letting the bottom fall off at high scaling.
        void ShrinkToScreen()
        {
            Screen screen = Screens.ScreenFromWindow(this);
            if (screen == null) return;
            Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling);
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling);
        }

        void ShowPage()
        {
            for (int i = 0; i < pages.Count; i++) pages[i].IsVisible = i == Nav.SelectedIndex;
            if (Nav.SelectedIndex == logIndex) { ShowLogBadge(false); ScrollLogToEnd(); }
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
                content.Children[1].IsVisible = !fold;
                ToolTip.SetTip(item, fold ? ((TextBlock)content.Children[1]).Text : null);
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
                calibrationBody.IsEnabled = !s.Direct && s.HasCalibration;
                ShowAvailability(s);
                ShowPreset();
            }
            finally { loading = false; }
        }

        // The newest log line at the bottom of the window; off unless chosen. The Log page always has all lines.
        void ShowStatusLine(bool show) { Status.IsVisible = show; }

        static void Say(string s) { AppLog.Add(s); }

        // ---------------- layout helpers ----------------
        // A page: heading, scrolling stack of cards, optional bar of buttons at the bottom.
        StackPanel NewPage(string name, string glyph, params Button[] bottom)
        {
            StackPanel nav = new StackPanel { Orientation = Orientation.Horizontal };
            nav.Children.Add(new TextBlock { Text = glyph, FontFamily = Ui.Icons, Width = 28, VerticalAlignment = VerticalAlignment.Center });
            nav.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            ListBoxItem item = Entry(nav);
            AutomationProperties.SetName(item, name);
            Nav.Items.Add(item);

            DockPanel page = new DockPanel { IsVisible = false };
            TextBlock heading = new TextBlock { Text = name, FontSize = 26, FontWeight = FontWeight.SemiBold, Margin = new Thickness(16, 8, 16, 12) };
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
            page.Children.Add(new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            pages.Add(page);
            Pages.Children.Add(page);
            return stack;
        }

        // Sidebar and list entry as in Windows 11 Settings: a soft fill and a short accent bar, not a solid accent block.
        static ListBoxItem Entry(object content)
        {
            ListBoxItem item = new ListBoxItem { Content = content, Height = 36, MinHeight = 0, MinWidth = 0, Margin = new Thickness(0, 2), Padding = new Thickness(0) };
            item.Template = new FuncControlTemplate<ListBoxItem>((owner, scope) =>
            {
                Rectangle pill = new Rectangle
                {
                    Name = "Pill", Width = 3, Height = 16, RadiusX = 1.5, RadiusY = 1.5, HorizontalAlignment = HorizontalAlignment.Left
                }.Brush(Shape.FillProperty, "AccentMark");
                // The theme paints selection and hover on the presenter of this name, as a second, square box inside
                // ours. Local values win over its styles.
                ContentPresenter presenter = new ContentPresenter
                {
                    Name = "PART_ContentPresenter", Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0)
                };
                presenter.Bind(ContentPresenter.ContentProperty, owner.GetObservable(ContentControl.ContentProperty));
                presenter.RegisterInNameScope(scope);
                Grid grid = new Grid();
                grid.Children.Add(pill);
                grid.Children.Add(presenter);
                pill.RegisterInNameScope(scope);
                Border back = new Border { Name = "Back", CornerRadius = new CornerRadius(4), Child = grid };
                back.RegisterInNameScope(scope);
                return back;
            });
            // Set by styles only, never in the template: a local value would win over the states below.
            item.Styles.Add(Part("Back", x => x, Border.BackgroundProperty, Brushes.Transparent));
            item.Styles.Add(Part("Pill", x => x, Visual.IsVisibleProperty, false));
            item.Styles.Add(Part("Back", x => x.Class(":pointerover"), Border.BackgroundProperty, Resource("SubtleSecondary")));
            item.Styles.Add(Part("Back", x => x.Class(":selected"), Border.BackgroundProperty, Resource("SubtleSecondary")));
            item.Styles.Add(Part("Back", x => x.Class(":selected").Class(":pointerover"), Border.BackgroundProperty, Resource("SubtleTertiary")));
            item.Styles.Add(Part("Pill", x => x.Class(":selected"), Visual.IsVisibleProperty, true));
            return item;
        }

        static DynamicResourceExtension Resource(string key) => new DynamicResourceExtension(key);

        static Style Part(string part, Func<Selector, Selector> state, AvaloniaProperty property, object value)
        {
            Style style = new Style(x => state(x.OfType<ListBoxItem>()).Template().Name(part));
            style.Setters.Add(new Setter(property, value));
            return style;
        }

        // A list whose entries look like the sidebar's. Fill it with AddEntry.
        static ListBox NewList(double height) => new ListBox { Height = height, Margin = new Thickness(0, 8), Background = Brushes.Transparent };

        static void AddEntry(ListBox list, string text)
        {
            ListBoxItem item = Entry(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis });
            item.Tag = text;
            AutomationProperties.SetName(item, text);
            list.Items.Add(item);
        }

        static string Chosen(ListBox list) => (list.SelectedItem as ListBoxItem)?.Tag as string;

        static int IndexOf(ListBox list, string text)
        {
            for (int i = 0; i < list.Items.Count; i++)
                if (((ListBoxItem)list.Items[i]).Tag as string == text) return i;
            return -1;
        }

        static TextBlock Sub(string text) => new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap }
            .Brush(TextBlock.ForegroundProperty, "TextSecondary");

        StackPanel NewCard(Panel page)
        {
            StackPanel rows = new StackPanel();
            page.Children.Add(Ui.Card(rows, new Thickness(16, 4)));
            return rows;
        }

        // Adds a row to a card, with a separator above every row but the first.
        static void AddRow(Panel card, Control row)
        {
            if (card.Children.Count > 0) card.Children.Add(Ui.Separator());
            card.Children.Add(row);
        }

        Control Titles(string title, string sub)
        {
            StackPanel s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 12, 6) };
            s.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
            if (sub != null) s.Children.Add(Sub(sub));
            return s;
        }

        // Title (with description) on the left, a control on the right.
        DockPanel PairRow(Panel card, string title, string sub, Control control)
        {
            DockPanel row = new DockPanel { MinHeight = 56 };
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

        ToggleSwitch SwitchRow(Panel card, string title, string sub)
        {
            ToggleSwitch box = Ui.Switch();
            PairRow(card, title, sub, box);
            return box;
        }

        Choice Choice(params string[] items)
        {
            Choice box = new Choice { Width = 240, VerticalAlignment = VerticalAlignment.Center };
            foreach (string item in items) box.Items.Add(item);
            return box;
        }

        static Button NewButton(string text, Action click, bool accent = false)
        {
            Button b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
            if (accent) b.Classes.Add("accent");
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
            box.SelectedIndex = (int)Math.Min(value, (uint)(box.ItemCount - 1));
        }

        Task<bool> Confirm(string question) => Dialog.Confirm(this, question);

        void Info(string text) { _ = Dialog.Info(this, text); }
    }
}
