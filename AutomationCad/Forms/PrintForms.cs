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
    /// <summary>How pages are printed: the printer, the paper, the copies. Remembered for the next time.</summary>
    public class PrintSetup
    {
        public string Printer = "";         // "" = Windows' default printer
        public PaperKind Paper = PaperKind.A3;
        public int Copies = 1;
        public bool Mono;                   // black and white
        public bool ActualSize;             // 1:1 (an A3 sheet on A3 paper), else fitted to the paper

        public static PrintSetup Load()
        {
            PrintSetup s = new PrintSetup { Printer = App.Settings.Str("printPrinter"), Mono = App.Settings.Bool("printMono") };
            if (App.Settings.Str("printPaper") == "A4") s.Paper = PaperKind.A4;
            return s;
        }

        public void Remember()
        {
            App.Settings["printPrinter"] = Printer;
            App.Settings["printPaper"] = Paper == PaperKind.A4 ? "A4" : "A3";
            App.Settings["printMono"] = Mono;
            App.SaveSettings();
        }
    }

    /// <summary>Prints the pages of the shown option combination, each page on one landscape sheet, or writes them as a PDF file.</summary>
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
            get { return project.Name + (project.ShowAllOptions || project.ActiveOptions.Count == 0 ? "" : " (" + string.Join(" + ", project.ActiveOptions.OrderBy(x => x)) + ")"); }
        }

        /// <summary>
        /// Prints on the chosen printer at once: the window with the preview has asked everything already, so Windows' own print
        /// window (which differs from one Windows to the next) is not needed. Returns false when it did not work (said why).
        /// </summary>
        public bool Print(IWin32Window owner, PrintSetup setup)
        {
            if (Pages.Count == 0) return false;
            try
            {
                using (PrintDocument doc = new PrintDocument())
                {
                    doc.DocumentName = Name;
                    doc.PrintController = new StandardPrintController();
                    if (setup.Printer != "") doc.PrinterSettings.PrinterName = setup.Printer;
                    if (!doc.PrinterSettings.IsValid)
                    {
                        Ui.Error(owner, string.Format(L.T("The printer \"{0}\" cannot be used. Choose another one, or save the drawing as a PDF file."), doc.PrinterSettings.PrinterName));
                        return false;
                    }
                    int most = Math.Max(1, doc.PrinterSettings.MaximumCopies), runs = setup.Copies <= most ? 1 : setup.Copies;      // a driver that knows no copies prints again
                    doc.PrinterSettings.Copies = (short)(runs == 1 ? Math.Max(1, setup.Copies) : 1);
                    PaperSize paper = PaperOf(doc.PrinterSettings, setup.Paper);
                    if (paper == null)
                    {
                        if (!Ui.Confirm(owner, string.Format(L.T("This printer has no {0} paper. Print on its own paper, made smaller or larger to fit?"), setup.Paper))) return false;
                    }
                    else doc.DefaultPageSettings.PaperSize = paper;
                    doc.DefaultPageSettings.Landscape = project.SheetWidth >= project.SheetHeight;
                    doc.DefaultPageSettings.Color = !setup.Mono;
                    doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                    doc.OriginAtMargins = false;
                    doc.PrintPage += (s, e) => PrintPage(e, setup);
                    for (int i = 0; i < runs; i++) { index = 0; doc.Print(); }
                }
                return true;
            }
            catch (InvalidPrinterException ex) { Ui.Error(owner, L.T("No usable printer was found. The drawing can still be saved as a PDF file.") + "\n\n" + ex.Message); }
            catch (Exception ex) { Ui.Error(owner, L.T("Printing failed:") + "\n" + ex.Message); }
            finally { Renderer.Mono = false; }
            return false;
        }

        public static PaperSize PaperOf(PrinterSettings printer, PaperKind kind)
        {
            foreach (PaperSize p in printer.PaperSizes) if (p.Kind == kind) return p;
            // some drivers name their papers themselves: the size decides
            SizeF mm = kind == PaperKind.A3 ? new SizeF(297, 420) : new SizeF(210, 297);
            foreach (PaperSize p in printer.PaperSizes)
                if (Math.Abs(p.Width * 0.254f - mm.Width) < 3 && Math.Abs(p.Height * 0.254f - mm.Height) < 3) return p;
            return null;
        }

        private void PrintPage(PrintPageEventArgs e, PrintSetup setup)
        {
            Graphics g = e.Graphics;
            g.PageUnit = GraphicsUnit.Millimeter;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pw = e.PageBounds.Width * 0.254f, ph = e.PageBounds.Height * 0.254f;      // 1/100 inch -> mm
            float hx = e.PageSettings.HardMarginX * 0.254f, hy = e.PageSettings.HardMarginY * 0.254f;
            float scale = Scale(project, pw, ph, hx, hy, setup.ActualSize);
            // the printer counts from the corner it can print at, not from the paper's corner
            g.TranslateTransform((pw - project.SheetWidth * scale) / 2 - hx, (ph - project.SheetHeight * scale) / 2 - hy);
            g.ScaleTransform(scale, scale);
            Renderer.Mono = setup.Mono;
            try { Renderer.DrawPage(g, project, Pages[index], null); }
            finally { Renderer.Mono = false; }
            index++;
            e.HasMorePages = index < Pages.Count;
        }

        /// <summary>The sheet as large as the paper; smaller when the printer could not reach the sheet's frame otherwise.</summary>
        public static float Scale(Project p, float paperW, float paperH, float edgeX, float edgeY, bool actual)
        {
            if (actual) return 1f;
            float s = Math.Min(paperW / p.SheetWidth, paperH / p.SheetHeight), frame = Renderer.Margin - 1f;
            return Math.Min(s, Math.Min((paperW - 2 * edgeX) / (p.SheetWidth - 2 * frame), (paperH - 2 * edgeY) / (p.SheetHeight - 2 * frame)));
        }

        /// <summary>Asks for the file and writes the pages as a PDF (by the program itself, no printer is used). Returns the file, "" when not written.</summary>
        public string SavePdf(IWin32Window owner, bool mono, bool open)
        {
            if (Pages.Count == 0) return "";
            string folder = App.Settings.Str("pdfFolder");
            string name = Name + (project.Revision != "" ? " Rev" + project.Revision : "") + (Pages.Count == 1 ? " - " + Pages[0].Id : "") + ".pdf";
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            string file;
            using (SaveFileDialog d = new SaveFileDialog
            {
                Title = L.T("Save as PDF"), Filter = "PDF (*.pdf)|*.pdf", FileName = name, DefaultExt = "pdf", AddExtension = true,
                InitialDirectory = System.IO.Directory.Exists(folder) ? folder : project.Folder
            })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return "";
                file = d.FileName;
            }
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                Renderer.Mono = mono;
                PdfFile.Write(file, project, Pages);
            }
            catch (System.IO.IOException ex)
            {
                Ui.Error(owner, L.T("The PDF could not be written. Is the old one still open in another program?") + "\n\n" + ex.Message);
                return "";
            }
            catch (Exception ex) { Ui.Error(owner, L.T("The PDF could not be written:") + "\n" + ex.Message); return ""; }
            finally { Renderer.Mono = false; Cursor.Current = Cursors.Default; }
            App.Settings["pdfFolder"] = System.IO.Path.GetDirectoryName(file);
            App.SaveSettings();
            if (open)
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true }); }
                catch (Exception) { /* no PDF reader: the file is written all the same */ }
            return file;
        }

        /// <summary>The pages of a typed range: "1-5, 12, 20A"; empty = all. Null when something in it is no page.</summary>
        public static List<Page> Range(List<Page> all, string text)
        {
            text = (text ?? "").Trim();
            if (text == "") return all.ToList();
            HashSet<Page> take = new HashSet<Page>();
            foreach (string part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] ends = part.Split('-').Select(x => x.Trim()).ToArray();
                int a = At(all, ends[0]), b = ends.Length == 1 ? a : ends.Length == 2 ? At(all, ends[1]) : -1;
                if (a < 0 || b < 0) return null;
                for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) take.Add(all[i]);
            }
            return all.Where(take.Contains).ToList();
        }

        private static int At(List<Page> all, string id) { return all.FindIndex(p => string.Equals(Xref.Short(p.Id), Xref.Short(id), StringComparison.OrdinalIgnoreCase)); }
    }

    /// <summary>
    /// Print preview drawn by the program itself (it needs no printer, unlike the Windows preview): the list of the pages
    /// that will be printed on the left, the selected page beside it, the printer and the PDF file on the right.
    /// Wheel = zoom, drag = move, PageUp / PageDown = other page.
    /// </summary>
    public class PrintPreviewForm : Form
    {
        private class View : Control
        {
            public Project Project;
            public Page Page;
            public float Zoom;              // 0 = fit
            public bool Mono;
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
                Renderer.Mono = Mono;
                try { Renderer.DrawPage(g, Project, Page, null); }
                finally { Renderer.Mono = false; }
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
        private readonly PrintSetup setup = PrintSetup.Load();
        private readonly ComboBox printers = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox paper = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly NumericUpDown copies = new NumericUpDown { Minimum = 1, Maximum = 99, Value = 1 };
        private readonly RadioButton allPages = new RadioButton(), thisPage = new RadioButton(), somePages = new RadioButton();
        private readonly TextBox range = new TextBox();
        private readonly CheckBox mono = new CheckBox(), points = new CheckBox(), actual = new CheckBox(), openPdf = new CheckBox();
        private readonly Label result = new Label();
        private Button printButton, pdfButton;

        public PrintPreviewForm(Project project, Page current)
        {
            this.project = project;
            pages = PrintJob.PrintablePages(project);
            Theme.Apply(this);
            Text = L.T("Print and PDF") + " - " + project.Name;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            KeyPreview = true;
            Size = new Size(1360, 860);

            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Window, Renderer = new ModernRenderer(), Padding = new Padding(6, 3, 6, 3) };
            bar.Items.Add(Theme.IconButton("up", L.T("Previous page (Page Up)"), delegate { Step(-1); }, 20));
            bar.Items.Add(Theme.IconButton("down", L.T("Next page (Page Down)"), delegate { Step(1); }, 20));
            bar.Items.Add(position);
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Theme.IconButton("zoom_fit", L.T("Whole page"), delegate { view.Fit(); }, 20));
            bar.Items.Add(new ToolStripLabel(L.T("Wheel: zoom. Drag: move.")) { ForeColor = Theme.SubText });
            string combo = project.Options.Count == 0 ? "" : project.ShowAllOptions ? L.T("All options") : project.ActiveOptions.Count == 0 ? L.T("no option") : string.Join(" + ", project.ActiveOptions.OrderBy(x => x));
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
            view.Mono = setup.Mono;
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, Side(), DockStyle.Right);
            Ui.Add(this, list, DockStyle.Left);
            Ui.Add(this, new Splitter { Width = 5, BackColor = Theme.Window }, DockStyle.Left);
            Ui.Add(this, view, DockStyle.Fill);
            view.BringToFront();

            int start = current != null ? pages.IndexOf(current) : -1;
            if (pages.Count > 0) list.SelectedIndex = Math.Max(0, start);
            Shown += delegate { view.Focus(); FillPrinters(); };
        }

        /// <summary>The right side: which pages, the PDF file, the printer.</summary>
        private Control Side()
        {
            Panel side = new Panel { Width = 310, Padding = new Padding(16, 10, 16, 10), BackColor = Theme.Window, AutoScroll = true };
            int y = 10, w = 278;
            Action<Control, int, int> put = (c, h, gap) => { c.SetBounds(16, y, w, h); side.Controls.Add(c); y += h + gap; };
            Func<string, Label> head = s => new Label { Text = s, Font = Theme.FontBold };
            Func<string, Label> small = s => new Label { Text = s, ForeColor = Theme.SubText, TextAlign = ContentAlignment.BottomLeft };

            put(head(L.T("Pages")), 24, 2);
            allPages.Text = string.Format(L.T("All ({0})"), pages.Count);
            thisPage.Text = L.T("The page shown");
            somePages.Text = L.T("These pages:");
            allPages.Checked = true;
            put(allPages, 26, 0); put(thisPage, 26, 0); put(somePages, 26, 0);
            put(range, 26, 2);
            put(small(L.T("For example: 1-5, 12")), 20, 6);
            range.TextChanged += delegate { if (range.Text != "") somePages.Checked = true; };
            mono.Text = L.T("Black and white");
            mono.Checked = setup.Mono;
            mono.CheckedChanged += delegate { setup.Mono = view.Mono = mono.Checked; view.Invalidate(); };
            put(mono, 26, 0);
            points.Text = L.T("Connection points (small)");
            points.Checked = Renderer.PinMarks;
            points.CheckedChanged += delegate { App.Settings["printPins"] = points.Checked; App.SaveSettings(); view.Invalidate(); };
            put(points, 26, 18);

            put(head(L.T("PDF file")), 24, 2);
            openPdf.Text = L.T("Open it afterwards");
            openPdf.Checked = App.Settings.Bool("pdfOpen", true);
            put(openPdf, 26, 4);
            pdfButton = Ui.IconBtn("export", L.T("Save as PDF..."), delegate { SavePdf(); }, w, true);
            put(pdfButton, 38, 22);

            put(head(L.T("Printer")), 24, 2);
            put(printers, 28, 2);
            put(small(L.T("Paper")), 20, 0);
            paper.Items.AddRange(new object[] { "A3", "A4" });
            paper.SelectedIndex = setup.Paper == PaperKind.A4 ? 1 : 0;
            paper.SelectedIndexChanged += delegate { setup.Paper = paper.SelectedIndex == 1 ? PaperKind.A4 : PaperKind.A3; };
            put(paper, 28, 2);
            put(small(L.T("Copies")), 20, 0);
            put(copies, 28, 6);
            actual.Text = L.T("Actual size (1:1, not fitted to the paper)");
            put(actual, 26, 4);
            printButton = Ui.IconBtn("print", L.T("Print"), delegate { PrintNow(); }, w);
            put(printButton, 38, 14);
            result.ForeColor = Theme.SubText;
            put(result, 80, 0);
            return side;
        }

        private void FillPrinters()
        {
            string def = "";
            try
            {
                foreach (string p in PrinterSettings.InstalledPrinters) printers.Items.Add(p);
                def = new PrinterSettings().PrinterName;
            }
            catch (Exception) { /* the print service does not run: the PDF file does not need it */ }
            printButton.Enabled = printers.Enabled = printers.Items.Count > 0;
            if (printers.Items.Count == 0) { printers.Items.Add(L.T("(no printer)")); printers.SelectedIndex = 0; return; }
            int i = printers.Items.IndexOf(setup.Printer);
            if (i < 0) i = printers.Items.IndexOf(def);
            printers.SelectedIndex = Math.Max(0, i);
        }

        /// <summary>The pages chosen on the right; null when the typed ones are not pages (it is said).</summary>
        private List<Page> Chosen()
        {
            if (thisPage.Checked) return view.Page == null ? null : new List<Page> { view.Page };
            if (!somePages.Checked) return pages;
            List<Page> some = range.Text.Trim() == "" ? null : PrintJob.Range(pages, range.Text);
            if (some == null) { Ui.Error(this, L.T("Type the pages as they are numbered on the sheets, for example 1-5, 12.")); range.Focus(); }
            return some;
        }

        private void SavePdf()
        {
            List<Page> chosen = Chosen();
            if (chosen == null) return;
            App.Settings["pdfOpen"] = openPdf.Checked;
            string file = new PrintJob(project, chosen).SavePdf(this, mono.Checked, openPdf.Checked);
            if (file != "") result.Text = string.Format(L.T("{0} pages written:"), chosen.Count) + "\n" + file;
        }

        private void PrintNow()
        {
            List<Page> chosen = Chosen();
            if (chosen == null) return;
            setup.Printer = Convert.ToString(printers.SelectedItem);
            setup.Copies = (int)copies.Value;
            setup.ActualSize = actual.Checked;
            setup.Remember();
            Cursor = Cursors.WaitCursor;
            bool ok;
            try { ok = new PrintJob(project, chosen).Print(this, setup); }
            finally { Cursor = Cursors.Default; }
            if (ok) result.Text = string.Format(L.T("{0} pages sent to {1}."), chosen.Count, setup.Printer);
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
            if (range.Focused && (e.KeyCode == Keys.Home || e.KeyCode == Keys.End)) return;
            if (e.KeyCode == Keys.PageDown) { Step(1); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Step(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { if (pages.Count > 0) list.SelectedIndex = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { if (pages.Count > 0) list.SelectedIndex = pages.Count - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) Close();
            else if (e.Control && e.KeyCode == Keys.S) { SavePdf(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.P) { PrintNow(); e.Handled = true; }
        }
    }
}
