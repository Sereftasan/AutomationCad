using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    /// <summary>Old versions of the project: save a named version, compare any two versions, restore.</summary>
    public class HistoryForm : Form
    {
        private readonly Project project;
        private readonly SmartGrid table = new SmartGrid();
        private List<VersionInfo> versions = new List<VersionInfo>();

        /// <summary>Saves the project before a version is stored or restored; false = cancelled.</summary>
        public Func<bool> SaveProject;
        /// <summary>Reloads the project from the disk after a restore.</summary>
        public Action Reload;
        /// <summary>Copies a page of an old version into the open project.</summary>
        public Action<Page, Page> RestorePage;
        /// <summary>Opens a folder as another project in the project list.</summary>
        public Action<string> OpenCopy;

        public HistoryForm(Project project)
        {
            this.project = project;
            Theme.Apply(this);
            Text = L.T("Version History") + " - " + project.Name;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(900, 560);

            DataGridView g = table.Grid;
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = true;
            table.AddColumn("date", L.T("Date"), 22);
            table.AddColumn("comment", L.T("Comment"), 50);
            table.AddColumn("pages", L.T("Pages"), 8);
            table.AddColumn("kind", L.T("Kind"), 14);
            table.LayoutKey = "versions";
            g.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) CompareWithCurrent(); };

            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Window, Renderer = new ModernRenderer(), Padding = new Padding(6, 4, 6, 4) };
            bar.Items.Add(new ToolStripButton(L.T("Save a named version..."), Icons.Get("save", 16), delegate { SaveNamed(); }));
            bar.Items.Add(new ToolStripButton(L.T("Rename..."), Icons.Get("edit", 16), delegate { Rename(); }));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(new ToolStripButton(L.T("Compare with the current drawing"), Icons.Get("compare", 16), delegate { CompareWithCurrent(); }));
            bar.Items.Add(new ToolStripButton(L.T("Compare the two selected versions"), Icons.Get("compare", 16), delegate { CompareTwo(); }));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(new ToolStripButton(L.T("Restore this version..."), Icons.Get("undo", 16), delegate { Restore(); }));
            bar.Items.Add(new ToolStripButton(L.T("Open as a separate project"), Icons.Get("open", 16), delegate { OpenAsCopy(); })
            { ToolTipText = L.T("Writes the version into a new folder and opens it next to the current project (the current project is not changed)") });

            Label hint = new Label
            {
                Text = L.T("Every save stores a version. Double-click a version to see what changed since then. Select two versions (Ctrl+click) to compare them."),
                AutoSize = true, Margin = new Padding(12, 9, 3, 3), ForeColor = Theme.SubText
            };
            Button close = Ui.Btn(L.T("Close"), delegate { Close(); }, 100);
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, Ui.Row(DockStyle.Bottom, close, hint), DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            Fill();
        }

        private void Fill()
        {
            versions = History.List(project);
            DataGridView g = table.Grid;
            g.Rows.Clear();
            foreach (VersionInfo v in versions)
            {
                int r = g.Rows.Add(v.Date.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture), v.Comment, v.Pages, v.Auto ? L.T("automatic") : L.T("named"));
                g.Rows[r].Tag = v;
                if (!v.Auto) g.Rows[r].DefaultCellStyle.Font = Theme.FontBold;
            }
            table.ApplyFilter();
        }

        private List<VersionInfo> Selected()
        {
            return table.Grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag as VersionInfo).Where(v => v != null).ToList();
        }

        private void SaveNamed()
        {
            if (SaveProject != null && !SaveProject()) return;
            string comment = InputBox.Show(this, L.T("Save a named version"), L.T("Name of the version (e.g. 'Rev 1 sent to the customer'):"), "");
            if (string.IsNullOrWhiteSpace(comment)) return;
            try
            {
                History.Save(project, comment.Trim(), false);
                Fill();
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void Rename()
        {
            List<VersionInfo> sel = Selected();
            if (sel.Count != 1) return;
            string comment = InputBox.Show(this, L.T("Rename..."), L.T("Name of the version (empty = automatic):"), sel[0].Comment);
            if (comment == null) return;
            try { History.SetComment(sel[0], comment.Trim()); Fill(); }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void CompareWithCurrent()
        {
            List<VersionInfo> sel = Selected();
            if (sel.Count == 0) { Ui.Info(this, L.T("Select a version first.")); return; }
            VersionInfo v = sel.Last();
            Project old;
            try { old = History.Load(v); }
            catch (Exception ex) { Ui.Error(this, ex.Message); return; }
            using (CompareForm f = new CompareForm(old, project, v.Label, L.T("Current drawing"), true))
            {
                f.RestorePage = RestorePage;
                f.ShowDialog(this);
            }
        }

        private void CompareTwo()
        {
            List<VersionInfo> sel = Selected();
            if (sel.Count != 2) { Ui.Info(this, L.T("Select two versions (Ctrl+click).")); return; }
            VersionInfo newer = sel.OrderByDescending(v => v.Date).First(), older = sel.OrderBy(v => v.Date).First();
            try
            {
                Project a = History.Load(older), b = History.Load(newer);
                using (CompareForm f = new CompareForm(a, b, older.Label, newer.Label, false)) f.ShowDialog(this);
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void OpenAsCopy()
        {
            List<VersionInfo> sel = Selected();
            if (sel.Count != 1) { Ui.Info(this, L.T("Select one version.")); return; }
            try
            {
                string folder = History.ExportCopy(project, sel[0]);
                if (OpenCopy != null) OpenCopy(folder);
                Close();
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void Restore()
        {
            List<VersionInfo> sel = Selected();
            if (sel.Count != 1) { Ui.Info(this, L.T("Select one version.")); return; }
            if (!Ui.Confirm(this, string.Format(L.T("Restore the version of {0}? The current drawing is stored as a version first, so you can go back."), sel[0].Label))) return;
            if (SaveProject != null && !SaveProject()) return;
            try
            {
                History.Restore(project, sel[0]);
                if (Reload != null) Reload();
                Close();
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }
    }

    /// <summary>
    /// What changed between two versions: the changed pages, the changes on each page, and the page drawn with the
    /// changes in colour (green = added, red = removed, orange = changed, grey = unchanged).
    /// </summary>
    public class CompareForm : Form
    {
        private readonly Project oldP, newP;
        private readonly ProjectChanges changes;
        private readonly ListBox pages = new ListBox();
        private readonly SmartGrid list = new SmartGrid();
        private readonly DiffView view = new DiffView();
        private readonly ComboBox mode = new ComboBox();
        private readonly Button restoreButton;
        private readonly bool newIsLive;

        public Action<Page, Page> RestorePage;

        public CompareForm(Project oldP, Project newP, string oldName, string newName, bool newIsLive)
        {
            this.oldP = oldP;
            this.newP = newP;
            this.newIsLive = newIsLive;
            Theme.Apply(this);
            Text = L.T("Compare") + ":  " + oldName + "   →   " + newName;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(1280, 800);
            WindowState = FormWindowState.Maximized;
            changes = Compare.Projects(oldP, newP);

            // ----- left: changed pages
            pages.DrawMode = DrawMode.OwnerDrawFixed;
            pages.ItemHeight = 44;
            pages.BorderStyle = BorderStyle.None;
            pages.IntegralHeight = false;
            pages.DrawItem += DrawPageItem;
            pages.SelectedIndexChanged += delegate { ShowPage(); };
            Panel left = new Panel { Width = 300, BackColor = Theme.Surface };
            Label leftTitle = new Label { Text = L.T("Changed pages"), Dock = DockStyle.Top, Height = 28, Font = Theme.FontBold, Padding = new Padding(8, 6, 0, 0), BackColor = Theme.Window };
            TextBox projectChanges = new TextBox
            {
                Multiline = true, ReadOnly = true, Dock = DockStyle.Bottom, Height = 110, BorderStyle = BorderStyle.None, BackColor = Theme.Window, ScrollBars = ScrollBars.Vertical,
                Text = changes.Project.Count == 0 ? L.T("Project data: no changes.") : L.T("Project data:") + "\r\n" + string.Join("\r\n", changes.Project)
            };
            Ui.Add(left, leftTitle, DockStyle.Top);
            Ui.Add(left, projectChanges, DockStyle.Bottom);
            Ui.Add(left, pages, DockStyle.Fill);
            foreach (PageChange pc in changes.Pages) pages.Items.Add(pc);

            // ----- bottom: changes on the page
            DataGridView g = list.Grid;
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            list.AddColumn("kind", L.T("Change"), 10);
            list.AddColumn("what", L.T("Part"), 30);
            list.AddColumn("details", L.T("Details"), 60);
            list.LayoutKey = "changes";
            g.SelectionChanged += delegate
            {
                view.Selected = g.CurrentRow != null ? g.CurrentRow.Tag as EntityChange : null;
                view.Invalidate();
            };
            Panel bottom = new Panel { Height = 220 };
            Ui.Add(bottom, list, DockStyle.Fill);

            // ----- top bar
            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Window, Renderer = new ModernRenderer(), Padding = new Padding(6, 4, 6, 4) };
            mode.DropDownStyle = ComboBoxStyle.DropDownList;
            mode.Items.AddRange(new object[] { L.T("Changes in colour"), L.T("Old version"), L.T("New version") });
            mode.SelectedIndex = 0;
            mode.SelectedIndexChanged += delegate { view.Mode = mode.SelectedIndex; view.Invalidate(); };
            bar.Items.Add(new ToolStripLabel(L.T("Show:")));
            bar.Items.Add(new ToolStripControlHost(mode) { AutoSize = false, Width = 180 });
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(new ToolStripLabel("■ " + L.T("added")) { ForeColor = DiffView.AddedColor, Font = Theme.FontBold });
            bar.Items.Add(new ToolStripLabel("■ " + L.T("removed")) { ForeColor = DiffView.RemovedColor, Font = Theme.FontBold });
            bar.Items.Add(new ToolStripLabel("■ " + L.T("changed")) { ForeColor = DiffView.ChangedColor, Font = Theme.FontBold });
            bar.Items.Add(new ToolStripLabel("■ " + L.T("unchanged")) { ForeColor = DiffView.SameColor, Font = Theme.FontBold });

            restoreButton = Ui.Btn(L.T("Take this page from the old version"), delegate { RestoreSelectedPage(); }, 0);
            restoreButton.AutoSize = true;
            restoreButton.Padding = new Padding(8, 0, 8, 0);
            restoreButton.Visible = newIsLive;
            Button close = Ui.Btn(L.T("Close"), delegate { Close(); }, 100);
            Label empty = new Label { AutoSize = true, Margin = new Padding(12, 9, 3, 3), ForeColor = Theme.SubText, Text = changes.Empty ? L.T("No differences.") : "" };

            Splitter s1 = new Splitter { Dock = DockStyle.Left, Width = 5, BackColor = Theme.Window };
            Splitter s2 = new Splitter { Dock = DockStyle.Bottom, Height = 5, BackColor = Theme.Window };
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, Ui.Row(DockStyle.Bottom, close, restoreButton, empty), DockStyle.Bottom);
            Ui.Add(this, left, DockStyle.Left);
            Ui.Add(this, s1, DockStyle.Left);
            Ui.Add(this, bottom, DockStyle.Bottom);
            Ui.Add(this, s2, DockStyle.Bottom);
            Ui.Add(this, view, DockStyle.Fill);
            Load += delegate { if (pages.Items.Count > 0) pages.SelectedIndex = 0; };
        }

        private void DrawPageItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            PageChange pc = (PageChange)pages.Items[e.Index];
            Graphics g = e.Graphics;
            Rectangle r = e.Bounds;
            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, r);
            if ((e.State & DrawItemState.Selected) != 0) Theme.FillRound(g, Theme.AccentSoft, new RectangleF(r.X + 3, r.Y + 2, r.Width - 6, r.Height - 4), 7);
            Color c = pc.Kind == ChangeKind.Added ? DiffView.AddedColor : pc.Kind == ChangeKind.Removed ? DiffView.RemovedColor : DiffView.ChangedColor;
            string kind = pc.Kind == ChangeKind.Added ? L.T("new page") : pc.Kind == ChangeKind.Removed ? L.T("removed page") : "";
            TextRenderer.DrawText(g, pc.Id + "  " + pc.Title, Theme.FontBold, new Rectangle(r.X + 12, r.Y + 4, r.Width - 16, 18), Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            int added = pc.Changes.Count(x => x.Kind == ChangeKind.Added), removed = pc.Changes.Count(x => x.Kind == ChangeKind.Removed), mod = pc.Changes.Count(x => x.Kind == ChangeKind.Modified);
            string counts = kind != "" ? kind : string.Format("+{0}  -{1}  ~{2}", added, removed, mod) + (pc.HeaderChanges.Count > 0 ? "   " + string.Join(", ", pc.HeaderChanges) : "");
            TextRenderer.DrawText(g, counts, Theme.FontSmall, new Rectangle(r.X + 12, r.Y + 22, r.Width - 16, 18), c, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        private void ShowPage()
        {
            PageChange pc = pages.SelectedItem as PageChange;
            view.Change = pc;
            view.OldProject = oldP;
            view.NewProject = newP;
            view.Selected = null;
            view.Fit();
            DataGridView g = list.Grid;
            g.Rows.Clear();
            if (pc != null)
            {
                foreach (string h in pc.HeaderChanges) g.Rows.Add(L.T("page"), L.T("Page data"), h);
                foreach (EntityChange c in pc.Changes)
                {
                    string k = c.Kind == ChangeKind.Added ? L.T("added") : c.Kind == ChangeKind.Removed ? L.T("removed") : L.T("changed");
                    int r = g.Rows.Add(k, c.What, c.Details);
                    g.Rows[r].Tag = c;
                    g.Rows[r].Cells[0].Style.ForeColor = c.Kind == ChangeKind.Added ? DiffView.AddedColor : c.Kind == ChangeKind.Removed ? DiffView.RemovedColor : DiffView.ChangedColor;
                }
            }
            list.ApplyFilter();
            restoreButton.Enabled = pc != null && pc.Old != null;
            view.Invalidate();
        }

        private void RestoreSelectedPage()
        {
            PageChange pc = pages.SelectedItem as PageChange;
            if (pc == null || pc.Old == null || RestorePage == null) return;
            if (!Ui.Confirm(this, string.Format(L.T("Replace page {0} of the drawing with the page of the old version?"), pc.Old.Id))) return;
            RestorePage(pc.Old, pc.New);
            Close();
        }
    }

    /// <summary>A page with the changes of a comparison drawn in colour. Wheel = zoom, drag = move.</summary>
    public class DiffView : Control
    {
        public static readonly Color AddedColor = Color.FromArgb(16, 150, 60);
        public static readonly Color RemovedColor = Color.FromArgb(215, 40, 40);
        public static readonly Color ChangedColor = Color.FromArgb(235, 130, 0);
        public static readonly Color SameColor = Color.FromArgb(175, 175, 185);

        public PageChange Change;
        public Project OldProject, NewProject;
        public EntityChange Selected;
        public int Mode;                    // 0 = colours, 1 = old, 2 = new
        private float zoom = 2;
        private PointF origin;
        private Point dragFrom;
        private bool dragging;

        public DiffView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(232, 232, 237);
        }

        private Project SheetProject { get { return Change != null && Change.New == null ? OldProject : NewProject; } }

        public void Fit()
        {
            Project p = SheetProject;
            if (p == null || Width < 20 || Height < 20) return;
            zoom = Math.Min((Width - 20) / p.SheetWidth, (Height - 20) / p.SheetHeight);
            origin = new PointF(-(Width / zoom - p.SheetWidth) / 2, -(Height / zoom - p.SheetHeight) / 2);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); Invalidate(); }

        private static Entity Colored(Entity e, Color c)
        {
            Entity x = e.Clone();
            x.Color = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
            return x;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (Change == null) return;
            Project p = SheetProject;
            Page sheetPage = Change.New ?? Change.Old;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(zoom, zoom);
            g.TranslateTransform(-origin.X, -origin.Y);
            Renderer.DrawSheet(g, p, sheetPage);

            if (Mode == 1 || Mode == 2)
            {
                Page pg = Mode == 1 ? Change.Old : Change.New;
                if (pg != null)
                    foreach (Entity ent in pg.Entities)
                        Renderer.DrawEntity(g, ent, false, ent is WireEntity ? Renderer.WireWidth : Renderer.LineWidth, Color.Black);
                return;
            }

            if (Change.Kind != ChangeKind.Modified)
            {
                // a whole page was added or removed
                Color c = Change.Kind == ChangeKind.Added ? AddedColor : RemovedColor;
                foreach (Entity ent in sheetPage.Entities)
                    Renderer.DrawEntity(g, Colored(ent, c), false, ent is WireEntity ? Renderer.WireWidth : Renderer.LineWidth, c);
            }
            else
            {
                HashSet<Entity> changedNew = new HashSet<Entity>(Change.Changes.Where(c => c.New != null).Select(c => c.New));
                foreach (Entity ent in Change.New.Entities)
                    if (!changedNew.Contains(ent))
                        Renderer.DrawEntity(g, Colored(ent, SameColor), false, ent is WireEntity ? Renderer.WireWidth : Renderer.LineWidth, SameColor);
            }
            if (Change.Kind == ChangeKind.Modified)
                foreach (EntityChange c in Change.Changes)
                {
                    if (c.Kind == ChangeKind.Removed || c.Kind == ChangeKind.Modified)
                    {
                        Entity old = Colored(c.Old, c.Kind == ChangeKind.Removed ? RemovedColor : Color.FromArgb(240, 170, 170));
                        if (c.Kind == ChangeKind.Modified && old is StrokeEntity) ((StrokeEntity)old).Style = LineStyle.Dashed;
                        Renderer.DrawEntity(g, old, false, old is WireEntity ? Renderer.WireWidth : Renderer.LineWidth, RemovedColor);
                    }
                    if (c.Kind == ChangeKind.Added || c.Kind == ChangeKind.Modified)
                        Renderer.DrawEntity(g, Colored(c.New, c.Kind == ChangeKind.Added ? AddedColor : ChangedColor), false,
                            c.New is WireEntity ? Renderer.WireWidth * 1.4f : Renderer.LineWidth * 1.4f, ChangedColor);
                }
            if (Selected != null)
            {
                RectangleF b = (Selected.New ?? Selected.Old).Bounds();
                if (Selected.Old != null && Selected.New != null) b = RectangleF.Union(b, Selected.Old.Bounds());
                b.Inflate(3, 3);
                using (Pen pen = new Pen(Theme.Accent, 0.6f) { DashPattern = new[] { 3f, 2f } })
                    g.DrawRectangle(pen, b.X, b.Y, b.Width, b.Height);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointF before = new PointF(e.X / zoom + origin.X, e.Y / zoom + origin.Y);
            zoom = Math.Max(0.3f, Math.Min(40f, zoom * (e.Delta > 0 ? 1.2f : 1 / 1.2f)));
            origin = new PointF(before.X - e.X / zoom, before.Y - e.Y / zoom);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); dragFrom = e.Location; dragging = true; }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            // take the focus for the mouse wheel, but not away from a filter box the user is typing in
            Form f = FindForm();
            if (f != null && !(f.ActiveControl is TextBoxBase)) Focus();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            origin = new PointF(origin.X - (e.X - dragFrom.X) / zoom, origin.Y - (e.Y - dragFrom.Y) / zoom);
            dragFrom = e.Location;
            Invalidate();
        }
    }
}
