// Small pieces shared by the settings window, the quick panel and the dialogs.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace OpenAE5.Desktop
{
    static class Ui
    {
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        // Follows the resource through theme and accent changes.
        public static T Brush<T>(this T control, AvaloniaProperty property, string key) where T : Control
        {
            control.Bind(property, control.GetResourceObservable(key));
            return control;
        }

        public static Border Card(Control child, Thickness padding) => new Border
        {
            Child = child, Padding = padding, Margin = new Thickness(0, 0, 0, 8),
            CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1)
        }.Brush(Border.BackgroundProperty, "CardFill").Brush(Border.BorderBrushProperty, "CardStroke");

        public static Control Separator() => new Border { Height = 1 }.Brush(Border.BackgroundProperty, "CardStroke");

        public static ToggleSwitch Switch() => new ToggleSwitch
        {
            OnContent = null, OffContent = null, MinWidth = 0,
            Width = 40,   // the track's width: the theme otherwise keeps empty label space to its right
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };

        // Runs `changed` for a change by mouse, keyboard or screen reader alike; callers check loading/syncing.
        public static void OnToggle(ToggleButton box, Action changed) => box.IsCheckedChanged += delegate { changed(); };
    }

    // The wheel scrolls the page; on a closed, focused box it would change the card setting instead.
    class Choice : ComboBox
    {
        protected override Type StyleKeyOverride => typeof(ComboBox);

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            if (IsDropDownOpen) base.OnPointerWheelChanged(e);
        }
    }
}
