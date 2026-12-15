using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    /// <summary>Prints the pages of the shown option combination, each page fitted on one landscape sheet.</summary>
    public class PrintJob
    {
        private readonly Project project;
        public readonly List<Page> Pages;
        private int index;

        public PrintJob(Project project, IEnumerable<Page> pages)
        {
            this.project = project;
            Pages = pages.ToList();
        }

        public static List<Page> PrintablePages(Project p) { return p.Pages.Where(pg => p.PageActive(pg)).ToList(); }

        private string Name
        {
            get { return project.Name + (project.ActiveOptions.Count == 0 ? "" : " [" + string.Join("+", project.ActiveOptions.OrderBy(x => x)) + "]"); }
        }

        /// <summary>Shows the printer dialog and prints. Returns false when the user cancelled.</summary>
        public bool Print(IWin32Window owner)
        {
            if (Pages.Count == 0) return false;
            using (PrintDocument doc = new PrintDocument())
            {
                doc.DocumentName = Name;
                doc.DefaultPageSettings.Landscape = true;
                doc.BeginPrint += delegate { index = 0; };
                doc.PrintPage += PrintPage;
                try
                {
                    using (PrintDialog d = new PrintDialog { Document = doc, UseEXDialog = true, AllowSomePages = false })
                    {
                        if (d.ShowDialog(owner) != DialogResult.OK) return false;
                        doc.Print();
                        return true;
                    }
                }
                catch (InvalidPrinterException ex)
                {
                    Ui.Error(owner, L.T("No usable printer was found. Install a printer or choose another one (\"Microsoft Print to PDF\" writes a PDF file).") + "\n\n" + ex.Message);
                }
                catch (Exception ex) { Ui.Error(owner, L.T("Printing failed:") + "\n" + ex.Message); }
                return false;
            }
        }

        private void PrintPage(object sender, PrintPageEventArgs e)
        {
            Graphics g = e.Graphics;
            g.PageUnit = GraphicsUnit.Millimeter;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pw = e.PageBounds.Width * 0.254f, ph = e.PageBounds.Height * 0.254f;      // 1/100 inch -> mm
            float scale = Math.Min(pw / project.SheetWidth, ph / project.SheetHeight) * 0.96f;
            g.TranslateTransform((pw - project.SheetWidth * scale) / 2, (ph - project.SheetHeight * scale) / 2);
            g.ScaleTransform(scale, scale);
            Renderer.DrawPage(g, project, Pages[index], null);
            index++;
            e.HasMorePages = index < Pages.Count;
        }
    }

    /// <summary>
    /// Print preview drawn by the program itself (it needs no printer, unlike the Windows preview): the list of the pages
    /// that will be printed on the left, the selected page on the right. Wheel = zoom, drag = move, PageUp / PageDown = other page.
    /// </summary>
    public class PrintPreviewForm : Form
    {
        private class View : Control
        {
            public Project Project;
            public Page Page;
            public float Zoom;              // 0 = fit
            public PointF Offset;           // of the sheet centre from the view centre, in pixels
            private Point dragFrom;
            private bool dragging;

            public View()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                BackColor = Color.FromArgb(226, 228, 233);
            }

            public float FitZoom
            {
                get { return Project == null ? 1 : Math.Max(0.05f, Math.Min((Width - 40f) / Project.SheetWidth, (Height - 40f) / Project.SheetHeight)); }
            }

            public float DrawScale { get { return Zoom > 0 ? Zoom : FitZoom; } }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(BackColor);
                if (Project == null || Page == null) return;
                float s = DrawScale, w = Project.SheetWidth * s, h = Project.SheetHeight * s;
                float x = (Width - w) / 2 + Offset.X, y = (Height - h) / 2 + Offset.Y;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillRectangle(shadow, x + 4, y + 4, w, h);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.TranslateTransform(x, y);
                g.ScaleTransform(s, s);
                Renderer.DrawPage(g, Project, Page, null);
                g.ResetTransform();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                float old = DrawScale, now = Math.Max(0.2f, Math.Min(30f, old * (e.Delta > 0 ? 1.2f : 1 / 1.2f)));
                // keep the point under the mouse where it is
                float cx = e.X - Width / 2f - Offset.X, cy = e.Y - Height / 2f - Offset.Y;
                Offset = new PointF(Offset.X - cx * (now / old - 1), Offset.Y - cy * (now / old - 1));
                Zoom = now;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e) { Focus(); dragging = true; dragFrom = e.Location; Cursor = Cursors.SizeAll; }
            protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Cursor = Cursors.Default; }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (!dragging) return;
                Offset = new PointF(Offset.X + e.X - dragFrom.X, Offset.Y + e.Y - dragFrom.Y);
                dragFrom = e.Location;
                Invalidate();
            }

            public void Fit() { Zoom = 0; Offset = PointF.Empty; Invalidate(); }
        }

        private readonly Project project;
        private readonly List<Page> pages;
        private readonly ListBox list = new ListBox();
        private readonly View view = new View();
        private readonly ToolStripLabel position = new ToolStripLabel();

        public PrintPreviewForm(Project project, Page current)
        {
            this.project = project;
            pages = PrintJob.PrintablePages(project);
            Theme.Apply(this);
            Text = L.T("Print Preview") + " - " + project.Name;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            KeyPreview = true;
            Size = new Size(1180, 800);

            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Window, Renderer = new ModernRenderer(), Padding = new Padding(6, 3, 6, 3) };
            bar.Items.Add(new ToolStripButton(L.T("Print..."), Icons.Get("print", 20), delegate { new PrintJob(project, pages).Print(this); }) { ToolTipText = L.T("Print all listed pages") });
            bar.Items.Add(new ToolStripButton(L.T("Print this page"), Icons.Get("print", 20), delegate { if (view.Page != null) new PrintJob(project, new[] { view.Page }).Print(this); }));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Theme.IconButton("up", L.T("Previous page (Page Up)"), delegate { Step(-1); }, 20));
            bar.Items.Add(Theme.IconButton("down", L.T("Next page (Page Down)"), delegate { Step(1); }, 20));
            bar.Items.Add(position);
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Theme.IconButton("zoom_fit", L.T("Whole page"), delegate { view.Fit(); }, 20));
            bar.Items.Add(new ToolStripLabel(L.T("Wheel: zoom. Drag: move.")) { ForeColor = Theme.SubText });
            string combo = project.Options.Count == 0 ? "" : project.ActiveOptions.Count == 0 ? L.T("no option") : string.Join(" + ", project.ActiveOptions.OrderBy(x => x));
            if (combo != "") bar.Items.Add(new ToolStripLabel(L.T("Options") + ": " + combo) { Alignment = ToolStripItemAlignment.Right, ForeColor = Theme.Accent });

            list.BorderStyle = BorderStyle.None;
            list.IntegralHeight = false;
            list.Width = 250;
            list.BackColor = Theme.Window;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 28;
            list.DrawItem += DrawItem;
            foreach (Page p in pages) list.Items.Add(p);
            list.SelectedIndexChanged += delegate { Show(list.SelectedItem as Page); };

            view.Project = project;
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, list, DockStyle.Left);
            Ui.Add(this, new Splitter { Width = 5, BackColor = Theme.Window }, DockStyle.Left);
            Ui.Add(this, view, DockStyle.Fill);
            view.BringToFront();

            int start = current != null ? pages.IndexOf(current) : -1;
            if (pages.Count > 0) list.SelectedIndex = Math.Max(0, start);
            Shown += delegate { view.Focus(); };
        }

        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Page p = (Page)list.Items[e.Index];
            using (SolidBrush back = new SolidBrush(Theme.Window)) e.Graphics.FillRectangle(back, e.Bounds);
            if ((e.State & DrawItemState.Selected) != 0)
                Theme.FillRound(e.Graphics, Theme.AccentSoft, new RectangleF(e.Bounds.X + 3, e.Bounds.Y + 1, e.Bounds.Width - 6, e.Bounds.Height - 2), 6);
            int idW = Math.Max(40, TextRenderer.MeasureText(p.Id, Theme.FontBold).Width + 6);
            TextRenderer.DrawText(e.Graphics, p.Id, Theme.FontBold, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, idW, e.Bounds.Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, p.Title.Get(App.Lang), Theme.Font, new Rectangle(e.Bounds.X + 10 + idW, e.Bounds.Y, e.Bounds.Width - idW - 14, e.Bounds.Height), Theme.SubText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void Show(Page p)
        {
            view.Page = p;
            view.Fit();
            position.Text = p == null ? "" : string.Format(L.T("Page {0} of {1}"), pages.IndexOf(p) + 1, pages.Count);
        }

        private void Step(int d)
        {
            if (pages.Count == 0) return;
            list.SelectedIndex = Math.Max(0, Math.Min(pages.Count - 1, list.SelectedIndex + d));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.PageDown) { Step(1); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Step(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { if (pages.Count > 0) list.SelectedIndex = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { if (pages.Count > 0) list.SelectedIndex = pages.Count - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) Close();
            else if (e.Control && e.KeyCode == Keys.P) { new PrintJob(project, pages).Print(this); e.Handled = true; }
        }
    }
}
