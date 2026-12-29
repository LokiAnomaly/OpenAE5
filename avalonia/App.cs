// The Avalonia application: theme, the few colours the app draws itself, and the tray controller.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;
using Avalonia.Threading;

namespace OpenAE5.Desktop
{
    class App : Application
    {
        public override void Initialize()
        {
            Name = "OpenAE5";
            Styles.Add(new Fluent2Theme());

            // Own keys, so that the look does not depend on the theme's internal resource names.
            Resources.ThemeDictionaries[ThemeVariant.Light] = Palette("#F3F3F3", "#B3FFFFFF", "#0F000000", "#9E000000", "#0A000000", "#06000000");
            Resources.ThemeDictionaries[ThemeVariant.Dark] = Palette("#202020", "#0DFFFFFF", "#19000000", "#C8FFFFFF", "#0FFFFFFF", "#0AFFFFFF");
        }

        static ResourceDictionary Palette(string window, string card, string stroke, string secondary, string hover, string pressed)
        {
            static SolidColorBrush B(string color) => new SolidColorBrush(Color.Parse(color));
            return new ResourceDictionary
            {
                ["WindowFallback"] = B(window), ["CardFill"] = B(card), ["CardStroke"] = B(stroke),
                ["TextSecondary"] = B(secondary), ["SubtleSecondary"] = B(hover), ["SubtleTertiary"] = B(pressed)
            };
        }

        public override void OnFrameworkInitializationCompleted()
        {
            ShowAccent();
            if (PlatformSettings != null) PlatformSettings.ColorValuesChanged += delegate { ShowAccent(); };
            ApplyTheme(AppSettings.Mode);
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) Program.Started(desktop);
            base.OnFrameworkInitializationCompleted();
        }

        // The Windows accent colour, for the sidebar mark, the equalizer curve and the swatch.
        void ShowAccent()
        {
            var color = PlatformSettings?.GetColorValues().AccentColor1 ?? Color.Parse("#0078D4");
            Resources["AccentMark"] = new SolidColorBrush(color);
        }

        public static void ApplyTheme(ThemeMode mode)
        {
            if (Current == null) return;
            Current.RequestedThemeVariant = mode == ThemeMode.Light ? ThemeVariant.Light
                                          : mode == ThemeMode.Dark ? ThemeVariant.Dark
                                          : ThemeVariant.Default;
        }
    }
}
