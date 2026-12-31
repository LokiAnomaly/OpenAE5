// The equalizer as a curve: 10 bands from left to right, +-12 dB, shifted by the preamp.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenAE5.Desktop
{
    class EqCurve : Control
    {
        static readonly StyledProperty<IBrush> LineProperty = AvaloniaProperty.Register<EqCurve, IBrush>("Line");
        static readonly StyledProperty<IBrush> GridProperty = AvaloniaProperty.Register<EqCurve, IBrush>("Grid");

        readonly float[] bands = new float[10];
        float preamp;
        bool on = true;

        static EqCurve() { AffectsRender<EqCurve>(LineProperty, GridProperty, IsEffectivelyEnabledProperty); }

        public EqCurve()
        {
            Focusable = false;
            AutomationProperties.SetName(this, L.T("eq.curve"));
            this.Brush(LineProperty, "AccentMark").Brush(GridProperty, "TextSecondary");
        }

        public void SetBand(int i, float db) { bands[i] = db; InvalidateVisual(); }
        public void SetPreamp(float db) { preamp = db; InvalidateVisual(); }
        public bool Active { set { on = value; InvalidateVisual(); } }

        public override void Render(DrawingContext g)
        {
            double pad = 8, w = Bounds.Width, h = Bounds.Height - 2 * pad, mid = pad + h / 2;
            IBrush line = GetValue(LineProperty), back = GetValue(GridProperty);
            if (w <= 0 || h <= 0) return;
            Pen grid = new Pen(back, 0.5);
            foreach (double y in new[] { pad, mid, pad + h }) g.DrawLine(grid, new Point(0, y), new Point(w, y));

            Point[] p = new Point[bands.Length];
            for (int i = 0; i < bands.Length; i++)
            {
                double db = Math.Max(-12.0, Math.Min(12.0, bands[i] + preamp));
                p[i] = new Point(w * (i + 0.5) / bands.Length, mid - db / 12 * h / 2);
            }

            StreamGeometry shape = new StreamGeometry();
            using (StreamGeometryContext c = shape.Open())
            {
                c.BeginFigure(p[0], false);
                for (int i = 0; i < p.Length - 1; i++)
                {
                    Point before = p[Math.Max(0, i - 1)], after = p[Math.Min(p.Length - 1, i + 2)];
                    c.CubicBezierTo(p[i] + (p[i + 1] - before) * 0.1, p[i + 1] - (after - p[i]) * 0.1, p[i + 1]);
                }
                c.EndFigure(false);
            }
            g.DrawGeometry(null, new Pen(IsEffectivelyEnabled && on ? line : back, 2), shape);
        }
    }
}
