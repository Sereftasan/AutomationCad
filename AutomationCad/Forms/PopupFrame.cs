using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AutomationCad.Forms
{
    /// <summary>
    /// A pop-up as a raised plate: a window that waits for an answer stands on a plate of its own instead of in Windows' frame - lit from above, with rounded
    /// corners, a large X and a soft shadow on the dark page behind. The window itself is not touched but for its border; the plate is a window of its own right
    /// under it, which goes where it goes and has what the frame had: the title, drag by the header, the X, full size, pull at the edge.
    /// (The same file is in the Automation Suite and, as Helpers\PopupFrame.cs, in Kaban HMI.)
    /// </summary>
    public static class PopupFrame
    {
        public sealed class Look
        {
            /// <summary>The header from its top to its foot, the rim, the writing.</summary>
            public Color Top = Color.White, Foot = Color.FromArgb(228, 233, 240), Rim = Color.FromArgb(240, 243, 247), Ink = Color.FromArgb(30, 38, 50);
            /// <summary>The light along the upper edges, the dark along the lower ones.</summary>
            public Color Light = Color.White, Dark = Color.FromArgb(150, 160, 174);
            public Font Title;
            /// <summary>Over the header: a mark of the program's own colour at its left (empty: none).</summary>
            public Color Mark = Color.Empty;
            public string Close = "", Full = "";
        }

        /// <summary>The program's colours now (they may change while it runs).</summary>
        public static Func<Look> Colours = () => new Look { Title = SystemFonts.MessageBoxFont };
        /// <summary>Sizes at the program's scale.</summary>
        public static Func<int, int> Px = v => v;
        /// <summary>No: Windows' own frames.</summary>
        public static Func<bool> Wanted = () => true;
        /// <summary>Off Windows (tests, pictures) the shadow is made of some thin windows; only where it is looked at.</summary>
        public static bool ShadowInPictures;

        private static readonly bool Windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        private static readonly Dictionary<Form, Plate> Plates = new Dictionary<Form, Plate>();

        /// <summary>For a window of the program, in its constructor: when it opens and waits for an answer it gets its plate. <paramref name="always"/>: also one
        /// that lets the page be used beside it (a message of the machine).</summary>
        public static void Follow(Form f, bool always = false)
        {
            if (f == null) return;
            f.Load += (s, e) =>
            {
                if (!Wanted() || !f.Modal && !always || !f.TopLevel || f.FormBorderStyle == FormBorderStyle.None || f.WindowState != FormWindowState.Normal || Plates.ContainsKey(f)) return;
                try { Attach(f); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("PopupFrame: " + ex.Message); }
            };
        }

        /// <summary>The plate of a window with its header and rim, without the shadow; empty: it has none.</summary>
        public static Rectangle PlateOf(Form f) { Plate p; return f != null && Plates.TryGetValue(f, out p) && !p.IsDisposed ? p.Solid() : Rectangle.Empty; }
        /// <summary>How round its corners are.</summary>
        public static int Corner { get { return Px(12); } }
        /// <summary>A plate, or its shadow: no window of the program's own.</summary>
        public static bool IsPlate(Form f) { return f is Plate || f is Shade; }
        /// <summary>Under its window again, both in front (off Windows).</summary>
        internal static void Raise(Form f) { Plate p; if (f != null && Plates.TryGetValue(f, out p) && !p.IsDisposed) p.Up(); }

        private static int Head { get { return Px(46); } }
        private static int Rim { get { return Px(7); } }

        private static void Attach(Form f)
        {
            bool pull = f.FormBorderStyle == FormBorderStyle.Sizable || f.FormBorderStyle == FormBorderStyle.SizableToolWindow, x = f.ControlBox;
            var client = f.ClientSize;
            var was = f.Bounds;
            f.FormBorderStyle = FormBorderStyle.None;
            if (f.ClientSize != client) f.ClientSize = client;
            // in the middle of what it stands over, the plate and all; never past the screen's edges
            var owner = f.Owner;
            var around = f.StartPosition == FormStartPosition.CenterParent && owner != null && owner.Visible ? owner.Bounds : f.StartPosition == FormStartPosition.CenterScreen || f.StartPosition == FormStartPosition.CenterParent ? Screen.FromRectangle(was).WorkingArea : was;
            var area = Screen.FromRectangle(around).WorkingArea;
            f.StartPosition = FormStartPosition.Manual;                                             // its place is given here, header and all
            if (pull) f.Size = new Size(Math.Min(f.Width, area.Width - 2 * Rim), Math.Min(f.Height, area.Height - Head - Rim));
            int w = f.Width + 2 * Rim, h = f.Height + Head + Rim, left = around.X + (around.Width - w) / 2, top = around.Y + (around.Height - h) / 2;
            left = Math.Max(area.Left, Math.Min(left, area.Right - w));
            top = Math.Min(Math.Max(area.Top, Math.Min(top, area.Bottom - h)), area.Bottom - h);      // higher than the screen: its keys at the foot are what is needed
            f.Location = new Point(left + Rim, top + Head);
            var p = new Plate(f, pull, x);
            Plates[f] = p;
            p.Up();
        }

        /// <summary>A window's round corners; null: square (Mono cannot make a shape as large as a screen).</summary>
        internal static Region Shape(Size s, int corner)
        {
            if (!Windows && (long)s.Width * s.Height > 2000000) return null;
            using (var p = Round(new RectangleF(0, 0, s.Width, s.Height), corner)) return new Region(p);
        }

        /// <summary>A small one, for a picture of it (View Preferences).</summary>
        public static void Sketch(Graphics g, Rectangle p, int head, int rim, int corner)
        {
            var look = Colours() ?? new Look();
            var state = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 6; i > 0; i--) using (var b = new SolidBrush(Color.FromArgb(16, 0, 0, 0))) using (var s = Round(new RectangleF(p.X - i, p.Y - i + rim, p.Width + 2 * i, p.Height + 2 * i), corner + i)) g.FillPath(b, s);
            using (var plate = Round(p, corner)) using (var b = new LinearGradientBrush(new Rectangle(p.X, p.Y - 1, p.Width, p.Height + 2), look.Top, look.Foot, 90f)) { g.FillPath(b, plate); using (var pen = new Pen(look.Dark)) g.DrawPath(pen, plate); }
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, p.X + rim, p.Y + head, p.Width - 2 * rim, p.Height - head - rim);
            if (!look.Mark.IsEmpty) using (var b = new SolidBrush(look.Mark)) g.FillRectangle(b, p.X + rim + 4, p.Y + head / 4, 2, head / 2);
            g.Restore(state);
        }

        private static GraphicsPath Round(RectangleF r, float c)
        {
            var p = new GraphicsPath(); float d = Math.Max(1, c * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }

        private sealed class Plate : Form
        {
            private readonly Form _of;
            private readonly bool _pull, _x;
            private readonly List<Shade> _shades = new List<Shade>();
            private Rectangle _drawn, _restore;
            private string _title;
            private int _over = -1, _grab = -1;             // the key under the pointer (0 X, 1 full size); what is being pulled: 0 the whole, 1 right, 2 foot, 3 both
            private Point _at; private Rectangle _was;
            private bool _shown;

            // the shadow's reach around the plate
            private static int Side { get { return Px(34); } }
            private static int Above { get { return Px(20); } }
            private static int Below { get { return Px(48); } }

            public Plate(Form of, bool pull, bool x)
            {
                _of = of; _pull = pull; _x = x;
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; ControlBox = false; StartPosition = FormStartPosition.Manual; Text = ""; Name = "popupPlate";
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                Owner = of.Owner;
                EventHandler moved = (s, e) => Go();
                _of.LocationChanged += moved; _of.SizeChanged += moved; _of.VisibleChanged += moved; _of.TextChanged += moved; _of.Activated += moved;
                FormClosedEventHandler closed = (s, e) => { if (!_of.Modal) Dispose(); };
                _of.FormClosed += closed;
                EventHandler gone = (s, e) => Dispose();
                _of.Disposed += gone;
                Disposed += (s, e) =>
                {
                    _of.LocationChanged -= moved; _of.SizeChanged -= moved; _of.VisibleChanged -= moved; _of.TextChanged -= moved; _of.Activated -= moved; _of.FormClosed -= closed; _of.Disposed -= gone;
                    Plates.Remove(_of);
                    foreach (var h in _shades) h.Dispose();
                };
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= (Windows ? 0x80000 : 0) | 0x80 | 0x08000000; return cp; } }   // LAYERED, TOOLWINDOW, NOACTIVATE

            /// <summary>The plate as it lies around its window.</summary>
            public Rectangle Solid() { var b = _of.Bounds; return new Rectangle(b.X - Rim, b.Y - Head, b.Width + 2 * Rim, b.Height + Head + Rim); }

            /// <summary>Shown, right under its window.</summary>
            public void Up() { Go(); if (!Windows && _shown) { foreach (var h in _shades) h.BringToFront(); BringToFront(); _of.BringToFront(); } }

            private void Go()
            {
                if (IsDisposed || _of.IsDisposed) return;
                bool on = _of.Visible || !_shown && _of.IsHandleCreated;
                var at = Solid();
                if (Windows) { OnWindows(at, on); return; }
                if (!on) { Hide(); foreach (var h in _shades) h.Hide(); return; }
                if (Bounds != at)
                {
                    bool size = Size != at.Size;
                    Bounds = at;
                    if (size) { var old = Region; Region = Shape(at.Size, Corner); if (old != null) old.Dispose(); }
                }
                if (ShadowInPictures && _shades.Count == 0) for (int i = 0; i < 9; i++) _shades.Add(new Shade { Owner = _of.Owner });
                for (int i = 0; i < _shades.Count; i++) { _shades[i].Lie(Rectangle.Inflate(at, Px(30) - i * Px(4), Px(30) - i * Px(4)), Px(14), Corner + Px(30) - i * Px(4)); if (!_shades[i].Visible) _shades[i].Show(); }
                if (!Visible) { Show(); _shown = true; }
                Invalidate();
            }

            // ---- drawn --------------------------------------------------------------------------------------------------------------------------------------

            private Rectangle Key(int i, Rectangle p) { int k = Px(34); return new Rectangle(p.Right - Rim - (i + 1) * (k + Px(6)), p.Y + (Head - k) / 2 + 1, k, k); }
            private bool HasKey(int i) { return i == 0 ? _x : _pull && _of.MaximizeBox; }

            private void Draw(Graphics g, Rectangle p)
            {
                var look = Colours() ?? new Look();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (var plate = Round(new RectangleF(p.X, p.Y, p.Width - 1, p.Height - 1), Corner))
                {
                    using (var b = new SolidBrush(look.Rim)) g.FillPath(b, plate);
                    var state = g.Save();
                    g.SetClip(new Rectangle(p.X, p.Y, p.Width, Head));
                    using (var b = new LinearGradientBrush(new Rectangle(p.X, p.Y - 1, p.Width, Head + 2), look.Top, look.Foot, 90f)) g.FillPath(b, plate);
                    g.Restore(state);
                    // the light falls from above: bright along the upper edge, dark along the lower one
                    using (var inner = Round(new RectangleF(p.X + 1.5f, p.Y + 1.5f, p.Width - 4, p.Height - 4), Corner - 1.5f))
                    using (var b = new LinearGradientBrush(new Rectangle(p.X, p.Y, p.Width, p.Height), look.Light, Color.FromArgb(150, look.Dark), 90f)) using (var pen = new Pen(b, 2f)) g.DrawPath(pen, inner);
                    using (var pen = new Pen(Color.FromArgb(170, look.Dark.R / 2, look.Dark.G / 2, look.Dark.B / 2), 1f)) g.DrawPath(pen, plate);
                }
                // the window lies a little deeper in it
                var w = new Rectangle(p.X + Rim, p.Y + Head, p.Width - 2 * Rim, p.Height - Head - Rim);
                using (var dark = new Pen(Color.FromArgb(200, look.Dark))) { g.DrawLine(dark, w.X - 1, w.Y - 1, w.Right, w.Y - 1); g.DrawLine(dark, w.X - 1, w.Y - 1, w.X - 1, w.Bottom); }
                using (var light = new Pen(look.Light)) { g.DrawLine(light, w.X - 1, w.Bottom, w.Right, w.Bottom); g.DrawLine(light, w.Right, w.Y - 1, w.Right, w.Bottom); }

                int x = p.X + Rim + Px(10);
                if (!look.Mark.IsEmpty)
                {
                    using (var b = new SolidBrush(look.Mark)) using (var m = Round(new RectangleF(x, p.Y + Head / 2f - Px(10), Px(4), Px(21)), Px(2))) g.FillPath(b, m);
                    x += Px(13);
                }
                int keys = (HasKey(0) ? 1 : 0) + (HasKey(1) ? 1 : 0), end = p.Right - Rim - keys * Px(40) - Px(8);
                _title = _of.Text ?? "";
                using (var f = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }) using (var b = new SolidBrush(look.Ink))
                    g.DrawString(_title, look.Title ?? SystemFonts.CaptionFont, b, new RectangleF(x, p.Y + 1, Math.Max(10, end - x), Head), f);
                for (int i = 0; i < 2; i++)
                {
                    if (!HasKey(i)) continue;
                    var k = Key(i, p);
                    using (var path = Round(new RectangleF(k.X, k.Y, k.Width - 1, k.Height - 1), Px(6)))
                    {
                        bool over = _over == i;
                        using (var b = new LinearGradientBrush(new Rectangle(k.X, k.Y - 1, k.Width, k.Height + 2), over && i == 0 ? Color.FromArgb(232, 92, 84) : over ? look.Light : look.Top, over && i == 0 ? Color.FromArgb(196, 43, 36) : over ? look.Top : look.Foot, 90f)) g.FillPath(b, path);
                        using (var pen = new Pen(Color.FromArgb(over ? 230 : 150, over && i == 0 ? Color.FromArgb(150, 30, 26) : look.Dark))) g.DrawPath(pen, path);
                    }
                    var c = new PointF(k.X + (k.Width - 1) / 2f, k.Y + (k.Height - 1) / 2f); float a = Px(5) + 0.5f;
                    using (var pen = new Pen(over0(i) ? Color.White : look.Ink, Px(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        if (i == 0) { g.DrawLine(pen, c.X - a, c.Y - a, c.X + a, c.Y + a); g.DrawLine(pen, c.X - a, c.Y + a, c.X + a, c.Y - a); }
                        else using (var sq = Round(new RectangleF(c.X - a, c.Y - a, 2 * a, 2 * a), Px(2))) { pen.Width = 1.6f; g.DrawPath(pen, sq); }
                }
            }
            private bool over0(int i) { return i == 0 && _over == 0; }

            protected override void OnPaintBackground(PaintEventArgs e) { }
            protected override void OnPaint(PaintEventArgs e) { if (!Windows) Draw(e.Graphics, ClientRectangle); }

            // ---- the pointer --------------------------------------------------------------------------------------------------------------------------------

            /// <summary>Where the plate lies in this window: on Windows the shadow is part of it.</summary>
            private Rectangle Mine() { return Windows ? new Rectangle(Side, Above, _drawn.Width, _drawn.Height) : new Rectangle(0, 0, Width, Height); }
            private int KeyAt(Point q) { var p = Mine(); for (int i = 0; i < 2; i++) if (HasKey(i) && Rectangle.Inflate(Key(i, p), Px(3), Px(5)).Contains(q)) return i; return -1; }

            private int PullAt(Point q)
            {
                var p = Mine();
                if (q.Y < p.Y + Head) return q.Y >= p.Y && q.X >= p.X && q.X < p.Right ? 0 : -1;
                if (!_pull) return -1;
                bool right = q.X >= p.Right - Rim, foot = q.Y >= p.Bottom - Rim;
                if (q.X >= p.Right - Px(24) && foot || q.Y >= p.Bottom - Px(24) && right) return 3;
                return right ? 1 : foot ? 2 : -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_grab >= 0)
                {
                    var now = Cursor.Position; int dx = now.X - _at.X, dy = now.Y - _at.Y;
                    if (_grab == 0)
                    {
                        // the header stays on the screen: it can always be pulled back
                        var area = Screen.FromPoint(now).WorkingArea;
                        _of.Location = new Point(Math.Max(area.Left - _was.Width + Px(120), Math.Min(_was.X + dx, area.Right - Px(120))), Math.Max(area.Top + Head, Math.Min(_was.Y + dy, area.Bottom)));
                    }
                    else _of.Size = new Size(Math.Max(Math.Max(Px(260), _of.MinimumSize.Width), _was.Width + (_grab == 2 ? 0 : dx)), Math.Max(Math.Max(Px(120), _of.MinimumSize.Height), _was.Height + (_grab == 1 ? 0 : dy)));
                    return;
                }
                int k = KeyAt(e.Location), pull = k >= 0 ? -1 : PullAt(e.Location);
                Cursor = k >= 0 ? Cursors.Hand : pull == 1 ? Cursors.SizeWE : pull == 2 ? Cursors.SizeNS : pull == 3 ? Cursors.SizeNWSE : Cursors.Default;
                if (k != _over) { _over = k; Again(); }
            }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_over >= 0) { _over = -1; Again(); } }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || KeyAt(e.Location) >= 0) return;
                _grab = PullAt(e.Location); _at = Cursor.Position; _was = _of.Bounds;
                if (_grab >= 0) { _restore = Rectangle.Empty; Capture = true; }
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (_grab >= 0) { _grab = -1; Capture = false; return; }
                int k = e.Button == MouseButtons.Left ? KeyAt(e.Location) : -1;
                if (k == 0) _of.BeginInvoke((Action)(() => { if (_of.IsDisposed) return; if (_of.Modal) _of.DialogResult = DialogResult.Cancel; _of.Close(); }));
                else if (k == 1) Full();
            }
            protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (HasKey(1) && KeyAt(e.Location) < 0 && PullAt(e.Location) == 0) Full(); }

            /// <summary>As large as the screen, and back.</summary>
            private void Full()
            {
                _grab = -1;
                if (!_restore.IsEmpty) { var r = _restore; _restore = Rectangle.Empty; _of.Bounds = r; return; }
                _restore = _of.Bounds;
                var a = Screen.FromControl(_of).WorkingArea;
                _of.Bounds = new Rectangle(a.X + Rim, a.Y + Head, a.Width - 2 * Rim, a.Height - Head - Rim);
            }

            private void Again() { if (Windows) { _drawn = Rectangle.Empty; Go(); } else Invalidate(); }

            // ---- Windows: one window with its shadow, each point as clear as it is --------------------------------------------------------------------------

            private void OnWindows(Rectangle at, bool on)
            {
                if (!on) { if (IsHandleCreated) SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | 0x4 | 0x10 | 0x80); return; }            // NOSIZE NOMOVE NOZORDER NOACTIVATE HIDEWINDOW
                var all = new Rectangle(at.X - Side, at.Y - Above, at.Width + 2 * Side, at.Height + Above + Below);
                if (_drawn.Size != at.Size || _title != (_of.Text ?? ""))
                {
                    _drawn = at;
                    using (var b = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppPArgb))
                    {
                        Shadow(b, new Rectangle(Side, Above, at.Width, at.Height));
                        using (var g = Graphics.FromImage(b))
                        {
                            Draw(g, new Rectangle(Side, Above, at.Width, at.Height));
                            // where its window lies the plate is a hole: should anything ever lay the plate over it, what is asked can still be read and pressed
                            int in0 = Px(4);
                            g.SmoothingMode = SmoothingMode.None; g.CompositingMode = CompositingMode.SourceCopy;
                            using (var nothing = new SolidBrush(Color.Transparent)) g.FillRectangle(nothing, Side + Rim + in0, Above + Head + in0, at.Width - 2 * (Rim + in0), at.Height - Head - Rim - 2 * in0);
                        }
                        Put(b, all.Location);
                    }
                }
                _shown = true;
                SetWindowPos(Handle, _of.Handle, all.X, all.Y, all.Width, all.Height, 0x10 | 0x200 | 0x40);                                        // NOACTIVATE NOOWNERZORDER SHOWWINDOW, right behind its window
            }

            /// <summary>A soft shadow around <paramref name="p"/>, further down than up (the light comes from above), and a narrow dark one at its edge.</summary>
            private static void Shadow(Bitmap b, Rectangle p)
            {
                var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    var row = new byte[d.Stride];
                    float corner = Corner, wide = Px(34), near = Px(7); int down = Px(14), little = Px(3);
                    var hole = Rectangle.Inflate(p, -(int)corner, -(int)corner);
                    for (int y = 0; y < b.Height; y++)
                    {
                        Array.Clear(row, 0, row.Length);
                        for (int x = 0; x < b.Width; x++)
                        {
                            if (y >= hole.Top && y < hole.Bottom && x >= p.X + 1 && x < p.Right - 1) { x = p.Right - 2; continue; }         // under the plate
                            float far = 1 - Away(x, y, p.X, p.Y + down, p.Right, p.Bottom + down, corner) / wide, close = 1 - Away(x, y, p.X, p.Y + little, p.Right, p.Bottom + little, corner) / near;
                            float a = (far > 0 ? 0.42f * far * far : 0) + (close > 0 ? 0.28f * close * close : 0);
                            row[x * 4 + 3] = (byte)Math.Min(255, a * 255);                                                                   // black: the colours stay 0
                        }
                        Marshal.Copy(row, 0, IntPtr.Add(d.Scan0, y * d.Stride), row.Length);
                    }
                }
                finally { b.UnlockBits(d); }
            }

            /// <summary>How far a point is from a rectangle with round corners (0 in it).</summary>
            private static float Away(float x, float y, float l, float t, float r, float b, float c)
            {
                float dx = Math.Max(Math.Max(l + c - x, x - (r - c)), 0), dy = Math.Max(Math.Max(t + c - y, y - (b - c)), 0);
                return Math.Max(0, (float)Math.Sqrt(dx * dx + dy * dy) - c);
            }

            private void Put(Bitmap b, Point at)
            {
                IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bits = IntPtr.Zero, had = IntPtr.Zero;
                try
                {
                    bits = b.GetHbitmap(Color.FromArgb(0)); had = SelectObject(mem, bits);
                    var size = new SIZE { Cx = b.Width, Cy = b.Height }; var from = new POINT(); var to = new POINT { X = at.X, Y = at.Y };
                    var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
                    UpdateLayeredWindow(Handle, screen, ref to, ref size, mem, ref from, 0, ref blend, 2);
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, screen);
                    if (bits != IntPtr.Zero) { SelectObject(mem, had); DeleteObject(bits); }
                    DeleteDC(mem);
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }               // WM_MOUSEACTIVATE: its window stays the active one
                base.WndProc(ref m);
            }
        }

        /// <summary>Off Windows: one layer of the shadow.</summary>
        private sealed class Shade : Form
        {
            public Shade() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; ControlBox = false; StartPosition = FormStartPosition.Manual; BackColor = Color.Black; Opacity = 0.055; Text = ""; }
            protected override bool ShowWithoutActivation { get { return true; } }
            public void Lie(Rectangle r, int down, int corner)
            {
                r.Offset(0, down);
                if (Bounds == r) return;
                bool size = Size != r.Size;
                Bounds = r;
                if (size) { var old = Region; Region = Shape(r.Size, corner); if (old != null) old.Dispose(); }
            }
        }

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int Cx, Cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref POINT to, ref SIZE size, IntPtr mem, ref POINT from, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    }
}
