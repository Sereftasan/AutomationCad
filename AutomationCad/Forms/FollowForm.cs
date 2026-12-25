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
    /// <summary>
    /// Follow the wire (G): where the picked wire goes, over all pages - a picture of each place with the wire in it marked, the page, the
    /// connections it reaches. It follows what is picked in the drawing; a click on a place shows it there.
    /// </summary>
    public class FollowForm : Form
    {
        private class Cards : Panel
        {
            public Cards() { DoubleBuffered = true; AutoScroll = true; SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); }
        }
        private readonly Cards cards = new Cards();
        private readonly Label head = new Label();
        private List<Followed> wires = new List<Followed>();
        private Project project;
        private readonly Dictionary<FollowPlace, Bitmap> pictures = new Dictionary<FollowPlace, Bitmap>();
        private readonly List<KeyValuePair<Rectangle, FollowPlace>> hits = new List<KeyValuePair<Rectangle, FollowPlace>>();
        private const int Pad = 12, PictureHeight = 132, Most = 24;

        /// <summary>A place clicked: its page, the wires and parts there.</summary>
        public Action<Page, List<Entity>> Go;
        /// <summary>What is shown (tests): the wires.</summary>
        public List<Followed> Wires { get { return wires; } }

        public FollowForm()
        {
            Theme.Apply(this);
            Text = L.T("Follow the Wire");
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(430, 700);
            MinimumSize = new Size(320, 300);
            StartPosition = FormStartPosition.Manual;
            head.Height = 38;
            head.Font = Theme.FontBold;
            head.TextAlign = ContentAlignment.MiddleLeft;
            head.Padding = new Padding(12, 0, 0, 0);
            head.AutoEllipsis = true;
            head.UseMnemonic = false;
            cards.BackColor = Theme.Window;
            Ui.Add(this, head, DockStyle.Top);
            Ui.Add(this, cards, DockStyle.Fill);
            cards.BringToFront();
            cards.Paint += (s, e) => { e.Graphics.TranslateTransform(cards.AutoScrollPosition.X, cards.AutoScrollPosition.Y); Draw(e.Graphics); };
            cards.MouseClick += (s, e) => { FollowPlace f = At(e.Location); if (f != null && Go != null) Go(f.Page, f.Wires.Cast<Entity>().ToList()); };
            cards.MouseMove += (s, e) => cards.Cursor = At(e.Location) != null ? Cursors.Hand : Cursors.Default;
            cards.MouseWheel += (s, e) => cards.Invalidate();
            cards.Resize += (s, e) => { Forget(); cards.AutoScrollMinSize = new Size(0, Draw(null)); cards.Invalidate(); };
            FormClosing += delegate(object s, FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Hide(); };
        }

        private FollowPlace At(Point p)
        {
            p.Offset(-cards.AutoScrollPosition.X, -cards.AutoScrollPosition.Y);
            return hits.Where(h => h.Key.Contains(p)).Select(h => h.Value).FirstOrDefault();
        }

        private void Forget()
        {
            foreach (Bitmap b in pictures.Values) b.Dispose();
            pictures.Clear();
        }

        public void ShowWires(Project p, List<Followed> list)
        {
            // the place clicked here is picked in the drawing: the same wire stays as it is
            if (p == project && list.Count == 1 && wires.Count > 0 && list[0].Places.SelectMany(x => x.Wires).All(w => wires.Any(f => f.Places.Any(x => x.Wires.Contains(w))))) return;
            project = p;
            wires = list;
            Forget();
            head.Text = wires.Count == 0 ? L.T("Click a wire or a component in the drawing.")
                : wires.Count == 1 ? Title(wires[0]) : string.Format(L.T("{0}: {1} wires"), wires[0].From.Split(':')[0], wires.Count);
            cards.AutoScrollPosition = Point.Empty;
            cards.AutoScrollMinSize = new Size(0, Draw(null));
            cards.Invalidate();
        }

        private static string Title(Followed f)
        {
            return (f.Name != "" ? string.Format(L.T("Wire {0}"), f.Name) : L.T("Wire without a number")) + "   \u00B7   " +
                   (f.Places.Count == 1 ? L.T("only on this page") : string.Format(L.T("on {0} pages"), f.Places.Count));
        }

        /// <summary>Draws the places (or only measures them: null); the height they take.</summary>
        private int Draw(Graphics g)
        {
            if (g != null) hits.Clear();
            int y = 4, w = Math.Max(200, cards.ClientSize.Width - 2 * Pad);
            Rectangle sight = new Rectangle(0, -cards.AutoScrollPosition.Y, cards.ClientSize.Width, cards.ClientSize.Height);
            foreach (Followed f in wires)
            {
                if (wires.Count > 1)
                {
                    if (g != null) TextRenderer.DrawText(g, f.From + "   " + Title(f), Theme.FontBold, new Rectangle(Pad, y, w, 26), Theme.Text, Flags);
                    y += 30;
                }
                foreach (FollowPlace at in f.Places.Take(Most))
                {
                    Rectangle box = new Rectangle(Pad, y, w, PictureHeight + 48);
                    if (g != null && box.IntersectsWith(sight))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (GraphicsPath path = Theme.RoundRect(box, 8))
                        {
                            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                            using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, path);
                        }
                        g.SmoothingMode = SmoothingMode.Default;
                        TextRenderer.DrawText(g, at.Page.DisplayName, Theme.FontBold, new Rectangle(box.X + 8, box.Y + 4, w - 16, 20), Theme.Text, Flags);
                        TextRenderer.DrawText(g, at.Ends.Count == 0 ? "-" : string.Join("     ", at.Ends), Theme.Font, new Rectangle(box.X + 8, box.Y + 23, w - 16, 20), Theme.SubText, Flags);
                        g.DrawImageUnscaled(Picture(at, w - 12, PictureHeight - 6), box.X + 6, box.Y + 46);
                    }
                    if (g != null) hits.Add(new KeyValuePair<Rectangle, FollowPlace>(box, at));
                    y += box.Height + 10;
                }
                if (f.Places.Count > Most)
                {
                    if (g != null) TextRenderer.DrawText(g, string.Format(L.T("and on {0} more pages: {1}"), f.Places.Count - Most, string.Join(", ", f.Places.Skip(Most).Select(x => x.Page.Id))), Theme.Font, new Rectangle(Pad, y, w, 40), Theme.SubText, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform);
                    y += 46;
                }
            }
            return y + 6;
        }

        private const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;

        /// <summary>The part of the page the wire is in, the wire marked - a long supply line only around its first component.</summary>
        private Bitmap Picture(FollowPlace at, int w, int h)
        {
            Bitmap b;
            if (pictures.TryGetValue(at, out b)) return b;
            b = new Bitmap(Math.Max(20, w), Math.Max(20, h));
            RectangleF area = RectangleF.Empty;
            foreach (RectangleF r in at.Wires.Select(x => x.Bounds()).Concat(at.Parts.Select(x => x.Bounds()).Where(x => x.Width < 60 && x.Height < 60))) area = area.IsEmpty ? r : RectangleF.Union(area, r);
            if (area.Width > 170 || area.Height > 110)
            {
                // the wire where it reaches its smallest component (a PLC card is wide: its middle may be far from the wire)
                SymbolEntity small = at.Parts.OrderBy(x => x.Bounds().Width * x.Bounds().Height).FirstOrDefault();
                PointF c = small != null ? small.PinPositions().Where(q => at.Wires.Any(x => x.Hit(q, 0.05f))).DefaultIfEmpty(at.Wires[0].Points[0]).First() : at.Wires[0].Points[0];
                area = RectangleF.Intersect(area, new RectangleF(c.X - 85, c.Y - 40, 170, 80));
            }
            area.Inflate(8, 8);
            float scale = Math.Min(4.2f, Math.Min(b.Width / area.Width, b.Height / area.Height));
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.TranslateTransform(b.Width / 2f, b.Height / 2f);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(-(area.X + area.Width / 2), -(area.Y + area.Height / 2));
                try { Renderer.DrawEntities(g, project, at.Page, null, false); } catch (Exception) { }
                // the wire itself, broad and clear like a marker pen's line
                using (Pen pen = new Pen(Color.FromArgb(120, 26, 115, 232), 6 / scale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    foreach (WireEntity x in at.Wires) if (x.Points.Count > 1) g.DrawLines(pen, x.Points.ToArray());
            }
            return pictures[at] = b;
        }

        protected override void Dispose(bool disposing) { if (disposing) Forget(); base.Dispose(disposing); }
    }
}
