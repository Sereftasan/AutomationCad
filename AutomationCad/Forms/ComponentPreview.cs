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
        private string key = "", title = "";
        private int rot;
        private bool mirror;
        private string detail = "", link = "";
        private Rectangle linkAt;
        /// <summary>The count was clicked: show the places.</summary>
        public event EventHandler UsesClicked;
        public int UseCount { get; private set; }
        private Point down = Point.Empty;

        public ComponentPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 186;
        }

        /// <summary>placed: the component with the direction it was picked in (Placing.Key).</summary>
        public void ShowSymbol(SymbolDef d, Project p, string placed = null)
        {
            def = d;
            key = placed ?? (d == null ? "" : d.Id);
            Placing.Split(key, out rot, out mirror);
            Placing way = d == null ? null : d.Placings.FirstOrDefault(x => x.Rot == rot && x.Mirror == mirror);
            title = d == null ? "" : (way != null ? way.Name : d.Name).Get(L.Lang);
            Visible = d != null;
            if (d == null) return;
            List<string> parts = new List<string>();
            if (p != null)
            {
                int n = UseCount = Usage.SymbolInProject(p, d.Id, way != null ? key : null).Count;
                link = n == 0 ? L.T("not in this project - look in the others") : n == 1 ? L.T("once in this project - show it") : string.Format(L.T("{0} times in this project - show them"), n);
            }
            else link = "";
            parts.Add(d.Pins.Count == 1 ? L.T("1 connection point") : string.Format(L.T("{0} connection points"), d.Pins.Count));
            List<string> numbers = App.Lib.Components.Where(c => string.Equals(c.Symbol, d.Id, StringComparison.OrdinalIgnoreCase)).Select(c => c.PartNo).ToList();
            if (numbers.Count > 0) parts.Add(string.Join(", ", numbers.Take(3)) + (numbers.Count > 3 ? " ..." : ""));
            detail = string.Join("  \u00b7  ", parts);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Looks.ParentBack(this))) g.FillRectangle(b, ClientRectangle);
            if (def == null) return;
            RectangleF box = new RectangleF(8, 4, Width - 17, Height - 66);
            Theme.FillRound(g, Theme.Surface2, box, 10);
            TextRenderer.DrawText(g, title, Theme.FontBold, new Rectangle(8, Height - 60, Width - 16, 20), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, detail, Theme.FontSmall, new Rectangle(8, Height - 41, Width - 16, 18), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            linkAt = link == "" ? Rectangle.Empty : new Rectangle(8, Height - 23, Math.Min(Width - 16, TextRenderer.MeasureText(link, Theme.FontSmall).Width + 4), 18);
            if (link != "") TextRenderer.DrawText(g, link, Theme.FontSmall, linkAt, Theme.AccentText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            RectangleF r = def.LocalBounds;
            foreach (PinDef p in def.Pins) r = RectangleF.Union(r, new RectangleF(p.X - 0.5f, p.Y - 0.5f, 1, 1));
            r.Inflate(2, 2);
            float zoom = Math.Min(9f, Math.Min((box.Width - 12) / (rot % 180 != 0 ? r.Height : r.Width), (box.Height - 12) / (rot % 180 != 0 ? r.Width : r.Height)));
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(box);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(box.X + box.Width / 2, box.Y + box.Height / 2);
                g.RotateTransform(rot);
                g.ScaleTransform(mirror ? -zoom : zoom, zoom);
                g.TranslateTransform(-(r.X + r.Width / 2), -(r.Y + r.Height / 2));
                float line = Math.Max(Renderer.SymbolWidth, 1f / zoom);
                foreach (Entity ent in def.Graphics) Renderer.DrawEntity(g, ent, false, line, Theme.Text);
                float d = Math.Max(0.9f, 4f / zoom);
                using (SolidBrush pin = new SolidBrush(Theme.AccentText))
                    foreach (PinDef p in def.Pins) g.FillEllipse(pin, p.X - d / 2, p.Y - d / 2, d, d);
            }
            finally { g.Restore(st); }
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left && !linkAt.Contains(e.Location) ? e.Location : Point.Empty; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && linkAt.Contains(e.Location) && UsesClicked != null) UsesClicked(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = linkAt.Contains(e.Location) ? Cursors.Hand : Cursors.SizeAll;
            if (def == null || down.IsEmpty || e.Button != MouseButtons.Left || Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) < 8) return;
            down = Point.Empty;
            DoDragDrop(new DataObject(CadCanvas.DragSymbol, key), DragDropEffects.Copy);
        }
    }
}
