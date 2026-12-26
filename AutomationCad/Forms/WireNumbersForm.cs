using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// Wires without a number, grouped by potential (wires connected to each other get the same number). Tick the ones
    /// that get a number; unticked ones can be marked "no number needed" so they are not offered again.
    /// Shown in a tool window (floating over the drawing or docked); selecting a line shows its wires on the page.
    /// </summary>
    public class WireNumbersPanel : UserControl, IPageKeys
    {
        public FlowLayoutPanel Keys { get; private set; }

        private class Net
        {
            public Page Page;
            public List<WireEntity> Wires;      // all wires of the potential
            public List<WireEntity> Open;       // the ones without a number
            public string Existing = "";        // number already used by another wire of the potential
            public float Length;
            public RectangleF Box;
            public string Number = "";          // proposed
            public bool Use;
        }

        private Project project;
        private readonly SmartGrid table = new SmartGrid();
        private readonly RadioButton sequential = new RadioButton(), pageBased = new RadioButton();
        private readonly NumericUpDown start = new NumericUpDown(), minLength = new NumericUpDown();
        private readonly CheckBox markRest = new CheckBox(), showMarked = new CheckBox();
        private List<Net> nets = new List<Net>();

        /// <summary>Shows a page with the given wires selected.</summary>
        public Action<Page, List<Entity>> ShowWires;
        /// <summary>Called after Apply changed the project.</summary>
        public Action Changed;
        /// <summary>The Close button was pressed.</summary>
        public Action CloseRequested;
        private bool filling;

        public WireNumbersPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;

            // ----- numbering scheme (wraps when the window is narrow)
            FlowLayoutPanel top = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Window, Padding = new Padding(8, 4, 8, 4), WrapContents = true };
            sequential.AutoSize = true;
            sequential.Margin = new Padding(3, 7, 3, 3);
            sequential.Checked = true;
            start.Width = 80;
            start.Margin = new Padding(3, 5, 18, 3);
            start.Maximum = 999999;
            start.Minimum = 1;
            pageBased.Text = L.T("Page number + counter (3.1, 3.2 ...)");
            pageBased.AutoSize = true;
            pageBased.Margin = new Padding(3, 7, 18, 3);
            Label lMin = new Label { Text = L.T("Untick wires shorter than (mm):"), AutoSize = true, Margin = new Padding(3, 9, 3, 3) };
            minLength.Width = 70;
            minLength.Margin = new Padding(3, 5, 18, 3);
            minLength.Maximum = 1000;
            minLength.Value = (decimal)App.Settings.Num("wireNumberMinLength", 10);
            Button propose = Ui.IconBtn("reload", L.T("Propose again"), delegate { Fill(); }, 0);
            foreach (Control c in new Control[] { sequential, start, pageBased, lMin, minLength }) top.Controls.Add(c);
            sequential.CheckedChanged += delegate { if (!filling) Propose(); };
            start.ValueChanged += delegate { if (!filling) Propose(); };
            minLength.ValueChanged += delegate { if (!filling) Propose(); };

            // ----- table
            DataGridView g = table.Grid;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.Columns.Add(new DataGridViewCheckBoxColumn { Name = "use", HeaderText = L.T("Number"), FillWeight = 8 });
            table.AddColumn("page", L.T("Page"), 8, true);
            table.AddColumn("ends", L.T("Connects"), 44, true);
            table.AddColumn("wires", L.T("Wires"), 8, true);
            table.AddColumn("length", L.T("Length (mm)"), 10, true);
            table.AddColumn("number", L.T("Wire number"), 16);
            table.AddColumn("note", L.T("Note"), 22, true);
            table.LayoutKey = "wireNumbers";
            g.SelectionChanged += delegate
            {
                if (filling) return;
                Net n = g.CurrentRow != null ? g.CurrentRow.Tag as Net : null;
                if (n != null && ShowWires != null) ShowWires(n.Page, n.Open.Cast<Entity>().ToList());
            };
            g.CurrentCellDirtyStateChanged += delegate { if (g.IsCurrentCellDirty) { typed = true; g.CommitEdit(DataGridViewDataErrorContexts.Commit); } };

            markRest.Text = L.T("The unticked need no number");
            markRest.Checked = true;
            markRest.AutoSize = true;
            markRest.Margin = new Padding(12, 10, 3, 3);
            showMarked.Text = L.T("Show those that need none");
            showMarked.AutoSize = true;
            showMarked.Margin = new Padding(12, 10, 3, 3);
            showMarked.CheckedChanged += delegate { Fill(); };

            Button apply = Ui.IconBtn("check", L.T("Number them"), delegate { if (Apply()) { if (Changed != null) Changed(); Fill(); } }, 0, true);
            Keys = Ui.Row(DockStyle.Bottom, apply, propose, markRest, showMarked);
            Keys.AutoSize = true;
            Keys.WrapContents = true;
            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, Keys, DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            table.BringToFront();
            // the pages may have changed while the window was hidden
            VisibleChanged += delegate { if (Visible && !Held && project != null) Fill(); };
        }

        /// <summary>Shows the wires of this project (the active project of the main window).</summary>
        public void SetProject(Project p)
        {
            project = p;
            if (IsHandleCreated && Visible && !Held) Fill();           // a hidden window is filled when it is shown
        }

        /// <summary>The main window shows the page first and fills it then: not a second time by itself.</summary>
        public bool Held;

        private bool typed;                      // numbers or ticks changed by hand and not given to the wires yet

        /// <summary>The drawing was changed: the list follows, unless something in it was changed by hand.</summary>
        public void Follow() { if (!typed) Fill(); }

        public void Fill()
        {
            typed = false;
            nets.Clear();
            if (project == null) { table.Grid.Rows.Clear(); return; }
            Func<string, string, bool> together = project.Together();
            filling = true;
            int next = WireTools.HighestNumber(project) + 1;
            sequential.Text = string.Format(L.T("Continue the numbers of the project (highest now: {0}) from"), next - 1);
            start.Value = Math.Max(start.Minimum, Math.Min(start.Maximum, next));
            filling = false;
            foreach (Page pg in project.Pages.Where(x => x.LoadError == null))
            {
                List<WireEntity> wires = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
                foreach (List<WireEntity> net in WireTools.Nets(wires, (a, b) => together(a.Opt, b.Opt)))
                {
                    List<WireEntity> open = net.Where(w => string.IsNullOrEmpty(w.Label) && (!w.NoNumber || showMarked.Checked)).ToList();
                    if (open.Count == 0) continue;
                    RectangleF box = Geo.BoundsOf(net.SelectMany(w => w.Points));
                    nets.Add(new Net
                    {
                        Page = pg, Wires = net, Open = open, Box = box,
                        Existing = net.Select(w => w.Label).FirstOrDefault(l => !string.IsNullOrEmpty(l)) ?? "",
                        Length = net.Sum(w => WireTools.Length(w.Points))
                    });
                }
            }
            // reading order: page, then column (left to right), then top to bottom (the selection must not jump to the page while filling)
            filling = true;
            nets = nets.OrderBy(n => project.Pages.IndexOf(n.Page)).ThenBy(n => Math.Round(n.Box.Left / 10)).ThenBy(n => n.Box.Top).ToList();
            Number();
            List<object[]> data = new List<object[]>();
            Page of = null;
            List<KeyValuePair<SymbolEntity, List<PointF>>> pins = null;
            foreach (Net n in nets)
            {
                if (n.Page != of) { of = n.Page; pins = WireTools.PinsOf(of, e => true); }
                List<string> ends = WireTools.Ends(pins, n.Wires);
                string note = n.Existing != "" ? L.T("same potential as") + " " + n.Existing : n.Open.Any(w => w.NoNumber) ? L.T("marked: no number needed") : "";
                data.Add(new object[] { n.Use, n.Page.Id, ends.Count > 0 ? string.Join("  –  ", ends) : L.T("(not connected to a component)"),
                    n.Open.Count == n.Wires.Count ? n.Wires.Count.ToString() : n.Open.Count + " / " + n.Wires.Count,
                    Math.Round(n.Length).ToString(CultureInfo.InvariantCulture), n.Number, note });
            }
            if (table.Fill(data, nets.Cast<object>().ToList())) { table.Grid.CurrentCell = null; table.ApplyFilter(); }
            filling = false;
        }

        private void Propose()
        {
            if (project == null) return;
            App.Settings["wireNumberMinLength"] = (double)minLength.Value;
            Number();
            foreach (DataGridViewRow row in table.Grid.Rows)
            {
                Net n = (Net)row.Tag;
                if (Convert.ToString(row.Cells["number"].Value) != n.Number) row.Cells["number"].Value = n.Number;
                if (!Equals(row.Cells["use"].Value, n.Use)) row.Cells["use"].Value = n.Use;
            }
            table.ApplyFilter();
        }

        /// <summary>The number proposed for each net, in the table's order.</summary>
        private void Number()
        {
            HashSet<string> used = new HashSet<string>(project.Pages.SelectMany(p => p.Entities.OfType<WireEntity>()).Select(w => w.Label).Where(l => !string.IsNullOrEmpty(l)));
            long counter = (long)start.Value;
            Dictionary<Page, int> pageCounters = new Dictionary<Page, int>();
            foreach (Net n in nets)
            {
                string number;
                if (n.Existing != "") number = n.Existing;
                else if (sequential.Checked)
                {
                    while (used.Contains(counter.ToString(CultureInfo.InvariantCulture))) counter++;
                    number = (counter++).ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    string prefix = WireTools.PagePrefix(n.Page) + ".";
                    int c;
                    if (!pageCounters.TryGetValue(n.Page, out c)) c = WireTools.HighestOnPage(n.Page, prefix);
                    do { c++; } while (used.Contains(prefix + c));
                    pageCounters[n.Page] = c;
                    number = prefix + c;
                }
                used.Add(number);
                n.Number = number;
                n.Use = n.Existing != "" || n.Length >= (float)minLength.Value;
            }
        }

        private bool Apply()
        {
            if (project == null) return false;
            table.Grid.EndEdit();
            project.BeginChanges();                // one undo step per changed page (Ctrl+Z)
            HashSet<Page> changed = new HashSet<Page>();
            foreach (DataGridViewRow row in table.Grid.Rows)
            {
                Net n = (Net)row.Tag;
                bool use = Convert.ToBoolean(row.Cells["use"].Value ?? false);
                string number = Convert.ToString(row.Cells["number"].Value).Trim();
                if (use && number != "")
                {
                    foreach (WireEntity w in n.Open) { w.Label = number; w.NoNumber = false; }
                    changed.Add(n.Page);
                }
                else if (!use && markRest.Checked)
                {
                    foreach (WireEntity w in n.Open) w.NoNumber = true;
                    changed.Add(n.Page);
                }
            }
            project.EndChanges();
            App.SaveSettings();
            return true;
        }
    }

    /// <summary>Asks the numbers of the wires that came out of a split (cut under a symbol or trimmed).</summary>
    public class SplitNumbersForm : Form
    {
        private readonly List<TextBox> boxes = new List<TextBox>();
        private readonly List<WireEntity> pieces;

        public SplitNumbersForm(Project project, Page page, string originalLabel, List<WireEntity> pieces)
        {
            this.pieces = pieces;
            Theme.Apply(this);
            Text = L.T("Numbers of the separated wires");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            HashSet<string> used = new HashSet<string>(project.Pages.SelectMany(p => p.Entities.OfType<WireEntity>()).Select(w => w.Label).Where(l => !string.IsNullOrEmpty(l)));
            TableLayoutPanel t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(12, 8, 12, 8) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            Label head = new Label
            {
                Text = originalLabel != "" ? string.Format(L.T("Wire {0} was separated into {1} wires. Enter their numbers:"), originalLabel, pieces.Count)
                                           : string.Format(L.T("The wire was separated into {0} wires. Enter their numbers (empty = no number):"), pieces.Count),
                AutoSize = false, Height = 40, Width = 470, Font = Theme.FontBold
            };
            t.Controls.Add(head);
            t.SetColumnSpan(head, 2);
            for (int i = 0; i < pieces.Count; i++)
            {
                List<string> ends = WireTools.Ends(page, new[] { pieces[i] }, e => true);
                string desc = ends.Count > 0 ? string.Join("  –  ", ends) : L.T("(not connected to a component)");
                t.Controls.Add(new Label { Text = (i + 1) + ".  " + desc, AutoSize = false, Height = 28, Width = 330, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true });
                string proposal = i == 0 ? originalLabel : WireTools.NextLabel(originalLabel, used.Contains);
                if (proposal != "") used.Add(proposal);
                TextBox box = new TextBox { Text = proposal, Width = 130, Margin = new Padding(3, 4, 3, 3) };
                boxes.Add(box);
                t.Controls.Add(box);
            }
            Button ok = Ui.Btn(L.T("OK"), null, 90);
            Theme.Style(ok, true);
            ok.DialogResult = DialogResult.OK;
            Button keep = Ui.Btn(L.T("Keep as they are"), null, 140);
            keep.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, keep, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Controls.Add(t);
            Ui.Add(this, buttons, DockStyle.Bottom);
            ClientSize = new Size(500, 70 + pieces.Count * 34 + 56);
            AcceptButton = ok;
            CancelButton = keep;
            FormClosed += delegate
            {
                if (DialogResult != DialogResult.OK) return;
                for (int i = 0; i < pieces.Count; i++) pieces[i].Label = boxes[i].Text.Trim();
            };
        }
    }
}
