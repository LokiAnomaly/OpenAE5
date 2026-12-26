// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The equalizer as a curve: 10 bands from left to right, +-12 dB, shifted by the preamp.

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenAE5.Wpf
{
    class EqCurve : Control
    {
        readonly float[] bands = new float[10];
        float preamp;
        bool on = true;

        public EqCurve()
        {
            Focusable = false;
            AutomationProperties.SetName(this, L.T("eq.curve"));
            SetResourceReference(ForegroundProperty, "AccentFillColorDefaultBrush");
            SetResourceReference(BorderBrushProperty, "TextFillColorSecondaryBrush");
            IsEnabledChanged += delegate { InvalidateVisual(); };
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == ForegroundProperty || e.Property == BorderBrushProperty) InvalidateVisual();   // theme change
        }

        public void SetBand(int i, float db) { bands[i] = db; InvalidateVisual(); }
        public void SetPreamp(float db) { preamp = db; InvalidateVisual(); }
        public bool Active { set { on = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext g)
        {
            double pad = 8, w = ActualWidth, h = ActualHeight - 2 * pad, mid = pad + h / 2;
            if (w <= 0 || h <= 0) return;
            Pen grid = new Pen(BorderBrush, 0.5);
            foreach (double y in new[] { pad, mid, pad + h }) g.DrawLine(grid, new Point(0, y), new Point(w, y));

            Point[] p = new Point[bands.Length];
            for (int i = 0; i < bands.Length; i++)
            {
                double db = Math.Max(-12.0, Math.Min(12.0, bands[i] + preamp));
                p[i] = new Point(w * (i + 0.5) / bands.Length, mid - db / 12 * h / 2);
            }

            StreamGeometry line = new StreamGeometry();
            using (StreamGeometryContext c = line.Open())
            {
                c.BeginFigure(p[0], false, false);
                for (int i = 0; i < p.Length - 1; i++)
                {
                    Point before = p[Math.Max(0, i - 1)], after = p[Math.Min(p.Length - 1, i + 2)];
                    c.BezierTo(p[i] + (p[i + 1] - before) * 0.1, p[i + 1] - (after - p[i]) * 0.1, p[i + 1], true, false);
                }
            }
            g.DrawGeometry(null, new Pen(IsEnabled && on ? Foreground : BorderBrush, 2), line);
        }
    }
}
