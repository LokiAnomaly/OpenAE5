// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// Effects and Microphone pages.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System.Collections.Generic;
using System.Globalization;
using OpenAE5.Com;

namespace OpenAE5.Desktop
{
    partial class MainWindow
    {
        // Controls of each effect, so they can be greyed out when the card refuses it (X-Bass on speakers).
        readonly Dictionary<uint, List<Control>> fxControls = new Dictionary<uint, List<Control>>();
        // At least one Acoustic Engine effect must stay on (all off flips the card into Direct Mode).
        readonly Dictionary<uint, ToggleSwitch> acousticToggles = new Dictionary<uint, ToggleSwitch>();
        readonly List<uint> refusedFx = new List<uint>();
        Control[] svStrength;   // Smart Volume's Strength only works in Normal mode
        ComboBox svMode;

        struct FxSliderDef
        {
            public string Name; public uint ParamId; public float Min, Max; public int Scale;
            public FxSliderDef(string name, uint paramId, float min, float max, int scale)
            { Name = name; ParamId = paramId; Min = min; Max = max; Scale = scale; }
        }
        struct EffectDef
        {
            public string Name; public uint Feature; public FxSliderDef[] Sliders; public bool HasMode;
            public EffectDef(string name, uint feature, FxSliderDef[] sliders, bool hasMode)
            { Name = name; Feature = feature; Sliders = sliders; HasMode = hasMode; }
        }
        static readonly EffectDef[] Effects =
        {
            new EffectDef(L.K("effects.surround"), Feature.Cmss3d, new[] { new FxSliderDef(L.K("effects.immersion"), FxParam.Strength, 0f, 1f, 100) }, false),
            new EffectDef(L.K("effects.crystalizer"), Feature.Crystalizer, new[] { new FxSliderDef(L.K("effects.level"), FxParam.Strength, 0f, 1f, 100) }, false),
            new EffectDef(L.K("effects.bass"), Feature.XBass, new[] { new FxSliderDef(L.K("common.strength"), FxParam.Strength, 0f, 1f, 100), new FxSliderDef(L.K("effects.frequency"), FxParam.XBassFreq, 10f, 1000f, 1) }, false),
            new EffectDef(L.K("common.smart_volume"), Feature.SmartVolume, new[] { new FxSliderDef(L.K("common.strength"), FxParam.Strength, 0f, 1f, 100) }, true),
            new EffectDef(L.K("effects.dialog"), Feature.DialogPlus, new[] { new FxSliderDef(L.K("common.strength"), FxParam.Strength, 0f, 1f, 100) }, false),
        };

        struct MicRangeDef
        {
            public string Name; public uint ParamId; public float Min, Max, Step, Display; public string NumFmt, Unit;
            public MicRangeDef(string name, uint paramId, float min, float max, float step, float display, string numFmt, string unit)
            { Name = name; ParamId = paramId; Min = min; Max = max; Step = step; Display = display; NumFmt = numFmt; Unit = unit; }
        }
        struct MicDef
        {
            public string Name; public uint Feature; public MicRangeDef[] Ranges;
            public MicDef(string name, uint feature, MicRangeDef[] ranges) { Name = name; Feature = feature; Ranges = ranges; }
        }
        static readonly MicDef[] MicEffects =
        {
            new MicDef(L.K("mic.noise"), Feature.NoiseReduction, new[] { new MicRangeDef(L.K("common.strength"), MicParam.Strength, 0f, 1f, 0.01f, 100f, "0", "%") }),
            new MicDef(L.K("mic.echo"), Feature.Aec, new MicRangeDef[0]),
            new MicDef(L.K("common.smart_volume"), Feature.MicSmartVolume, new[] { new MicRangeDef(L.K("common.strength"), MicParam.Strength, 0f, 1f, 0.01f, 100f, "0", "%") }),
            new MicDef(L.K("mic.voice_morph"), Feature.VoiceFx, new[]
            {
                new MicRangeDef(L.K("mic.formant1"), MicParam.Formant1, 200f, 800f, 1f, 1f, "0", " Hz"),
                new MicRangeDef(L.K("mic.formant2"), MicParam.Formant2, 800f, 1800f, 1f, 1f, "0", " Hz"),
                new MicRangeDef(L.K("mic.formant3"), MicParam.Formant3, 1600f, 2750f, 1f, 1f, "0", " Hz"),
                new MicRangeDef(L.K("mic.pitch"), MicParam.PitchMod, 0.25f, 4f, 0.01f, 1f, "0.00", "x"),
                new MicRangeDef(L.K("mic.envelope"), MicParam.EnvelopeMod, 0.4f, 2f, 0.01f, 1f, "0.00", "x"),
                new MicRangeDef(L.K("mic.variability"), MicParam.PitchVariability, -1f, 5f, 0.01f, 1f, "0.00", ""),
                new MicRangeDef(L.K("mic.quiver"), MicParam.QuiverDepth, 0f, 0.2f, 0.005f, 1f, "0.000", ""),
                new MicRangeDef(L.K("mic.contour"), MicParam.ContourDepth, 0f, 0.4f, 0.005f, 1f, "0.000", ""),
            }),
        };

        void BuildEffectsPage()
        {
            StackPanel page = NewPage(L.T("common.effects"), "\uE945",
                NewButton(L.T("effects.reset"), delegate { ResetToDefaults(Profiles.EffectItems, "Effects"); }));
            effectsBody = pages[pages.Count - 1];
            AddSbxSwitch(NewCard(page));
            foreach (EffectDef def in Effects)
            {
                StackPanel card = NewCard(page);
                AddEffectSwitch(card, def.Name, def.Feature);
                foreach (FxSliderDef sl in def.Sliders) AddFxSlider(card, def.Name, sl, def.Feature);
                if (def.HasMode) AddSmartVolumeMode(card, def.Feature);
            }
        }

        void AddSbxSwitch(Panel card)
        {
            ToggleSwitch box = SwitchRow(card, L.T("effects.sbx"), L.T("effects.sbx_sub"));
            AutomationProperties.SetName(box, L.T("effects.sbx"));
            Ui.OnToggle(box, delegate
            {
                if (loading) return;
                bool on = box.IsChecked == true;
                Session.Run("SBX Profile", delegate { return "SBX Profile" + (Card.SetSbx(on) ? " on" : " off"); }, null);
            });
            appliers.Add(delegate(CardState s)
            {
                box.IsEnabled = s.HasSbx && !s.Direct;
                if (s.HasSbx) box.IsChecked = s.Sbx;
            });
        }

        void BuildMicrophonePage()
        {
            StackPanel page = NewPage(L.T("common.microphone"), "\uE720",
                NewButton(L.T("effects.reset"), delegate { ResetToDefaults(Profiles.MicItems, "Microphone"); }));
            microphoneBody = pages[pages.Count - 1];
            foreach (MicDef def in MicEffects)
            {
                StackPanel card = NewCard(page);
                AddEffectSwitch(card, def.Name, def.Feature);
                foreach (MicRangeDef r in def.Ranges) AddRangeSlider(card, def.Name, r, def.Feature);
            }
        }

        static bool IsMicFeature(uint feature)
        {
            return feature == Feature.NoiseReduction || feature == Feature.Aec
                || feature == Feature.MicSmartVolume || feature == Feature.VoiceFx;
        }

        static bool IsAcousticEngine(uint feature)
        {
            return feature == Feature.Cmss3d || feature == Feature.Crystalizer || feature == Feature.XBass
                || feature == Feature.SmartVolume || feature == Feature.DialogPlus;
        }

        // Playback and microphone both have a Smart Volume, so log lines say which one (and for playback, the output).
        string LogName(bool mic, string name)
        {
            if (mic) return "Microphone " + name;
            return "Playback " + name + OutputSuffix();
        }

        string OutputSuffix()
        {
            return activeOutput == Card.Headphones ? " (Headphones)" : activeOutput == Card.Speakers ? " (Speakers)" : "";
        }

        void AddEffectSwitch(Panel card, string name, uint feature)
        {
            ToggleSwitch box = SwitchRow(card, L.T(name), null);
            bool mic = IsMicFeature(feature);
            AutomationProperties.SetName(box, L.F(mic ? L.K("spoken.microphone") : L.K("spoken.playback"), L.T(name)));
            Ui.OnToggle(box, delegate
            {
                if (loading) return;
                bool on = box.IsChecked == true;
                UpdateAcousticLock();
                string label = LogName(mic, L.En(name));
                Session.Run(label, delegate
                {
                    bool back = mic ? Card.SetMicEffect(feature, on) : Card.SetBool(feature, FxParam.Enable, on);
                    return label + (back ? " on" : " off");
                }, null);
            });
            appliers.Add(delegate(CardState s) { uint raw; if (s.TryRaw(feature, FxParam.Enable, out raw)) box.IsChecked = raw != 0; });
            if (IsAcousticEngine(feature)) acousticToggles[feature] = box;
            Reg(feature, box);
        }

        // label | slider | value. Positions are whole numbers; `text` turns a position into what is shown.
        // The card write waits for a drag to end; `commit` runs on the UI thread and posts it.
        Slider AddSliderRow(Panel card, string name, string spoken, int min, int max, Func<int, string> text, Action<int> commit, out Control[] parts)
        {
            Grid row = new Grid { MinHeight = 40 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            TextBlock label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Slider bar = NewSlider(min, max, spoken);
            bar.VerticalAlignment = VerticalAlignment.Center;
            TextBlock value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(bar, 1);
            Grid.SetColumn(value, 2);
            row.Children.Add(label);
            row.Children.Add(bar);
            row.Children.Add(value);
            card.Children.Add(row);

            Action show = delegate { value.Text = text((int)Math.Round(bar.Value)); };
            bar.ValueChanged += delegate { show(); };
            show();
            OnCommit(bar, delegate { commit((int)Math.Round(bar.Value)); });
            parts = new Control[] { label, bar, value };
            return bar;
        }

        static Slider NewSlider(int min, int max, string spoken)
        {
            Slider bar = new Slider
            {
                Minimum = min, Maximum = max, TickFrequency = 1, IsSnapToTickEnabled = true,
                SmallChange = 1, LargeChange = Math.Max(1, (max - min) / 10)
            };
            bar.Value = Math.Max(min, Math.Min(max, 0));
            AutomationProperties.SetName(bar, spoken);
            return bar;
        }

        readonly HashSet<Slider> dragging = new HashSet<Slider>();   // snapshots leave these alone

        void OnCommit(Slider bar, Action commit)
        {
            // Pointer events rather than the thumb's drag events: a press on the track drags too.
            bar.AddHandler(InputElement.PointerPressedEvent, (s, e) =>
            {
                if (e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed) dragging.Add(bar);
            }, RoutingStrategies.Tunnel);
            void Released() { if (dragging.Remove(bar) && !loading) commit(); }
            bar.AddHandler(InputElement.PointerReleasedEvent, (s, e) => Released(), RoutingStrategies.Bubble, true);
            bar.AddHandler(InputElement.PointerCaptureLostEvent, (s, e) => Released(), RoutingStrategies.Bubble, true);
            bar.ValueChanged += delegate { if (!loading && !dragging.Contains(bar)) commit(); };
        }

        void Bind(Slider bar, uint feature, uint paramId, Func<float, int> position)
        {
            appliers.Add(delegate(CardState s)
            {
                uint raw;
                if (!dragging.Contains(bar) && s.TryRaw(feature, paramId, out raw)) bar.Value = position(CardState.AsFloat(raw));
            });
        }

        static void WriteFloat(uint feature, uint paramId, string name, float v)
        {
            Session.Write(feature.ToString("X8") + "/" + paramId, name, delegate { Card.SetFloat(feature, paramId, v); });
        }

        // Scale 100 for 0..1 parameters, 1 for Hz.
        void AddFxSlider(Panel card, string effect, FxSliderDef d, uint feature)
        {
            Control[] parts;
            Slider bar = AddSliderRow(card, L.T(d.Name), L.F("spoken.playback", L.F("spoken.pair", L.T(effect), L.T(d.Name))),
                (int)Math.Round(d.Min * d.Scale), (int)Math.Round(d.Max * d.Scale),
                delegate(int p) { return p.ToString(CultureInfo.InvariantCulture) + (d.Scale == 100 ? "%" : " Hz"); },
                delegate(int p) { WriteFloat(feature, d.ParamId, "Playback " + L.En(effect) + " " + L.En(d.Name), p / (float)d.Scale); },
                out parts);
            Bind(bar, feature, d.ParamId, delegate(float v) { return (int)Math.Round(v * d.Scale); });
            if (feature == Feature.SmartVolume && d.ParamId == FxParam.Strength) svStrength = parts;
            Reg(feature, parts);
        }

        void AddRangeSlider(Panel card, string effect, MicRangeDef d, uint feature)
        {
            Func<int, float> value = delegate(int p) { return Math.Min(d.Max, d.Min + p * d.Step); };
            Control[] parts;
            Slider bar = AddSliderRow(card, L.T(d.Name), L.F("spoken.microphone", L.F("spoken.pair", L.T(effect), L.T(d.Name))),
                0, (int)Math.Round((d.Max - d.Min) / d.Step),
                delegate(int p) { return (value(p) * d.Display).ToString(d.NumFmt, CultureInfo.InvariantCulture) + d.Unit; },
                delegate(int p) { WriteFloat(feature, d.ParamId, "Microphone " + L.En(effect) + " " + L.En(d.Name), value(p)); },
                out parts);
            Bind(bar, feature, d.ParamId, delegate(float v) { return (int)Math.Round((v - d.Min) / d.Step); });
            Reg(feature, parts);
        }

        void AddSmartVolumeMode(Panel card, uint feature)
        {
            ComboBox box = Choice(L.T("effects.mode_normal"), L.T("effects.mode_loud"), L.T("effects.mode_night"));
            DockPanel row = PairRow(card, L.T("effects.mode"), null, box);
            AutomationProperties.SetName(box, L.F("spoken.playback", L.T("effects.smart_volume_mode")));
            box.SelectionChanged += delegate
            {
                UpdateSmartVolumeStrength();
                if (loading || box.SelectedIndex < 0) return;
                uint v = (uint)box.SelectedIndex;
                string label = L.ToEnglish((string)box.SelectedItem);
                string what = LogName(false, "Smart Volume mode");
                Session.Run(what, delegate { Card.SetDword(feature, FxParam.SmartVolMode, v); return what + ": " + label; }, null);
            };
            svMode = box;
            appliers.Add(delegate(CardState s) { uint raw; if (s.TryRaw(feature, FxParam.SmartVolMode, out raw)) Select(box, raw); });
            Reg(feature, row);
        }

        void Reg(uint feature, params Control[] controls)
        {
            List<Control> l;
            if (!fxControls.TryGetValue(feature, out l)) { l = new List<Control>(); fxControls[feature] = l; }
            l.AddRange(controls);
        }

        void UpdateSmartVolumeStrength()
        {
            if (svStrength == null || svMode == null) return;
            bool on = !refusedFx.Contains(Feature.SmartVolume) && svMode.SelectedIndex == 0;
            foreach (Control c in svStrength) c.IsEnabled = on;
        }

        void UpdateAcousticLock()
        {
            ToggleSwitch lastOn = null; int on = 0;
            foreach (KeyValuePair<uint, ToggleSwitch> kv in acousticToggles)
                if (!refusedFx.Contains(kv.Key) && kv.Value.IsChecked == true) { on++; lastOn = kv.Value; }
            foreach (KeyValuePair<uint, ToggleSwitch> kv in acousticToggles)
                kv.Value.IsEnabled = !refusedFx.Contains(kv.Key) && !(on == 1 && kv.Value == lastOn);
        }

        void ShowAvailability(CardState s)
        {
            refusedFx.Clear();
            refusedFx.AddRange(s.Refused);
            foreach (KeyValuePair<uint, List<Control>> kv in fxControls)
                foreach (Control c in kv.Value)
                {
                    bool ruledBelow = (c is ToggleSwitch && acousticToggles.ContainsKey(kv.Key)) || (svStrength != null && Array.IndexOf(svStrength, c) >= 0);
                    if (!ruledBelow) c.IsEnabled = !refusedFx.Contains(kv.Key);
                }
            // Like Command, X-Bass that is not available shows as off, whatever the card still holds. Nothing is written.
            ToggleSwitch bass;
            if (refusedFx.Contains(Feature.XBass) && acousticToggles.TryGetValue(Feature.XBass, out bass)) bass.IsChecked = false;
            UpdateAcousticLock();
            UpdateSmartVolumeStrength();
        }

        void ResetToDefaults(List<Profiles.Item> items, string what)
        {
            Session.Run("Reset", delegate
            {
                int failed = Profiles.ResetToDefaults(items);
                return failed == 0 ? what + " reset to defaults" : what + ": " + failed + " of " + items.Count + " values could not be reset";
            }, null);
        }
    }
}
