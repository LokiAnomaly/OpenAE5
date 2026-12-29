// Shows a hotkey; with the keyboard focus, the next key combination replaces it. Backspace or Delete clears it.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Keys = System.Windows.Forms.Keys;

namespace OpenAE5.Desktop
{
    class HotkeyBox : Button
    {
        Hotkey value;
        public event EventHandler Changed;

        protected override Type StyleKeyOverride => typeof(Button);

        public HotkeyBox()
        {
            Width = 240;
            HorizontalContentAlignment = HorizontalAlignment.Center;
            Click += delegate { Focus(); };
            GotFocus += delegate { Show(); };
            LostFocus += delegate { Show(); };
            // Before the button sees it, so that Space and Enter can be part of a combination.
            AddHandler(KeyDownEvent, Press, RoutingStrategies.Tunnel);
            AddHandler(KeyUpEvent, (s, e) => { if (e.Key != Key.Tab && e.Key != Key.Escape) e.Handled = true; }, RoutingStrategies.Tunnel);
        }

        public Hotkey Value { get { return value; } set { this.value = value; Show(); } }

        void Show()
        {
            Content = value.IsNone ? L.T(IsFocused ? L.K("auto.press_keys") : L.K("auto.no_key")) : value.ToString();
        }

        void Set(Hotkey k)
        {
            Value = k;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        void Press(object sender, KeyEventArgs e)
        {
            Key key = e.Key;
            if (key == Key.Tab || key == Key.Escape) return;   // keep keyboard navigation
            e.Handled = true;
            KeyModifiers m = e.KeyModifiers;
            if ((key == Key.Back || key == Key.Delete) && m == KeyModifiers.None) { Set(new Hotkey()); return; }
            uint mods = ((m & KeyModifiers.Control) != 0 ? Hotkey.Control : 0) | ((m & KeyModifiers.Alt) != 0 ? Hotkey.Alt : 0)
                      | ((m & KeyModifiers.Shift) != 0 ? Hotkey.Shift : 0);
            // The two key enums use the same names apart from letter case. Lone left/right modifiers have no match.
            if (!Enum.TryParse(key.ToString(), true, out Keys k)) return;
            if (Hotkey.Acceptable(mods, k)) Set(new Hotkey(mods, k));
        }
    }
}
