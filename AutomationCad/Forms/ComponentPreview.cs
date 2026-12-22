using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    /// <summary>The picked component of the toolbox, large: its picture with its terminals, how often this project has it, and
    /// the part numbers of the database that are drawn with it. A drag puts it on the sheet.</summary>
    public class ComponentPreview : Control
    {
        private SymbolDef def;
        private string detail = "";
        private Point down = Point.Empty;

        public ComponentPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 168;
        }

        public void ShowSymbol(SymbolDef d, Project p)
        {
            def = d;
            Visible = d != null;
            if (d == null) return;
            List<string> parts = new List<string>();
            if (p != null)
            {
                int n = Usage.SymbolInProject(p, d.Id).Count;
                parts.Add(n == 0 ? L.T("not used in this project") : string.Format(L.T("{0} times in this project"), n));
            }
            parts.Add(string.Format(L.T("{0} terminals"), d.Pins.Count));
            List<string> numbers = App.Lib.Components.Where(c => string.Equals(c.Symbol, d.Id, StringComparison.OrdinalIgnoreCase)).Select(c => c.PartNo).ToList();
            if (numbers.Count > 0) parts.Add(string.Join(", ", numbers.Take(3)) + (numbers.Count > 3 ? " ..." : ""));
            detail = string.Join("  \u00b7  ", parts);
            Cursor = Cursors.Hand;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Looks.ParentBack(this))) g.FillRectangle(b, ClientRectangle);
            if (def == null) return;
            RectangleF box = new RectangleF(8, 4, Width - 17, Height - 48);
            Theme.FillRound(g, Theme.Surface2, box, 10);
            TextRenderer.DrawText(g, def.Name.Get(L.Lang), Theme.FontBold, new Rectangle(8, Height - 42, Width - 16, 20), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, detail, Theme.FontSmall, new Rectangle(8, Height - 23, Width - 16, 18), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            RectangleF r = def.LocalBounds;
            foreach (PinDef p in def.Pins) r = RectangleF.Union(r, new RectangleF(p.X - 0.5f, p.Y - 0.5f, 1, 1));
            r.Inflate(2, 2);
            float zoom = Math.Min(9f, Math.Min((box.Width - 12) / r.Width, (box.Height - 12) / r.Height));
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(box);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(box.X + box.Width / 2, box.Y + box.Height / 2);
                g.ScaleTransform(zoom, zoom);
                g.TranslateTransform(-(r.X + r.Width / 2), -(r.Y + r.Height / 2));
                float line = Math.Max(Renderer.SymbolWidth, 1f / zoom);
                foreach (Entity ent in def.Graphics) Renderer.DrawEntity(g, ent, false, line, Theme.Text);
                float d = Math.Max(0.9f, 4f / zoom);
                using (SolidBrush pin = new SolidBrush(Theme.AccentText))
                    foreach (PinDef p in def.Pins) g.FillEllipse(pin, p.X - d / 2, p.Y - d / 2, d, d);
            }
            finally { g.Restore(st); }
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left ? e.Location : Point.Empty; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (def == null || down.IsEmpty || e.Button != MouseButtons.Left || Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) < 8) return;
            down = Point.Empty;
            DoDragDrop(new DataObject(CadCanvas.DragSymbol, def.Id), DragDropEffects.Copy);
        }
    }
}
