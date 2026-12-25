using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The connection numbers of a project as a map: used, free and used at several places. A click on a used one lists its places
    /// and shows them; a free one can be given to the terminal that is selected on the page.
    /// </summary>
    public class NumbersForm : Form
    {
        private readonly ComboBox which = new ComboBox();
        private readonly Label sum = new Label(), free = new Label(), picked = new Label();
        private readonly Panel scroll = new BufferedPanel();
        private readonly DataGridView places = new CopyGrid();
        private readonly CheckBox twice = new CheckBox();
        private readonly Button give, unnumbered;
        private Project project;
        private List<NumberSet> sets = new List<NumberSet>();
        private List<KeyValuePair<string, List<NumberUse>>> cells = new List<KeyValuePair<string, List<NumberUse>>>();
        private string pick = "";
        private int hover = -1;
        private const int CellW = 46, CellH = 24;

        public Action<Page, List<Entity>> ShowParts;
        /// <summary>The terminal selected on the page, null when it is something else.</summary>
        public Func<SymbolEntity> SelectedTerminal;
        public Action<SymbolEntity, string> Give;
        public Action NumberMissing;

        private class BufferedPanel : Panel { public BufferedPanel() { DoubleBuffered = true; AutoScroll = true; ResizeRedraw = true; } }

        public NumbersForm()
        {
            Theme.Apply(this);
            Text = L.T("Connection numbers");
            ShowInTaskbar = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(900, 640);
            MinimumSize = new Size(640, 420);
            FlowLayoutPanel top = new FlowLayoutPanel { AutoSize = true, Padding = new Padding(10, 8, 10, 2), WrapContents = true };
            which.DropDownStyle = ComboBoxStyle.DropDownList;
            which.Width = 250;
            which.SelectedIndexChanged += delegate { pick = ""; Lay(); };
            twice.Text = L.T("Only those at several places");
            twice.AutoSize = true;
            twice.Margin = new Padding(14, 7, 3, 3);
            twice.CheckedChanged += delegate { Lay(); };
            unnumbered = Ui.Btn("", delegate { if (NumberMissing != null) NumberMissing(); }, 270);
            unnumbered.Margin = new Padding(14, 2, 3, 3);
            top.Controls.AddRange(new Control[] { which, twice, unnumbered });
            sum.Height = 28;
            sum.Padding = new Padding(12, 0, 0, 0);
            sum.TextAlign = ContentAlignment.MiddleLeft;
            free.Height = 24;
            free.AutoEllipsis = true;
            free.UseMnemonic = false;
            free.ForeColor = Theme.SubText;
            free.Padding = new Padding(12, 0, 0, 0);
            scroll.BackColor = Theme.Surface;
            scroll.Paint += Draw;
            scroll.MouseMove += delegate(object s, MouseEventArgs e) { int i = At(e.Location); if (i != hover) { hover = i; scroll.Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; scroll.Invalidate(); } };
            scroll.MouseLeave += delegate { hover = -1; scroll.Invalidate(); };
            scroll.MouseDown += delegate(object s, MouseEventArgs e) { int i = At(e.Location); if (i >= 0) Pick(cells[i].Key); };
            scroll.Resize += delegate { Size(); };

            Panel right = new Panel { Width = 300, Padding = new Padding(10, 6, 10, 10), BackColor = Theme.Window };
            picked.Height = 34;
            picked.Font = Theme.FontBold;
            picked.TextAlign = ContentAlignment.MiddleLeft;
            picked.UseMnemonic = false;
            give = Ui.Btn(L.T("Give it to the selected terminal"), delegate
            {
                SymbolEntity t = SelectedTerminal == null ? null : SelectedTerminal();
                if (t == null) { Ui.Info(this, L.T("Select one terminal on the page first.")); return; }
                Give(t, Set.Strip + ":" + pick);
            }, 270);
            places.ReadOnly = true;
            places.AllowUserToAddRows = places.AllowUserToDeleteRows = places.AllowUserToResizeRows = false;
            places.RowHeadersVisible = false;
            places.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            places.MultiSelect = false;
            places.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            places.BackgroundColor = Theme.Surface;
            places.BorderStyle = BorderStyle.None;
            places.GridColor = Theme.Border;
            places.EnableHeadersVisualStyles = false;
            places.ColumnHeadersDefaultCellStyle.BackColor = Theme.Window;
            places.ColumnHeadersDefaultCellStyle.ForeColor = Theme.SubText;
            places.DefaultCellStyle.BackColor = Theme.Surface;
            places.DefaultCellStyle.ForeColor = Theme.Text;
            places.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            places.DefaultCellStyle.SelectionForeColor = Theme.Text;
            places.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            places.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            places.Columns.Add("at", L.T("Page"));
            places.Columns.Add("ends", L.T("Connects"));
            places.Columns[0].FillWeight = 34;
            places.CellClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) Go(e.RowIndex); };
            Ui.Add(right, picked, DockStyle.Top);
            Ui.Add(right, give, DockStyle.Bottom);
            Ui.Add(right, places, DockStyle.Fill);
            places.BringToFront();

            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, sum, DockStyle.Top);
            Ui.Add(this, free, DockStyle.Top);
            Ui.Add(this, right, DockStyle.Right);
            Ui.Add(this, scroll, DockStyle.Fill);
            scroll.BringToFront();
            Activated += delegate { if (project != null) Read(); };        // the drawing may have changed meanwhile
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }

        private NumberSet Set { get { return which.SelectedIndex >= 0 && which.SelectedIndex < sets.Count ? sets[which.SelectedIndex] : new NumberSet(); } }

        public void SetProject(Project p) { project = p; Read(); }

        private void Read()
        {
            string was = which.SelectedIndex >= 0 ? Set.Strip : null;
            sets = Numbers.Of(project);
            which.Items.Clear();
            foreach (NumberSet s in sets) which.Items.Add(s.Strip == "" ? string.Format(L.T("Wire numbers ({0})"), s.Count) : string.Format(L.T("Terminals {0} ({1})"), s.Strip, s.Count));
            int at = was == null ? 0 : sets.FindIndex(s => s.Strip == was);
            string keep = pick;
            which.SelectedIndex = Math.Max(0, at);
            int n = Numbers.Unnumbered(project).Count;
            unnumbered.Text = string.Format(L.T("Number the {0} terminals without one..."), n);
            unnumbered.Visible = n > 0;
            if (keep != "") Pick(keep, false);
        }

        private static bool Several(List<NumberUse> l) { return l != null && l.Count > 1; }

        private void Lay()
        {
            NumberSet s = Set;
            cells = s.Names.Select(k => new KeyValuePair<string, List<NumberUse>>(k.Key, k.Value)).ToList();
            // the free ones between the used ones, and ten beyond; a strip with numbers far apart shows no thousands of free ones
            int last = 0;
            foreach (int n in s.Used.Keys)
            {
                for (int i = last + 1; i < n && n - last < 400; i++) cells.Add(new KeyValuePair<string, List<NumberUse>>(i.ToString(), null));
                cells.Add(new KeyValuePair<string, List<NumberUse>>(n.ToString(), s.Used[n]));
                last = n;
            }
            for (int i = 1; i <= 10; i++) cells.Add(new KeyValuePair<string, List<NumberUse>>((last + i).ToString(), null));
            int many = cells.Count(c => Several(c.Value)), gaps = Math.Max(0, s.Highest - s.Used.Count);
            if (twice.Checked) cells = cells.Where(c => Several(c.Value)).ToList();
            sum.Text = string.Format(L.T("{0} used   \u00b7   {1} at several places   \u00b7   {2} free below {3}   \u00b7   next: {4}"), s.Count, many, gaps, s.Highest, s.Highest + 1);
            free.Text = gaps == 0 ? "" : L.T("Free:") + " " + s.FreeText(40);
            Size();
            Pick(pick, false);
        }

        private int Columns { get { return Math.Max(1, (scroll.ClientSize.Width - 16) / CellW); } }
        private new void Size() { scroll.AutoScrollMinSize = new Size(0, 16 + (cells.Count + Columns - 1) / Columns * CellH); scroll.Invalidate(); }

        private int At(Point p)
        {
            int x = (p.X - 8) / CellW, y = (p.Y - scroll.AutoScrollPosition.Y - 8) / CellH;
            if (p.X < 8 || x >= Columns || y < 0 || p.Y - scroll.AutoScrollPosition.Y < 8) return -1;
            int i = y * Columns + x;
            return i < cells.Count ? i : -1;
        }

        private void Draw(object sender, PaintEventArgs e)
        {
            int top = scroll.AutoScrollPosition.Y, cols = Columns;
            for (int i = 0; i < cells.Count; i++)
            {
                Rectangle r = new Rectangle(8 + i % cols * CellW, top + 8 + i / cols * CellH, CellW - 4, CellH - 4);
                if (r.Bottom < e.ClipRectangle.Top || r.Top > e.ClipRectangle.Bottom) continue;
                List<NumberUse> u = cells[i].Value;
                Color back = u == null ? Theme.Surface : Several(u) ? Theme.WarningBack : Theme.AccentSoft;
                using (SolidBrush b = new SolidBrush(back)) e.Graphics.FillRectangle(b, r);
                bool on = cells[i].Key == pick;
                using (Pen p = new Pen(on || i == hover ? Theme.Accent : u == null ? Theme.Border : back, on ? 2 : 1)) e.Graphics.DrawRectangle(p, r);
                TextRenderer.DrawText(e.Graphics, cells[i].Key, Theme.Font, r, u == null ? Theme.SubText : Several(u) ? Theme.WarningText : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private void Pick(string no, bool go = true)
        {
            pick = no;
            int at = cells.FindIndex(c => c.Key == no);
            List<NumberUse> u = at < 0 ? null : cells[at].Value;
            places.Rows.Clear();
            string name = Set.Strip == "" ? no : Set.Strip + ":" + no;
            picked.Text = no == "" ? L.T("Click a number") : u == null ? string.Format(L.T("{0} is free"), name) : string.Format(L.T("{0}: {1} place(s)"), name, u.Count);
            if (u != null)
                foreach (NumberUse x in u)
                    places.Rows[places.Rows.Add(x.Label, Ends(x))].Tag = x;
            places.ClearSelection();
            give.Visible = no != "" && u == null && Set.Strip != "";
            scroll.Invalidate();
            if (go && u != null && u.Count == 1) Go(0);
        }

        /// <summary>What hangs on both sides of a terminal, or on the wire.</summary>
        private static string Ends(NumberUse x)
        {
            List<KeyValuePair<SymbolEntity, List<PointF>>> pins = WireTools.PinsOf(x.Page, e => e != x.Terminal);
            List<List<WireEntity>> nets = WireTools.Nets(x.Page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList());
            IEnumerable<List<WireEntity>> on = x.Terminal != null ? nets.Where(n => x.Terminal.PinPositions().Any(q => n.Any(w => w.Hit(q, 0.06f)))) : nets.Where(n => n.Any(x.Wires.Contains));
            return string.Join("  \u2013  ", on.Select(n => { List<string> l = WireTools.Ends(pins, n); return string.Join(", ", l.Take(4)) + (l.Count > 4 ? " ..." : ""); }).Where(t => t != "").Distinct());
        }

        private void Go(int row)
        {
            NumberUse x = places.Rows[row].Tag as NumberUse;
            if (x != null && ShowParts != null) ShowParts(x.Page, x.Parts);
        }
    }

    /// <summary>Terminals and the numbers proposed for them: each can be changed or left out before they are written.</summary>
    public class NumberTerminalsForm : Form
    {
        private readonly Project project;
        private readonly List<KeyValuePair<Page, SymbolEntity>> terminals;
        private readonly DataGridView grid = new CopyGrid();
        private readonly TextBox strip = new TextBox();
        private readonly NumericUpDown from = new NumericUpDown();
        private readonly Label note = new Label();
        public int Done { get; private set; }

        public NumberTerminalsForm(Project p, List<KeyValuePair<Page, SymbolEntity>> t)
        {
            project = p;
            terminals = t;
            Theme.Apply(this);
            Text = L.T("Number terminals");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = false;
            ClientSize = new Size(640, 560);
            MinimumSize = new Size(520, 360);
            FlowLayoutPanel top = new FlowLayoutPanel { AutoSize = true, Padding = new Padding(10, 8, 10, 4) };
            strip.Text = Numbers.MainStrip(p);
            strip.Width = 70;
            from.Maximum = 99999;
            from.Minimum = 1;
            from.Width = 80;
            NumberSet set = Numbers.Of(p).FirstOrDefault(s => s.Strip == strip.Text);
            from.Value = set == null ? 1 : Math.Min(99999, set.Highest + 1);
            Func<string, Label> cap = s => new Label { Text = L.T(s), AutoSize = true, Margin = new Padding(6, 7, 3, 3) };
            top.Controls.AddRange(new Control[] { cap("Strip:"), strip, cap("Free numbers from:"), from });
            strip.TextChanged += delegate { Fill(); };
            from.ValueChanged += delegate { Fill(); };
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Theme.Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Theme.Border;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Window;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.SubText;
            grid.DefaultCellStyle.BackColor = Theme.Surface;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "use", HeaderText = "", FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "at", HeaderText = L.T("Page"), ReadOnly = true, FillWeight = 16 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "tag", HeaderText = L.T("Number"), FillWeight = 26 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "why", HeaderText = L.T("Note"), ReadOnly = true, FillWeight = 60 });
            note.Height = 40;
            note.ForeColor = Theme.SubText;
            note.Padding = new Padding(12, 0, 8, 0);
            note.TextAlign = ContentAlignment.MiddleLeft;
            note.Text = L.T("A terminal on a line that has a name already gets this name; the others get the next free numbers from left to right.");
            Button ok = Ui.Btn(L.T("Apply"), delegate { Apply(); }, 110, true);
            Button cancel = Ui.Btn(L.T("Cancel"), delegate { DialogResult = DialogResult.Cancel; }, 100);
            CancelButton = cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, note, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, grid, DockStyle.Fill);
            grid.BringToFront();
            Fill();
        }

        private void Fill()
        {
            grid.Rows.Clear();
            foreach (Numbers.Proposal q in Numbers.Propose(project, terminals, strip.Text.Trim(), (int)from.Value))
                grid.Rows[grid.Rows.Add(true, Xref.Short(q.Page.Id) + "." + Xref.ColumnOf(project, q.Terminal.X), q.Tag, q.Why == "same" ? L.T("the line has this name") : L.T("free number"))].Tag = q;
        }

        private void Apply()
        {
            grid.EndEdit();
            project.BeginChanges();
            foreach (DataGridViewRow r in grid.Rows)
            {
                string tag = Convert.ToString(r.Cells["tag"].Value).Trim();
                if (!Equals(r.Cells["use"].Value, true) || tag == "") continue;
                ((Numbers.Proposal)r.Tag).Terminal.Tag = tag;
                Done++;
            }
            project.EndChanges();
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>The name and the length of a supply line; the pages that have the same name already are shown, the arrows follow from them.</summary>
    public class RailForm : Form
    {
        private readonly TextBox name = new TextBox();
        private readonly NumericUpDown left = new NumericUpDown(), right = new NumericUpDown();
        private readonly ListBox known = new ListBox();
        private readonly Label arrows = new Label();
        private readonly Project project;
        private readonly Page page;
        private readonly SortedDictionary<string, List<Page>> all;

        public List<string> Names { get { return name.Text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList(); } }
        public float From { get { return (float)Math.Min(left.Value, right.Value); } }
        public float To { get { return (float)Math.Max(left.Value, right.Value); } }

        public RailForm(Project p, Page g, string was, float from, float to)
        {
            project = p;
            page = g;
            all = Rails.Known(p);
            Theme.Apply(this);
            Text = L.T("Supply line");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = MaximizeBox = false;
            ClientSize = new Size(470, 430);
            Func<string, int, int, Label> cap = (s, x, y) => new Label { Text = L.T(s), AutoSize = true, Location = new Point(x, y), ForeColor = Theme.SubText };
            name.SetBounds(130, 16, 320, 26);
            name.Text = was;
            left.DecimalPlaces = right.DecimalPlaces = 1;
            left.Maximum = right.Maximum = (decimal)p.SheetWidth;
            left.Increment = right.Increment = 2.5m;
            left.SetBounds(130, 52, 80, 26);
            right.SetBounds(250, 52, 80, 26);
            left.Value = (decimal)from;
            right.Value = (decimal)to;
            known.SetBounds(16, 118, 434, 190);
            known.BackColor = Theme.Surface;
            known.ForeColor = Theme.Text;
            known.IntegralHeight = false;
            foreach (var k in all) known.Items.Add(k.Key + "     " + string.Format(L.T("pages {0}"), Pages(k.Value)));
            known.Click += delegate
            {
                int i = known.SelectedIndex;
                if (i < 0) return;
                string n = all.Keys.ElementAt(i);
                List<string> now = Names;
                if (was != "") now = new List<string> { n };                // one line that is there already
                else if (now.RemoveAll(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) == 0) now.Add(n);
                name.Text = string.Join(", ", now);
            };
            arrows.SetBounds(16, 314, 434, 58);
            name.TextChanged += delegate { Tell(); };
            Button ok = Ui.Btn(L.T("OK"), delegate { if (Names.Count > 0) DialogResult = DialogResult.OK; else name.Focus(); }, 100, true);
            Button cancel = Ui.Btn(L.T("Cancel"), delegate { DialogResult = DialogResult.Cancel; }, 100);
            AcceptButton = ok;
            CancelButton = cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Controls.AddRange(new Control[] { cap("Name", 16, 20), name, cap("From - to (mm)", 16, 56), left, right, cap("In this project already (click to take it, several make several lines):", 16, 92), known, arrows });
            Ui.Add(this, buttons, DockStyle.Bottom);
            Tell();
        }

        private static string Pages(List<Page> l) { return string.Join(", ", l.Take(10).Select(g => Xref.Short(g.Id))) + (l.Count > 10 ? " ... (" + l.Count + ")" : ""); }

        private void Tell()
        {
            int me = project.Pages.IndexOf(page);
            arrows.Text = string.Join("\n", Names.Take(3).Select(n =>
            {
                List<Page> l;
                bool before = false, after = false;
                if (all.TryGetValue(n, out l)) { before = l.Any(g => project.Pages.IndexOf(g) < me); after = l.Any(g => project.Pages.IndexOf(g) > me); }
                return n + ":  " + (before && after ? L.T("goes on at both ends") : before ? L.T("comes from a page before") : after ? L.T("goes on to a page after") : L.T("new: no arrows until another page has it"));
            }));
        }
    }
}
