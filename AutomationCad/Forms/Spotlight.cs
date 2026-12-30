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
    /// <summary>A plate over the drawing with a few keys on it: the card of the problem, and the strip under it.</summary>
    internal class SpotPlate : Control
    {
        public class Key { public string Text, Help; public Action Click; public bool Main, Quiet, Off; public Rectangle Box; }

        protected readonly CadCanvas Canvas;
        public readonly List<Key> Keys = new List<Key>();
        private Key hot, down;
        private readonly ToolTip tips = new ToolTip();
        public const int Edge = 12;              // room for the shadow
        protected float Round = 16;

        public SpotPlate(CadCanvas canvas)
        {
            Canvas = canvas;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);       // the keys go on to the drawing
            Font = Theme.Font;
            Visible = false;
        }

        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            GraphicsState s = g.Save();
            g.TranslateTransform(-Left, -Top);
            Canvas.PaintSpot(g);
            g.Restore(s);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(Edge, Edge - 2, Width - 2 * Edge, Height - 2 * Edge);
            for (int i = 5; i > 0; i--) Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 28 : 8, 0, 0, 0), new RectangleF(r.X - i * 1.6f, r.Y - i * 1.6f + 4, r.Width + i * 3.2f, r.Height + i * 3.2f), Round + i * 1.6f);
            Theme.FillRound(g, Theme.Surface, r, Round);
            Draw(g);
            foreach (Key k in Keys) DrawKey(g, k);
        }

        protected virtual void Draw(Graphics g) { }

        private void DrawKey(Graphics g, Key k)
        {
            Color fore = k.Off ? Theme.Outline : k.Main ? Color.White : k.Quiet ? Theme.SubText : Theme.Text;
            if (k.Main)
            {
                Color face = Color.FromArgb(198, 93, 58);
                if (k == down) face = Color.FromArgb(168, 76, 46); else if (k == hot) face = Color.FromArgb(184, 84, 52);
                Theme.FillRound(g, face, k.Box, 8);
            }
            else
            {
                if (k == hot && !k.Off) Theme.FillRound(g, k == down ? Theme.Pressed : Theme.Hover, k.Box, 8);
                if (!k.Quiet) using (Pen p = new Pen(Theme.Border)) using (GraphicsPath path = Theme.RoundRect(new RectangleF(k.Box.X + 0.5f, k.Box.Y + 0.5f, k.Box.Width - 1, k.Box.Height - 1), 8)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, k.Text, k.Main ? Theme.FontBold : Theme.Font, k.Box, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        private Key At(Point p) { return Keys.FirstOrDefault(k => !k.Off && k.Box.Contains(p)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Key now = At(e.Location);
            if (now == hot) return;
            hot = now;
            Cursor = now != null ? Cursors.Hand : Cursors.Default;
            tips.SetToolTip(this, now != null ? now.Help ?? "" : "");
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = down = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = At(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Key k = down;
            down = null;
            Invalidate();
            if (k != null && At(e.Location) == k) k.Click();
        }

        public void Forget() { hot = down = null; Keys.Clear(); }
        protected static int WidthOf(string text, Font f) { return TextRenderer.MeasureText(text, f, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width; }
    }

    /// <summary>What is wrong at the place, in a few words, and what can be done about it.</summary>
    internal class SpotCard : SpotPlate
    {
        private const int Inner = 300, Pad = 20;
        public const int Wide = Inner + 2 * Pad + 2 * Edge;
        private const TextFormatFlags Lines = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        private string where = "", title = "", line = "";
        private bool error;
        private Rectangle whereBox, titleBox, lineBox;

        public SpotCard(CadCanvas c) : base(c) { }

        /// <summary>"A wire is interrupted: its two ends ..." → the first words large, the rest under them.</summary>
        internal static void Split(string message, out string title, out string line)
        {
            title = message; line = "";
            int at = message.IndexOf(": ", StringComparison.Ordinal);
            if (at > 8 && at < 110) { title = message.Substring(0, at); line = message.Substring(at + 2); }
            else if ((at = message.IndexOf(". ", StringComparison.Ordinal)) > 8) { title = message.Substring(0, at); line = message.Substring(at + 2); }
            if (line != "") line = char.ToUpper(line[0]) + line.Substring(1);
            title = title.TrimEnd('.');
        }

        public void Set(string place, bool isError, string message, IEnumerable<Key> fixes, IEnumerable<Key> others)
        {
            Forget();
            where = place; error = isError;
            Split(message, out title, out line);
            int x = Edge + Pad, y = Edge - 2 + 16;
            whereBox = new Rectangle(x, y, Inner, 18);
            y += 24;
            Size t = TextRenderer.MeasureText(title, Theme.Big, new Size(Inner, 0), Lines);
            titleBox = new Rectangle(x - 3, y, Inner + 6, t.Height);
            y += t.Height + 4;
            lineBox = Rectangle.Empty;
            if (line != "")
            {
                Size l = TextRenderer.MeasureText(line, Theme.Font, new Size(Inner, 0), Lines);
                lineBox = new Rectangle(x - 1, y, Inner + 4, l.Height);
                y += l.Height + 4;
            }
            y += 10;
            y = Rows(fixes, x, y, 36);
            y = Rows(others, x, y + 2, 30);
            Size = new Size(Wide, y + 6 + Edge);
            AccessibleName = where + " " + message;
            Invalidate();
        }

        private int Rows(IEnumerable<Key> keys, int left, int y, int high)
        {
            int x = left;
            bool any = false;
            foreach (Key k in keys)
            {
                int w = Math.Min(Inner, WidthOf(k.Text, k.Main ? Theme.FontBold : Theme.Font) + (k.Quiet ? 16 : 30));
                if (k.Text.Length > 0 && WidthOf(k.Text, k.Main ? Theme.FontBold : Theme.Font) + 8 > Inner && k.Help == null) k.Help = k.Text;
                if (any && x + w > left + Inner) { x = left; y += high + 6; }
                k.Box = new Rectangle(x - (k.Quiet && x == left ? 8 : 0), y, w, high);
                x += w + 8;
                any = true;
                Keys.Add(k);
            }
            return any ? y + high + 8 : y;
        }

        protected override void Draw(Graphics g)
        {
            // an error has a small red point, a warning a grey one: no second strong colour beside the orange
            using (SolidBrush b = new SolidBrush(error ? Theme.ErrorColor : Theme.Outline)) g.FillEllipse(b, whereBox.X, whereBox.Y + 5, 8, 8);
            TextRenderer.DrawText(g, where, Theme.FontSmall, new Rectangle(whereBox.X + 14, whereBox.Y, whereBox.Width - 14, whereBox.Height), Theme.SubText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, title, Theme.Big, titleBox, Theme.Text, Lines);
            if (line != "") TextRenderer.DrawText(g, line, Theme.Font, lineBox, Theme.SubText, Lines);
        }
    }

    /// <summary>Where one is among the problems, back and on, and the ways out.</summary>
    internal class SpotStrip : SpotPlate
    {
        public const int High = 48 + 2 * Edge;
        private string count = "";
        private float part;
        private Rectangle countBox, bar;

        public SpotStrip(CadCanvas c) : base(c) { Round = 22; }

        public void Set(int at, int of, string corrected, Key back, Key on, IEnumerable<Key> others)
        {
            Forget();
            part = of == 0 ? 1 : (at + 1f) / of;
            count = corrected;
            string n = of == 0 ? "" : string.Format(L.T("{0} of {1}"), at + 1, of);
            count = n + (n != "" && corrected != "" ? "   ·   " : "") + corrected;
            int y = Edge - 2 + 8, x = Edge + 10;
            Action<Key, int> put = delegate(Key k, int w) { k.Box = new Rectangle(x, y, w, 32); Keys.Add(k); x += w + 4; };
            put(back, 36);
            int cw = Math.Max(120, WidthOf(count, Theme.FontBold) + 12);
            countBox = new Rectangle(x, y + 1, cw, 22);
            bar = new Rectangle(x + 6, y + 25, cw - 12, 3);
            x += cw + 4;
            put(on, 36);
            x += 8;
            foreach (Key k in others) put(k, Math.Max(36, WidthOf(k.Text, Theme.Font) + 22));
            Size = new Size(x + 6 + Edge, High);
            Invalidate();
        }

        protected override void Draw(Graphics g)
        {
            TextRenderer.DrawText(g, count, Theme.FontBold, countBox, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            Theme.FillRound(g, Theme.Border, bar, 1.5f);
            Theme.FillRound(g, CadCanvas.SpotColor, new RectangleF(bar.X, bar.Y, Math.Max(3, bar.Width * part), bar.Height), 1.5f);
        }
    }

    /// <summary>
    /// The problems of the drawing one after the other (Shift+F8): each stands alone, sharp on its sheet, with a card that says what is wrong
    /// and corrects it. Enter corrects, Right goes on, Esc ends. A click on the drawing stays at the place to correct it by hand.
    /// </summary>
    internal class Spotlight
    {
        private readonly CadCanvas canvas;
        private readonly SpotCard card;
        private readonly SpotStrip strip;
        private List<Issue> issues = new List<Issue>();
        private int at, corrected;
        private bool placing;
        private List<Page> lastChanged;
        private string lastKey = "";
        private Page fromPage;
        private float[] fromView;

        public Func<Project> GetProject;
        public Func<List<Issue>> Check;
        /// <summary>The page is chosen in the list of pages as well.</summary>
        public Action<Page> Open;
        public Action Changed, AsList;
        public Action<string> RunCommand;
        /// <summary>Makes a part visible that the shown options hide.</summary>
        public Action<Entity> Unhide;

        public bool On { get; private set; }
        public Issue Current { get { return On && at < issues.Count ? issues[at] : null; } }
        public SpotCard Card { get { return card; } }
        public SpotStrip Strip { get { return strip; } }
        public int Count { get { return issues.Count; } }

        public Spotlight(CadCanvas c)
        {
            canvas = c;
            card = new SpotCard(c);
            strip = new SpotStrip(c);
            c.Controls.Add(card);
            c.Controls.Add(strip);
            c.ViewMoved += delegate { if (On && !placing) Place(); };
            c.Resize += delegate { if (On) Show(); };
            c.SpotLeft += delegate(bool byClick) { if (On) Leave(byClick); };
        }

        /// <summary>Begins at the given problem (null: where one was, else the first).</summary>
        public void Start(Issue first)
        {
            Project p = GetProject();
            if (p == null) return;
            if (!On) { fromPage = canvas.Page; fromView = canvas.View; }
            string key = first != null ? first.Key : lastKey;
            corrected = 0;
            lastChanged = null;
            Read();
            at = Math.Max(0, issues.FindIndex(i => i.Key == key));
            On = true;
            Show();
            canvas.Focus();
        }

        private void Read()
        {
            Project p = GetProject();
            // errors first, page by page; what belongs to no page at the end of its kind
            issues = Check().Where(i => !i.Waits(p)).Select((i, n) => new { i, n, page = p.Pages.FindIndex(g => g.Id == i.PageId) })
                .OrderBy(x => x.i.Error ? 0 : 1).ThenBy(x => x.page < 0 ? int.MaxValue : x.page).ThenBy(x => x.n).Select(x => x.i).ToList();
        }

        public void Go(int step)
        {
            if (!On || issues.Count == 0) return;
            at = (at + step + issues.Count) % issues.Count;
            Show();
        }

        private void Show()
        {
            Project p = GetProject();
            if (p == null) { End(); return; }
            Issue i = Current;
            lastKey = i != null ? i.Key : "";
            Page page = i == null ? null : p.Pages.FirstOrDefault(x => x.Id == i.PageId);
            RectangleF area = RectangleF.Empty;
            Entity e = page == null || i.EntityId == "" ? null : page.Entities.FirstOrDefault(x => x.Id == i.EntityId);
            if (e != null)
            {
                area = i.Near.IsEmpty ? RectangleF.Inflate(e.Bounds(), 0.5f, 0.5f) : i.Near;      // a straight wire has no width
                if (Unhide != null) Unhide(e);
            }
            else if (page != null) area = new RectangleF(0, 0, p.SheetWidth, p.SheetHeight);

            placing = true;
            try
            {
                Fill(i, page);
                canvas.ShowSpot(p, page ?? canvas.Page, area, SpotCard.Wide, SpotStrip.High, Open);
            }
            finally { placing = false; }
            card.Visible = strip.Visible = true;
            Place();
            card.BringToFront();
            strip.BringToFront();
        }

        private void Fill(Issue i, Page page)
        {
            Func<string, string, Action, SpotPlate.Key> key = (t, h, a) => new SpotPlate.Key { Text = t, Help = h, Click = a };
            List<SpotPlate.Key> fixes = new List<SpotPlate.Key>(), others = new List<SpotPlate.Key>();
            if (i == null)
            {
                SpotPlate.Key done = key(L.T("Back to the drawing"), "Esc", End);
                done.Main = true;
                fixes.Add(done);
                card.Set(corrected > 0 ? string.Format(L.T("{0} corrected"), corrected) : "", false, L.T("Nothing left to look at."), fixes, others);
            }
            else
            {
                foreach (IssueFix f in i.Fixes)
                {
                    IssueFix fix = f;
                    SpotPlate.Key k = key(f.Text, f == i.Primary ? "Enter" : null, () => Apply(fix));
                    k.Main = f == i.Primary;
                    fixes.Add(k);
                }
                if (i.EntityId != "" && i.Fixes.All(f => f.Command == ""))
                    others.Add(key(i.Fixes.Count == 0 ? L.T("Correct it by hand") : L.T("By hand"), L.T("Leaves the part selected on its sheet. Shift+F8 goes on from here."), () => Leave(true)));
                SpotPlate.Key wait = key(L.T("Wait for the next revision"), L.T("Not shown again until the project has another revision number."), Aside);
                wait.Quiet = true;
                others.Add(wait);
                card.Set((i.Error ? L.T("Error") : L.T("Warning")) + (page != null ? "  ·  " + L.T("Page") + " " + page.Id + (page.Title.Get(L.Lang) != "" ? "  " + page.Title.Get(L.Lang) : "") : ""), i.Error, i.Message, fixes, others);
            }
            SpotPlate.Key back = key("‹", L.T("The one before") + " (Left)", () => Go(-1)), on = key("›", L.T("The next one") + " (Right)", () => Go(1));
            back.Off = on.Off = issues.Count < 2;
            List<SpotPlate.Key> ways = new List<SpotPlate.Key>();
            if (lastChanged != null && lastChanged.Count > 0) ways.Add(key(L.T("Undo"), "Ctrl+Z", Undo));
            ways.Add(key(L.T("As a list"), "F8", () => { End(); AsList(); }));
            ways.Add(key("✕", L.T("Back to the drawing") + " (Esc)", End));
            foreach (SpotPlate.Key k in ways) k.Quiet = true;
            strip.Set(at, issues.Count, corrected > 0 ? string.Format(L.T("{0} corrected"), corrected) : "", back, on, ways);
        }

        /// <summary>The card beside the place, where there is room; the strip under the sheet's middle.</summary>
        private void Place()
        {
            Size view = canvas.SpotView;
            Rectangle box = canvas.SpotBox;
            strip.Location = new Point(Math.Max(0, (view.Width - strip.Width) / 2), Math.Max(0, view.Height - strip.Height - 2));
            int x, y, low = Math.Max(0, strip.Top - card.Height + 6);
            if (box.IsEmpty) { x = (view.Width - card.Width) / 2; y = (view.Height - card.Height) / 2; }
            else
            {
                x = box.Right + 8;
                if (x + card.Width > view.Width) x = box.Left - card.Width - 8 >= 0 ? box.Left - card.Width - 8 : view.Width - card.Width;
                y = box.Top - SpotPlate.Edge + 2;
            }
            card.Location = new Point(Math.Max(0, x), Math.Max(0, Math.Min(y, low)));
            card.Invalidate();
            strip.Invalidate();
        }

        public void CorrectIt() { Issue i = Current; if (i == null) End(); else if (i.Primary != null) Apply(i.Primary); }

        private void Apply(IssueFix f)
        {
            if (f.Command != "") { End(); if (RunCommand != null) RunCommand(f.Command); return; }
            Project p = GetProject();
            if (p == null || f.Apply == null) return;
            string was = Current.Key;
            p.BeginChanges();
            List<Page> pages = null;
            string failed = null;
            try { f.Apply(); }
            catch (Exception ex) { failed = ex.Message; }
            finally { pages = p.EndChanges(); }
            if (failed != null) Ui.Error(canvas, failed);
            Again(was);
            if (failed == null && (Current == null || Current.Key != was)) corrected++;
            lastChanged = pages;
            Refill();
        }

        private void Aside()
        {
            Project p = GetProject();
            Issue i = Current;
            if (p == null || i == null) return;
            p.Aside[i.Key] = p.Revision;
            p.Modified = true;
            lastChanged = null;
            Again(i.Key);
        }

        public void Undo()
        {
            Project p = GetProject();
            if (p == null || lastChanged == null) return;
            placing = true;
            try
            {
                foreach (Page g in lastChanged.Where(p.Pages.Contains))
                {
                    if (canvas.Page != g) canvas.TurnSpot(p, g);
                    canvas.Undo();
                }
            }
            finally { placing = false; }
            lastChanged = null;
            if (corrected > 0) corrected--;
            if (at > 0) at--;
            Again(null);
        }

        /// <summary>Looks through the drawing again after a change and shows what stands at the place now: the next one.</summary>
        private void Again(string was)
        {
            int before = at;
            if (Changed != null) Changed();
            Read();
            at = issues.Count == 0 ? 0 : Math.Min(before, issues.Count - 1);
            // another one of the same kind may have come in before it
            if (was != null && issues.Count > 0 && issues[at].Key == was) { int k = issues.FindIndex(i => i.Key == was); if (k >= 0) at = k; }
            canvas.RefreshSpot();
            Show();
        }

        private void Refill()
        {
            if (!On) return;
            Issue i = Current;
            Fill(i, i == null ? null : GetProject().Pages.FirstOrDefault(x => x.Id == i.PageId));
            Place();
        }

        /// <summary>To the drawing at this place, with the part selected.</summary>
        private void Leave(bool select)
        {
            Issue i = Current;
            Hide();
            if (select && i != null && i.EntityId != "" && canvas.Page != null && canvas.Page.Id == i.PageId) canvas.SelectById(i.EntityId);
            canvas.Focus();
        }

        /// <summary>Back to what was on the screen before.</summary>
        public void End()
        {
            if (!On) return;
            Hide();
            Project p = GetProject();
            if (p != null && fromPage != null && p.Pages.Contains(fromPage))
            {
                if (canvas.Page != fromPage && Open != null) Open(fromPage);
                if (fromView != null && canvas.Page == fromPage) canvas.View = fromView;
            }
            canvas.Focus();
        }

        private void Hide()
        {
            On = false;
            card.Visible = strip.Visible = false;
            canvas.EndSpot();
        }

        /// <summary>The keys while a problem is shown alone.</summary>
        public bool KeyPressed(Keys k)
        {
            switch (k)
            {
                case Keys.Escape: End(); return true;
                case Keys.Enter: CorrectIt(); return true;
                case Keys.Right: case Keys.Down: case Keys.Space: Go(1); return true;
                case Keys.Left: case Keys.Up: Go(-1); return true;
                case Keys.Control | Keys.Z: if (lastChanged != null) Undo(); return true;
                case Keys.F8: End(); AsList(); return true;
                case Keys.Shift | Keys.F8: Go(1); return true;
                case Keys.Delete: case Keys.Back: case Keys.Control | Keys.V: case Keys.Control | Keys.Y: return true;       // nothing is changed unseen
            }
            return false;
        }
    }
}
