using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>One colour set of the user interface (light or dark). Every colour of the program's windows comes from here.</summary>
    public sealed class Palette
    {
        public bool Dark;
        public Color Window;        // behind the cards
        public Color Surface;       // cards, menu, top band, status bar
        public Color Surface2;      // category headers, inputs, the page tab strip
        public Color Border;
        public Color Text;
        public Color SubText;       // labels, hints
        public Color Accent;        // filled accent (buttons, underlines, the zoom knob)
        public Color AccentPressed;
        public Color AccentText;    // accent text and icons
        public Color AccentSoft;    // selected rows, the active tool, chips
        public Color Hover;
        public Color AroundSheet;   // the canvas around the drawing sheet
        public Color ChipOff;
        public Color WarningBack, WarningText;
        public Color ErrorBack;
        public Color NewRow, ChangedRow;
        public Color RowAlt;        // every second row of a table
        public Color TipBack, TipText;
        public Color Shadow;
        public Color IconNeutral;   // icons without their own colour
        public Color Field, Divider, Outline, Pressed;      // filled search fields, a line between parts, the edge of pill buttons
        public Color OnAccent, OnAccentSoft;                // text on the accent, on the soft accent
        public Color Good, Bad;

        /// <summary>The colours as (role, colour) pairs, in the order used to map one set onto the other.</summary>
        public Color[] Roles()
        {
            // every colour here is a different one in each set: a control's role is found again by its colour (the text colours are not here: the dark window has the light text's colour)
            return new[] { Window, Surface, Surface2, Border, Accent, AccentPressed, AccentSoft, Hover, AroundSheet,
                           WarningBack, ErrorBack, NewRow, ChangedRow, RowAlt,
                           Field, Outline, Divider };
        }
    }

    /// <summary>
    /// Colours, fonts and drawing helpers for the light, calm look of the program (and its dark variant).
    /// The colours are properties: they always return the colour of the current theme.
    /// </summary>
    public static class Theme
    {
        private static Color H(string hex) { return ColorTranslator.FromHtml(hex); }

        public static readonly Palette LightSet = new Palette
        {
            // the Automation Suite's colours (its Forms\Theme.cs): white pages, a light blue for what is picked, a blue accent
            Window = H("#fefefe"), Surface = H("#ffffff"), Surface2 = H("#f0f4f9"), Border = H("#e3e3e3"), Text = H("#1f1f1f"),
            SubText = H("#474747"), Accent = H("#0b57d0"), AccentPressed = H("#0842a0"), AccentText = H("#0b57d0"),
            AccentSoft = H("#d3e3fd"), Hover = H("#f1f3f4"), AroundSheet = H("#e9eef6"), ChipOff = H("#f0f1f3"),
            WarningBack = H("#fef0d9"), WarningText = H("#b05e00"), ErrorBack = H("#fce8e6"), NewRow = H("#e6f4ea"),
            ChangedRow = H("#fef7e0"), RowAlt = H("#fdfdfd"), TipBack = H("#fffffe"), TipText = H("#1f1f1f"),
            Shadow = Color.FromArgb(34, 60, 64, 67), IconNeutral = H("#1f1f1f"),
            Field = H("#e9eef6"), Divider = H("#e1e3e1"), Outline = H("#c4c7c5"), Pressed = H("#e3e6ea"),
            OnAccent = H("#ffffff"), OnAccentSoft = H("#041e49"), Good = H("#146c2e"), Bad = H("#b3261e")
        };

        public static readonly Palette DarkSet = new Palette
        {
            Dark = true,
            Window = H("#1f1f1f"), Surface = H("#292a2d"), Surface2 = H("#333438"), Border = H("#3c3d40"), Text = H("#e3e3e3"),
            SubText = H("#c4c7c5"), Accent = H("#a8c7fa"), AccentPressed = H("#7cacf8"), AccentText = H("#a8c7fa"),
            AccentSoft = H("#004a77"), Hover = H("#35363a"), AroundSheet = H("#17181a"), ChipOff = H("#36373b"),
            WarningBack = H("#3f2e14"), WarningText = H("#ffb95c"), ErrorBack = H("#4a2422"), NewRow = H("#1c3324"),
            ChangedRow = H("#3b3418"), RowAlt = H("#2b2c2f"), TipBack = H("#2e2f33"), TipText = H("#e3e3e3"),
            Shadow = Color.FromArgb(90, 0, 0, 0), IconNeutral = H("#e3e3e3"),
            Field = H("#303134"), Divider = H("#444746"), Outline = H("#6f7376"), Pressed = H("#3f4044"),
            OnAccent = H("#062e6f"), OnAccentSoft = H("#d3e3fd"), Good = H("#6dd58c"), Bad = H("#f2b8b5")
        };

        private static Palette cur = LightSet;

        /// <summary>The colour set in use now.</summary>
        public static Palette Current { get { return cur; } }
        public static bool IsDark { get { return cur.Dark; } }

        /// <summary>Raised after the theme was switched (owner-drawn parts repaint, cached images are made again).</summary>
        public static event EventHandler Changed;

        public static Color Window { get { return cur.Window; } }
        public static Color Surface { get { return cur.Surface; } }
        public static Color Surface2 { get { return cur.Surface2; } }
        public static Color Border { get { return cur.Border; } }
        public static Color Text { get { return cur.Text; } }
        public static Color SubText { get { return cur.SubText; } }
        public static Color Accent { get { return cur.Accent; } }
        public static Color AccentPressed { get { return cur.AccentPressed; } }
        public static Color AccentText { get { return cur.AccentText; } }
        public static Color AccentSoft { get { return cur.AccentSoft; } }
        public static Color Hover { get { return cur.Hover; } }
        public static Color AroundSheet { get { return cur.AroundSheet; } }
        public static Color ChipOff { get { return cur.ChipOff; } }
        public static Color WarningBack { get { return cur.WarningBack; } }
        public static Color WarningText { get { return cur.WarningText; } }
        public static Color ErrorBack { get { return cur.ErrorBack; } }
        public static Color NewRow { get { return cur.NewRow; } }
        public static Color ChangedRow { get { return cur.ChangedRow; } }
        public static Color RowAlt { get { return cur.RowAlt; } }
        public static Color TipBack { get { return cur.TipBack; } }
        public static Color TipText { get { return cur.TipText; } }
        public static Color Shadow { get { return cur.Shadow; } }
        public static Color IconNeutral { get { return cur.IconNeutral; } }
        public static Color Field { get { return cur.Field; } }
        public static Color Divider { get { return cur.Divider; } }
        public static Color Outline { get { return cur.Outline; } }
        public static Color Pressed { get { return cur.Pressed; } }
        public static Color OnAccent { get { return cur.OnAccent; } }
        public static Color OnAccentSoft { get { return cur.OnAccentSoft; } }
        public static Color Good { get { return cur.Good; } }
        public static Color Bad { get { return cur.Bad; } }
        public static Color ErrorColor { get { return cur.Bad; } }
        public static Color WarningColor { get { return cur.WarningText; } }
        public static Color Info { get { return cur.AccentText; } }
        public static Color Warn { get { return cur.WarningText; } }
        /// <summary>Older names: the title bar and the band behind the menu and the icon row are the surface colour now.</summary>
        public static Color Caption { get { return cur.Window; } }
        public static Color Ribbon { get { return cur.Window; } }

        // colours that are the same in both themes
        public static readonly Color InfoColor = H("#2563eb");
        public static readonly Color Amber = H("#c98a00");
        public static readonly Color Blue = H("#2563eb");
        public static readonly Color Orange = H("#e8710a");
        public static readonly Color Green = H("#2e9e44");
        public static readonly Color Purple = H("#8250df");
        public static readonly Color Star = H("#f2b01e");

        public static readonly Font Font = new Font("Segoe UI", 9.5f);
        public static readonly Font FontBold = new Font("Segoe UI Semibold", 9.5f);
        public static readonly Font FontSmall = new Font("Segoe UI", 8.5f);
        public static readonly Font Big = new Font("Segoe UI", 14f);
        public static readonly Font MenuFont = new Font("Segoe UI", 10f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 10.5f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 11f);      // a card's title
        public static readonly Font PageTitle = new Font("Segoe UI", 17f);
        public static readonly Font Mono = new Font("Consolas", 9f);
        public static readonly Font MonoSmall = new Font("Consolas", 8.5f);
        public static readonly Font ButtonName = new Font("Segoe UI", 8.5f);
        public static readonly Font Emoji = new Font("Segoe UI Emoji", 13f);
        public static readonly Font EmojiSmall = new Font("Segoe UI Emoji", 10.5f);

        /// <summary>Reads the saved theme (call once at the start, before the first window is made).</summary>
        public static void Init()
        {
            cur = App.Settings.Str("theme", "light") == "dark" ? DarkSet : LightSet;
            ApplyToDrawing();
        }

        private static void ApplyToDrawing()
        {
            AutomationCad.Drawing.Renderer.SelectColor = cur.AccentText;
        }

        /// <summary>Switches between the light and the dark theme, for every open window, and remembers the choice.</summary>
        public static void SetDark(bool dark)
        {
            if (dark == cur.Dark) return;
            Palette from = cur;
            cur = dark ? DarkSet : LightSet;
            App.Settings["theme"] = dark ? "dark" : "light";
            App.SaveSettings();
            ApplyToDrawing();
            Icons.ClearCache();
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            {
                f.SuspendLayout();
                Recolor(f, from, cur);
                Icons.Refresh(f);
                ColorTitleBar(f);
                f.ResumeLayout();
                f.Invalidate(true);
            }
            if (Changed != null) Changed(null, EventArgs.Empty);
        }

        // ------------------------------------------------------------------ recolouring
        private static Color MapBack(Color c, Palette from, Palette to)
        {
            if (c.IsEmpty || c.A == 0) return c;
            int argb = c.ToArgb();
            Color[] a = from.Roles(), b = to.Roles();
            for (int i = 0; i < a.Length; i++) if (a[i].ToArgb() == argb) return b[i];
            if (!to.Dark && from.Dark) return c;
            // the light default colours of Windows controls
            if (argb == SystemColors.Window.ToArgb() || argb == Color.White.ToArgb()) return to.Surface;
            if (argb == SystemColors.Control.ToArgb()) return to.Surface;
            return c;
        }

        private static Color MapFore(Color c, Palette from, Palette to)
        {
            if (c.IsEmpty) return c;
            int argb = c.ToArgb();
            if (argb == from.Text.ToArgb()) return to.Text;
            if (argb == from.SubText.ToArgb()) return to.SubText;
            if (argb == from.Bad.ToArgb()) return to.Bad;
            if (argb == from.Good.ToArgb()) return to.Good;
            if (argb == from.WarningText.ToArgb()) return to.WarningText;
            if (argb == from.AccentText.ToArgb() || argb == from.Accent.ToArgb()) return to.AccentText;
            if (to.Dark && (argb == SystemColors.ControlText.ToArgb() || argb == SystemColors.WindowText.ToArgb() || argb == Color.Black.ToArgb())) return to.Text;
            return c;
        }

        private static void SetIfDifferent(Action<Color> set, Color now, Color want) { if (now != want) set(want); }

        /// <summary>
        /// Gives a window and all its controls the colours of another colour set: every colour of the old set is replaced by
        /// the colour of the same role in the new set. Owner-drawn parts read the theme while painting and only need a repaint.
        /// </summary>
        public static void Recolor(Control root, Palette from, Palette to)
        {
            Stack<Control> todo = new Stack<Control>();
            todo.Push(root);
            while (todo.Count > 0)
            {
                Control c = todo.Pop();
                foreach (Control child in c.Controls) todo.Push(child);
                try { RecolorOne(c, from, to); }
                catch (Exception) { /* a control that refuses a colour keeps its own */ }
            }
        }

        private static void RecolorOne(Control c, Palette from, Palette to)
        {
            Color back = MapBack(c.BackColor, from, to);
            if ((c is TextBoxBase || c is ComboBox || c is NumericUpDown || c is ListBox) && to.Dark && back == to.Surface) back = to.Surface2;
            if ((c is TextBoxBase || c is ComboBox || c is NumericUpDown || c is ListBox) && !to.Dark && c.BackColor == from.Surface2 && from.Dark) back = SystemColors.Window;
            SetIfDifferent(x => c.BackColor = x, c.BackColor, back);
            SetIfDifferent(x => c.ForeColor = x, c.ForeColor, MapFore(c.ForeColor, from, to));

            Button b = c as Button;
            if (b != null && b.FlatStyle == FlatStyle.Flat) Style(b, b.BackColor == to.Accent);

            ToolStrip ts = c as ToolStrip;
            if (ts != null)
                foreach (ToolStripItem item in ts.Items) RecolorItem(item, from, to);

            DataGridView g = c as DataGridView;
            if (g != null)
            {
                g.BackgroundColor = MapBack(g.BackgroundColor, from, to);
                g.GridColor = MapBack(g.GridColor, from, to);
                foreach (DataGridViewCellStyle s in new[] { g.DefaultCellStyle, g.ColumnHeadersDefaultCellStyle, g.RowHeadersDefaultCellStyle, g.AlternatingRowsDefaultCellStyle })
                    RecolorStyle(s, from, to);
                foreach (DataGridViewColumn col in g.Columns) if (col.HasDefaultCellStyle) RecolorStyle(col.DefaultCellStyle, from, to);
                foreach (DataGridViewRow row in g.Rows) if (row.HasDefaultCellStyle) RecolorStyle(row.DefaultCellStyle, from, to);
            }

            TreeView tv = c as TreeView;
            if (tv != null)
            {
                tv.LineColor = MapFore(tv.LineColor, from, to);
                Stack<TreeNode> nodes = new Stack<TreeNode>(tv.Nodes.Cast<TreeNode>());
                while (nodes.Count > 0)
                {
                    TreeNode n = nodes.Pop();
                    if (!n.ForeColor.IsEmpty) n.ForeColor = MapFore(n.ForeColor, from, to);
                    if (!n.BackColor.IsEmpty) n.BackColor = MapBack(n.BackColor, from, to);
                    foreach (TreeNode k in n.Nodes) nodes.Push(k);
                }
            }

            PropertyGrid pg = c as PropertyGrid;
            if (pg != null) Style(pg);

            LinkLabel ll = c as LinkLabel;
            if (ll != null) ll.LinkColor = to.AccentText;

            if (c is TreeView || c is ListView || c is ListBox || c is DataGridView || c is ScrollBar || (c is TextBoxBase && ((TextBoxBase)c).Multiline)
                || (c is ScrollableControl && ((ScrollableControl)c).AutoScroll))
                ScrollBarTheme(c);
            c.Invalidate();
        }

        /// <summary>The items of every bar in the bar's own colour (made again after a switch, some systems give them the bar's first one).</summary>
        public static void FreshBars(Control root)
        {
            ToolStrip ts = root as ToolStrip;
            if (ts != null) foreach (ToolStripItem i in ts.Items) if (i.BackColor != ts.BackColor && i.BackColor.A == 255) i.BackColor = ts.BackColor;
            foreach (Control c in root.Controls) FreshBars(c);
        }

        private static void RecolorItem(ToolStripItem item, Palette from, Palette to)
        {
            if (item.ForeColor != MapFore(item.ForeColor, from, to)) item.ForeColor = MapFore(item.ForeColor, from, to);
            if (item.BackColor != MapBack(item.BackColor, from, to)) item.BackColor = MapBack(item.BackColor, from, to);     // not every system takes the bar's new colour
            ToolStripControlHost host = item as ToolStripControlHost;
            if (host != null && host.Control != null) Recolor(host.Control, from, to);
            ToolStripDropDownItem dd = item as ToolStripDropDownItem;
            if (dd != null && dd.HasDropDownItems)
                foreach (ToolStripItem sub in dd.DropDownItems) RecolorItem(sub, from, to);
        }

        private static void RecolorStyle(DataGridViewCellStyle s, Palette from, Palette to)
        {
            if (!s.BackColor.IsEmpty) s.BackColor = MapBack(s.BackColor, from, to);
            if (!s.ForeColor.IsEmpty) s.ForeColor = MapFore(s.ForeColor, from, to);
            if (!s.SelectionBackColor.IsEmpty) s.SelectionBackColor = MapBack(s.SelectionBackColor, from, to);
            if (!s.SelectionForeColor.IsEmpty) s.SelectionForeColor = MapFore(s.SelectionForeColor, from, to);
        }

        // ------------------------------------------------------------------ windows
        /// <summary>Where a card's face goes in a control of this size: room around it for its shadow (CardRoom).</summary>
        public static RectangleF CardRect(Size s)
        {
            return new RectangleF(CardRoom.Left, CardRoom.Top, s.Width - CardRoom.Horizontal - 0.5f, s.Height - CardRoom.Vertical - 0.5f);
        }

        public static readonly Padding CardRoom = new Padding(6, 3, 6, 9);

        /// <summary>
        /// A card as on Chrome's pages: the rounded face lifted by a soft shadow that spreads below it, with a hairline edge.
        /// elevation 0: a light lift (a field with the cursor); 1: a card (needs CardRoom around it); 2: a card under the
        /// mouse, lifted higher. In dark colours the face has a lighter edge and a deeper shadow.
        /// </summary>
        public static void DrawCard(Graphics g, RectangleF r, float radius, Color face, int elevation = 1)
        {
            // the corners and one row / column of the edges are drawn once and kept; a card is those pieces put together (its
            // seven soft layers drawn over a card's whole face took most of the time of every scroll step)
            int m = 9, c = (int)Math.Ceiling(radius) + m + 3;                    // the shadow's room, a corner piece's size
            int x0 = (int)Math.Floor(r.X), y0 = (int)Math.Floor(r.Y), x1 = (int)Math.Ceiling(r.Right), y1 = (int)Math.Ceiling(r.Bottom);
            int w = x1 - x0 + 2 * m, h = y1 - y0 + 2 * m;
            if (w < 2 * c + 2 || h < 2 * c + 2 || g.Transform.Elements[0] != 1f) { DrawCardWhole(g, r, radius, face, elevation); return; }
            float fx = r.X - x0, fy = r.Y - y0, rx = x1 - r.Right, ry = y1 - r.Bottom;
            string key = Math.Round(fx, 2) + "|" + Math.Round(fy, 2) + "|" + Math.Round(rx, 2) + "|" + Math.Round(ry, 2) + "|" + radius + "|" + face.ToArgb() + "|" + elevation + "|" + IsDark;
            Bitmap b;
            const int run = 240;                                     // the edges' length in the kept picture: a longer edge takes it again
            int s = 2 * c + run;
            if (!cards.TryGetValue(key, out b))
            {
                if (cards.Count > 40) { foreach (Bitmap o in cards.Values) o.Dispose(); cards.Clear(); }
                b = new Bitmap(s, s, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                b.SetResolution(96, 96);
                using (Graphics bg = Graphics.FromImage(b)) DrawCardWhole(bg, new RectangleF(m + fx, m + fy, s - 2 * m - fx - rx, s - 2 * m - fy - ry), radius, face, elevation);
                cards[key] = b;
            }
            int X = x0 - m, Y = y0 - m, iw = w - 2 * c, ih = h - 2 * c;
            System.Drawing.Drawing2D.InterpolationMode oi = g.InterpolationMode;
            PixelOffsetMode op = g.PixelOffsetMode;
            SmoothingMode os = g.SmoothingMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            Piece(g, b, X, Y, c, c, 0, 0);
            Piece(g, b, X + c + iw, Y, c, c, c + run, 0);
            Piece(g, b, X, Y + c + ih, c, c, 0, c + run);
            Piece(g, b, X + c + iw, Y + c + ih, c, c, c + run, c + run);
            for (int at = 0; at < iw; at += run)
            {
                int n = Math.Min(run, iw - at);
                Piece(g, b, X + c + at, Y, n, c, c, 0);
                Piece(g, b, X + c + at, Y + c + ih, n, c, c, c + run);
            }
            for (int at = 0; at < ih; at += run)
            {
                int n = Math.Min(run, ih - at);
                Piece(g, b, X, Y + c + at, c, n, 0, c);
                Piece(g, b, X + c + iw, Y + c + at, c, n, c + run, c);
            }
            using (SolidBrush f = new SolidBrush(face)) g.FillRectangle(f, X + c, Y + c, iw, ih);
            g.InterpolationMode = oi;
            g.PixelOffsetMode = op;
            g.SmoothingMode = os;
        }

        private static readonly Dictionary<string, Bitmap> cards = new Dictionary<string, Bitmap>();

        private static void Piece(Graphics g, Bitmap b, int x, int y, int w, int h, int sx, int sy)
        {
            Rectangle to = new Rectangle(x, y, w, h);
            g.DrawImage(b, to, sx, sy, w, h, GraphicsUnit.Pixel);
        }

        private static void DrawCardWhole(Graphics g, RectangleF r, float radius, Color face, int elevation)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int baseA = IsDark ? 70 : 255;
            Func<int, int> a = v => Math.Min(255, v * (IsDark ? 3 : 1) * baseA / 255);
            if (elevation <= 0)
            {
                FillRound(g, Color.FromArgb(a(14), 60, 64, 67), new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height + 2.5f), radius + 1);
                FillRound(g, Color.FromArgb(a(34), 60, 64, 67), new RectangleF(r.X - 0.5f, r.Y + 0.5f, r.Width + 1, r.Height + 1.2f), radius + 0.5f);
            }
            else
            {
                // the ambient shadow, spread wider and lower as the card rises
                int spread = elevation == 1 ? 5 : 7, drop = elevation == 1 ? 3 : 5;
                for (int i = spread; i >= 1; i--)
                    FillRound(g, Color.FromArgb(a(elevation == 1 ? 5 : 6), 60, 64, 67),
                        new RectangleF(r.X - i, r.Y - i / 2f + drop * 0.5f, r.Width + 2 * i, r.Height + i + drop * 0.6f), radius + i);
                // the key shadow right under the card
                FillRound(g, Color.FromArgb(a(elevation == 1 ? 38 : 46), 60, 64, 67), new RectangleF(r.X - 0.5f, r.Y + 1, r.Width + 1, r.Height + 1.5f), radius + 0.5f);
            }
            FillRound(g, face, r, radius);
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(IsDark ? Blend(face, Text, 0.14f) : Color.FromArgb(elevation <= 0 ? 0 : 40, 60, 64, 67))) g.DrawPath(pen, p);
            g.SmoothingMode = old;
        }

        /// <summary>
        /// A switch as on Chrome's pages: on, a blue track with a white knob at its right end; off, a grey edge with a smaller
        /// grey knob at its left.
        /// </summary>
        public static void DrawSwitch(Graphics g, RectangleF track, bool on, bool hot, bool enabled)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = track.Height;
            Color off = enabled ? (hot ? Text : SubText) : Blend(Surface, Text, 0.35f);
            if (on)
            {
                FillRound(g, enabled ? (hot ? Blend(Accent, Text, IsDark ? 0f : 0.15f) : Accent) : Blend(Surface, Text, 0.2f), track, h / 2);
                float k = h - 6;
                using (SolidBrush b = new SolidBrush(enabled ? OnAccent : Surface)) g.FillEllipse(b, track.Right - k - 3, track.Y + 3, k, k);
            }
            else
            {
                FillRound(g, Surface2, track, h / 2);
                using (GraphicsPath p = RoundRect(new RectangleF(track.X + 0.8f, track.Y + 0.8f, track.Width - 1.6f, track.Height - 1.6f), h / 2 - 0.8f))
                using (Pen pen = new Pen(off, 1.6f)) g.DrawPath(pen, p);
                float k = h - 10;
                using (SolidBrush b = new SolidBrush(off)) g.FillEllipse(b, track.X + 5, track.Y + 5, k, k);
            }
            g.SmoothingMode = old;
        }

        /// <summary>An icon in one colour (its shape kept): the picked page's icon in the accent, say.</summary>
        public static Image Tinted(Image img, Color c)
        {
            if (img == null) return null;
            Bitmap b = new Bitmap(img.Width, img.Height);
            using (Graphics g = Graphics.FromImage(b))
            using (System.Drawing.Imaging.ImageAttributes a = new System.Drawing.Imaging.ImageAttributes())
            {
                float r = c.R / 255f, gr = c.G / 255f, bl = c.B / 255f;
                a.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new[]
                {
                    new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 }, new float[] { r, gr, bl, 0, 1 }
                }));
                g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, a);
            }
            return b;
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33,
                          DWMWA_BORDER_COLOR = 34, DWMWA_CAPTION_COLOR = 35, DWMWA_TEXT_COLOR = 36;

        /// <summary>Basic look of every window. Call first in the constructor so child controls inherit the font.</summary>
        public static void Apply(Form form)
        {
            form.Font = Font;
            form.BackColor = Surface;
            form.ForeColor = Text;
            Icon icon = AppIcon;
            if (icon != null) form.Icon = icon;
            form.HandleCreated += delegate { ColorTitleBar(form); };
            Framed(form);
            EscKey.Follow(form);
            PopupFrame.Follow(form);
            // controls with the light Windows defaults (text boxes, lists ...) get the dark colours when the window opens
            form.Load += delegate { if (IsDark) Recolor(form, LightSet, DarkSet); };
        }

        /// <summary>The plate of a window that waits for an answer, in the theme's colours (PopupFrame).</summary>
        public static PopupFrame.Look Plate()
        {
            bool dark = IsDark;
            return new PopupFrame.Look
            {
                Top = dark ? ControlPaint.Light(Surface2, 0.25f) : Color.White, Foot = dark ? Surface2 : Color.FromArgb(0xDC, 0xE6, 0xF4), Rim = dark ? Surface2 : Color.FromArgb(0xEC, 0xF1, 0xF8), Ink = Text,
                Light = dark ? ControlPaint.Light(Surface2, 0.7f) : Color.White, Dark = dark ? Color.FromArgb(0x10, 0x11, 0x13) : Color.FromArgb(0x90, 0x9C, 0xAD), Mark = Accent, Title = Heading
            };
        }

        /// <summary>A window over the program's window that can be used beside it: its edge is drawn in the accent colour, so it does not run into the page behind it.</summary>
        public static void PaintFrame(Form form, Graphics g)
        {
            Rectangle r = form.ClientRectangle;
            using (SolidBrush b = new SolidBrush(Accent))
            {
                g.FillRectangle(b, 0, 0, r.Width, 2);
                g.FillRectangle(b, 0, r.Height - 2, r.Width, 2);
                g.FillRectangle(b, 0, 0, 2, r.Height);
                g.FillRectangle(b, r.Width - 2, 0, 2, r.Height);
            }
        }

        private static bool Over(Form form) { return (form.Owner != null || form.Modal) && form.FormBorderStyle != FormBorderStyle.None && !form.ShowInTaskbar; }

        private static void Framed(Form form)
        {
            form.Paint += delegate(object s, PaintEventArgs e) { if (Over(form)) PaintFrame(form, e.Graphics); };
            form.Resize += delegate { if (Over(form)) form.Invalidate(); };
            form.Load += delegate { ColorTitleBar(form); };             // now it is known whether it stands over another window
        }

        private static Icon appIcon;
        private static bool appIconLoaded;

        /// <summary>The program icon (embedded AutomationCad.ico with all sizes), for the title bars of all windows.</summary>
        public static Icon AppIcon
        {
            get
            {
                if (appIconLoaded) return appIcon;
                appIconLoaded = true;
                try
                {
                    using (System.IO.Stream st = typeof(Theme).Assembly.GetManifestResourceStream("AutomationCad.AutomationCad.ico"))
                        if (st != null) appIcon = new Icon(st);
                }
                catch { appIcon = null; }
                return appIcon;
            }
        }

        private static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        /// <summary>
        /// The standard Windows title bar in the surface colour with the text colour (Windows 11; older Windows keeps its own
        /// colours). The window keeps its normal frame, so resizing, snapping and scaling work as usual.
        /// </summary>
        public static void ColorTitleBar(Form form)
        {
            if (!form.IsHandleCreated) return;
            try
            {
                int dark = IsDark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);
                bool over = Over(form);
                int caption = ColorRef(over ? AccentSoft : Surface), text = ColorRef(Text), border = ColorRef(over ? Accent : Border);
                DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref caption, 4);
                DwmSetWindowAttribute(form.Handle, DWMWA_BORDER_COLOR, ref border, 4);
                DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref text, 4);
            }
            catch { /* dwmapi missing or attribute not supported */ }
        }

        /// <summary>Rounded corners and the soft Windows shadow for a pop-up (menus, tooltips, lists). Windows 11 only.</summary>
        public static void RoundPopup(Control c, bool small = false)
        {
            if (c == null || !c.IsHandleCreated) return;
            try
            {
                int pref = small ? 3 : 2;           // DWMWCP_ROUNDSMALL / DWMWCP_ROUND
                DwmSetWindowAttribute(c.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, 4);
            }
            catch { /* older Windows: square corners */ }
        }

        /// <summary>Modern (Explorer style) selection and expand arrows for tree views and list views, dark in the dark theme.</summary>
        public static void ExplorerStyle(Control c)
        {
            EventHandler apply = delegate { ScrollBarTheme(c); };
            if (c.IsHandleCreated) apply(c, EventArgs.Empty);
            c.HandleCreated += apply;
        }

        /// <summary>Light or dark scroll bars (and tree arrows) for a control with a Windows scroll bar.</summary>
        public static void ScrollBarTheme(Control c)
        {
            if (!c.IsHandleCreated) return;
            try { SetWindowTheme(c.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null); }
            catch { /* older Windows: keep the classic look */ }
        }

        private static void SetProp(object target, string name, object value)
        {
            try
            {
                PropertyInfo p = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
                if (p != null && p.CanWrite) p.SetValue(target, value, null);
            }
            catch (Exception) { /* property not available in this .NET version */ }
        }

        /// <summary>The property list: flat, the category rows in the surface-2 colour, no tool bar.</summary>
        public static void Style(PropertyGrid grid)
        {
            grid.ToolbarVisible = false;
            grid.PropertySort = PropertySort.Categorized;
            grid.BackColor = Surface;
            grid.ViewBackColor = Surface;
            grid.ViewForeColor = Text;
            grid.LineColor = Surface2;
            grid.CategoryForeColor = SubText;
            grid.HelpBackColor = Surface2;
            grid.HelpForeColor = SubText;
            SetProp(grid, "CategorySplitterColor", Border);
            SetProp(grid, "ViewBorderColor", Surface);
            SetProp(grid, "HelpBorderColor", Border);
            SetProp(grid, "CommandsBackColor", Surface);
            SetProp(grid, "CommandsForeColor", Text);
            SetProp(grid, "CommandsBorderColor", Border);
            SetProp(grid, "DisabledItemForeColor", SubText);
            SetProp(grid, "SelectedItemWithFocusBackColor", Accent);
            SetProp(grid, "SelectedItemWithFocusForeColor", OnAccent);
            ScrollBarTheme(grid);
            foreach (Control c in grid.Controls) ScrollBarTheme(c);
        }

        public static void Style(Button b, bool primary)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = primary ? Accent : Outline;
            b.FlatAppearance.MouseOverBackColor = primary ? AccentPressed : Hover;
            b.FlatAppearance.MouseDownBackColor = primary ? AccentPressed : Pressed;
            b.BackColor = primary ? Accent : Surface;
            b.ForeColor = primary ? OnAccent : Text;
            b.UseVisualStyleBackColor = false;
            PillLook.Attach(b);
        }

        /// <summary>Mixes two colours (amount 0 = a, 1 = b).</summary>
        public static Color Blend(Color a, Color b, float amount)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));
        }

        // ------------------------------------------------------------------ drawing helpers
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, p);
            g.SmoothingMode = old;
        }

        public static void DrawRound(Graphics g, Color color, RectangleF r, float radius, float width = 1f)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, p);
            g.SmoothingMode = old;
        }

        /// <summary>
        /// Paints the rounded corners of the card a control lies in: the parts of the control outside the card's rounded
        /// outline get the window colour, and the outline itself is drawn. Call at the end of OnPaint of controls that may
        /// touch a corner of a card (headers, the drawing, its scroll bars).
        /// </summary>
        public static void PaintCardCorners(Control c, Graphics g)
        {
            Card card = null;
            for (Control p = c.Parent; p != null; p = p.Parent) { card = p as Card; if (card != null) break; }
            if (card == null || !card.IsHandleCreated || !c.IsHandleCreated) return;
            Point off = c.PointToScreen(Point.Empty), cardAt = card.PointToScreen(Point.Empty);
            Rectangle cr = new Rectangle(cardAt.X - off.X, cardAt.Y - off.Y, card.Width, card.Height);
            int r = card.Radius;
            Rectangle mine = new Rectangle(0, 0, c.Width, c.Height);
            Rectangle[] corners =
            {
                new Rectangle(cr.X, cr.Y, r, r), new Rectangle(cr.Right - r, cr.Y, r, r),
                new Rectangle(cr.X, cr.Bottom - r, r, r), new Rectangle(cr.Right - r, cr.Bottom - r, r, r)
            };
            if (!corners.Any(x => x.IntersectsWith(mine))) return;
            GraphicsState state = g.Save();
            g.ResetTransform();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF outline = new RectangleF(cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1, cr.Height - 1);
            using (GraphicsPath path = RoundRect(outline, r))
            using (SolidBrush outside = new SolidBrush(card.OutsideColor))
            using (Pen border = new Pen(Border))
            {
                foreach (Rectangle corner in corners)
                {
                    if (!corner.IntersectsWith(mine)) continue;
                    using (Region reg = new Region(corner))
                    {
                        reg.Exclude(path);
                        g.FillRegion(outside, reg);
                    }
                    g.SetClip(corner);
                    g.DrawPath(border, path);
                    g.ResetClip();
                }
            }
            g.Restore(state);
        }

        /// <summary>Icon-only toolbar button: the icon is the face of the button, the name appears as a tooltip.</summary>
        public static ToolStripButton IconButton(string icon, string tooltip, EventHandler click, int iconSize = 24)
        {
            Image img = Icons.Get(icon, iconSize);
            int box = iconSize + 12;
            ToolStripButton b = new ToolStripButton(img == null ? icon : "", img, click)
            {
                DisplayStyle = img == null ? ToolStripItemDisplayStyle.Text : ToolStripItemDisplayStyle.Image,
                ImageScaling = ToolStripItemImageScaling.None,
                AutoSize = false,
                Size = new Size(box, box),
                ToolTipText = tooltip,
                AutoToolTip = false,
                Margin = new Padding(1, 2, 1, 2)
            };
            return b;
        }

        /// <summary>Taller menu items (30 px rows) for menus and right-click menus.</summary>
        public static void Roomy(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (item is ToolStripMenuItem) item.Padding = new Padding(item.Padding.Left, 4, item.Padding.Right, 4);
                ToolStripDropDownItem dd = item as ToolStripDropDownItem;
                if (dd != null && dd.HasDropDownItems) Roomy(dd.DropDownItems);
            }
        }
    }

    public class ModernColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Surface; } }
        public override Color StatusStripGradientBegin { get { return Theme.Surface; } }
        public override Color StatusStripGradientEnd { get { return Theme.Surface; } }
        public override Color ToolStripGradientBegin { get { return Theme.Surface; } }
        public override Color ToolStripGradientMiddle { get { return Theme.Surface; } }
        public override Color ToolStripGradientEnd { get { return Theme.Surface; } }
        public override Color MenuStripGradientBegin { get { return Theme.Surface; } }
        public override Color MenuStripGradientEnd { get { return Theme.Surface; } }
        public override Color CheckBackground { get { return Theme.AccentSoft; } }
        public override Color CheckSelectedBackground { get { return Theme.AccentSoft; } }
        public override Color CheckPressedBackground { get { return Theme.AccentSoft; } }
        public override Color ButtonSelectedBorder { get { return Color.Transparent; } }
    }

    /// <summary>
    /// Flat renderer for the menus, toolbars, the status bar and right-click menus: no gradients, rounded hover and checked
    /// states, thin separators. It reads the theme while painting, so it follows a theme switch at once.
    /// </summary>
    public class ModernRenderer : ToolStripProfessionalRenderer
    {
        private static readonly ConditionalWeakTable<ToolStrip, object> rounded = new ConditionalWeakTable<ToolStrip, object>();

        public ModernRenderer() : base(new ModernColors()) { RoundedEdges = false; }

        /// <summary>Every bar has the program's font (Windows gives a tool strip its own).</summary>
        protected override void Initialize(ToolStrip strip)
        {
            base.Initialize(strip);
            if (!(strip is MenuStrip) && !(strip is StatusStrip) && !(strip is ToolStripDropDown)) strip.Font = Theme.Font;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            ToolStripDropDown dd = e.ToolStrip as ToolStripDropDown;
            if (dd != null)
            {
                object done;
                if (!rounded.TryGetValue(dd, out done))
                {
                    rounded.Add(dd, true);
                    Theme.RoundPopup(dd);
                }
            }
            // the menu row, the status bar and the pop-ups always have the surface colour of the theme
            Color c = dd != null || e.ToolStrip is MenuStrip || e.ToolStrip is StatusStrip ? Theme.Surface : e.ToolStrip.BackColor;
            using (SolidBrush b = new SolidBrush(c)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown)
            {
                using (Pen p = new Pen(Theme.Border))
                    e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
            else if (e.ToolStrip is StatusStrip)
            {
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, e.ToolStrip.Width, 0);
            }
        }

        private static void ButtonBack(Graphics g, ToolStripItem item, bool isChecked)
        {
            RectangleF r = new RectangleF(1, 1, item.Width - 2, item.Height - 2);
            if (isChecked) Theme.FillRound(g, Theme.AccentSoft, r, 8);
            else if (item.Pressed) Theme.FillRound(g, Theme.Border, r, 8);
            else if (item.Selected) Theme.FillRound(g, Theme.Hover, r, 8);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ChipButton chip = e.Item as ChipButton;
            if (chip != null) { chip.PaintChip(e.Graphics); return; }
            ToolStripButton b = e.Item as ToolStripButton;
            ButtonBack(e.Graphics, e.Item, b != null && b.Checked);
        }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            PillButton pill = e.Item as PillButton;
            if (pill != null)
            {
                RectangleF r = new RectangleF(1.5f, 2.5f, e.Item.Width - 3, e.Item.Height - 5);
                if (e.Item.Selected || e.Item.Pressed) Theme.FillRound(e.Graphics, Theme.Hover, r, r.Height / 2);
                Theme.DrawRound(e.Graphics, Theme.Outline, r, r.Height / 2);
                return;
            }
            ButtonBack(e.Graphics, e.Item, false);
        }

        protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ButtonBack(e.Graphics, e.Item, false);
            ToolStripSplitButton sb = e.Item as ToolStripSplitButton;
            if (sb != null) DrawArrow(new ToolStripArrowRenderEventArgs(e.Graphics, sb, sb.DropDownButtonBounds, Theme.SubText, ArrowDirection.Down));
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item != null && !e.Item.Enabled ? Theme.Border : Theme.SubText;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.IsOnDropDown && e.Item.Owner is MenuStrip)
            {
                // the menu row: a light rounded hover, and the hover colour while the menu is open
                if (e.Item.Selected || e.Item.Pressed)
                    Theme.FillRound(e.Graphics, e.Item.Pressed ? Theme.Border : Theme.Hover, new RectangleF(1, 3, e.Item.Width - 2, e.Item.Height - 6), 6);
                return;
            }
            if ((!e.Item.Selected && !e.Item.Pressed) || !e.Item.Enabled) return;
            RectangleF r = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            Theme.FillRound(e.Graphics, Theme.Hover, r, 6);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // a soft-green rounded box with a tick (or the item's image on it)
            Rectangle r = e.ImageRectangle;
            RectangleF box = new RectangleF(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6);
            Theme.FillRound(e.Graphics, Theme.AccentSoft, box, 5);
            if (e.Image != null && e.Item.Image != null) { e.Graphics.DrawImage(e.Image, r); return; }
            SmoothingMode old = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Theme.AccentText, 1.8f))
                e.Graphics.DrawLines(pen, new[] { new PointF(r.X + 3, r.Y + r.Height / 2f), new PointF(r.X + r.Width * 0.42f, r.Bottom - 4), new PointF(r.Right - 3, r.Y + 4) });
            e.Graphics.SmoothingMode = old;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ChipButton chip = e.Item as ChipButton;
            ToolStripButton b = e.Item as ToolStripButton;
            if (chip != null) e.TextColor = chip.Checked ? Theme.AccentText : Theme.SubText;
            else if (!e.Item.Enabled) e.TextColor = Theme.IsDark ? Theme.Blend(Theme.SubText, Theme.Surface, 0.4f) : Theme.Blend(Theme.SubText, Color.White, 0.45f);
            else if (b != null && b.Checked && !(e.Item.Owner is StatusStrip)) e.TextColor = Theme.AccentText;
            else if (e.Item.ForeColor.ToArgb() == Theme.SubText.ToArgb()) e.TextColor = Theme.SubText;
            else if (e.Item.IsOnDropDown && e.Item is ToolStripMenuItem && e.Text != e.Item.Text) e.TextColor = Theme.SubText;   // the shortcut key
            else e.TextColor = Theme.Text;
            if (e.Item is ToolStripStatusLabel) e.TextFormat = (e.TextFormat & ~TextFormatFlags.WordBreak) | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Theme.Border))
            {
                if (e.Vertical)
                {
                    int h = Math.Min(24, e.Item.Height - 8);
                    int top = (e.Item.Height - h) / 2;
                    e.Graphics.DrawLine(p, e.Item.Width / 2, top, e.Item.Width / 2, top + h);
                }
                else e.Graphics.DrawLine(p, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderLabelBackground(ToolStripItemRenderEventArgs e) { }

        protected override void OnRenderOverflowButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ButtonBack(e.Graphics, e.Item, false);
            float s = 14;
            Glyphs.Draw(e.Graphics, e.ToolStrip.Orientation == Orientation.Horizontal ? "down" : "right",
                new RectangleF((e.Item.Width - s) / 2f, (e.Item.Height - s) / 2f, s, s), Theme.SubText);
        }
    }

    /// <summary>The icon row: plain, on the page's colour (Chrome has no frame around its buttons).</summary>
    public class CardRenderer : ModernRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Theme.Ribbon)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            // a round grey spot under the mouse, as Chrome's icon buttons
            ToolStripButton b = e.Item as ToolStripButton;
            int d = Math.Min(e.Item.Width, e.Item.Height) - 2;
            RectangleF r = b != null && b.DisplayStyle == ToolStripItemDisplayStyle.Image
                ? new RectangleF((e.Item.Width - d) / 2f, (e.Item.Height - d) / 2f, d, d)
                : new RectangleF(1, 1, e.Item.Width - 2, e.Item.Height - 2);
            float radius = r.Height / 2;
            if (b != null && b.Checked) Theme.FillRound(e.Graphics, Theme.AccentSoft, r, radius);
            else if (e.Item.Pressed) Theme.FillRound(e.Graphics, Theme.Pressed, r, radius);
            else if (e.Item.Selected) Theme.FillRound(e.Graphics, Theme.Hover, r, radius);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item is PillButton) { base.OnRenderDropDownButtonBackground(e); return; }
            OnRenderButtonBackground(e);
        }
    }

    /// <summary>A rounded drop-down button with a border (the option selector and the text language in the menu row).</summary>
    public class PillButton : ToolStripDropDownButton
    {
        public PillButton(string text, Image image) : base(text, image)
        {
            Font = Theme.Font;
            Padding = new Padding(10, 0, 8, 0);
            Margin = new Padding(3, 0, 3, 0);
        }
    }

    /// <summary>A clickable toggle "chip" of the status bar (Snap, Grid ...): soft green with a tick when on, grey when off.</summary>
    public class ChipButton : ToolStripButton
    {
        public ChipButton(string text, EventHandler click) : base(text, null, click)
        {
            DisplayStyle = ToolStripItemDisplayStyle.Text;
            Font = Theme.FontSmall;
            Margin = new Padding(3, 4, 3, 4);
            Padding = new Padding(16, 0, 6, 0);
            AutoToolTip = false;
        }

        public void PaintChip(Graphics g)
        {
            RectangleF r = new RectangleF(0.5f, Math.Max(0, (Height - 20) / 2f), Width - 1, Math.Min(20, Height));
            Theme.FillRound(g, Checked ? Theme.AccentSoft : (Selected ? Theme.Hover : Theme.ChipOff), r, 10);
            if (Selected && !Checked) Theme.DrawRound(g, Theme.Border, r, 10);
            float cy = r.Y + r.Height / 2;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Checked)
                using (Pen p = new Pen(Theme.AccentText, 1.6f))
                    g.DrawLines(p, new[] { new PointF(7, cy), new PointF(9.5f, cy + 2.5f), new PointF(13.5f, cy - 2.5f) });
            else
                using (Pen p = new Pen(Theme.SubText, 1.2f))
                    g.DrawEllipse(p, 7, cy - 3, 6, 6);
            g.SmoothingMode = old;
        }
    }
}
