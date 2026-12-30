using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Forms;

namespace AutomationCad.Drawing
{
    /// <summary>
    /// One place of the sheet at a time (Forms\Spotlight.cs): the place is sharp in a thin orange frame, the rest of the sheet stands soft
    /// and pale behind it. The colours around stay grey: orange is only the frame, so red wires and warnings keep their meaning.
    /// </summary>
    public partial class CadCanvas
    {
        public static readonly Color SpotColor = Color.FromArgb(217, 119, 87);
        private const int FadeMs = 200;

        private RectangleF spot;                 // on the sheet; empty: no place of the sheet, all of it is soft
        private bool spotOn, spotSetting;
        private Bitmap spotFrame, spotBefore;
        private string spotKey = "";
        private Timer spotFade;
        private int spotFadeFrom;

        public bool SpotOn { get { return spotOn; } }
        /// <summary>The user went on to the drawing (a click, another page): the place is no longer shown alone.</summary>
        public event Action<bool> SpotLeft;

        /// <summary>The place in the window, without the scroll bars.</summary>
        public Rectangle SpotBox
        {
            get { return spot.IsEmpty ? Rectangle.Empty : Rectangle.Round(new RectangleF((spot.X - origin.X) * zoom, (spot.Y - origin.Y) * zoom, spot.Width * zoom, spot.Height * zoom)); }
        }
        public Size SpotView { get { return new Size(ViewW, ViewH); } }

        /// <summary>Shows a place alone, with room for its card at the right and for the strip under it. An empty area: the whole sheet, soft.</summary>
        public void ShowSpot(Project prj, Page pg, RectangleF area, int cardWidth, int stripHeight, Action<Page> turn)
        {
            if (pg == null) return;
            if (ViewW < 60 || ViewH < 60) return;
            Bitmap before = spotOn && spotFrame != null ? spotFrame : Picture();
            if (before == spotFrame) spotFrame = null;
            spotSetting = true;
            try
            {
                if (page != pg && turn != null) turn(pg);
                if (page != pg || project != prj) SetPage(prj, pg);
            }
            finally { spotSetting = false; }
            if (Tool != CadTool.Select) SetTool(CadTool.Select);
            selection.Clear();
            OnSelectionChanged();
            hotLink = null;
            ring = RectangleF.Empty;
            spotOn = true;
            spot = RectangleF.Empty;
            ZoomFit();
            if (!area.IsEmpty)
            {
                RectangleF r = RectangleF.Inflate(area, 9, 9);
                if (r.Width < 64) r.Inflate((64 - r.Width) / 2, 0);
                if (r.Height < 56) r.Inflate(0, (56 - r.Height) / 2);
                float roomW = Math.Max(120, ViewW - cardWidth - 70), roomH = Math.Max(100, ViewH - stripHeight - 40);
                // near enough to read, far enough to see where one is; a large part as large as it goes
                float z = Math.Min(zoom * 1.9f, Math.Min(roomW * 0.8f / r.Width, roomH * 0.86f / r.Height));
                if (z > zoom * 0.6f) zoom = z;
                float w = ViewW / zoom, h = ViewH / zoom;
                float left = project.SheetWidth + 16 / zoom, top = project.SheetHeight + 16 / zoom;
                // the place where it is on the sheet, moved only as far as its card needs
                float ox = r.X + r.Width / 2 - (roomW * 0.5f + 20) / zoom, oy = r.Y + r.Height / 2 - (roomH * 0.5f + 20) / zoom;
                if (w < left) ox = Math.Max(-16 / zoom, Math.Min(ox, left - w + (cardWidth + 40) / zoom));
                if (h < top) oy = Math.Max(-16 / zoom, Math.Min(oy, top - h + stripHeight / zoom));
                origin = new PointF(ox, oy);
                spot = r;
            }
            autoFit = autoWidth = false;
            StartFade(before);
            ViewChanged();
        }

        /// <summary>Another page under the place shown (a correction on several pages is taken back).</summary>
        public void TurnSpot(Project prj, Page pg)
        {
            spotSetting = true;
            try { SetPage(prj, pg); }
            finally { spotSetting = false; }
            spotKey = "";
        }

        public void EndSpot()
        {
            if (!spotOn) return;
            spotOn = false;
            DropSpot();
            Invalidate(true);
        }

        /// <summary>The page was changed: the picture is made again.</summary>
        public void RefreshSpot() { spotKey = ""; Invalidate(true); }

        private void LeaveSpot(bool byClick)
        {
            EndSpot();
            if (SpotLeft != null) SpotLeft(byClick);
        }

        private void DropSpot()
        {
            if (spotFade != null) spotFade.Stop();
            if (spotFrame != null) spotFrame.Dispose();
            if (spotBefore != null) spotBefore.Dispose();
            spotFrame = spotBefore = null;
            spotKey = "";
        }

        private void StartFade(Bitmap before)
        {
            if (spotBefore != null) spotBefore.Dispose();
            spotBefore = before;
            spotKey = "";
            if (SystemInformation.TerminalServerSession) { spotBefore.Dispose(); spotBefore = null; return; }
            if (spotFade == null)
            {
                spotFade = new Timer { Interval = 15 };
                spotFade.Tick += delegate
                {
                    if (unchecked(Environment.TickCount - spotFadeFrom) >= FadeMs)
                    {
                        spotFade.Stop();
                        if (spotBefore != null) { spotBefore.Dispose(); spotBefore = null; }
                    }
                    Invalidate(true);
                };
                Disposed += delegate { spotFade.Dispose(); DropSpot(); };
            }
            spotFade.Stop();
            MakeFrame();                          // before the clock starts: the first step is not skipped
            spotFadeFrom = Environment.TickCount;
            spotFade.Start();
        }

        /// <summary>The drawing as it is on the screen now, without what is written over it.</summary>
        private Bitmap Picture()
        {
            Bitmap b = new Bitmap(ViewW, ViewH, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b)) { g.Clear(Theme.AroundSheet); if (project != null && page != null) DrawAll(g); }
            return b;
        }

        private void MakeFrame()
        {
            string key = zoom + "|" + origin + "|" + spot + "|" + ViewW + "x" + ViewH + "|" + page.Id + "|" + Theme.IsDark;
            if (spotFrame != null && key == spotKey) return;
            if (spotFrame != null) spotFrame.Dispose();
            spotKey = key;
            spotFrame = new Bitmap(ViewW, ViewH, PixelFormat.Format32bppPArgb);
            using (Bitmap sharp = Picture())
            using (Graphics g = Graphics.FromImage(spotFrame))
            {
                g.Clear(Theme.AroundSheet);
                // soft: made small and large again
                const int Step = 5;
                using (Bitmap little = new Bitmap(Math.Max(1, ViewW / Step), Math.Max(1, ViewH / Step), PixelFormat.Format32bppPArgb))
                using (ImageAttributes edge = new ImageAttributes())
                {
                    edge.SetWrapMode(WrapMode.TileFlipXY);
                    using (Graphics s = Graphics.FromImage(little))
                    {
                        s.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        s.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        s.DrawImage(sharp, new Rectangle(0, 0, little.Width, little.Height), 0, 0, ViewW, ViewH, GraphicsUnit.Pixel, edge);
                    }
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(little, new Rectangle(0, 0, ViewW, ViewH), 0, 0, little.Width, little.Height, GraphicsUnit.Pixel, edge);
                }
                using (SolidBrush veil = new SolidBrush(Theme.IsDark ? Color.FromArgb(120, Theme.AroundSheet) : Color.FromArgb(125, 236, 236, 237))) g.FillRectangle(veil, 0, 0, ViewW, ViewH);
                if (spot.IsEmpty) return;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                RectangleF r = SpotBox;
                const float Round = 16;
                for (int i = 5; i > 0; i--) Theme.FillRound(g, Color.FromArgb(Theme.IsDark ? 26 : 9, 0, 0, 0), new RectangleF(r.X - i * 2, r.Y - i * 2 + 5, r.Width + i * 4, r.Height + i * 4), Round + i * 2);
                using (TextureBrush clear = new TextureBrush(sharp))
                using (GraphicsPath path = Theme.RoundRect(r, Round))
                using (Pen line = new Pen(SpotColor, 2f))
                {
                    g.FillPath(clear, path);
                    g.DrawPath(line, path);
                }
            }
        }

        /// <summary>What stands behind the card and the strip over the drawing.</summary>
        internal void PaintSpot(Graphics g)
        {
            if (page == null || project == null) return;
            MakeFrame();
            g.DrawImageUnscaled(spotFrame, 0, 0);
            if (spotBefore == null) return;
            float gone = Math.Max(0, Math.Min(1, unchecked(Environment.TickCount - spotFadeFrom) / (float)FadeMs));
            using (ImageAttributes pale = new ImageAttributes())
            {
                pale.SetColorMatrix(new ColorMatrix { Matrix33 = (1 - gone) * (1 - gone) });
                g.DrawImage(spotBefore, new Rectangle(0, 0, spotBefore.Width, spotBefore.Height), 0, 0, spotBefore.Width, spotBefore.Height, GraphicsUnit.Pixel, pale);
            }
        }
    }
}
