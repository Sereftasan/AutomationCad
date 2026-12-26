using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    public enum DockSpot { LeftTop, LeftBottom, RightTop, RightBottom, Bottom }

    /// <summary>One side panel (Pages, Symbols, Properties, Options). Several of them can share a place as tabs.</summary>
    public class DockTab
    {
        public string Key;
        public string Icon;             // icon name (Data\Icons)
        public string Title;            // English; translated when shown
        public Control Content;
        public DockSpot Spot;
        /// <summary>A tool window that was docked: its tab has a close button, and it can be made floating again.</summary>
        public bool Closable;
        public Action Closing, Floating;
        /// <summary>A small count shown after the title (the number of problems of the verification), or null.</summary>
        public string Badge;
        /// <summary>Called after the tab was dragged to another place.</summary>
        public Action<DockSpot> Moved;
    }

    /// <summary>
    /// Simple docking: the window has a left and a right column, each with an upper and a lower place, and a place
    /// under the drawing (wide panels like the translations). Panels in the same place form a tab group (one visible at a time).
    /// A tab can be dragged to another place, a column can be folded to a narrow strip of buttons, and the bottom place
    /// to its row of tabs.
    /// </summary>
    public class DockManager
    {
        private readonly Control host;
        private readonly DockColumn left, right;
        private readonly DockBottom bottom;
        private readonly Splitter leftSplitter, rightSplitter, bottomSplitter;
        private readonly List<DockTab> tabs = new List<DockTab>();
        private Rectangle dragFrame = Rectangle.Empty;

        /// <summary>The room between the drawing and the panels.</summary>
        public const int Gap = 8;

        private bool alone;

        /// <summary>Only the middle is shown (a page like Home or Translations, or F11): the side panels are put away for now.</summary>
        public bool Alone
        {
            get { return alone; }
            set
            {
                if (alone == value) return;
                alone = value;
                if (alone) folded = new[] { left.Collapsed, right.Collapsed, bottom.Collapsed };
                else if (folded != null)
                {
                    // the places opened in full screen are as they were before
                    left.Collapsed = folded[0]; right.Collapsed = folded[1]; bottom.Collapsed = folded[2];
                }
                peek[0] = peek[1] = peek[2] = false;
                UpdateLayout();
            }
        }

        // in full screen (the drawing alone) a panel that is asked for is shown, until it is folded or full screen is left
        private readonly bool[] peek = new bool[3];              // left, right, under the drawing
        private bool[] folded;
        public bool CanPeek;

        private bool Peeking { get { return alone && CanPeek; } }

        /// <summary>In full screen: the place of a panel shown, or put away again when the panel is on the screen.</summary>
        public void TogglePeek(string key)
        {
            DockTab tab = tabs.FirstOrDefault(t => t.Key == key);
            if (tab == null) return;
            if (Peeking && IsShown(key)) { peek[PlaceOf(tab.Spot)] = false; UpdateLayout(); }
            else Activate(key);
        }

        private static int PlaceOf(DockSpot spot) { return spot == DockSpot.Bottom ? 2 : spot == DockSpot.LeftTop || spot == DockSpot.LeftBottom ? 0 : 1; }

        /// <summary>Folding a place in full screen puts it away whole. False: not in full screen.</summary>
        public bool PutAway(DockColumn column)
        {
            if (!Peeking) return false;
            peek[column == null ? 2 : column == left ? 0 : 1] = false;
            UpdateLayout();
            return true;
        }

        public DockManager(Control host, Control center)
        {
            this.host = host;
            host.Padding = new Padding(0, 0, Gap, 4);
            left = new DockColumn(this, true) { Width = (int)App.Settings.Num("dockLeftWidth", 240), MinimumSize = new Size(IconStrip.StripWidth + 2, 0) };
            right = new DockColumn(this, false) { Width = (int)App.Settings.Num("dockRightWidth", 290), MinimumSize = new Size(IconStrip.StripWidth + 2, 0) };
            leftSplitter = new GapSplitter { Width = Gap, MinSize = 200 };
            rightSplitter = new GapSplitter { Width = Gap, MinSize = 240 };
            bottom = new DockBottom(this) { Height = (int)App.Settings.Num("dockBottomHeight", 150) };
            bottomSplitter = new GapSplitter { Height = Gap, MinSize = 80, MinExtra = 120 };
            middle = new CardHost();
            this.center = center;
            bottomWide = App.Settings.Bool("dockBottomWide", false);
            Arrange();
            left.Collapsed = App.Settings.Bool("dockLeftCollapsed");
            right.Collapsed = App.Settings.Bool("dockRightCollapsed");
            bottom.Collapsed = App.Settings.Bool("dockBottomCollapsed", true);      // at first only its tabs show
        }

        private readonly CardHost middle;
        private readonly Control center;
        private bool bottomWide;

        /// <summary>
        /// Who gets the lower corners of the window: the panel under the drawing (it then runs over the full width, under the
        /// side panels too - good for wide tables like the translations), or the side panels (they run down to the bottom).
        /// </summary>
        public bool BottomWide
        {
            get { return bottomWide; }
            set
            {
                if (bottomWide == value) return;
                bottomWide = value;
                Arrange();
                UpdateLayout();
                App.Settings["dockBottomWide"] = value;
                Save();
            }
        }

        /// <summary>Puts the panels into the window; controls added first get the outer edges.</summary>
        private void Arrange()
        {
            host.SuspendLayout();
            foreach (Control c in new Control[] { bottom, bottomSplitter, left, leftSplitter, right, rightSplitter, center, middle })
                if (c.Parent != null) c.Parent.Controls.Remove(c);
            if (bottomWide)
            {
                Ui.Add(host, bottom, DockStyle.Bottom);
                Ui.Add(host, bottomSplitter, DockStyle.Bottom);
            }
            else
            {
                Ui.Add(middle, bottom, DockStyle.Bottom);
                Ui.Add(middle, bottomSplitter, DockStyle.Bottom);
            }
            Ui.Add(middle, center, DockStyle.Fill);
            Ui.Add(host, left, DockStyle.Left);
            Ui.Add(host, leftSplitter, DockStyle.Left);
            Ui.Add(host, right, DockStyle.Right);
            Ui.Add(host, rightSplitter, DockStyle.Right);
            Ui.Add(host, middle, DockStyle.Fill);
            host.ResumeLayout();
        }

        public Control Host { get { return host; } }

        public IList<DockTab> Tabs { get { return tabs; } }

        public void Add(DockTab tab)
        {
            JsonObject saved = App.Settings.Obj("dock");
            if (!tab.Closable && saved != null && saved.Has(tab.Key)) tab.Spot = Geo.ParseEnum(saved.Str(tab.Key), tab.Spot);
            tabs.Add(tab);
            Zone(tab.Spot).AddTab(tab);
            UpdateLayout();
        }

        /// <summary>Takes a panel out of the window (a closed or floating tool window).</summary>
        public void Remove(DockTab tab)
        {
            if (!tabs.Remove(tab)) return;
            Zone(tab.Spot).RemoveTab(tab);
            UpdateLayout();
        }

        public bool Has(string key) { return tabs.Any(t => t.Key == key); }

        private DockColumn Column(DockSpot spot)
        {
            if (spot == DockSpot.Bottom) return null;
            return spot == DockSpot.LeftTop || spot == DockSpot.LeftBottom ? left : right;
        }

        private DockZone Zone(DockSpot spot)
        {
            if (spot == DockSpot.Bottom) return bottom.Zone;
            DockColumn c = Column(spot);
            return spot == DockSpot.LeftTop || spot == DockSpot.RightTop ? c.ZoneTop : c.ZoneBottom;
        }

        private void Open(DockSpot spot)
        {
            DockColumn c = Column(spot);
            if (c != null) c.Collapsed = false; else bottom.Collapsed = false;
        }

        public void Move(DockTab tab, DockSpot spot)
        {
            if (tab.Spot == spot) return;
            Zone(tab.Spot).RemoveTab(tab);
            tab.Spot = spot;
            Zone(spot).AddTab(tab);
            Open(spot);
            UpdateLayout();
            if (tab.Moved != null) tab.Moved(spot);
            Save();
        }

        public void Activate(string key)
        {
            DockTab tab = tabs.FirstOrDefault(t => t.Key == key);
            if (tab == null) return;
            Open(tab.Spot);
            if (Peeking) peek[PlaceOf(tab.Spot)] = true;
            Zone(tab.Spot).Activate(tab);
            UpdateLayout();
        }

        /// <summary>Is the panel on the screen now (its place is open and it is the active tab)?</summary>
        public bool IsShown(string key)
        {
            DockTab tab = tabs.FirstOrDefault(t => t.Key == key);
            if (tab == null) return false;
            DockColumn c = Column(tab.Spot);
            bool open = c != null ? c.Visible && !c.Collapsed : bottom.Visible && !bottom.Collapsed;
            return open && Zone(tab.Spot).Active == tab;
        }

        /// <summary>Call after the program language changed.</summary>
        public void RefreshHeaders() { Retitle(); }

        public void Retitle()
        {
            left.Invalidate(true);
            right.Invalidate(true);
            bottom.Invalidate(true);
        }

        public void UpdateLayout()
        {
            if (alone)
            {
                host.SuspendLayout();
                if (peek[0]) left.UpdateLayout(); else left.Visible = false;
                if (peek[1]) right.UpdateLayout(); else right.Visible = false;
                if (peek[2]) bottom.UpdateLayout(); else bottom.Visible = false;
                leftSplitter.Visible = peek[0];
                rightSplitter.Visible = peek[1];
                bottomSplitter.Visible = peek[2];
                host.ResumeLayout(true);
                return;
            }
            left.UpdateLayout();
            right.UpdateLayout();
            bottom.UpdateLayout();
            leftSplitter.Visible = left.Visible && !left.Collapsed;
            rightSplitter.Visible = right.Visible && !right.Collapsed;
            bottomSplitter.Visible = bottom.Visible && !bottom.Collapsed;
        }

        public void Save()
        {
            if (alone && folded != null) return;             // full screen is not the window's arrangement
            JsonObject o = new JsonObject();
            foreach (DockTab t in tabs) if (!t.Closable) o[t.Key] = t.Spot.ToString();
            App.Settings["dock"] = o;
            if (!left.Collapsed) App.Settings["dockLeftWidth"] = (double)left.Width;
            if (!right.Collapsed) App.Settings["dockRightWidth"] = (double)right.Width;
            if (!bottom.Collapsed && bottom.Visible) App.Settings["dockBottomHeight"] = (double)bottom.Height;
            App.Settings["dockLeftCollapsed"] = left.Collapsed;
            App.Settings["dockRightCollapsed"] = right.Collapsed;
            App.Settings["dockBottomCollapsed"] = bottom.Collapsed;
            App.SaveSettings();
        }

        // ----- dragging a tab to another place
        private DockSpot SpotAt(Point screen)
        {
            Rectangle r = host.RectangleToScreen(host.ClientRectangle);
            // the lower third of the middle: under the drawing
            if (screen.X > r.Left + r.Width / 4 && screen.X < r.Right - r.Width / 4 && screen.Y > r.Top + r.Height * 2 / 3) return DockSpot.Bottom;
            bool isLeft = screen.X < r.Left + r.Width / 2, isTop = screen.Y < r.Top + r.Height / 2;
            return isLeft ? (isTop ? DockSpot.LeftTop : DockSpot.LeftBottom) : (isTop ? DockSpot.RightTop : DockSpot.RightBottom);
        }

        private Rectangle SpotRect(DockSpot spot)
        {
            Rectangle r = host.RectangleToScreen(host.ClientRectangle);
            int w = Math.Min(280, r.Width / 3), h = r.Height / 2;
            if (spot == DockSpot.Bottom) return new Rectangle(r.Left + w, r.Bottom - r.Height / 3, r.Width - 2 * w, r.Height / 3);
            bool isLeft = spot == DockSpot.LeftTop || spot == DockSpot.LeftBottom, isTop = spot == DockSpot.LeftTop || spot == DockSpot.RightTop;
            return new Rectangle(isLeft ? r.Left : r.Right - w, isTop ? r.Top : r.Top + h, w, h);
        }

        private DropHint dropHint;

        public void DragOver(Point screen)
        {
            Rectangle target = SpotRect(SpotAt(screen));
            if (target == dragFrame) return;
            dragFrame = target;
            if (dropHint == null || dropHint.IsDisposed) dropHint = new DropHint();
            dropHint.ShowAt(target, host.FindForm());
        }

        public void DragEnd(DockTab tab, Point screen, bool drop)
        {
            if (dropHint != null && !dropHint.IsDisposed) dropHint.Hide();
            dragFrame = Rectangle.Empty;
            if (drop) Move(tab, SpotAt(screen));
        }

        public ContextMenuStrip MoveMenu(DockTab tab)
        {
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
            m.Opening += delegate { Theme.Roomy(m.Items); };
            string[] names = { "Move to left, top", "Move to left, bottom", "Move to right, top", "Move to right, bottom", "Move under the drawing" };
            string[] icons = { "dock_left", "dock_left", "dock_right", "dock_right", "dock_bottom" };
            for (int i = 0; i < names.Length; i++)
            {
                DockSpot spot = (DockSpot)i;
                ToolStripMenuItem item = new ToolStripMenuItem(L.T(names[i]), Icons.Get(icons[i], 16), delegate { Move(tab, spot); });
                item.Enabled = tab.Spot != spot;
                m.Items.Add(item);
            }
            if (tab.Spot == DockSpot.Bottom)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(new ToolStripMenuItem(L.T("Use the full window width (under the side panels too)"), null, delegate { BottomWide = !BottomWide; }) { Checked = BottomWide });
            }
            if (tab.Closable)
            {
                m.Items.Add(new ToolStripSeparator());
                if (tab.Floating != null) m.Items.Add(new ToolStripMenuItem(L.T("Float (separate window)"), Icons.Get("float", 16), delegate { tab.Floating(); }));
                m.Items.Add(new ToolStripMenuItem(L.T("Close"), Icons.Get("close", 16), delegate { CloseTab(tab); }));
            }
            return m;
        }

        public void CloseTab(DockTab tab)
        {
            if (tab.Closing != null) tab.Closing(); else Remove(tab);
        }

        /// <summary>Folds the place of a zone: a column to its strip, the bottom place to its tab row.</summary>
        public void Fold(DockZone zone)
        {
            if (PutAway(zone.Column)) return;
            if (zone.Column != null) zone.Column.Collapse();
            else { bottom.Collapsed = !bottom.Collapsed; UpdateLayout(); Save(); }
        }

        public void Unfold(DockZone zone, DockTab tab)
        {
            if (zone.Column == null && bottom.Collapsed) { bottom.Collapsed = false; zone.Activate(tab); UpdateLayout(); Save(); }
        }

        public bool BottomFolded { get { return bottom.Collapsed; } }

        /// <summary>Makes the open panel under the drawing at least this high (a list that needs room was opened there).</summary>
        public void EnsureBottomHeight(int height)
        {
            if (!bottom.Visible || bottom.Collapsed || bottom.Height >= height) return;
            int room = host.ClientSize.Height - 2 * Gap - 220;          // leave the drawing a usable height
            bottom.Height = Math.Max(bottom.Height, Math.Min(height, room));
            UpdateLayout();
        }
    }

    /// <summary>Left or right column (a card): upper place, lower place, and the folded strip.</summary>
    public class DockColumn : Card
    {
        private readonly DockManager manager;
        private readonly bool isLeft;
        private readonly Splitter splitter = new Splitter { Height = 7, BackColor = Theme.Surface, MinSize = 60 };
        private readonly IconStrip strip;
        private bool collapsed;
        private int expandedWidth = 270;

        public readonly DockZone ZoneTop, ZoneBottom;

        public DockColumn(DockManager manager, bool isLeft)
        {
            this.manager = manager;
            this.isLeft = isLeft;
            ZoneTop = new DockZone(manager, this);
            ZoneBottom = new DockZone(manager, this) { Height = 300 };
            strip = new IconStrip(this);
            Ui.Add(this, strip, isLeft ? DockStyle.Left : DockStyle.Right);
            Ui.Add(this, ZoneBottom, DockStyle.Bottom);
            Ui.Add(this, splitter, DockStyle.Bottom);
            Ui.Add(this, ZoneTop, DockStyle.Fill);
            strip.Visible = false;
        }

        public bool IsLeft { get { return isLeft; } }
        public IEnumerable<DockTab> AllTabs { get { return ZoneTop.Tabs.Concat(ZoneBottom.Tabs); } }

        public bool Collapsed
        {
            get { return collapsed; }
            set
            {
                if (collapsed == value) return;
                if (value) expandedWidth = Width;
                collapsed = value;
                UpdateLayout();
                if (!value) Width = Math.Max(200, expandedWidth);
            }
        }

        public void Expand(DockTab tab)
        {
            Collapsed = false;
            if (tab != null) (ZoneTop.Tabs.Contains(tab) ? ZoneTop : ZoneBottom).Activate(tab);
            manager.UpdateLayout();
            manager.Save();
        }

        public void Collapse()
        {
            if (manager.PutAway(this)) return;
            Collapsed = true;
            manager.UpdateLayout();
            manager.Save();
        }

        public void UpdateLayout()
        {
            bool hasTop = ZoneTop.Tabs.Count > 0, hasBottom = ZoneBottom.Tabs.Count > 0;
            Visible = hasTop || hasBottom;
            if (!Visible) return;
            SuspendLayout();
            strip.Visible = collapsed;
            if (collapsed)
            {
                ZoneTop.Visible = ZoneBottom.Visible = splitter.Visible = false;
                Width = IconStrip.StripWidth + Padding.Horizontal;
                strip.Invalidate();
            }
            else
            {
                ZoneTop.Visible = hasTop;
                ZoneBottom.Visible = hasBottom;
                splitter.Visible = hasTop && hasBottom;
                if (hasBottom && !hasTop) ZoneBottom.Dock = DockStyle.Fill;
                else
                {
                    if (ZoneBottom.Dock != DockStyle.Bottom)
                    {
                        ZoneBottom.Dock = DockStyle.Bottom;
                        ZoneBottom.Height = Math.Max(120, Height / 2);
                    }
                    else if (hasTop && ZoneBottom.Height > Height - 100) ZoneBottom.Height = Math.Max(120, Height / 2);
                }
                if (Width <= IconStrip.StripWidth + Padding.Horizontal) Width = Math.Max(200, expandedWidth);
            }
            ResumeLayout();
        }
    }

    /// <summary>The place under the drawing (a card): one tab group; folded it shows only its row of tabs.</summary>
    public class DockBottom : Card
    {
        public readonly DockZone Zone;
        private bool collapsed;
        private int expandedHeight = 150;

        public DockBottom(DockManager manager)
        {
            Zone = new DockZone(manager, null);
            Ui.Add(this, Zone, DockStyle.Fill);
        }

        public bool Collapsed
        {
            get { return collapsed; }
            set
            {
                if (collapsed == value) return;
                if (value && Height > TabHeader.HeaderHeight + 10) expandedHeight = Height;
                collapsed = value;
                UpdateLayout();
            }
        }

        public void UpdateLayout()
        {
            Visible = Zone.Tabs.Count > 0;
            if (!Visible) return;
            Zone.ShowBody(!collapsed);
            if (collapsed) Height = TabHeader.HeaderHeight + Padding.Vertical;
            else if (Height <= TabHeader.HeaderHeight + Padding.Vertical + 10) Height = Math.Max(120, expandedHeight);
            Zone.Invalidate(true);
        }
    }

    /// <summary>One place in a column: a row of tabs and the content of the active tab.</summary>
    public class DockZone : Panel
    {
        private readonly TabHeader header;
        private readonly CornerPanel body = new CornerPanel { BackColor = Theme.Surface, Padding = new Padding(4, 0, 4, 4) };

        public void ShowBody(bool show) { body.Visible = show; }
        public readonly List<DockTab> Tabs = new List<DockTab>();
        public DockTab Active;
        public readonly DockColumn Column;          // null for the place under the drawing
        public readonly DockManager Manager;
        public event EventHandler ActiveChanged;

        /// <summary>Repaints the tab row (after a badge changed).</summary>
        public void RefreshHeader() { header.Invalidate(); }

        public DockZone(DockManager manager, DockColumn column)
        {
            Manager = manager;
            Column = column;
            BackColor = Theme.Surface;
            header = new TabHeader(this);
            Ui.Add(this, header, DockStyle.Top);
            Ui.Add(this, body, DockStyle.Fill);
        }

        public void AddTab(DockTab tab)
        {
            Tabs.Add(tab);
            tab.Content.Dock = DockStyle.Fill;
            body.Controls.Add(tab.Content);
            Activate(tab);
        }

        public void RemoveTab(DockTab tab)
        {
            Tabs.Remove(tab);
            body.Controls.Remove(tab.Content);
            if (Active == tab) Activate(Tabs.FirstOrDefault());
        }

        public void Activate(DockTab tab)
        {
            Active = tab;
            foreach (DockTab t in Tabs) t.Content.Visible = t == tab;
            if (tab != null) tab.Content.BringToFront();
            header.UpdateHeight();
            header.Invalidate();
            if (ActiveChanged != null) ActiveChanged(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Header of a zone. A zone with one panel in a side column shows the panel's name as a title; a zone with several
    /// panels shows them as tabs with an accent underline under the active one. Right: fold (and close for tool windows).
    /// </summary>
    public class TabHeader : Control
    {
        public const int HeaderHeight = 40, TitleHeight = 44;
        private const int Chevron = 28, CloseW = 22, IconSize = 16;
        private readonly DockZone zone;
        private readonly ToolTip tip = new ToolTip();
        private readonly List<Rectangle> rects = new List<Rectangle>();
        private readonly List<bool> compact = new List<bool>();
        private DockTab pressed, hoverTab;
        private Point pressPoint;
        private bool dragging, hoverChevron, hoverClose, hoverWide;

        public TabHeader(DockZone zone)
        {
            this.zone = zone;
            Height = HeaderHeight;
            BackColor = Theme.Surface;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>One panel in a side column: its name is shown as the title of the card.</summary>
        private bool TitleMode { get { return zone.Column != null && zone.Tabs.Count == 1; } }

        public void UpdateHeight()
        {
            int h = TitleMode ? TitleHeight : HeaderHeight;
            if (Height != h) Height = h;
        }

        /// <summary>Button of the panel under the drawing: full window width or only under the drawing.</summary>
        private Rectangle WideRect { get { return zone.Column == null ? new Rectangle(Width - 2 * Chevron - 10, (Height - Chevron) / 2, Chevron, Chevron) : Rectangle.Empty; } }

        private Rectangle ChevronRect { get { return new Rectangle(Width - Chevron - 6, (Height - Chevron) / 2, Chevron, Chevron); } }

        private int TabsRight { get { return (zone.Column == null ? WideRect.X : ChevronRect.X) - 4; } }

        private void DrawWide(Graphics g, Rectangle r)
        {
            // narrow now: arrows pointing outwards (click = widen); wide now: arrows pointing inwards, in the accent colour
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, w = 9, d = 3;
            bool wide = zone.Manager.BottomWide;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(wide ? Theme.AccentText : Theme.SubText, 1.6f))
            {
                foreach (int side in new[] { -1, 1 })
                {
                    int outer = cx + side * w, inner = cx + side * 2;
                    g.DrawLine(pen, inner, cy, outer, cy);
                    int tip = wide ? inner : outer, back = wide ? inner + side * d : outer - side * d;
                    g.DrawLines(pen, new[] { new Point(back, cy - d), new Point(tip, cy), new Point(back, cy + d) });
                }
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        }

        private static int BadgeWidth(DockTab t)
        {
            return string.IsNullOrEmpty(t.Badge) ? 0 : TextRenderer.MeasureText(t.Badge, Theme.FontSmall).Width + 10;
        }

        private int FullWidth(DockTab t, bool active)
        {
            Font f = TitleMode ? Theme.Title : Theme.FontBold;
            int w = (TitleMode ? 14 : 10 + IconSize + 6) + TextRenderer.MeasureText(L.T(t.Title), f).Width + 10;
            if (BadgeWidth(t) > 0) w += BadgeWidth(t) + 4;
            if (active && t.Closable) w += CloseW;
            return w;
        }

        private void Measure()
        {
            rects.Clear();
            compact.Clear();
            int x = 6, right = TabsRight;
            List<int> full = zone.Tabs.Select(t => FullWidth(t, t == zone.Active)).ToList();
            bool squeeze = full.Sum() + 2 * full.Count > right - x;
            for (int i = 0; i < zone.Tabs.Count; i++)
            {
                DockTab t = zone.Tabs[i];
                bool small = squeeze && t != zone.Active;
                int w = small ? IconSize + 20 + BadgeWidth(t) : full[i];
                rects.Add(new Rectangle(x, 4, w, Height - 8));
                compact.Add(small);
                x += w + 2;
            }
        }

        /// <summary>The close button of the active tab (only tool windows have one).</summary>
        private Rectangle CloseRect
        {
            get
            {
                Measure();
                int i = zone.Active == null ? -1 : zone.Tabs.IndexOf(zone.Active);
                if (i < 0 || !zone.Active.Closable) return Rectangle.Empty;
                Rectangle r = rects[i];
                return new Rectangle(r.Right - CloseW, r.Y + (r.Height - 20) / 2, 20, 20);
            }
        }

        /// <summary>Chevron: which way the panel folds (left / right for the columns, down / up for the place under the drawing).</summary>
        private void DrawChevron(Graphics g, Rectangle r)
        {
            string kind = zone.Column == null ? (zone.Manager.BottomFolded ? "up" : "down") : zone.Column.IsLeft ? "left" : "right";
            if (kind == "up")
            {
                int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, d = 4;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(Theme.SubText, 1.6f)) g.DrawLines(pen, new[] { new Point(cx - d, cy + 2), new Point(cx, cy - 2), new Point(cx + d, cy + 2) });
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                return;
            }
            Glyphs.Draw(g, kind, new RectangleF(r.X + 6, r.Y + 6, r.Width - 12, r.Height - 12), Theme.SubText);
        }

        private DockTab TabAt(Point p)
        {
            Measure();
            for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return zone.Tabs[i];
            return null;
        }

        private static void DrawBadge(Graphics g, string text, int x, int cy)
        {
            Size sz = TextRenderer.MeasureText(text, Theme.FontSmall);
            Rectangle b = new Rectangle(x, cy - 9, sz.Width + 10, 18);
            Theme.FillRound(g, Theme.WarningBack, b, 9);
            TextRenderer.DrawText(g, text, Theme.FontSmall, b, Theme.WarningText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            Measure();
            bool title = TitleMode;
            for (int i = 0; i < zone.Tabs.Count; i++)
            {
                DockTab t = zone.Tabs[i];
                Rectangle r = rects[i];
                bool active = t == zone.Active;
                int closeW = active && t.Closable ? CloseW : 0;
                if (title)
                {
                    int tw = TextRenderer.MeasureText(L.T(t.Title), Theme.Title).Width;
                    TextRenderer.DrawText(g, L.T(t.Title), Theme.Title, new Rectangle(r.X + 8, r.Y, r.Width - 8 - closeW, r.Height), Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    if (!string.IsNullOrEmpty(t.Badge)) DrawBadge(g, t.Badge, r.X + 12 + tw, r.Y + r.Height / 2);
                }
                else
                {
                    if (t == hoverTab && !active) Theme.FillRound(g, Theme.Hover, r, 7);
                    Image icon = active ? Icons.Accent(t.Icon, IconSize) : Icons.Get(t.Icon, IconSize);
                    int ix = compact[i] ? r.X + 10 : r.X + 10;
                    if (icon != null) g.DrawImage(icon, ix, r.Y + (r.Height - IconSize) / 2, IconSize, IconSize);
                    int x = ix + IconSize + 6;
                    if (!compact[i])
                    {
                        int tw = TextRenderer.MeasureText(L.T(t.Title), Theme.FontBold).Width;
                        TextRenderer.DrawText(g, L.T(t.Title), Theme.FontBold, new Rectangle(x, r.Y, Math.Max(0, r.Right - x - closeW), r.Height), active ? Theme.AccentText : Theme.SubText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                        x += tw + 6;
                    }
                    if (!string.IsNullOrEmpty(t.Badge)) DrawBadge(g, t.Badge, x, r.Y + r.Height / 2);
                    if (active) Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + 6, Height - 3, r.Width - 12, 2.5f), 1.2f);
                }
                if (active && t.Closable)
                {
                    Rectangle c = CloseRect;
                    if (hoverClose) Theme.FillRound(g, Theme.Hover, c, 5);
                    Glyphs.Draw(g, "close", c, hoverClose ? Theme.ErrorColor : Theme.SubText);
                }
            }
            if (hoverChevron) Theme.FillRound(g, Theme.Hover, ChevronRect, 7);
            DrawChevron(g, ChevronRect);
            if (zone.Column == null)
            {
                if (hoverWide) Theme.FillRound(g, Theme.Hover, WideRect, 7);
                DrawWide(g, WideRect);
            }
            if (!title) using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            Theme.PaintCardCorners(this, g);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            DockTab t = TabAt(e.Location);
            if (e.Button == MouseButtons.Right)
            {
                if (t != null) zone.Manager.MoveMenu(t).Show(this, e.Location);
                return;
            }
            if (e.Button == MouseButtons.Middle && t != null && t.Closable) { zone.Manager.CloseTab(t); return; }
            if (e.Button != MouseButtons.Left) return;
            if (ChevronRect.Contains(e.Location)) { zone.Manager.Fold(zone); return; }
            if (WideRect.Contains(e.Location)) { zone.Manager.BottomWide = !zone.Manager.BottomWide; Invalidate(); return; }
            if (CloseRect.Contains(e.Location)) { zone.Manager.CloseTab(zone.Active); return; }
            if (t == null) return;
            zone.Activate(t);
            zone.Manager.Unfold(zone, t);
            pressed = t;
            pressPoint = e.Location;
            dragging = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressed != null && e.Button == MouseButtons.Left)
            {
                if (!dragging && Math.Abs(e.X - pressPoint.X) + Math.Abs(e.Y - pressPoint.Y) > 10)
                {
                    dragging = true;
                    Cursor = Cursors.SizeAll;
                }
                if (dragging) zone.Manager.DragOver(PointToScreen(e.Location));
                return;
            }
            DockTab t = TabAt(e.Location);
            bool chev = ChevronRect.Contains(e.Location), close = CloseRect.Contains(e.Location), wide = WideRect.Contains(e.Location);
            if (wide != hoverWide)
            {
                hoverWide = wide;
                if (wide) tip.SetToolTip(this, zone.Manager.BottomWide ? L.T("Only under the drawing (the side panels reach the bottom)") : L.T("Use the full window width (under the side panels too)"));
                Invalidate();
                if (wide) { hoverTab = null; hoverChevron = hoverClose = false; return; }
            }
            if (wide) return;
            if (t != hoverTab || chev != hoverChevron || close != hoverClose)
            {
                hoverTab = t;
                hoverChevron = chev;
                hoverClose = close;
                string chevTip = zone.Column != null ? L.T("Hide this side panel") : zone.Manager.BottomFolded ? L.T("Show the panel") : L.T("Fold the panel");
                tip.SetToolTip(this, chev ? chevTip : close ? L.T("Close") : t != null ? L.T(t.Title) + "  -  " + L.T("drag to move it to another side") : "");
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed != null && dragging)
            {
                Cursor = Cursors.Default;
                zone.Manager.DragEnd(pressed, PointToScreen(e.Location), true);
            }
            pressed = null;
            dragging = false;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverTab = null;
            hoverChevron = hoverClose = hoverWide = false;
            Invalidate();
        }
    }

    /// <summary>Narrow strip shown when a column is folded: one button to open it again, and one per panel.</summary>
    public class IconStrip : Control
    {
        public const int StripWidth = 40;
        private const int Cell = 38;
        private readonly DockColumn column;
        private readonly ToolTip tip = new ToolTip();
        private int hover = -2;

        public IconStrip(DockColumn column)
        {
            this.column = column;
            Width = StripWidth;
            BackColor = Theme.Surface;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>-1 = the open button, 0.. = panel index, -2 = nothing.</summary>
        private int IndexAt(Point p)
        {
            int i = (p.Y - 6) / Cell - 1;
            return p.Y < 6 || i >= column.AllTabs.Count() ? -2 : i;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            List<DockTab> tabs = column.AllTabs.ToList();
            for (int i = -1; i < tabs.Count; i++)
            {
                Rectangle r = new Rectangle(3, 6 + (i + 1) * Cell, Width - 6, Cell - 4);
                if (i == hover) Theme.FillRound(g, Theme.Hover, r, 8);
                if (i < 0)
                    Glyphs.Draw(g, column.IsLeft ? "right" : "left", new RectangleF(r.X + 9, r.Y + 8, r.Width - 18, r.Height - 16), Theme.SubText);
                else
                {
                    Image icon = Icons.Get(tabs[i].Icon, 20);
                    if (icon != null) g.DrawImage(icon, r.X + (r.Width - 20) / 2, r.Y + (r.Height - 20) / 2, 20, 20);
                }
            }
            Theme.PaintCardCorners(this, g);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);
            if (i == hover) return;
            hover = i;
            List<DockTab> tabs = column.AllTabs.ToList();
            tip.SetToolTip(this, i == -1 ? L.T("Show the side panel") : i >= 0 ? L.T(tabs[i].Title) : "");
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -2;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = IndexAt(e.Location);
            if (i == -2) return;
            column.Expand(i >= 0 ? column.AllTabs.ElementAt(i) : null);
        }
    }

    /// <summary>The place a dragged panel would go to: a translucent accent rectangle over the window.</summary>
    public class DropHint : Form
    {
        public DropHint()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Accent;
            Opacity = 0.18;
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

        public void ShowAt(Rectangle screen, Form owner)
        {
            BackColor = Theme.Accent;
            Bounds = Rectangle.Inflate(screen, -6, -6);
            if (!Visible)
            {
                if (owner != null && Owner == null) Owner = owner;
                Show();
            }
        }
    }

    /// <summary>
    /// A tool window (verification, wire numbers ...): it opens as a separate window over the drawing, with buttons to dock it
    /// to the left, under the drawing or to the right. Docked it has a close button and can be folded with its place.
    /// After it was closed it opens as a separate window again.
    /// </summary>
    public class ToolWindow
    {
        public readonly string Key, Title, Icon;
        public readonly Control Content;
        public Size FloatSize = new Size(900, 420);
        /// <summary>
        /// Where the window opens when it was never moved: docked at this place (the verification opens under the drawing),
        /// or null = as a separate window. Such a window also remembers where it was last time (docked or floating).
        /// </summary>
        public DockSpot? DefaultSpot;
        private readonly DockManager dock;
        private readonly Form owner;
        private FloatForm form;
        private DockTab tab;

        /// <summary>Raised after the user closed the window (floating or docked).</summary>
        public event EventHandler Closed;
        /// <summary>Raised before the content leaves a page of the main window (it goes beside the drawing).</summary>
        public event EventHandler LeavesPage;

        public ToolWindow(DockManager dock, Form owner, string key, string title, string icon, Control content)
        {
            this.dock = dock;
            this.owner = owner;
            Key = key;
            Title = title;
            Icon = icon;
            Content = content;
        }

        public bool IsOpen { get { return form != null || tab != null || page != null; } }

        private Control page;

        /// <summary>The window is shown as a whole page of the main window (its line in the list at the left).</summary>
        public bool IsPage { get { return page != null; } }

        /// <summary>Puts the content into a page of the main window; Show() takes it beside the drawing again.</summary>
        public void AsPage(Control place)
        {
            if (page == place) return;
            Detach();
            page = place;
            Content.Visible = true;
            Content.Dock = DockStyle.Fill;
            place.Controls.Add(Content);
            Content.BringToFront();
        }
        public bool IsDocked { get { return tab != null; } }
        /// <summary>Where the window is docked, or null when it floats or is closed.</summary>
        public DockSpot? DockedAt { get { return tab != null ? tab.Spot : (DockSpot?)null; } }

        /// <summary>A small count after the title of the docked tab (null = none).</summary>
        public void SetBadge(string value)
        {
            badge = value;
            if (tab == null) return;
            tab.Badge = value;
            dock.RefreshHeaders();
        }
        private string badge;

        public void Show()
        {
            if (tab != null) { dock.Activate(Key); return; }
            if (form != null) { form.Activate(); return; }
            if (DefaultSpot.HasValue)
            {
                JsonObject saved = App.Settings.Obj("toolPlace");
                string place = saved != null ? saved.Str(Key) : "";
                if (place != "float") { DockAt(place != "" ? Geo.ParseEnum(place, DefaultSpot.Value) : DefaultSpot.Value); return; }
            }
            Float();
        }

        private void RememberPlace(string place)
        {
            if (!DefaultSpot.HasValue) return;
            JsonObject saved = App.Settings.Obj("toolPlace") ?? new JsonObject();
            saved[Key] = place;
            App.Settings["toolPlace"] = saved;
        }

        public void Float()
        {
            if (form != null) { form.Activate(); return; }
            RememberPlace("float");
            Detach();
            form = new FloatForm(this);
            JsonObject saved = App.Settings.Obj("float");
            JsonObject r = saved != null ? saved.Obj(Key) : null;
            Rectangle screen = Screen.FromControl(owner).WorkingArea;
            Rectangle bounds = r != null ? new Rectangle((int)r.Num("x"), (int)r.Num("y"), (int)r.Num("w"), (int)r.Num("h")) : Rectangle.Empty;
            if (bounds.Width < 200 || bounds.Height < 120 || !screen.IntersectsWith(bounds))
            {
                Rectangle o = owner.Bounds;
                Size size = new Size(Math.Min(FloatSize.Width, o.Width - 80), Math.Min(FloatSize.Height, o.Height - 160));
                bounds = new Rectangle(o.Left + (o.Width - size.Width) / 2, o.Bottom - size.Height - 60, size.Width, size.Height);
            }
            form.Bounds = bounds;
            form.Show(owner);
        }

        public void DockAt(DockSpot spot)
        {
            RememberPlace(spot.ToString());
            Detach();
            tab = new DockTab { Key = Key, Icon = Icon, Title = Title, Content = Content, Spot = spot, Closable = true, Closing = Close, Floating = Float, Badge = badge };
            tab.Moved = delegate(DockSpot moved) { RememberPlace(moved.ToString()); };
            dock.Add(tab);
            dock.Activate(Key);
        }

        /// <summary>Closes the window (also called by its own Close button).</summary>
        public void Close()
        {
            if (!IsOpen) return;
            Detach();
            if (Closed != null) Closed(this, EventArgs.Empty);
        }

        private void Detach()
        {
            if (page != null)
            {
                if (LeavesPage != null) LeavesPage(this, EventArgs.Empty);
                page.Controls.Remove(Content);
                page = null;
            }
            if (form != null)
            {
                FloatForm f = form;
                form = null;
                f.Release();
                f.Close();
            }
            if (tab != null)
            {
                DockTab t = tab;
                tab = null;
                dock.Remove(t);
            }
        }

        internal void FormClosedByUser(FloatForm f)
        {
            if (form != f) return;
            form = null;
            if (Closed != null) Closed(this, EventArgs.Empty);
        }

        internal void Remember(Rectangle r)
        {
            JsonObject saved = App.Settings.Obj("float") ?? new JsonObject();
            JsonObject o = new JsonObject();
            o["x"] = (double)r.X; o["y"] = (double)r.Y; o["w"] = (double)r.Width; o["h"] = (double)r.Height;
            saved[Key] = o;
            App.Settings["float"] = saved;
        }
    }

    /// <summary>
    /// The separate window of a floating tool window. It draws its own frame, so that it stands out from the page behind it on
    /// every Windows: a coloured header with the title, the dock buttons and Close, a coloured edge and a shadow. The header is
    /// strong while the window is the active one and soft while the drawing is worked on.
    /// </summary>
    public class FloatForm : Form
    {
        private const int Edge = 5;
        private readonly ToolWindow tool;
        private readonly FloatHeader header;
        private bool released;

        public FloatForm(ToolWindow tool)
        {
            this.tool = tool;
            Theme.Apply(this);
            BackColor = Theme.Window;
            Text = L.T(tool.Title);
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(360, 200);
            Padding = new Padding(Edge);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);

            header = new FloatHeader(tool, Close);
            tool.Content.Dock = DockStyle.Fill;
            tool.Content.Visible = true;
            Ui.Add(this, header, DockStyle.Top);
            Ui.Add(this, tool.Content, DockStyle.Fill);
            tool.Content.BringToFront();
            Activated += delegate { header.Active = true; };
            Deactivate += delegate { header.Active = false; };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;               // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.PaintFrame(this, e.Graphics);
        }

        /// <summary>The edge of the window can be pulled, as with a window that Windows frames.</summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84) return;                  // WM_NCHITTEST
            int at = unchecked((int)m.LParam.ToInt64());
            Point p = PointToClient(new Point((short)(at & 0xFFFF), (short)((at >> 16) & 0xFFFF)));
            const int corner = 14;
            bool l = p.X < Edge, r = p.X >= ClientSize.Width - Edge, t = p.Y < Edge, b = p.Y >= ClientSize.Height - Edge;
            if (!l && !r && !t && !b) return;
            if (p.X < corner) l = true;
            if (p.X >= ClientSize.Width - corner) r = true;
            if (p.Y < corner) t = true;
            if (p.Y >= ClientSize.Height - corner) b = true;
            m.Result = (IntPtr)(t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : 15);
        }

        /// <summary>Gives the content back without disposing it (the window is docked or closed by the program).</summary>
        public void Release()
        {
            released = true;
            Controls.Remove(tool.Content);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            tool.Remember(WindowState == FormWindowState.Normal ? Bounds : RestoreBounds);
            if (released) return;
            Release();
            tool.FormClosedByUser(this);
        }
    }

    /// <summary>The header of a floating window: icon and title (pull it to move the window), dock left / below / right, close.</summary>
    public class FloatHeader : Control
    {
        private const int Button = 34;
        private readonly ToolWindow tool;
        private readonly Action close;
        private readonly string[] icons = { "dock_left", "dock_bottom", "dock_right", "" };
        private readonly string[] tips;
        private readonly ToolTip tip = new ToolTip();
        private int hover = -1;
        private bool active = true;

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public FloatHeader(ToolWindow tool, Action close)
        {
            this.tool = tool;
            this.close = close;
            tips = new[] { L.T("Dock to the left side"), L.T("Dock under the drawing"), L.T("Dock to the right side"), L.T("Close") };
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 38;
        }

        public bool Active { set { active = value; Invalidate(); } }

        private Rectangle Box(int i) { return new Rectangle(Width - (4 - i) * Button - 3, (Height - 28) / 2, Button - 4, 28); }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < 4; i++) if (Box(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = active ? Theme.Accent : Theme.AccentSoft, fore = active ? Theme.OnAccent : Theme.AccentText;
            g.Clear(back);
            Image icon = Icons.Tinted(tool.Icon, 18, fore);
            if (icon != null) g.DrawImage(icon, 10, (Height - 18) / 2, 18, 18);
            TextRenderer.DrawText(g, L.T(tool.Title), Theme.FontBold, new Rectangle(36, 0, Math.Max(0, Box(0).Left - 44), Height), fore, back,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            for (int i = 0; i < 4; i++)
            {
                Rectangle b = Box(i);
                if (i == hover) Theme.FillRound(g, i == 3 ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Theme.Blend(back, fore, 0.18f), b, 6);
                Color c = i == 3 && i == hover ? Color.White : fore;
                if (i < 3)
                {
                    Image x = Icons.Tinted(icons[i], 18, c);
                    if (x != null) g.DrawImage(x, b.X + (b.Width - 18) / 2, b.Y + (b.Height - 18) / 2, 18, 18);
                    continue;
                }
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float mx = b.X + b.Width / 2f, my = b.Y + b.Height / 2f;
                using (Pen p = new Pen(c, 1.7f)) { g.DrawLine(p, mx - 5, my - 5, mx + 5, my + 5); g.DrawLine(p, mx - 5, my + 5, mx + 5, my - 5); }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);
            if (i == hover) return;
            hover = i;
            tip.SetToolTip(this, i < 0 ? "" : tips[i]);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || IndexAt(e.Location) >= 0) return;
            Form f = FindForm();
            if (f == null) return;
            try { ReleaseCapture(); SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }      // as if the title bar of Windows was pulled
            catch (Exception) { /* no Windows */ }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int i = IndexAt(e.Location);
            if (i < 0) return;
            // after this click is over: the window goes away with its header
            BeginInvoke((Action)delegate { if (i == 3) close(); else tool.DockAt(i == 0 ? DockSpot.LeftBottom : i == 1 ? DockSpot.Bottom : DockSpot.RightBottom); });
        }

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
    }
}
