using System;
using System.Drawing;
using System.Windows.Forms;
using AutomationCad.Forms;

namespace AutomationCad.Drawing
{
    /// <summary>Thin modern scroll bar. Range and position are in page millimetres.</summary>
    public class SlimScrollBar : Control
    {
        public const int BarSize = 12;

        private readonly bool vertical;
        private double min, max = 1, view = 1, value;
        private bool hover, dragging;
        private float dragOffset;

        /// <summary>Raised when the user moves the bar.</summary>
        public event EventHandler Scrolled;

        public SlimScrollBar(bool vertical)
        {
            this.vertical = vertical;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.AroundSheet;
            TabStop = false;
        }

        public double Value { get { return value; } }

        public void SetRange(double minimum, double maximum, double viewSize, double position)
        {
            min = minimum;
            view = Math.Max(1e-6, viewSize);
            max = Math.Max(maximum, min + view);
            value = Clamp(position);
            Invalidate();
        }

        private double Clamp(double v) { return Math.Max(min, Math.Min(max - view, v)); }
        private float Track { get { return (vertical ? Height : Width) - 4; } }

        private RectangleF Thumb()
        {
            double range = max - min;
            if (range <= view * 1.0001 || Track <= 8) return RectangleF.Empty;
            float len = (float)Math.Max(28, Track * view / range);
            if (len >= Track) return RectangleF.Empty;
            float pos = 2 + (float)((value - min) / (range - view) * (Track - len));
            return vertical ? new RectangleF(3, pos, Width - 6, len) : new RectangleF(pos, 3, len, Height - 6);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.AroundSheet);
            RectangleF t = Thumb();
            if (!t.IsEmpty)
            {
                float mix = dragging ? 0.25f : hover ? 0.4f : 0.62f;
                Color c = Theme.Blend(Theme.SubText, Theme.AroundSheet, mix);
                Theme.FillRound(e.Graphics, c, t, Math.Min(t.Width, t.Height) / 2);
            }
            Theme.PaintCardCorners(this, e.Graphics);
        }

        private float Pos(MouseEventArgs e) { return vertical ? e.Y : e.X; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            RectangleF t = Thumb();
            if (t.IsEmpty) return;
            float start = vertical ? t.Y : t.X;
            if (t.Contains(e.Location))
            {
                dragging = true;
                dragOffset = Pos(e) - start;
                Capture = true;
                Invalidate();
                return;
            }
            // click beside the thumb: one page further
            value = Clamp(value + (Pos(e) < start ? -1 : 1) * view * 0.9);
            Raise();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            RectangleF t = Thumb();
            bool h = !t.IsEmpty && t.Contains(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            if (!dragging || t.IsEmpty) return;
            float len = vertical ? t.Height : t.Width;
            double frac = (Pos(e) - dragOffset - 2) / Math.Max(1, Track - len);
            value = Clamp(min + frac * (max - min - view));
            Raise();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            Invalidate();
        }

        private void Raise()
        {
            Invalidate();
            if (Scrolled != null) Scrolled(this, EventArgs.Empty);
        }
    }
}
