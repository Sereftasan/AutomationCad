using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using AutomationCad.Core;

namespace AutomationCad.Drawing
{
    /// <summary>
    /// What a page is drawn on: the screen or a printer (Graphics) or a PDF file (PdfPage). The renderer draws on it the same
    /// way, so the preview, the print and the PDF are the same picture. A Graphics can be given wherever a Surface is asked for.
    /// </summary>
    public abstract class Surface
    {
        public static implicit operator Surface(Graphics g) { return g == null ? null : new GdiSurface(g); }

        public abstract object Save();
        public abstract void Restore(object state);
        public abstract void TranslateTransform(float dx, float dy);
        public abstract void RotateTransform(float angle);
        public abstract void ScaleTransform(float sx, float sy);
        public abstract void DrawLine(Pen pen, float x1, float y1, float x2, float y2);
        public abstract void DrawLines(Pen pen, PointF[] points);
        public abstract void DrawPolygon(Pen pen, PointF[] points);
        public abstract void FillPolygon(Brush brush, PointF[] points);
        public abstract void DrawRectangle(Pen pen, float x, float y, float w, float h);
        public abstract void FillRectangle(Brush brush, float x, float y, float w, float h);
        public abstract void DrawEllipse(Pen pen, float x, float y, float w, float h);
        public abstract void FillEllipse(Brush brush, float x, float y, float w, float h);
        public abstract void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep);
        public abstract void DrawImage(Bitmap image, RectangleF at);
        public abstract float TextWidth(string text, Font font, StringFormat format);
        public abstract void DrawString(string text, Font font, Brush brush, float x, float y, StringFormat format);
        /// <summary>A place that leads to another page when clicked (a PDF only).</summary>
        public virtual void Link(RectangleF box, Xref.Place to) { }
    }

    internal class GdiSurface : Surface
    {
        private readonly Graphics g;
        public GdiSurface(Graphics g) { this.g = g; }
        public override object Save() { return g.Save(); }
        public override void Restore(object state) { g.Restore((GraphicsState)state); }
        public override void TranslateTransform(float dx, float dy) { g.TranslateTransform(dx, dy); }
        public override void RotateTransform(float angle) { g.RotateTransform(angle); }
        public override void ScaleTransform(float sx, float sy) { g.ScaleTransform(sx, sy); }
        public override void DrawLine(Pen pen, float x1, float y1, float x2, float y2) { g.DrawLine(pen, x1, y1, x2, y2); }
        public override void DrawLines(Pen pen, PointF[] points) { g.DrawLines(pen, points); }
        public override void DrawPolygon(Pen pen, PointF[] points) { g.DrawPolygon(pen, points); }
        public override void FillPolygon(Brush brush, PointF[] points) { g.FillPolygon(brush, points); }
        public override void DrawRectangle(Pen pen, float x, float y, float w, float h) { g.DrawRectangle(pen, x, y, w, h); }
        public override void FillRectangle(Brush brush, float x, float y, float w, float h) { g.FillRectangle(brush, x, y, w, h); }
        public override void DrawEllipse(Pen pen, float x, float y, float w, float h) { g.DrawEllipse(pen, x, y, w, h); }
        public override void FillEllipse(Brush brush, float x, float y, float w, float h) { g.FillEllipse(brush, x, y, w, h); }
        public override void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep) { g.DrawArc(pen, x, y, w, h, start, sweep); }
        public override void DrawImage(Bitmap image, RectangleF at) { g.DrawImage(image, at); }
        public override float TextWidth(string text, Font font, StringFormat format) { return g.MeasureString(text, font, new PointF(0, 0), format).Width; }
        public override void DrawString(string text, Font font, Brush brush, float x, float y, StringFormat format) { g.DrawString(text, font, brush, x, y, format); }
    }
}
