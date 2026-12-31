// Message and question boxes in the app's theme.

using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace OpenAE5.Desktop
{
    static class Dialog
    {
        public static Task Info(Window owner, string text)
        {
            Button ok = NewButton(L.T("dialog.ok"));
            ok.IsDefault = ok.IsCancel = true;
            return Show(owner, text, "\uE946", ok, ok);
        }

        // "No" has the focus, so Enter or Escape never confirms by accident.
        public static Task<bool> Confirm(Window owner, string question)
        {
            Button yes = NewButton(L.T("dialog.yes")), no = NewButton(L.T("dialog.no"));
            no.IsDefault = no.IsCancel = true;
            return Show(owner, question, "\uE7BA", no, yes, no);
        }

        static Button NewButton(string text) => new Button
        {
            Content = text, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center
        };

        // True if the dialog was closed with a button other than the one that cancels.
        static Task<bool> Show(Window owner, string text, string glyph, Button focused, params Button[] buttons)
        {
            Window window = new Window
            {
                Title = "OpenAE5", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false,
                CanMinimize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Icon = owner.Icon
            };
            Backdrop.Prepare(window);

            TextBlock icon = new TextBlock { Text = glyph, FontFamily = Ui.Icons, FontSize = 28, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top }
                .Brush(TextBlock.ForegroundProperty, "AccentMark");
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
                    window.Close(!button.IsCancel);
                };
                bar.Children.Add(button);
            }
            focused.Classes.Add("accent");

            StackPanel root = new StackPanel();
            root.Children.Add(message);
            root.Children.Add(bar);
            window.Content = root;
            window.Opened += delegate { focused.Focus(); };
            return window.ShowDialog<bool>(owner);
        }
    }
}
