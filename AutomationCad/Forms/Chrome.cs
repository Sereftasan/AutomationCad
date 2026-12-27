using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    // =====================================================================
    //  Cards: white rounded panels floating on the warm-grey window background
    // =====================================================================

    /// <summary>
    /// A white card with a 1 px border and rounded corners. Its Padding keeps the child controls inside the border; controls
    /// that reach a rounded corner paint the corner themselves (Theme.PaintCardCorners).
    /// </summary>
    public class Card : Panel
    {
        public int Radius = 14;

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Padding = new Padding(1);
            BackColor = Theme.Surface;
        }

        /// <summary>The colour around the card (the window background).</summary>
        public Color OutsideColor { get { return Theme.Window; } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(OutsideColor);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Surface, r, Radius);
            Theme.DrawRound(g, Theme.Border, r, Radius);
        }
    }

    /// <summary>The window background behind the cards: it draws a very light shadow under each card.</summary>
    public class CardHost : Panel
    {
        public CardHost()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            e.Control.SizeChanged += Moved;
            e.Control.LocationChanged += Moved;
            e.Control.VisibleChanged += Moved;
        }

        protected override void OnControlRemoved(ControlEventArgs e)
        {
            base.OnControlRemoved(e);
            e.Control.SizeChanged -= Moved;
            e.Control.LocationChanged -= Moved;
            e.Control.VisibleChanged -= Moved;
        }

        private void Moved(object sender, EventArgs e)
        {
            Invalidate();
            foreach (Control c in Controls) if (c is GapSplitter) c.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) { PaintArea(e.Graphics, ClientRectangle); }

        /// <summary>Paints the background with the card shadows; area = the part to paint, in this control's coordinates.</summary>
        public void PaintArea(Graphics g, Rectangle area)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(-area.X, -area.Y);
            using (SolidBrush b = new SolidBrush(Theme.Window)) g.FillRectangle(b, area);
            int[] alpha = Theme.IsDark ? new[] { 34, 20, 9 } : new[] { 11, 7, 3 };
            foreach (Control c in Controls)
            {
                Card card = c as Card;
                if (card == null || !card.Visible) continue;
                Rectangle r = card.Bounds;
                if (!Rectangle.Inflate(r, 4, 5).IntersectsWith(area)) continue;
                for (int i = alpha.Length - 1; i >= 0; i--)
                {
                    RectangleF s = new RectangleF(r.X - i - 0.5f, r.Y - i + 1f, r.Width + 2 * i + 1, r.Height + 2 * i + 1);
                    Theme.FillRound(g, Color.FromArgb(alpha[i], 0, 0, 0), s, card.Radius + i);
                }
            }
            g.Restore(state);
        }
    }

    /// <summary>A splitter in the gap between two cards: it shows the window background (with the card shadows).</summary>
    public class GapSplitter : Splitter
    {
        public GapSplitter()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            CardHost host = Parent as CardHost;
            if (host != null) host.PaintArea(e.Graphics, Bounds);
            else e.Graphics.Clear(Theme.Window);
        }
    }

    /// <summary>A plain panel inside a card that paints the card's rounded corners where it reaches them.</summary>
    public class CornerPanel : Panel
    {
        public CornerPanel() { DoubleBuffered = true; ResizeRedraw = true; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.PaintCardCorners(this, e.Graphics);
        }
    }

    // =====================================================================
    //  Page tabs: the recently visited pages above the drawing
    // =====================================================================
    public class PageTab
    {
        public Project Project;
        public Page Page;
        public long Used;
        /// <summary>Only paged to (PageUp, PageDown): the next page takes its place, until something is changed on it or its tab is clicked.</summary>
        public bool Passing;
    }

    /// <summary>
    /// The strip of page tabs over the drawing. The program shows one page at a time, so the strip lists the recently
    /// visited pages: the open page is a folder tab joined to the drawing, the others plain text. Every closable tab has
    /// a × (click or middle-click closes it); + opens another page.
    /// </summary>
    public class PageTabStrip : Control
    {
        public const int StripHeight = 32, MaxTabs = 16;
        private const int TabTop = 3, PlusSize = 24, CloseSize = 16, Pad = 10;
        public readonly List<PageTab> Tabs = new List<PageTab>();
        public PageTab Active;
        /// <summary>The text of a tab: (tab, short) - short = only the page number.</summary>
        public Func<PageTab, bool, string> LabelOf;
        public Func<PageTab, string> TipOf;
        public event Action<PageTab> TabSelected;
        public event Action<PageTab> TabClosed;
        public event Action<Point> AddClicked;

        private readonly List<PageTab> shown = new List<PageTab>();
        private readonly List<Rectangle> rects = new List<Rectangle>();
        private readonly List<string> labels = new List<string>();
        private Rectangle plus;
        private int hover = -1;
        private bool hoverClose, hoverPlus;
        private long counter;
        private readonly ToolTip tip = new ToolTip();
        private string tipText = "";

        public PageTabStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = StripHeight;
            BackColor = Theme.Surface2;
            Font = Theme.Font;
        }

        public bool Closable { get { return Tabs.Count > 1; } }

        /// <summary>
        /// The page is shown now: its tab becomes the open tab (a new tab is put next to the current one). Paging through a project
        /// (passing) needs one tab for all of its pages: it used to push away the tabs one had opened to work on.
        /// </summary>
        public void Visit(Project p, Page page, bool passing = false)
        {
            if (page == null) { Active = null; Invalidate(); return; }
            PageTab t = Tabs.FirstOrDefault(x => x.Page == page);
            if (t != null) { if (!passing) t.Passing = false; }
            else if (passing && (t = Tabs.FirstOrDefault(x => x.Passing)) != null) t.Page = page;
            else
            {
                t = new PageTab { Project = p, Page = page, Passing = passing };
                int at = Active != null && Tabs.Contains(Active) ? Tabs.IndexOf(Active) + 1 : Tabs.Count;
                Tabs.Insert(at, t);
            }
            t.Project = p;
            t.Used = ++counter;
            Active = t;
            while (Tabs.Count > MaxTabs) Tabs.Remove(Tabs.Where(x => x != Active).OrderBy(x => x.Used).First());
            Invalidate();
        }

        /// <summary>The open page is worked on: its tab stays.</summary>
        public void Keep() { if (Active != null) Active.Passing = false; }

        /// <summary>Removes the tabs of pages that are gone (closed projects, deleted pages).</summary>
        public void Prune(Func<PageTab, bool> keep)
        {
            Tabs.RemoveAll(t => !keep(t));
            if (Active != null && !Tabs.Contains(Active)) Active = null;
            Invalidate();
        }

        private string Label(PageTab t, bool small)
        {
            return LabelOf != null ? LabelOf(t, small) : t.Page.Id;
        }

        private int TabWidth(string label, bool closable)
        {
            return Pad + 16 + 6 + TextRenderer.MeasureText(label, Theme.Font).Width + (closable ? 6 + CloseSize : 0) + Pad;
        }

        private void Layout2()
        {
            shown.Clear();
            rects.Clear();
            labels.Clear();
            int left = 8, avail = Math.Max(60, Width - left - PlusSize - 16);
            bool closable = Closable;
            List<string> full = Tabs.Select(t => Label(t, false)).ToList();
            List<string> small = Tabs.Select(t => Label(t, true)).ToList();
            List<int> w = Tabs.Select((t, i) => TabWidth(full[i], closable)).ToList();
            if (w.Sum() > avail)
                for (int i = 0; i < Tabs.Count; i++)
                    if (Tabs[i] != Active) { full[i] = small[i]; w[i] = TabWidth(small[i], closable); }
            // still too wide: keep the open tab and its neighbours
            List<int> keep = Enumerable.Range(0, Tabs.Count).ToList();
            int ai = Active != null ? Tabs.IndexOf(Active) : -1;
            while (keep.Sum(i => w[i]) > avail && keep.Count > 1)
            {
                int far = keep.OrderByDescending(i => Math.Abs(i - Math.Max(0, ai))).First();
                if (far == ai) break;
                keep.Remove(far);
            }
            int x = left;
            foreach (int i in keep)
            {
                shown.Add(Tabs[i]);
                labels.Add(full[i]);
                rects.Add(new Rectangle(x, TabTop, w[i], Height - TabTop));
                x += w[i];
            }
            plus = new Rectangle(x + 6, TabTop + (Height - TabTop - PlusSize) / 2, PlusSize, PlusSize);
        }

        private Rectangle CloseRectOf(Rectangle r)
        {
            return new Rectangle(r.Right - Pad - CloseSize + 2, r.Y + (r.Height - CloseSize) / 2, CloseSize, CloseSize);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface2);
            Layout2();
            int ai = Active != null ? shown.IndexOf(Active) : -1;
            Rectangle act = ai >= 0 ? rects[ai] : Rectangle.Empty;
            using (Pen line = new Pen(Theme.Border))
            {
                if (act.IsEmpty) g.DrawLine(line, 0, Height - 1, Width, Height - 1);
                else
                {
                    g.DrawLine(line, 0, Height - 1, act.X, Height - 1);
                    g.DrawLine(line, act.Right, Height - 1, Width, Height - 1);
                }
            }
            Color sep = Theme.IsDark ? Theme.Border : ColorTranslator.FromHtml("#cecfd4");
            bool closable = Closable;
            for (int i = 0; i < shown.Count; i++)
            {
                Rectangle r = rects[i];
                bool active = i == ai;
                if (active)
                {
                    // a folder tab: rounded top corners, open at the bottom towards the drawing, accent line along its top
                    RectangleF tr = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height + 8);
                    using (GraphicsPath path = TopRounded(tr, 7))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                        using (Pen p = new Pen(Theme.Border)) g.DrawPath(p, path);
                        GraphicsState st = g.Save();
                        g.SetClip(path);
                        using (SolidBrush a = new SolidBrush(Theme.Accent)) g.FillRectangle(a, r.X, r.Y, r.Width, 2.5f);
                        g.Restore(st);
                        g.SmoothingMode = SmoothingMode.Default;
                    }
                }
                else if (i == hover)
                    Theme.FillRound(g, Theme.Hover, new RectangleF(r.X + 3, r.Y + 2, r.Width - 6, r.Height - 5), 7);
                Color fg = active ? Theme.AccentText : Theme.Text;
                Glyphs.Draw(g, "page", new RectangleF(r.X + Pad, r.Y + (r.Height - 16) / 2f, 16, 16), active ? Theme.AccentText : Theme.SubText);
                int tx = r.X + Pad + 16 + 6;
                int tw = r.Right - tx - Pad - (closable ? 6 + CloseSize : 0);
                TextRenderer.DrawText(g, labels[i], active ? Theme.FontBold : Theme.Font, new Rectangle(tx, r.Y, Math.Max(0, tw + 4), r.Height), fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (closable)
                {
                    Rectangle c = CloseRectOf(r);
                    bool hot = i == hover && hoverClose;
                    if (hot) Theme.FillRound(g, active ? Theme.Hover : Theme.Border, Rectangle.Inflate(c, 2, 2), 4);
                    Glyphs.Draw(g, "close", c, hot ? Theme.Text : Theme.SubText);
                }
                // a thin line between two plain tabs (none next to the open tab)
                if (i < shown.Count - 1 && i != ai && i + 1 != ai)
                    using (Pen p = new Pen(sep))
                    {
                        int h = (Height - TabTop) / 2, top = TabTop + (Height - TabTop - h) / 2;
                        g.DrawLine(p, r.Right, top, r.Right, top + h);
                    }
            }
            if (hoverPlus) Theme.FillRound(g, Theme.Hover, plus, 7);
            Glyphs.Draw(g, "plus", new RectangleF(plus.X + 6, plus.Y + 6, plus.Width - 12, plus.Height - 12), Theme.SubText);
            Theme.PaintCardCorners(this, g);
        }

        private static GraphicsPath TopRounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddLine(r.X, r.Bottom, r.X, r.Y + radius);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Y + radius, r.Right, r.Bottom);
            return p;
        }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Layout2();
            int i = IndexAt(e.Location);
            bool close = i >= 0 && Closable && Rectangle.Inflate(CloseRectOf(rects[i]), 2, 2).Contains(e.Location);
            bool plusHot = plus.Contains(e.Location);
            if (i != hover || close != hoverClose || plusHot != hoverPlus)
            {
                hover = i;
                hoverClose = close;
                hoverPlus = plusHot;
                string t = plusHot ? L.T("Open another page") : close ? L.T("Close the tab") : i >= 0 && TipOf != null ? TipOf(shown[i]) : "";
                if (t != tipText) { tipText = t; tip.SetToolTip(this, t); }
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1;
            hoverClose = hoverPlus = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Layout2();
            if (e.Button == MouseButtons.Left && plus.Contains(e.Location))
            {
                if (AddClicked != null) AddClicked(PointToScreen(new Point(plus.X, plus.Bottom + 2)));
                return;
            }
            int i = IndexAt(e.Location);
            if (i < 0) return;
            PageTab t = shown[i];
            bool close = Closable && (e.Button == MouseButtons.Middle ||
                                      (e.Button == MouseButtons.Left && Rectangle.Inflate(CloseRectOf(rects[i]), 2, 2).Contains(e.Location)));
            if (close) { if (TabClosed != null) TabClosed(t); return; }
            if (e.Button == MouseButtons.Left && TabSelected != null) TabSelected(t);
        }
    }

    // =====================================================================
    //  Search box (command search, symbol search)
    // =====================================================================

    /// <summary>A rounded search box: a search icon, a borderless text box, a grey placeholder and an optional key hint.</summary>
    public class SearchBox : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, string lp);
        private const int EM_SETCUEBANNER = 0x1501;

        public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None };
        private string placeholder = "", hint = "";

        public SearchBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 30;
            Cursor = Cursors.IBeam;
            Box.Font = Theme.Font;
            Controls.Add(Box);
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Box.TextChanged += delegate { Invalidate(); };
            Box.HandleCreated += delegate { ApplyCue(); };
            BackColor = Theme.Surface;
        }

        public string Placeholder { get { return placeholder; } set { placeholder = value ?? ""; ApplyCue(); } }

        /// <summary>A grey key hint at the right end (Ctrl+Q), shown while the box is empty.</summary>
        public string Hint { get { return hint; } set { hint = value ?? ""; PerformLayout(); Invalidate(); } }

        private void ApplyCue()
        {
            if (!Box.IsHandleCreated) return;
            try { SendMessage(Box.Handle, EM_SETCUEBANNER, (IntPtr)1, placeholder); }
            catch (Exception) { /* no cue banner on this system */ }
        }

        private Color Fill { get { return Theme.Field; } }

        private int HintWidth { get { return hint == "" ? 0 : TextRenderer.MeasureText(hint, Theme.FontSmall).Width + 12; } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int left = Height >= 36 ? 40 : 34, right = 14 + HintWidth;
            Box.SetBounds(left, Math.Max(0, (Height - Box.PreferredHeight) / 2 + 1), Math.Max(10, Width - left - right), Box.PreferredHeight);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parent = Parent != null ? Parent.BackColor : Theme.Surface;
            g.Clear(parent);
            if (Box.BackColor != Fill) Box.BackColor = Fill;
            if (Box.ForeColor != Theme.Text) Box.ForeColor = Theme.Text;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillRound(g, Fill, r, r.Height / 2);
            if (Box.Focused) Theme.DrawRound(g, Theme.Accent, r, r.Height / 2);
            Glyphs.Draw(g, "search", new RectangleF(Height >= 36 ? 15 : 11, (Height - 16) / 2f, 16, 16), Theme.SubText);
            if (hint != "" && Box.Text == "")
            {
                Rectangle key = new Rectangle(Width - HintWidth - 14, (Height - 22) / 2, HintWidth + 2, 22);
                Theme.FillRound(g, Theme.Surface, key, 5);
                TextRenderer.DrawText(g, hint, Theme.FontSmall, key, Theme.SubText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    // =====================================================================
    //  Command search (Ctrl+Q)
    // =====================================================================
    public class CommandEntry
    {
        public string Name, Path, Shortcut;
        public Action Run;
    }

    /// <summary>The list under the command search: name, menu path in grey, shortcut. It never takes the focus.</summary>
    public class CommandPopup : Form
    {
        private const int RowH = 30, MaxRows = 10, ListWidth = 460;
        private List<CommandEntry> items = new List<CommandEntry>();
        private int selected = -1, hover = -1, top;
        public Action<CommandEntry> Chosen;

        public CommandPopup()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.Font;
            HandleCreated += delegate { Theme.RoundPopup(this); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80;        // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                cp.ClassStyle |= 0x20000;               // CS_DROPSHADOW
                return cp;
            }
        }

        public CommandEntry Current { get { return selected >= 0 && selected < items.Count ? items[selected] : null; } }

        public void ShowList(Control anchor, List<CommandEntry> list)
        {
            items = list;
            selected = list.Count > 0 ? 0 : -1;
            top = 0;
            int rows = Math.Max(1, Math.Min(MaxRows, list.Count));
            Point at = anchor.PointToScreen(new Point(anchor.Width - ListWidth, anchor.Height + 4));
            Rectangle screen = Screen.FromControl(anchor).WorkingArea;
            at.X = Math.Max(screen.Left + 4, Math.Min(at.X, screen.Right - ListWidth - 4));
            Bounds = new Rectangle(at, new Size(ListWidth, rows * RowH + 10));
            if (!Visible) Show(anchor.FindForm());
            Invalidate();
        }

        public void MoveSelection(int delta)
        {
            if (items.Count == 0) return;
            selected = Math.Max(0, Math.Min(items.Count - 1, selected + delta));
            if (selected < top) top = selected;
            if (selected >= top + MaxRows) top = selected - MaxRows + 1;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (items.Count == 0)
            {
                TextRenderer.DrawText(g, L.T("No command found."), Theme.Font, new Rectangle(14, 5, Width - 28, RowH), Theme.SubText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }
            for (int i = top; i < Math.Min(items.Count, top + MaxRows); i++)
            {
                CommandEntry c = items[i];
                Rectangle r = new Rectangle(5, 5 + (i - top) * RowH, Width - 10, RowH);
                if (i == selected) Theme.FillRound(g, Theme.AccentSoft, r, 6);
                else if (i == hover) Theme.FillRound(g, Theme.Hover, r, 6);
                int sw = string.IsNullOrEmpty(c.Shortcut) ? 0 : TextRenderer.MeasureText(c.Shortcut, Theme.FontSmall).Width + 12;
                int nw = TextRenderer.MeasureText(c.Name, Theme.Font).Width;
                Rectangle nr = new Rectangle(r.X + 10, r.Y, Math.Min(nw + 2, r.Width - 20 - sw), r.Height);
                TextRenderer.DrawText(g, c.Name, Theme.Font, nr, i == selected ? Theme.AccentText : Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                Rectangle pr = new Rectangle(nr.Right + 8, r.Y, Math.Max(0, r.Right - sw - nr.Right - 16), r.Height);
                TextRenderer.DrawText(g, c.Path, Theme.FontSmall, pr, Theme.SubText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (sw > 0)
                    TextRenderer.DrawText(g, c.Shortcut, Theme.FontSmall, new Rectangle(r.Right - sw - 6, r.Y, sw, r.Height), Theme.SubText,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private int RowAt(Point p)
        {
            int i = top + (p.Y - 5) / RowH;
            return p.Y < 5 || i >= items.Count || i >= top + MaxRows ? -1 : i;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = RowAt(e.Location);
            if (i != hover) { hover = i; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            MoveSelection(e.Delta > 0 ? -3 : 3);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = RowAt(e.Location);
            if (i >= 0 && Chosen != null) Chosen(items[i]);
        }
    }

    // =====================================================================
    //  Rich tooltips of the icon row
    // =====================================================================

    /// <summary>
    /// A dark tooltip with the bold name of the command, its shortcut key in a small outlined box and one line of help.
    /// </summary>
    public sealed class RichTip : Form
    {
        private const int TipWidth = 230;
        private static RichTip instance;
        private static readonly Timer timer = new Timer { Interval = 450 };
        private static ToolStripItem pending;
        private static readonly ConditionalWeakTable<ToolStripItem, Func<string[]>> texts = new ConditionalWeakTable<ToolStripItem, Func<string[]>>();
        private string title = "", key = "", help = "";

        static RichTip()
        {
            timer.Tick += delegate
            {
                timer.Stop();
                if (pending == null || !pending.Selected || pending.Owner == null || !pending.Owner.Visible) return;
                Func<string[]> f;
                if (!texts.TryGetValue(pending, out f)) return;
                if (instance == null || instance.IsDisposed) instance = new RichTip();
                instance.ShowFor(pending, f());
            };
        }

        private RichTip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            HandleCreated += delegate { Theme.RoundPopup(this, true); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x20;     // no activate, tool window, click-through
                return cp;
            }
        }

        /// <summary>Gives a toolbar item a rich tooltip; text returns { name, key (or ""), help }.</summary>
        public static void Attach(ToolStripItem item, Func<string[]> text)
        {
            item.ToolTipText = "";
            item.AutoToolTip = false;
            Func<string[]> old;
            if (texts.TryGetValue(item, out old)) texts.Remove(item);
            texts.Add(item, text);
            item.MouseEnter += delegate { pending = item; timer.Stop(); timer.Start(); };
            item.MouseLeave += delegate { HideTip(); };
            item.MouseDown += delegate { HideTip(); };
        }

        public static void HideTip()
        {
            timer.Stop();
            pending = null;
            if (instance != null && !instance.IsDisposed && instance.Visible) instance.Hide();
        }

        private void ShowFor(ToolStripItem item, string[] t)
        {
            title = t.Length > 0 ? t[0] : "";
            key = t.Length > 1 ? t[1] ?? "" : "";
            help = t.Length > 2 ? t[2] ?? "" : "";
            int textW = TipWidth - 24;
            Size hs = help == "" ? Size.Empty : TextRenderer.MeasureText(help, Theme.FontSmall, new Size(textW, 0), TextFormatFlags.WordBreak);
            int h = 10 + 20 + (help == "" ? 0 : 4 + hs.Height) + 10;
            Rectangle b = item.Bounds;
            Point at = item.Owner.PointToScreen(new Point(b.X, b.Bottom + 6));
            Rectangle screen = Screen.FromPoint(at).WorkingArea;
            at.X = Math.Max(screen.Left + 4, Math.Min(at.X, screen.Right - TipWidth - 4));
            if (at.Y + h > screen.Bottom) at.Y = item.Owner.PointToScreen(new Point(b.X, b.Y)).Y - h - 6;
            Bounds = new Rectangle(at, new Size(TipWidth, h));
            if (!Visible) Show(item.Owner.FindForm());
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.TipBack);
            int x = 12, y = 10;
            int kw = key == "" ? 0 : TextRenderer.MeasureText(key, Theme.FontSmall).Width + 10;
            TextRenderer.DrawText(g, title, Theme.FontBold, new Rectangle(x, y, Width - 2 * x - kw - 6, 20), Theme.TipText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            if (kw > 0)
            {
                Rectangle kr = new Rectangle(Width - x - kw, y + 1, kw, 18);
                Theme.DrawRound(g, Theme.Blend(Theme.TipText, Theme.TipBack, 0.55f), kr, 4);
                TextRenderer.DrawText(g, key, Theme.FontSmall, kr, Theme.TipText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (help != "")
                TextRenderer.DrawText(g, help, Theme.FontSmall, new Rectangle(x, y + 24, Width - 2 * x, Height - y - 24), Theme.Blend(Theme.TipText, Theme.TipBack, 0.22f),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        }
    }

    // =====================================================================
    //  Zoom slider of the status bar
    // =====================================================================
    public class ZoomSlider : Control
    {
        public const float Min = 10, Max = 1600;
        private float value = 100;
        private bool dragging;
        public event EventHandler ValueChanged;

        public ZoomSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(110, 22);
            Cursor = Cursors.Hand;
        }

        /// <summary>Zoom in percent (set by the program; does not raise ValueChanged).</summary>
        public float Value
        {
            get { return value; }
            set { this.value = Math.Max(Min, Math.Min(Max, value)); Invalidate(); }
        }

        private float Frac { get { return (float)(Math.Log(value / Min) / Math.Log(Max / Min)); } }
        private int Left0 { get { return 7; } }
        private int TrackW { get { return Math.Max(1, Width - 14); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            float cy = Height / 2f;
            Theme.FillRound(g, Theme.Border, new RectangleF(Left0, cy - 2, TrackW, 4), 2);
            float kx = Left0 + Frac * TrackW;
            Theme.FillRound(g, Theme.Accent, new RectangleF(Left0, cy - 2, kx - Left0, 4), 2);
            Theme.FillRound(g, dragging ? Theme.AccentPressed : Theme.Accent, new RectangleF(kx - 7, cy - 7, 14, 14), 7);
        }

        private void SetFromX(int x)
        {
            float f = Math.Max(0, Math.Min(1, (x - Left0) / (float)TrackW));
            value = (float)(Min * Math.Pow(Max / Min, f));
            // snap near 100 %
            if (Math.Abs(value - 100) < 6) value = 100;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            Capture = true;
            SetFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
            Invalidate();
        }
    }

    // =====================================================================
    //  Properties panel: a header with the symbol preview over the property list
    // =====================================================================
    public class PropertiesPanel : UserControl
    {
        public readonly PropertyGrid Grid;
        private readonly PropertiesHeader header = new PropertiesHeader();

        public PropertiesPanel(PropertyGrid grid)
        {
            Grid = grid;
            BackColor = Theme.Surface;
            ofPage = Ui.IconBtn("settings", L.T("Page Properties..."), delegate { if (EditPage != null) EditPage(); }, 170);
            ofPage.Location = new Point(12, 70);
            Controls.Add(ofPage);
            Ui.Add(this, header, DockStyle.Top);
            Ui.Add(this, grid, DockStyle.Fill);
        }

        private readonly Button ofPage;
        /// <summary>The page's own properties are asked for (nothing is selected).</summary>
        public Action EditPage;

        /// <summary>
        /// Shows what is selected: a symbol with its name, tag and place, or the page when nothing is selected - with the key to its
        /// properties in place of an empty list.
        /// </summary>
        public void ShowSelection(Project p, Page page, IList<Entity> sel)
        {
            header.Set(p, page, sel);
            bool some = sel != null && sel.Count > 0;
            Grid.Visible = some;
            ofPage.Visible = !some && p != null && page != null;
        }
    }

    public class PropertiesHeader : Control
    {
        private string title = "", tag = "", place = "", icon = "pages";
        private SymbolDef def;

        public PropertiesHeader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 64;
        }

        /// <summary>"Page 012, column 5, row B" for a point of the sheet.</summary>
        public static string PlaceOf(Project p, Page page, float x, float y)
        {
            int col = Xref.ColumnOf(p, x);
            float rh = Math.Max(1f, (Renderer.DrawingArea(p).Bottom - Renderer.Margin) / 6f);
            int row = Math.Max(0, Math.Min(5, (int)Math.Floor((y - Renderer.Margin) / rh)));
            return string.Format(L.T("Page {0}, column {1}, row {2}"), page.Id, col, (char)('A' + row));
        }

        public void Set(Project p, Page page, IList<Entity> sel)
        {
            def = null;
            tag = "";
            icon = "pages";
            if (p == null || page == null)
            {
                title = L.T("Nothing selected");
                place = "";
            }
            else if (sel == null || sel.Count == 0)
            {
                title = page.DisplayName;
                place = p.Name != "" ? p.Name : System.IO.Path.GetFileName(p.Folder);
            }
            else if (sel.Count > 1)
            {
                title = string.Format(L.T("{0} parts selected"), sel.Count);
                place = string.Format(L.T("Page {0}"), page.Id);
                icon = "select";
            }
            else
            {
                Entity e = sel[0];
                SymbolEntity s = e as SymbolEntity;
                WireEntity w = e as WireEntity;
                TextEntity t = e as TextEntity;
                RectangleF b = e.Bounds();
                PointF at = s != null ? new PointF(s.X, s.Y) : t != null ? new PointF(t.X, t.Y) : new PointF(b.X + b.Width / 2, b.Y + b.Height / 2);
                place = PlaceOf(p, page, at.X, at.Y);
                if (s != null)
                {
                    def = s.Def;
                    title = def != null && def.Name.Get(L.Lang) != "" ? def.Name.Get(L.Lang) : s.Symbol;
                    tag = s.Tag ?? "";
                    icon = "symbols";
                }
                else if (w != null) { title = L.T("Wire"); tag = w.Label ?? ""; icon = "wire"; }
                else if (t != null) { title = L.T("Text"); tag = t.Key ?? ""; icon = "text"; }
                else if (e is RectEntity) { title = L.T("Rectangle"); icon = "rect"; }
                else if (e is LineEntity) { title = L.T("Line"); icon = "line"; }
                else { title = e.TypeName; icon = "properties"; }
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            Rectangle tile = new Rectangle(12, 12, 40, 40);
            Theme.FillRound(g, Theme.AccentSoft, tile, 10);
            if (def != null) SymbolThumb.Draw(g, def, RectangleF.Inflate(tile, -7, -7), Theme.AccentText);
            else
            {
                Image img = Icons.Accent(icon, 20);
                if (img != null) g.DrawImage(img, tile.X + 10, tile.Y + 10, 20, 20);
            }
            int x = tile.Right + 12, w = Width - x - 10;
            int tw = Math.Min(TextRenderer.MeasureText(title, Theme.Title).Width, w - (tag != "" ? 50 : 0));
            TextRenderer.DrawText(g, title, Theme.Title, new Rectangle(x, 12, Math.Max(0, tw + 2), 22), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (tag != "")
                TextRenderer.DrawText(g, tag, Theme.Mono, new Rectangle(x + tw + 8, 12, Math.Max(0, w - tw - 8), 22), Theme.AccentText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, place, Theme.FontSmall, new Rectangle(x, 34, Math.Max(0, w), 18), Theme.SubText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    /// <summary>Small pictures of library symbols (the property header, the symbol list).</summary>
    public static class SymbolThumb
    {
        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();
        private static Library cachedFor;

        private static RectangleF BoundsOf(SymbolDef def)
        {
            RectangleF b = RectangleF.Empty;
            foreach (Entity gr in def.Graphics)
            {
                if (gr is TextEntity || gr is SymbolEntity) continue;
                RectangleF r = gr.Bounds();
                if (r.Width <= 0 && r.Height <= 0) continue;
                b = b.IsEmpty ? r : RectangleF.Union(b, r);
            }
            return b;
        }

        /// <summary>Draws the lines of a symbol (no texts) fitted into a box, in one colour.</summary>
        public static void Draw(Graphics g, SymbolDef def, RectangleF box, Color color, int rot = 0, bool mirror = false)
        {
            if (def == null) return;
            RectangleF b = BoundsOf(def);
            if (b.IsEmpty) return;
            bool across = rot % 180 != 0;
            float scale = Math.Min(box.Width / Math.Max(across ? b.Height : b.Width, 0.5f), box.Height / Math.Max(across ? b.Width : b.Height, 0.5f));
            scale = Math.Min(scale, 6f);
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X + box.Width / 2, box.Y + box.Height / 2);
            g.RotateTransform(rot);
            g.ScaleTransform(mirror ? -scale : scale, scale);
            g.TranslateTransform(-(b.X + b.Width / 2), -(b.Y + b.Height / 2));
            float width = 1.3f / scale;
            foreach (Entity gr in def.Graphics)
            {
                if (gr is TextEntity || gr is SymbolEntity) continue;
                Entity x = gr.Clone();
                x.Color = "";
                StrokeEntity se = x as StrokeEntity;
                if (se != null) se.Width = 0;
                Renderer.DrawEntity(g, x, false, width, color);
            }
            g.Restore(st);
        }

        /// <summary>A small picture of a symbol (kept until the library is loaded again).</summary>
        public static Image Icon(SymbolDef def, int size, Color color, int rot = 0, bool mirror = false)
        {
            if (def == null) return null;
            if (cachedFor != App.Lib) { cache.Clear(); cachedFor = App.Lib; }
            string key = Placing.Key(def.Id, rot, mirror) + "@" + size + "@" + color.ToArgb();
            Image img;
            if (cache.TryGetValue(key, out img)) return img;
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp)) Draw(g, def, new RectangleF(1, 1, size - 2, size - 2), color, rot, mirror);
            cache[key] = bmp;
            return bmp;
        }
    }
}
