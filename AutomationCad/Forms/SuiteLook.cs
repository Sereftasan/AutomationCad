using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    // =====================================================================
    //  The parts of the look the Automation Suite and AutomationCad share: the list of pages at the left, pills, cards,
    //  tiles. They are the suite's (its Forms\Looks.cs, Widgets.cs, HomePage.cs, Theme.cs) - change them in both programs.
    // =====================================================================

    /// <summary>Small helpers of the shared look.</summary>
    public static class Looks
    {
        /// <summary>
        /// A table's rows: a light line under each, nothing between the columns - drawn here, on a row filled whole with its own
        /// colour (the grid's own cell borders came out as dark lines around every cell on Windows).
        /// </summary>
        public static void RowLines(DataGridView g)
        {
            g.CellBorderStyle = DataGridViewCellBorderStyle.None;
            g.RowPrePaint += delegate(object s, DataGridViewRowPrePaintEventArgs e)
            {
                bool on = (e.State & DataGridViewElementStates.Selected) != 0 && g.SelectionMode == DataGridViewSelectionMode.FullRowSelect;
                using (SolidBrush b = new SolidBrush(on ? e.InheritedRowStyle.SelectionBackColor : e.InheritedRowStyle.BackColor)) e.Graphics.FillRectangle(b, e.RowBounds);
            };
            g.RowPostPaint += delegate(object s, DataGridViewRowPostPaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Divider)) e.Graphics.DrawLine(p, e.RowBounds.Left, e.RowBounds.Bottom - 1, e.RowBounds.Right, e.RowBounds.Bottom - 1);
            };
        }

        /// <summary>
        /// A page's bar with the buttons' look (PillBarRenderer): its commands framed pills with room around their words, the
        /// items added later too.
        /// </summary>
        public static void PillBar(ToolStrip bar)
        {
            bar.GripStyle = ToolStripGripStyle.Hidden;
            bar.Renderer = new PillBarRenderer();
            // one height on every page (a strip sizing itself took only its words' height, the pills came out flat)
            bar.AutoSize = false;
            bar.Height = 46;
            foreach (ToolStripItem i in bar.Items) PillItem(i);
            bar.ItemAdded += delegate(object s, ToolStripItemEventArgs e) { PillItem(e.Item); };
        }

        private static void PillItem(ToolStripItem i)
        {
            if (i is ToolStripSeparator) { i.Margin = new Padding(4, 0, 4, 0); return; }
            if (!(i is ToolStripButton) && !(i is ToolStripDropDownButton)) return;
            if (PillBarRenderer.IsSegment(i)) return;
            bool iconOnly = PillBarRenderer.IconOnly(i);
            i.Padding = iconOnly ? new Padding(6, 6, 6, 6) : new Padding(12, 6, 14, 6);
            i.Margin = new Padding(3, 0, 3, 0);
            if (!iconOnly && !i.Font.Bold && i.Font.Size < 11) i.Font = Theme.FontBold;
        }

        /// <summary>The choices of one filter, drawn as one framed pill parted by thin lines (the picked one is Checked).</summary>
        public static void Segments(params ToolStripButton[] choices)
        {
            foreach (ToolStripButton b in choices)
            {
                b.Tag = PillBarRenderer.Segment;
                b.Margin = new Padding(0, 0, 0, 0);
                b.Padding = new Padding(14, 6, 14, 6);
                b.Font = Theme.Font;
            }
            if (choices.Length > 0)
            {
                choices[0].Margin = new Padding(6, 0, 0, 0);
                choices[choices.Length - 1].Margin = new Padding(0, 0, 6, 0);
            }
        }

        public static Color ParentBack(Control c)
        {
            for (Control p = c.Parent; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return Theme.Surface;
        }

        private static readonly PropertyInfo DoubleBufferedProperty = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly PropertyInfo FocusCuesProperty = typeof(Control).GetProperty("ShowFocusCues", BindingFlags.NonPublic | BindingFlags.Instance);

        public static void Buffer(Control c)
        {
            try { DoubleBufferedProperty.SetValue(c, true, null); }
            catch (Exception) { }
        }

        /// <summary>The control shows where the keyboard is (it was reached with Tab).</summary>
        public static bool FocusCues(Control c)
        {
            try { return c.Focused && (bool)FocusCuesProperty.GetValue(c, null); }
            catch (Exception) { return false; }
        }
    }

    /// <summary>
    /// A themed button drawn as a pill over Windows' own drawing: the primary one filled with the accent, the others with a
    /// thin edge and the accent's text, one that stands for something picked (light blue back) filled light blue; an icon
    /// button without text is a round spot. The icon and the text are centred together.
    /// </summary>
    public sealed class PillLook
    {
        private Image white, whiteOf;
        private static readonly ConditionalWeakTable<Button, PillLook> All = new ConditionalWeakTable<Button, PillLook>();
        private readonly Button b;
        private bool hot, down;

        public static void Attach(Button b)
        {
            PillLook l;
            if (All.TryGetValue(b, out l)) return;
            All.Add(b, new PillLook(b));
        }

        private PillLook(Button b)
        {
            this.b = b;
            Looks.Buffer(b);
            b.Paint += Paint;
            b.MouseEnter += delegate { hot = true; b.Invalidate(); };
            b.MouseLeave += delegate { hot = down = false; b.Invalidate(); };
            b.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; b.Invalidate(); } };
            b.MouseUp += delegate { down = false; b.Invalidate(); };
            b.EnabledChanged += delegate { b.Invalidate(); };
            b.GotFocus += delegate { b.Invalidate(); };
            b.LostFocus += delegate { b.Invalidate(); };
        }

        private static bool Same(Color a, Color c) { return a.ToArgb() == c.ToArgb(); }

        private void Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color bg = Looks.ParentBack(b);
            using (SolidBrush br = new SolidBrush(bg)) g.FillRectangle(br, b.ClientRectangle);
            bool primary = Same(b.BackColor, Theme.Accent) || Same(b.BackColor, Theme.AccentPressed);
            bool picked = !primary && Same(b.BackColor, Theme.AccentSoft);
            string text = b.Text ?? "";
            Image img = b.Image;
            bool iconOnly = text == "" && img != null;
            Color fill, edge, fore;
            if (!b.Enabled)
            {
                fill = primary ? Theme.Blend(bg, Theme.Text, 0.1f) : bg;
                edge = iconOnly ? fill : Theme.Blend(bg, Theme.Text, 0.12f);
                fore = Theme.Blend(bg, Theme.Text, 0.4f);
            }
            else if (primary)
            {
                fill = down ? Theme.AccentPressed : hot ? Theme.Blend(Theme.Accent, Theme.OnAccent, 0.12f) : Theme.Accent;
                edge = fill;
                fore = Theme.OnAccent;
            }
            else if (picked)
            {
                fill = down ? Theme.Blend(Theme.AccentSoft, Theme.Accent, 0.2f) : hot ? Theme.Blend(Theme.AccentSoft, Theme.Accent, 0.1f) : Theme.AccentSoft;
                edge = fill;
                fore = Theme.OnAccentSoft;
            }
            else
            {
                fill = down ? Theme.Blend(bg, Theme.Accent, 0.14f) : hot ? Theme.Blend(bg, Theme.Accent, 0.07f) : bg;
                edge = iconOnly ? fill : Theme.Outline;
                fore = Same(b.ForeColor, Theme.Text) || Same(b.ForeColor, SystemColors.ControlText) ? Theme.AccentText : b.ForeColor;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = iconOnly && Math.Abs(b.Width - b.Height) < 8
                ? new RectangleF((b.Width - Math.Min(b.Width, b.Height)) / 2f + 0.5f, (b.Height - Math.Min(b.Width, b.Height)) / 2f + 0.5f, Math.Min(b.Width, b.Height) - 2f, Math.Min(b.Width, b.Height) - 2f)
                : new RectangleF(0.5f, 0.5f, b.Width - 2f, b.Height - 2f);
            float radius = Math.Min(r.Height / 2f, 20f);
            Theme.FillRound(g, fill, r, radius);
            if (edge != fill)
                using (GraphicsPath p = Theme.RoundRect(r, radius))
                using (Pen pen = new Pen(edge)) g.DrawPath(pen, p);
            if (Looks.FocusCues(b))
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), Math.Max(2, radius - 2)))
                using (Pen pen = new Pen(primary ? Theme.OnAccent : Theme.Accent, 1.6f)) g.DrawPath(pen, p);

            // the icon and the text, centred together (from the left when they do not fit)
            Font f = b.Font;
            if (f.Equals(Theme.Font)) f = Theme.FontBold;
            const TextFormatFlags flags = TextFormatFlags.HidePrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            Size ts = text == "" ? Size.Empty : TextRenderer.MeasureText(g, text, f, Size.Empty, flags);
            if (text != "" && !ReferenceEquals(f, b.Font) && ts.Width > b.Width - 24 - (img != null ? img.Width + 8 : 0))
            {
                f = b.Font;
                ts = TextRenderer.MeasureText(g, text, f, Size.Empty, flags);
            }
            int iw = img != null ? img.Width : 0, gap = img != null && text != "" ? 8 : 0;
            int total = iw + gap + ts.Width;
            int x = total <= b.Width - 24 ? (b.Width - total) / 2 : 12;
            if (img != null)
            {
                int y = (b.Height - img.Height) / 2;
                if (b.Enabled && primary)
                {
                    // on the blue button the icon in the words' colour
                    if (!ReferenceEquals(whiteOf, img)) { if (white != null) white.Dispose(); white = Theme.Tinted(img, Theme.OnAccent); whiteOf = img; }
                    g.DrawImage(white, x, y, img.Width, img.Height);
                }
                else if (b.Enabled) g.DrawImage(img, x, y, img.Width, img.Height);
                else ControlPaint.DrawImageDisabled(g, img, x, y, bg);
                x += iw + gap;
            }
            if (text != "")
                TextRenderer.DrawText(g, text, f, new Rectangle(x, 0, Math.Max(4, b.Width - x - 8), b.Height - 1), fore, flags | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// A number that matters, big, with what it counts under it and a line more: a coloured edge says what kind of news it is
    /// (good, a warning, a fault, information). A click takes to it.
    /// </summary>
    public class StatTile : Control
    {
        private bool hot;
        public string Number = "", Caption = "", Detail = "", Icon = "";
        public Color Accent = Theme.Info;
        public bool Picked;                 // the tile whose list is shown (a filter)
        public Action Click2;
        private readonly ToolTip tip = new ToolTip();

        public StatTile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(200, 118);
            BackColor = Color.Transparent;
            Margin = new Padding(0, 0, 12, 0);
        }

        public string Tip { set { tip.SetToolTip(this, value); } }

        public void Set(string number, string caption, string detail, Color accent)
        {
            Number = number ?? "";
            Caption = caption ?? "";
            Detail = detail ?? "";
            Accent = accent;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Looks.ParentBack(this))) g.FillRectangle(b, ClientRectangle);
            // a card as on Chrome's pages: the icon in a soft round spot of its colour, the figure big beside it
            RectangleF box = Theme.CardRect(Size);
            Theme.DrawCard(g, box, 12, Picked ? Theme.Blend(Theme.Surface, Accent, Theme.IsDark ? 0.16f : 0.07f) : hot && Click2 != null ? Theme.Blend(Theme.Surface, Theme.Text, 0.02f) : Theme.Surface, hot && Click2 != null ? 2 : 1);
            if (Picked) using (GraphicsPath p = Theme.RoundRect(box, 12)) using (Pen pen = new Pen(Accent, 1.6f)) g.DrawPath(pen, p);
            int top = (int)box.Y + 12;
            Image img = Icon != "" ? Icons.Get(Icon, 20) : null;
            int x = 20;
            if (img != null)
            {
                using (SolidBrush spot = new SolidBrush(Theme.Blend(Theme.Surface, Accent, Theme.IsDark ? 0.25f : 0.13f))) g.FillEllipse(spot, 18, top, 40, 40);
                g.DrawImage(img, 28, top + 10, 20, 20);
                x = 68;
            }
            using (Font big = new Font("Segoe UI Semibold", 21f))
                TextRenderer.DrawText(g, Number, big, new Rectangle(x - 2, top - 4, Width - x - 10, 48), Accent, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            int ty = top + 50;
            TextRenderer.DrawText(g, Caption, Theme.FontBold, new Rectangle(20, ty, Width - 34, 20), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Detail, Theme.FontSmall, new Rectangle(20, ty + 20, Width - 34, 18), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Cursor = Click2 != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left && Click2 != null) Click2(); }
    }

    /// <summary>A small rounded button of a line (an action of the home page's "Up next"): the first of a line filled with its
    /// colour, the others framed in it.</summary>
    public class Pill : Control
    {
        public bool Primary;
        public Color Accent;
        public Action Click2;
        private bool hot;

        public Pill(string text, bool primary, Color accent)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = text;
            Primary = primary;
            Accent = accent;
            Font = Theme.FontBold;
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + 34, 34);
            Cursor = Cursors.Hand;
        }

        public static Color Darker(Color c, float by)
        {
            return Color.FromArgb((int)(c.R * (1 - by)), (int)(c.G * (1 - by)), (int)(c.B * (1 - by)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Looks.ParentBack(this);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, ClientRectangle);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            float radius = r.Height / 2;
            // as Chrome's: the first framed in grey with blue text, the main one filled blue
            Color fill = Primary ? (hot ? Theme.Blend(Accent, Theme.OnAccent, 0.12f) : Accent) : hot ? Theme.Blend(bg, Accent, 0.08f) : bg;
            Theme.FillRound(g, fill, r, radius);
            if (!Primary) using (GraphicsPath p = Theme.RoundRect(r, radius)) using (Pen pen = new Pen(Theme.Outline)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width - 1, Height - 1), Primary ? Theme.OnAccent : Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left && Click2 != null) Click2(); }
    }

    /// <summary>
    /// A card of the home page's "Up next", as an extension's card on Chrome's page: a round coloured icon, the title, a few
    /// lines of what it is, its actions as pills along the bottom (the main one filled), a x at the top right corner to put
    /// it aside until something about it changes. A click on the card does its first action.
    /// </summary>
    public class NextCard : Control
    {
        private readonly Color accent;
        private readonly string icon, sub, tag;
        private readonly Action open, aside;
        private readonly List<Pill> pills = new List<Pill>();
        private bool hot, xHot;
        private Rectangle xBox;
        private readonly ToolTip tip = new ToolTip();
        public static readonly Font TitleFont = new Font("Segoe UI Semibold", 10.5f);

        public NextCard(Color accent, string icon, string title, string sub, string tag, Action open, Action aside, params KeyValuePair<string, Action>[] actions)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            this.accent = accent;
            this.icon = icon;
            this.sub = sub ?? "";
            this.tag = tag ?? "";
            this.open = open;
            this.aside = aside;
            Text = title;
            BackColor = Theme.Surface;
            Size = new Size(380, 190);
            Cursor = open != null ? Cursors.Hand : Cursors.Default;
            foreach (KeyValuePair<string, Action> a in actions)
            {
                if (a.Value == null) continue;
                Pill p = new Pill(a.Key, pills.Count == 0, Theme.Accent) { Click2 = a.Value };
                p.MouseEnter += delegate { hot = true; Invalidate(); };
                pills.Add(p);
                Controls.Add(p);
            }
            tip.SetToolTip(this, Text + (this.sub != "" ? "\n" + this.sub : "") + (aside != null ? "\n\n" + L.T("x: not now (it comes back when something changes)") : ""));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int x = 20;
            foreach (Pill p in pills)
            {
                p.Visible = x + p.Width <= Width - 16 || p == pills[0];
                p.Location = new Point(x + 2, Height - Theme.CardRoom.Bottom - 16 - p.Height);
                x += p.Width + 10;
            }
            xBox = new Rectangle(Width - 42, 10, 26, 26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Looks.ParentBack(this))) g.FillRectangle(b, ClientRectangle);
            RectangleF r = Theme.CardRect(Size);
            Theme.DrawCard(g, r, 12, Theme.Surface, hot && open != null ? 2 : 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Blend(Theme.Surface, accent, Theme.IsDark ? 0.25f : 0.13f))) g.FillEllipse(b, 22, 20, 44, 44);
            Image img = Icons.Get(icon, 24);
            if (img != null) g.DrawImage(img, 32, 30, 24, 24);
            int x = 82, right = Width - (aside != null ? 48 : 24);
            int y = 20;
            if (tag != "")
            {
                Size ts = TextRenderer.MeasureText(tag, Theme.FontSmall);
                Rectangle tr = new Rectangle(x, y, ts.Width + 14, 20);
                Theme.FillRound(g, Theme.Blend(Theme.Surface, accent, Theme.IsDark ? 0.3f : 0.14f), tr, 10);
                TextRenderer.DrawText(g, tag, Theme.FontSmall, tr, accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                y += 24;
            }
            int titleH = TextRenderer.MeasureText(g, Text, TitleFont, new Size(right - x, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            titleH = Math.Min(titleH, 42);
            TextRenderer.DrawText(g, Text, TitleFont, new Rectangle(x, y, right - x, titleH), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            y += titleH + 4;
            int bottom = pills.Count > 0 ? pills[0].Top - 8 : Height - 18;
            if (sub != "" && bottom - y > 14)
                TextRenderer.DrawText(g, sub, Theme.Font, new Rectangle(x, y, Width - 24 - x, bottom - y), Theme.SubText, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (aside != null && hot)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (xHot) using (SolidBrush b = new SolidBrush(Theme.Hover)) g.FillEllipse(b, xBox);
                using (Pen p = new Pen(Theme.SubText, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    float cx = xBox.X + xBox.Width / 2f, cy = xBox.Y + xBox.Height / 2f;
                    g.DrawLine(p, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                    g.DrawLine(p, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (ClientRectangle.Contains(PointToClient(Cursor.Position))) return;     // over a pill of its own
            hot = xHot = false;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool x = aside != null && xBox.Contains(e.Location);
            if (x != xHot) { xHot = x; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (aside != null && xBox.Contains(e.Location)) aside();
            else if (open != null) open();
        }
    }

    /// <summary>
    /// A part of a page as on Chrome's extensions page: its title ("Up next") with a count, a link at the right ("Show the 2
    /// put aside"), then cards side by side - three a row on a wide page, two or one on a narrow one.
    /// </summary>
    public class CardGrid : Panel
    {
        public string Title = "", Count = "";
        public Color CountColor = Theme.SubText;
        private readonly LinkLabel link = new LinkLabel { AutoSize = true, LinkBehavior = LinkBehavior.HoverUnderline, Font = Theme.FontBold };
        private Action linkAction;
        public int CardHeight = 190;

        public CardGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            link.LinkColor = Theme.AccentText;
            link.ActiveLinkColor = Theme.AccentPressed;
            link.BackColor = Theme.Window;
            link.Visible = false;
            link.LinkClicked += delegate { if (linkAction != null) linkAction(); };
            Controls.Add(link);
        }

        public void SetLink(string text, Action a)
        {
            link.Text = text ?? "";
            linkAction = a;
            link.Visible = !string.IsNullOrEmpty(text);
        }

        public void Clear()
        {
            foreach (Control c in Controls.Cast<Control>().Where(c => c != link).ToList()) { Controls.Remove(c); c.Dispose(); }
        }

        public void Add(Control card) { Controls.Add(card); }

        public void FitHeight(int width)
        {
            Width = width;
            List<Control> cards = Controls.Cast<Control>().Where(c => c != link).ToList();
            int cols = width >= 1180 ? 3 : width >= 760 ? 2 : 1;
            const int gap = 16, head = 52;
            int cw = (width - (cols - 1) * gap) / cols;
            for (int i = 0; i < cards.Count; i++)
                cards[i].SetBounds(i % cols * (cw + gap), head + i / cols * (CardHeight + gap), cw, CardHeight);
            int rows = (cards.Count + cols - 1) / cols;
            Height = head + rows * (CardHeight + gap);
            link.Location = new Point(width - link.Width - 4, 14);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            using (Font f = new Font("Segoe UI", 14f))
            {
                Size ts = TextRenderer.MeasureText(Title, f);
                TextRenderer.DrawText(g, Title, f, new Point(0, 8), Theme.Text, TextFormatFlags.NoPrefix);
                if (Count != "")
                {
                    Size cs = TextRenderer.MeasureText(Count, Theme.FontSmall);
                    RectangleF cr = new RectangleF(ts.Width + 8, 14, cs.Width + 14, 22);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Theme.FillRound(g, Theme.Blend(Theme.Surface, CountColor, Theme.IsDark ? 0.25f : 0.12f), cr, 11);
                    TextRenderer.DrawText(g, Count, Theme.FontSmall, Rectangle.Round(cr), CountColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    /// <summary>A rounded card with a title line, as the parts of the machine are shown on the overview.</summary>
    public class TitleCard : Panel
    {
        public string Title = "", Icon = "";
        public Color Accent = Theme.Accent;
        public string Badge = "";
        public Color BadgeColor = Theme.SubText;

        public TitleCard()
        {
            DoubleBuffered = true;
            BackColor = Theme.Surface;
            Padding = new Padding(16, 46, 16, 12);
            Margin = new Padding(8);
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush outside = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Window)) g.FillRectangle(outside, ClientRectangle);
            RectangleF r = Theme.CardRect(Size);
            Theme.DrawCard(g, r, 12, Theme.Surface);
            // the title as on Chrome's cards: an icon in a soft round spot, the title beside it, a count at the right
            Image img = Icons.Get(Icon, 20);
            int x = 18;
            if (img != null)
            {
                using (SolidBrush spot = new SolidBrush(Theme.Blend(Theme.Surface, BadgeColor == Theme.SubText ? Theme.Accent : BadgeColor, Theme.IsDark ? 0.22f : 0.1f)))
                    g.FillEllipse(spot, 14, 9, 32, 32);
                g.DrawImage(img, 20, 15, 20, 20);
                x = 54;
            }
            TextRenderer.DrawText(g, Title, Theme.Heading, new Rectangle(x, 8, Width - x - 120, 34), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Badge != "")
            {
                Size sz = TextRenderer.MeasureText(Badge, Theme.FontSmall);
                RectangleF b = new RectangleF(Width - sz.Width - 32, 14, sz.Width + 16, 22);
                Theme.FillRound(g, Theme.Blend(Theme.Surface, BadgeColor, Theme.IsDark ? 0.25f : 0.12f), b, 11);
                TextRenderer.DrawText(g, Badge, Theme.FontSmall, Rectangle.Round(b), BadgeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>A card of the home page: a title with an icon and a badge, then rows (a dot, a text, a grey line under it),
    /// figures, text, buttons - its height follows what it holds.</summary>
    public class HomeCard : TitleCard
    {
        private readonly FlowLayoutPanel body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Surface, Dock = DockStyle.Fill };
        private readonly Dictionary<string, HomeRow> keyed = new Dictionary<string, HomeRow>();

        public HomeCard(string title, string icon, string badge, Color badgeColor)
        {
            Title = title;
            Icon = icon;
            Badge = badge;
            BadgeColor = badgeColor;
            Padding = new Padding(16, 48, 16, 14);
            Margin = new Padding(0);
            Controls.Add(body);
            body.Resize += delegate { foreach (Control c in body.Controls) c.Width = body.ClientSize.Width - 2; };
        }

        public void FitHeight(int width)
        {
            Width = width;
            int h = Padding.Top + Padding.Bottom;
            foreach (Control c in body.Controls)
            {
                c.Width = width - Padding.Horizontal - 2;
                Label l = c as Label;
                if (l != null) l.Height = TextRenderer.MeasureText(l.Text, l.Font, new Size(c.Width, 2000), TextFormatFlags.WordBreak).Height + 6;
                h += c.Height + c.Margin.Vertical;
            }
            Height = h + 4;
        }

        /// <summary>The rows emptied (the mails read again).</summary>
        public void ClearRows()
        {
            foreach (Control c in body.Controls.Cast<Control>().ToList()) c.Dispose();
            body.Controls.Clear();
            keyed.Clear();
            Invalidate();
        }

        public void AddControl(Control c)
        {
            body.Controls.Add(c);
        }

        public void AddText(string text)
        {
            body.Controls.Add(new Label { Text = text, AutoSize = false, ForeColor = Theme.SubText, Font = Theme.Font, Margin = new Padding(0, 2, 0, 6), UseMnemonic = false });
        }

        public HomeRow AddRow(Color dot, string text, string sub, Action click, string key = null)
        {
            HomeRow r = new HomeRow(dot, text, sub, click);
            body.Controls.Add(r);
            if (key != null) keyed[key] = r;
            return r;
        }

        public void UpdateSub(string key, string text)
        {
            HomeRow r;
            if (!keyed.TryGetValue(key, out r)) return;
            int i = r.Sub.IndexOf("  ·  ", StringComparison.Ordinal);
            r.Sub = (i >= 0 ? r.Sub.Substring(0, i) : r.Sub) + "  ·  " + text;
            r.Invalidate();
        }

        public void AddStats(IEnumerable<KeyValuePair<string, string>> stats)
        {
            FlowLayoutPanel f = new FlowLayoutPanel { Height = 62, WrapContents = false, BackColor = Theme.Surface, Margin = new Padding(0, 0, 0, 8) };
            foreach (KeyValuePair<string, string> s in stats)
            {
                int w = Math.Max(96, TextRenderer.MeasureText(s.Value, Theme.FontSmall).Width + 18);
                Panel p = new Panel { Width = w, Height = 58, BackColor = Theme.Surface, Margin = new Padding(0, 0, 10, 0) };
                Label n = new Label { Text = s.Key, AutoSize = false, Height = 32, Dock = DockStyle.Top, Font = new Font("Segoe UI Semibold", 17f), ForeColor = Theme.Text, UseMnemonic = false };
                Label t = new Label { Text = s.Value, AutoSize = false, Dock = DockStyle.Fill, Font = Theme.FontSmall, ForeColor = Theme.SubText, UseMnemonic = false };
                p.Controls.Add(t);
                p.Controls.Add(n);
                f.Controls.Add(p);
            }
            body.Controls.Add(f);
        }

        public void AddButtons(params Button[] buttons)
        {
            FlowLayoutPanel f = new FlowLayoutPanel { Height = 40, WrapContents = false, BackColor = Theme.Surface, Margin = new Padding(0, 8, 0, 0) };
            f.Controls.AddRange(buttons);
            body.Controls.Add(f);
        }

        public void AddLinks(params KeyValuePair<string, Action>[] links)
        {
            FlowLayoutPanel f = new FlowLayoutPanel { Height = 30, WrapContents = false, BackColor = Theme.Surface, Margin = new Padding(0, 6, 0, 0) };
            foreach (KeyValuePair<string, Action> l in links)
            {
                Action a = l.Value;
                LinkLabel ll = new LinkLabel { Text = l.Key + "  ›", AutoSize = true, LinkColor = Theme.AccentText, ActiveLinkColor = Theme.AccentPressed, LinkBehavior = LinkBehavior.HoverUnderline, Font = Theme.FontBold, Margin = new Padding(0, 4, 14, 0) };
                ll.LinkClicked += delegate { if (a != null) a(); };
                f.Controls.Add(ll);
            }
            body.Controls.Add(f);
        }
    }

    /// <summary>A row of a home card: a dot, the text, a grey line under it; hover and click when it has an action.</summary>
    public class HomeRow : Control
    {
        private readonly Color dot;
        private readonly Action click;
        private bool hover;
        public string Sub;
        public bool DropHot;                  // files are dragged over it (they go to what it stands for)

        public HomeRow(Color dot, string text, string sub, Action click)
        {
            this.dot = dot;
            this.click = click;
            Text = text;
            Sub = sub ?? "";
            DoubleBuffered = true;
            Height = Sub != "" ? 48 : 32;
            Margin = new Padding(0, 0, 0, 2);
            Cursor = click != null ? Cursors.Hand : Cursors.Default;
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
            MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left && this.click != null) this.click(); };   // a right click: its menu
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, ClientRectangle);
            if (hover && click != null) Theme.FillRound(g, Theme.Hover, new RectangleF(0, 0, Width - 1, Height - 1), 8);
            if (DropHot)
            {
                Theme.FillRound(g, Theme.AccentSoft, new RectangleF(0, 0, Width - 1, Height - 1), 8);
                using (Pen p = new Pen(Theme.Accent, 1.6f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
            }
            using (SolidBrush d = new SolidBrush(dot)) g.FillEllipse(d, 8, 11, 9, 9);
            int right = click != null ? Width - 26 : Width - 6;
            TextRenderer.DrawText(g, Text, Theme.Font, new Rectangle(26, 4, right - 26, 22), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Sub != "") TextRenderer.DrawText(g, Sub, Theme.FontSmall, new Rectangle(26, 25, right - 26, 18), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (click != null && hover) TextRenderer.DrawText(g, "›", Theme.Big, new Rectangle(Width - 24, 0, 20, Height), Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>
    /// The main window's list of pages at its left, as on Chrome's own pages: the open page is a light blue pill that runs
    /// out of the left edge, its icon and name in blue; a grey pill under the mouse; a page's count at the right end of its
    /// line; an opened file has its x there.
    /// </summary>
    public class NavRenderer : ModernRenderer
    {
        private readonly Dictionary<Image, Image> tinted = new Dictionary<Image, Image>();

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(e.ToolStrip.BackColor)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripButton b = e.Item as ToolStripButton;
            if (b == null) { base.OnRenderButtonBackground(e); return; }
            TabButton tb = b as TabButton;
            RectangleF r = tb != null && tb.Compact ? new RectangleF(8, 4, b.Width - 16, b.Height - 8) : new RectangleF(-30, 2, b.Width + 30 - 8, b.Height - 4);
            Color c = b.Checked ? (b.Selected ? Theme.Blend(Theme.AccentSoft, Theme.Accent, 0.1f) : Theme.AccentSoft) : b.Pressed ? Theme.Pressed : b.Selected ? Theme.Hover : Color.Empty;
            if (!c.IsEmpty) Theme.FillRound(e.Graphics, c, r, r.Height / 2);
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            ToolStripButton b = e.Item as ToolStripButton;
            Image img = e.Image;
            if (img == null) return;
            if (b != null && b.Checked)
            {
                Image t;
                if (!tinted.TryGetValue(img, out t)) tinted[img] = t = Theme.Tinted(img, Theme.IsDark ? Theme.OnAccentSoft : Theme.AccentText);
                img = t;
            }
            // placed here, not by the strip's layout (the same on every system)
            TabButton tb = e.Item as TabButton;
            Rectangle r = tb == null ? e.ImageRectangle
                : tb.Compact ? new Rectangle((e.Item.Width - img.Width) / 2, (e.Item.Height - img.Height) / 2, img.Width, img.Height)
                : new Rectangle(TabButton.IconLeft, (e.Item.Height - img.Height) / 2, img.Width, img.Height);
            e.Graphics.DrawImage(img, r);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ToolStripButton b = e.Item as ToolStripButton;
            if (b == null) { base.OnRenderItemText(e); return; }
            TabButton t = b as TabButton;
            if (t != null && t.Compact) return;
            Graphics g = e.Graphics;
            bool on = b.Checked;
            Color color = on ? (Theme.IsDark ? Theme.OnAccentSoft : Theme.AccentText) : Theme.Text;
            int right = b.Width - 18 - (t != null && t.Closable ? 26 : 0);
            string badge = t != null ? t.Badge : "";
            if (badge != "")
            {
                Size sz = TextRenderer.MeasureText(badge, Theme.FontSmall);
                TextRenderer.DrawText(g, badge, Theme.FontSmall, new Rectangle(right - sz.Width, 0, sz.Width + 2, b.Height),
                    on ? color : t.BadgeColor.IsEmpty ? Theme.SubText : t.BadgeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                right -= sz.Width + 8;
            }
            int tx = t != null ? TabButton.TextLeft : e.TextRectangle.X;
            Rectangle tr = new Rectangle(tx, 0, Math.Max(10, right - tx), b.Height);
            TextRenderer.DrawText(g, b.Text, on ? Theme.FontBold : b.Font, tr, color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Theme.Divider)) e.Graphics.DrawLine(p, 0, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
    }

    /// <summary>A tab of the main window's tab row. A closable tab (an opened file) shows a close cross on the right
    /// of its name.</summary>
    public class TabButton : ToolStripButton
    {
        private bool closable, closeHot, downOnClose;

        public event EventHandler CloseClicked;

        public const int IconLeft = 22, TextLeft = 56;
        public string Badge = "";             // a count at the right end of the line (the problems, the to-dos)
        public Color BadgeColor = Color.Empty;

        public TabButton(string text, Image image, EventHandler click) : base(text, image, click)
        {
            DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            ImageScaling = ToolStripItemImageScaling.None;
            Margin = new Padding(0);
            Padding = new Padding(20, 0, 12, 0);
            AutoSize = false;
            Height = 40;
            TextAlign = ContentAlignment.MiddleLeft;
            ImageAlign = ContentAlignment.MiddleLeft;
            TextImageRelation = TextImageRelation.ImageBeforeText;
        }

        public bool Closable
        {
            get { return closable; }
            set { closable = value; Invalidate(); }
        }

        private bool compact;

        /// <summary>The narrow side list: the icon alone, its name in the tooltip.</summary>
        public bool Compact
        {
            get { return compact; }
            set
            {
                compact = value;
                DisplayStyle = value ? ToolStripItemDisplayStyle.Image : ToolStripItemDisplayStyle.ImageAndText;
                Padding = value ? new Padding(0) : new Padding(20, 0, 12, 0);
                ImageAlign = value ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;
                Invalidate();
            }
        }

        private Rectangle CloseBounds { get { return new Rectangle(Width - 40, (Height - 20) / 2, 20, 20); } }

        /// <summary>The mouse position in the tab's own coordinates.</summary>
        private Point Mouse()
        {
            if (Owner == null) return new Point(-1, -1);
            Point p = Owner.PointToClient(Control.MousePosition);
            return new Point(p.X - Bounds.X, p.Y - Bounds.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hot = closable && CloseBounds.Contains(Mouse());
            if (hot != closeHot) { closeHot = hot; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (closeHot) { closeHot = false; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            downOnClose = closable && e.Button == MouseButtons.Left && CloseBounds.Contains(Mouse());
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (downOnClose)
            {
                downOnClose = false;
                if (CloseClicked != null) CloseClicked(this, EventArgs.Empty);
                return;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (compact && Badge != "" && BadgeColor == Theme.Bad)
                using (SolidBrush b = new SolidBrush(Theme.Bad)) e.Graphics.FillEllipse(b, Width / 2 + 6, 8, 8, 8);   // problems: a red dot on the icon
            if (!closable || compact) return;
            Rectangle r = CloseBounds;
            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (closeHot) Theme.FillRound(g, Theme.Pressed, r, 10);
            using (Pen p = new Pen(closeHot ? Theme.Text : Theme.SubText, 1.4f))
            {
                const int m = 5;
                g.DrawLine(p, r.Left + m, r.Top + m, r.Right - m, r.Bottom - m);
                g.DrawLine(p, r.Right - m, r.Top + m, r.Left + m, r.Bottom - m);
            }
            g.SmoothingMode = old;
        }
    }

    /// <summary>
    /// A page's bar drawn as its buttons are everywhere: a command is a framed pill with blue words (as Comments / Edit), an
    /// icon alone a round spot, a switched-on toggle light blue; the choices of one filter (To do | Done | Notes | All) are one
    /// framed pill parted by thin lines, the picked one light blue. Separators are only room.
    /// </summary>
    public class PillBarRenderer : ModernRenderer
    {
        public const string Segment = "segment";

        public static bool IsSegment(ToolStripItem i) { return i != null && i.Available && ReferenceEquals(i.Tag, Segment); }

        public static bool IconOnly(ToolStripItem i)
        {
            return i.DisplayStyle == ToolStripItemDisplayStyle.Image || string.IsNullOrEmpty(i.Text) || i.Text.Trim().Length <= 2;
        }

        /// <summary>The pill's place in the item: a little in from its top and bottom.</summary>
        private static RectangleF PillRect(ToolStripItem i) { return new RectangleF(1.5f, 3.5f, i.Width - 3f, i.Height - 7f); }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(e.ToolStrip.BackColor)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip.Dock == DockStyle.Top)
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) { Pill(e.Graphics, e.Item); }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) { Pill(e.Graphics, e.Item); }

        private static void Pill(Graphics g, ToolStripItem item)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = item.Owner != null ? item.Owner.BackColor : Theme.Surface;
            ToolStripButton b = item as ToolStripButton;
            bool on = b != null && b.Checked;
            if (IsSegment(item)) { SegmentPart(g, item, bg, on); return; }
            if (IconOnly(item))
            {
                float d = Math.Min(item.Width, item.Height) - 4;
                RectangleF c = new RectangleF((item.Width - d) / 2f, (item.Height - d) / 2f, d, d);
                if (on) Theme.FillRound(g, Theme.AccentSoft, c, d / 2);
                else if (item.Pressed) Theme.FillRound(g, Theme.Pressed, c, d / 2);
                else if (item.Selected && item.Enabled) Theme.FillRound(g, Theme.Hover, c, d / 2);
                return;
            }
            RectangleF r = PillRect(item);
            float radius = r.Height / 2;
            Color fill = on ? (item.Selected ? Theme.Blend(Theme.AccentSoft, Theme.Accent, 0.1f) : Theme.AccentSoft)
                : !item.Enabled ? bg
                : item.Pressed ? Theme.Blend(bg, Theme.Accent, 0.14f)
                : item.Selected ? Theme.Blend(bg, Theme.Accent, 0.07f) : bg;
            Color edge = on ? fill : item.Enabled ? Theme.Outline : Theme.Blend(bg, Theme.Text, 0.12f);
            Theme.FillRound(g, fill, r, radius);
            if (edge != fill)
                using (GraphicsPath p = Theme.RoundRect(r, radius))
                using (Pen pen = new Pen(edge)) g.DrawPath(pen, p);
        }

        /// <summary>One choice of a filter: its part of the group's framed pill (the frame drawn whole, kept to its part).</summary>
        private static void SegmentPart(Graphics g, ToolStripItem item, Color bg, bool on)
        {
            ToolStrip owner = item.Owner;
            int i = owner.Items.IndexOf(item), first = i, last = i;
            while (first > 0 && IsSegment(owner.Items[first - 1])) first--;
            while (last < owner.Items.Count - 1 && IsSegment(owner.Items[last + 1])) last++;
            int left = owner.Items[first].Bounds.Left - item.Bounds.Left, right = owner.Items[last].Bounds.Right - item.Bounds.Left;
            RectangleF group = new RectangleF(left + 1.5f, 3.5f, right - left - 3f, item.Height - 7f);
            float radius = group.Height / 2;
            using (GraphicsPath shape = Theme.RoundRect(group, radius))
            {
                Region old = g.Clip;
                g.SetClip(new Rectangle(0, 0, item.Width, item.Height), CombineMode.Intersect);
                g.SetClip(shape, CombineMode.Intersect);
                Color fill = on ? (item.Selected ? Theme.Blend(Theme.AccentSoft, Theme.Accent, 0.08f) : Theme.AccentSoft)
                    : item.Pressed ? Theme.Blend(bg, Theme.Accent, 0.12f) : item.Selected ? Theme.Hover : bg;
                using (SolidBrush br = new SolidBrush(fill)) g.FillRectangle(br, 0, 0, item.Width, item.Height);
                g.Clip = old;
                g.SetClip(new Rectangle(0, 0, item.Width, item.Height), CombineMode.Intersect);
                using (Pen pen = new Pen(Theme.Outline))
                {
                    g.DrawPath(pen, shape);
                    if (i > first) g.DrawLine(pen, 0.5f, group.Top, 0.5f, group.Bottom);
                }
                g.Clip = old;
            }
        }

        private static Color TextColorOf(ToolStripItem item)
        {
            if (!item.Enabled) return Theme.Blend(Theme.Surface, Theme.Text, 0.45f);
            ToolStripButton b = item as ToolStripButton;
            if (b != null && b.Checked) return Theme.OnAccentSoft;
            if (item is ToolStripLabel) return item.ForeColor == Theme.Text || item.ForeColor == SystemColors.ControlText ? Theme.SubText : item.ForeColor;
            if (IsSegment(item)) return Theme.Text;
            return item is ToolStripButton || item is ToolStripDropDownItem ? Theme.AccentText : Theme.Text;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, TextColorOf(e.Item), e.TextFormat | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>An on / off switch with its words beside it (Only the changes).</summary>
    public class ToggleSwitch : Control
    {
        private bool on, hot;
        public event Action Toggled;
        private readonly ToolTip tip = new ToolTip();

        public ToggleSwitch(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Text = text;
            Font = Theme.Font;
            Height = 32;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Width = TextRenderer.MeasureText(text, Theme.FontBold).Width + 62;
        }

        public string Tip { set { tip.SetToolTip(this, value); } }

        public bool Checked
        {
            get { return on; }
            set { if (on == value) return; on = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hot) Theme.FillRound(g, Theme.Hover, new RectangleF(0, 2, Width - 1, Height - 4), (Height - 4) / 2f);
            Theme.DrawSwitch(g, new RectangleF(8, (Height - 20) / 2f, 36, 20), on, hot, Enabled);
            TextRenderer.DrawText(g, Text, on ? Theme.FontBold : Theme.Font, new Rectangle(50, 0, Width - 52, Height), on ? Theme.AccentText : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            on = !on;
            Invalidate();
            if (Toggled != null) Toggled();
        }
    }
}
