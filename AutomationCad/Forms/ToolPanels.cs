using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    // =====================================================================
    //  Find and replace (Ctrl+F)
    // =====================================================================
    /// <summary>Finds texts, tags, descriptions, part numbers and wire numbers on all pages and replaces them (one undo step per page).</summary>
    public class FindPanel : UserControl
    {
        private readonly TextBox query = new TextBox(), replacement = new TextBox();
        private readonly CheckBox matchCase = new CheckBox(), wholeWord = new CheckBox(), thisPage = new CheckBox();
        private readonly CheckBox texts = new CheckBox(), tags = new CheckBox(), descriptions = new CheckBox(), parts = new CheckBox(), wires = new CheckBox();
        private readonly SmartGrid table = new SmartGrid();
        private readonly Label status = new Label();
        private List<FindHit> hits = new List<FindHit>();
        private bool filling;

        public Func<Project> GetProject;
        public Func<Page> GetPage;
        public Action<Page, List<Entity>> ShowParts;
        public Action Changed;
        public Action CloseRequested;

        public FindPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;

            FlowLayoutPanel top = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Window, Padding = new Padding(8, 4, 8, 4), WrapContents = true };
            Label lq = new Label { Text = L.T("Find:"), AutoSize = true, Margin = new Padding(3, 9, 3, 3) };
            query.Width = 220;
            query.Margin = new Padding(3, 5, 12, 3);
            query.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Run(); } };
            Label lr = new Label { Text = L.T("Replace with:"), AutoSize = true, Margin = new Padding(3, 9, 3, 3) };
            replacement.Width = 200;
            replacement.Margin = new Padding(3, 5, 12, 3);
            Button find = Ui.Btn(L.T("Find"), delegate { Run(); }, 90);
            Theme.Style(find, true);
            foreach (Control c in new Control[] { lq, query, lr, replacement, find }) top.Controls.Add(c);

            FlowLayoutPanel opts = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Window, Padding = new Padding(8, 0, 8, 4), WrapContents = true };
            Box(matchCase, "Match case", false); Box(wholeWord, "Whole word", false); Box(thisPage, "This page only", false);
            Box(texts, "Texts", true); Box(tags, "Tags", true); Box(descriptions, "Descriptions", true); Box(parts, "Part numbers", true); Box(wires, "Wire numbers", true);
            foreach (CheckBox c in new[] { matchCase, wholeWord, thisPage, texts, tags, descriptions, parts, wires }) opts.Controls.Add(c);
            texts.Margin = new Padding(24, 6, 3, 3);

            DataGridView g = table.Grid;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.MultiSelect = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            table.AddColumn("page", L.T("Page"), 10, true);
            table.AddColumn("kind", L.T("Found in"), 16, true);
            table.AddColumn("where", L.T("Part"), 16, true);
            table.AddColumn("value", L.T("Value"), 58, true);
            table.LayoutKey = "find";
            g.SelectionChanged += delegate
            {
                if (filling || g.CurrentRow == null) return;
                FindHit h = g.CurrentRow.Tag as FindHit;
                if (h != null && ShowParts != null) ShowParts(h.Page, new List<Entity> { h.Entity });
            };

            Button replaceSel = Ui.Btn(L.T("Replace in selected lines"), delegate { DoReplace(true); }, 190);
            Button replaceAll = Ui.Btn(L.T("Replace all"), delegate { DoReplace(false); }, 120);
            Button close = Ui.Btn(L.T("Close"), delegate { if (CloseRequested != null) CloseRequested(); }, 90);
            status.AutoSize = true;
            status.Margin = new Padding(12, 10, 3, 3);
            status.ForeColor = Theme.SubText;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, replaceSel, replaceAll, close, status);
            buttons.AutoSize = true;
            buttons.WrapContents = true;
            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, opts, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            table.BringToFront();
        }

        private static void Box(CheckBox c, string text, bool on)
        {
            c.Text = L.T(text);
            c.Checked = on;
            c.AutoSize = true;
            c.Margin = new Padding(3, 6, 3, 3);
        }

        /// <summary>Puts the cursor in the search box (with the given text, e.g. the selected tag).</summary>
        public void Start(string text)
        {
            if (!string.IsNullOrEmpty(text)) query.Text = text;
            query.Focus();
            query.SelectAll();
        }

        public void StartReplace() { if (query.Text != "") { replacement.Focus(); replacement.SelectAll(); } }

        /// <summary>F3: the next (or previous) place that was found. False: nothing was looked for yet.</summary>
        public bool Step(int by)
        {
            List<DataGridViewRow> rows = table.Grid.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow).ToList();
            if (rows.Count == 0) return false;
            int i = rows.IndexOf(table.Grid.CurrentRow);
            i = i < 0 ? 0 : (i + by + rows.Count) % rows.Count;
            table.Grid.CurrentCell = rows[i].Cells.Cast<DataGridViewCell>().First(c => c.Visible);
            FindHit h = rows[i].Tag as FindHit;
            if (h != null && ShowParts != null) ShowParts(h.Page, new List<Entity> { h.Entity });
            return true;
        }

        private FindOptions Options()
        {
            return new FindOptions
            {
                Query = query.Text, MatchCase = matchCase.Checked, WholeWord = wholeWord.Checked,
                Texts = texts.Checked, Tags = tags.Checked, Descriptions = descriptions.Checked, Components = parts.Checked, WireNumbers = wires.Checked,
                OnlyPage = thisPage.Checked && GetPage != null ? GetPage() : null
            };
        }

        public void Run()
        {
            Project p = GetProject != null ? GetProject() : null;
            filling = true;
            table.Grid.Rows.Clear();
            hits = p == null ? new List<FindHit>() : Finder.Find(p, Options());
            foreach (FindHit h in hits)
            {
                string where = h.Entity is SymbolEntity ? ((SymbolEntity)h.Entity).Tag : h.Entity is WireEntity ? L.T("wire") : L.T("text");
                int i = table.Grid.Rows.Add(h.Page.Id, Finder.FieldName(h.Field), where, (h.Value ?? "").Replace("\n", " ⏎ "));
                table.Grid.Rows[i].Tag = h;
            }
            filling = false;
            table.RefreshCount();
            status.Text = query.Text == "" ? L.T("Type what to look for.") :
                hits.Count == 0 ? L.T("Nothing found.") : string.Format(L.T("{0} found on {1} page(s)."), hits.Count, hits.Select(h => h.Page).Distinct().Count());
        }

        private void DoReplace(bool selectedOnly)
        {
            Project p = GetProject != null ? GetProject() : null;
            if (p == null || hits.Count == 0) return;
            List<FindHit> list = selectedOnly
                ? table.Grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag as FindHit).Where(h => h != null).ToList()
                : table.Grid.Rows.Cast<DataGridViewRow>().Where(r => r.Visible).Select(r => r.Tag as FindHit).Where(h => h != null).ToList();
            if (list.Count == 0) { status.Text = L.T("Select the lines to change first."); return; }
            if (!selectedOnly && !Ui.Confirm(this, string.Format(L.T("Replace \"{0}\" with \"{1}\" in {2} place(s)?"), query.Text, replacement.Text, list.Count))) return;
            List<string> notes = new List<string>();
            p.BeginChanges();
            int n;
            try { n = Finder.Replace(p, list, Options(), replacement.Text, notes); }
            finally { p.EndChanges(); }
            if (Changed != null) Changed();
            Run();
            status.Text = string.Format(L.T("{0} change(s). Ctrl+Z on a page undoes them there."), n) + (notes.Count > 0 ? "  " + string.Join(" ", notes.Distinct()) : "");
        }
    }

    // =====================================================================
    //  Devices (navigator)
    // =====================================================================
    /// <summary>
    /// Every device of the project with its parts. Tag, description and part number are changed right in the table: a new
    /// tag goes to all parts of the device. Selecting a line shows the device; Renumber gives new tags in drawing order.
    /// </summary>
    public class DevicesPanel : UserControl
    {
        private readonly SmartGrid table = new SmartGrid();
        private readonly CheckBox showTerminals = new CheckBox();
        private List<Device> devices = new List<Device>();
        private bool filling;

        public Func<Project> GetProject;
        public Action<Page, List<Entity>> ShowParts;
        public Action Changed;
        public Action CloseRequested;
        public Action Renumber;

        public DevicesPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            DataGridView g = table.Grid;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            table.AddColumn("tag", L.T("Tag"), 12);
            table.AddColumn("desc", L.T("Description"), 26);
            table.AddColumn("part", L.T("Part number"), 18);
            table.AddColumn("maker", L.T("Manufacturer"), 12, true);
            table.AddColumn("partdesc", L.T("Part description"), 22, true);
            table.AddColumn("places", L.T("Places (page.column)"), 22, true);
            table.AddColumn("count", L.T("Parts"), 6, true);
            table.LayoutKey = "devices";
            CopyGrid cg = (CopyGrid)g;
            cg.KeyColumns = new[] { "tag" };
            cg.LineBreak = " / ";
            cg.PasteStarts += delegate { Project p = GetProject != null ? GetProject() : null; if (p != null) p.BeginChanges(); };
            cg.PasteEnds += delegate { Project p = GetProject != null ? GetProject() : null; if (p == null) return; p.EndChanges(); if (Changed != null) Changed(); BeginInvoke((Action)Fill); };
            g.SelectionChanged += delegate
            {
                if (filling || g.CurrentRow == null) return;
                Device d = g.CurrentRow.Tag as Device;
                if (d != null && ShowParts != null && d.Parts.Count > 0)
                    ShowParts(d.Parts[0].Page, d.Parts.Where(x => x.Page == d.Parts[0].Page).Select(x => (Entity)x.Symbol).ToList());
            };
            g.CellEndEdit += delegate(object s, DataGridViewCellEventArgs e) { if (!filling) CellChanged(e.RowIndex, e.ColumnIndex); };
            g.CellMouseClick += delegate(object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                Device d = g.Rows[e.RowIndex].Tag as Device;
                if (d == null) return;
                ContextMenuStrip m = new ContextMenuStrip();
                foreach (Xref.Place pl in d.Parts)
                {
                    Xref.Place place = pl;
                    SymbolDef def = place.Symbol.Def;
                    m.Items.Add(string.Format(L.T("Go to {0} ({1})"), place.Label, def != null ? def.Name.Get(App.Lang) : place.Symbol.Symbol), null,
                        delegate { if (ShowParts != null) ShowParts(place.Page, new List<Entity> { place.Symbol }); });
                }
                m.Show(g, g.PointToClient(Cursor.Position));
            };

            showTerminals.Text = L.T("Show terminals and reference arrows");
            showTerminals.AutoSize = true;
            showTerminals.Margin = new Padding(12, 10, 3, 3);
            showTerminals.CheckedChanged += delegate { Fill(); };
            Button refresh = Ui.Btn(L.T("Refresh"), delegate { Fill(); }, 100);
            Button renumber = Ui.Btn(L.T("Renumber Devices..."), delegate { if (Renumber != null) Renumber(); }, 240);
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, refresh, renumber, showTerminals);
            buttons.AutoSize = true;
            buttons.WrapContents = true;
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            table.BringToFront();
            VisibleChanged += delegate { if (Visible && !Held) Fill(); };
        }

        /// <summary>The main window shows the page first and fills it then: not a second time by itself.</summary>
        public bool Held;

        public void Fill()
        {
            Project p = GetProject != null ? GetProject() : null;
            filling = true;
            List<object[]> data = new List<object[]>();
            List<object> tags = new List<object>();
            devices = p == null ? new List<Device>() : DeviceTools.Build(p);
            foreach (Device d in devices)
            {
                if (!showTerminals.Checked && (d.IsTerminal || d.IsReference)) continue;
                Component c = d.Component != "" ? App.Lib.FindComponent(d.Component) : null;
                data.Add(new object[] { d.Tag, d.Description.Replace("\n", " / "), d.Component, c != null ? c.Manufacturer : "",
                    c != null ? c.Description.Get(App.Lang) : (d.Component != "" ? L.T("(not in the component database)") : ""), d.Places, d.Parts.Count });
                tags.Add(d);
            }
            if (table.Fill(data, tags)) table.ApplyFilter();
            filling = false;
        }

        private void CellChanged(int row, int col)
        {
            Project p = GetProject != null ? GetProject() : null;
            if (p == null || row < 0) return;
            DataGridViewRow r = table.Grid.Rows[row];
            Device d = r.Tag as Device;
            if (d == null) return;
            string name = table.Grid.Columns[col].Name;
            string value = Convert.ToString(r.Cells[col].Value ?? "").Trim();
            bool one = !((CopyGrid)table.Grid).Pasting;             // a pasted block is one step to undo
            if (one) p.BeginChanges();
            try
            {
                if (name == "tag")
                {
                    if (value == "" || value == d.Tag) { r.Cells[col].Value = d.Tag; return; }
                    if (devices.Any(x => x != d && string.Equals(x.Tag, value, StringComparison.OrdinalIgnoreCase)) &&
                        !Ui.Confirm(this, string.Format(L.T("{0} already exists. Make the parts of {1} parts of {0} too?"), value, d.Tag)))
                    { r.Cells[col].Value = d.Tag; return; }
                    DeviceTools.Rename(p, d.Tag, value);
                }
                else if (name == "desc")
                {
                    value = value.Replace(" / ", "\n");
                    List<SymbolEntity> withDesc = d.Parts.Select(x => x.Symbol).Where(s => !string.IsNullOrEmpty(s.Description)).ToList();
                    if (withDesc.Count == 0 && d.Function != null && value != "")
                    {
                        // what stands on the drawing: changed in the language shown, the others stay
                        TextEntity f = d.Function.FieldText("function");
                        LocText old = App.FindTranslationIn(p, App.Lib, f.Key);
                        List<string> langs = p.Languages.Count > 0 ? p.Languages.ToList() : new List<string> { App.Lang };
                        if (!langs.Contains(App.Lang)) langs.Add(App.Lang);
                        string first, key;
                        FieldsForm.TextFor(p, langs, langs.Select((l, i) => l == App.Lang ? value : old != null ? old.GetExact(l) : i == 0 ? f.Text : "").ToList(), out first, out key);
                        d.Function.SetField("function", first, key);
                    }
                    else if (withDesc.Count == 0) withDesc.Add(d.Main);
                    foreach (SymbolEntity s in withDesc) s.Description = value;
                }
                else if (name == "part")
                {
                    foreach (SymbolEntity s in d.Parts.Select(x => x.Symbol).Where(s => s != d.Main && s.Component != "")) s.Component = "";
                    d.Main.Component = value;
                }
            }
            finally { if (one) p.EndChanges(); }
            if (!one) return;
            if (Changed != null) Changed();
            BeginInvoke((Action)Fill);
        }
    }

    // =====================================================================
    //  Renumber devices
    // =====================================================================
    public class RenumberForm : Form
    {
        private readonly Project project;
        private readonly CheckedListBox prefixes = new CheckedListBox();
        private readonly RadioButton sequential = new RadioButton(), pageBased = new RadioButton();
        private readonly NumericUpDown start = new NumericUpDown();
        private readonly ListView preview = new ListView();
        public Dictionary<string, string> Plan = new Dictionary<string, string>();

        public RenumberForm(Project p)
        {
            project = p;
            Theme.Apply(this);
            Text = L.T("Renumber Devices");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(760, 520);
            MinimumSize = new Size(640, 420);

            Label intro = new Label
            {
                Text = L.T("New tags in drawing order: page by page, then column by column, then from top to bottom. All parts of a device get the same new tag. Terminals, reference arrows and tags that are not a letter + number keep their tags."),
                Dock = DockStyle.Top, Height = 56, Padding = new Padding(12, 10, 12, 0), ForeColor = Theme.SubText
            };
            Panel left = new Panel { Dock = DockStyle.Left, Width = 250, Padding = new Padding(12, 4, 6, 4) };
            Label lp = new Label { Text = L.T("Letters to renumber:"), Dock = DockStyle.Top, Height = 22 };
            prefixes.Dock = DockStyle.Fill;
            prefixes.CheckOnClick = true;
            List<Device> all = DeviceTools.Build(p).Where(d => !d.IsTerminal && !d.IsReference).ToList();
            foreach (var grp in all.GroupBy(d => d.Prefix).OrderBy(x => x.Key))
                prefixes.Items.Add(new PrefixItem { Prefix = grp.Key, Count = grp.Count() }, true);
            prefixes.ItemCheck += delegate { BeginInvoke((Action)UpdatePreview); };
            FlowLayoutPanel scheme = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 120, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            sequential.Text = L.T("One counter per letter (-K1, -K2 ...) from");
            sequential.AutoSize = true;
            sequential.Checked = true;
            start.Minimum = 0; start.Maximum = 99999; start.Value = 1; start.Width = 80;
            pageBased.Text = L.T("Page number + counter on the page (-K3.1, -K3.2 ...)");
            pageBased.AutoSize = true;
            pageBased.MaximumSize = new Size(230, 0);
            sequential.CheckedChanged += delegate { UpdatePreview(); };
            start.ValueChanged += delegate { UpdatePreview(); };
            scheme.Controls.AddRange(new Control[] { sequential, start, pageBased });
            left.Controls.Add(prefixes);
            left.Controls.Add(lp);
            left.Controls.Add(scheme);

            preview.Dock = DockStyle.Fill;
            preview.View = View.Details;
            preview.FullRowSelect = true;
            preview.Columns.Add(L.T("Now"), 140);
            preview.Columns.Add(L.T("New"), 140);
            preview.Columns.Add(L.T("Places"), 200);
            Panel right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 4, 12, 4) };
            right.Controls.Add(preview);

            Button ok = Ui.Btn(L.T("Renumber"), null, 120);
            Theme.Style(ok, true);
            ok.DialogResult = DialogResult.OK;
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, ok, cancel);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Controls.SetChildIndex(ok, 0);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(buttons);
            Controls.Add(intro);
            UpdatePreview();
        }

        private class PrefixItem
        {
            public string Prefix; public int Count;
            public override string ToString() { return (Prefix == "" ? L.T("(no letter)") : Prefix) + "   (" + Count + ")"; }
        }

        private void UpdatePreview()
        {
            List<string> chosen = new List<string>();
            for (int i = 0; i < prefixes.Items.Count; i++)
                if (prefixes.GetItemChecked(i)) chosen.Add(((PrefixItem)prefixes.Items[i]).Prefix);
            Plan = DeviceTools.PlanRenumber(project, chosen, pageBased.Checked, (int)start.Value);
            start.Enabled = sequential.Checked;
            preview.BeginUpdate();
            preview.Items.Clear();
            Dictionary<string, Device> byTag = DeviceTools.Build(project).GroupBy(d => d.Tag, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in Plan)
            {
                Device d;
                byTag.TryGetValue(kv.Key, out d);
                preview.Items.Add(new ListViewItem(new[] { kv.Key, kv.Value, d != null ? d.Places : "" }));
            }
            if (Plan.Count == 0) preview.Items.Add(new ListViewItem(new[] { L.T("nothing changes"), "", "" }));
            preview.EndUpdate();
        }
    }

    // =====================================================================
    //  Circuit macros
    // =====================================================================
    public class MacroSaveForm : Form
    {
        private readonly TextBox name = new TextBox(), category = new TextBox(), description = new TextBox();
        public string MacroName { get { return name.Text.Trim(); } }
        public string Category { get { return category.Text.Trim(); } }
        public string Description { get { return description.Text.Trim(); } }

        public MacroSaveForm(int parts, IEnumerable<string> categories)
        {
            Theme.Apply(this);
            Text = L.T("Save Selection as Macro");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ClientSize = new Size(520, 300);
            Label intro = new Label
            {
                Text = string.Format(L.T("The {0} selected part(s) are saved in the library and can be inserted on any page of any project (Library > Insert Macro). Inserted symbols get new tags."), parts),
                ForeColor = Theme.SubText
            };
            intro.SetBounds(14, 10, 490, 50);
            Controls.Add(intro);
            AddRow(L.T("Name:"), name, 68);
            AddRow(L.T("Group:"), category, 104);
            AddRow(L.T("Description:"), description, 140, 70);
            AutoCompleteStringCollection ac = new AutoCompleteStringCollection();
            ac.AddRange(categories.Where(c => c != "").Distinct().ToArray());
            category.AutoCompleteCustomSource = ac;
            category.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            category.AutoCompleteSource = AutoCompleteSource.CustomSource;
            Button ok = Ui.Btn(L.T("Save"), delegate
            {
                if (MacroName == "") { Ui.Error(this, L.T("Give the macro a name.")); return; }
                DialogResult = DialogResult.OK;
            }, 110);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            ok.SetBounds(290, 250, 110, 32);
            cancel.SetBounds(406, 250, 100, 32);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private void AddRow(string label, TextBox box, int y, int h = 0)
        {
            Label l = new Label { Text = label, AutoSize = false };
            l.SetBounds(14, y + 3, 110, 24);
            box.SetBounds(126, y, 380, h > 0 ? h : 26);
            if (h > 0) { box.Multiline = true; box.ScrollBars = ScrollBars.Vertical; }
            Controls.Add(l);
            Controls.Add(box);
        }
    }

    /// <summary>Choose a macro to insert, with a picture of it.</summary>
    public class MacroPickerForm : Form
    {
        private readonly SmartGrid table = new SmartGrid();
        private readonly Panel preview = new Panel();
        private readonly Label info = new Label();
        public MacroDef Selected;

        public MacroPickerForm()
        {
            Theme.Apply(this);
            Text = L.T("Insert Macro");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(900, 540);
            MinimumSize = new Size(700, 420);

            DataGridView g = table.Grid;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.MultiSelect = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            table.AddColumn("name", L.T("Macro"), 60, true);
            table.AddColumn("group", L.T("Group"), 25, true);
            table.AddColumn("parts", L.T("Parts"), 15, true);
            table.LayoutKey = "macros";
            g.SelectionChanged += delegate { Selected = g.CurrentRow != null ? g.CurrentRow.Tag as MacroDef : null; UpdateInfo(); preview.Invalidate(); };
            g.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && Selected != null) DialogResult = DialogResult.OK; };

            preview.Dock = DockStyle.Fill;
            preview.BackColor = Color.White;
            preview.Paint += PaintPreview;
            preview.Resize += delegate { preview.Invalidate(); };
            typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(preview, true, null);
            info.Dock = DockStyle.Bottom;
            info.Height = 62;
            info.Padding = new Padding(8, 6, 8, 4);
            info.ForeColor = Theme.SubText;
            Panel right = new Panel { Dock = DockStyle.Right, Width = 420, Padding = new Padding(6, 8, 12, 4) };
            right.Controls.Add(preview);
            right.Controls.Add(info);
            Panel left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 4, 4) };
            table.Dock = DockStyle.Fill;
            left.Controls.Add(table);

            Button ok = Ui.Btn(L.T("Insert"), delegate { if (Selected != null) DialogResult = DialogResult.OK; }, 110);
            Theme.Style(ok, true);
            Button del = Ui.Btn(L.T("Delete Macro"), delegate { DeleteSelected(); }, 130);
            Button folder = Ui.Btn(L.T("Open Macros Folder"), delegate
            {
                try { Directory.CreateDirectory(App.Lib.MacrosFolder); System.Diagnostics.Process.Start(App.Lib.MacrosFolder); }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }, 170);
            Button cancel = Ui.Btn(L.T("Close"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, ok, del, folder, cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(left);
            Controls.Add(right);
            Controls.Add(buttons);
            Fill();
        }

        private void Fill()
        {
            table.Grid.Rows.Clear();
            foreach (MacroDef m in App.Lib.Macros.Values.OrderBy(x => x.Category).ThenBy(x => x.Name.Get(App.Lang)))
            {
                int i = table.Grid.Rows.Add(m.Name.Get(App.Lang), m.Category, m.Entities.OfType<SymbolEntity>().Count());
                table.Grid.Rows[i].Tag = m;
            }
            table.RefreshCount();
            if (table.Grid.Rows.Count == 0)
                info.Text = L.T("No macros yet. Select parts of a drawing and use Edit > Save Selection as Macro.");
        }

        private void UpdateInfo()
        {
            if (Selected == null) return;
            string d = Selected.Description.Get(App.Lang);
            info.Text = (d != "" ? d + "\n" : "") + string.Join(", ", Selected.Entities.OfType<SymbolEntity>().Where(s => s.Tag != "").Select(s => s.Tag).Distinct());
        }

        private void DeleteSelected()
        {
            if (Selected == null) return;
            if (!Ui.Confirm(this, string.Format(L.T("Delete the macro \"{0}\" from the library?"), Selected.Name.Get(App.Lang)))) return;
            try { MacroTools.Delete(App.Lib, Selected); }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
            Selected = null;
            Fill();
            preview.Invalidate();
        }

        private void PaintPreview(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            if (Selected == null || Selected.Entities.Count == 0) return;
            RectangleF b = Selected.Bounds;
            b.Inflate(8, 8);
            float scale = Math.Min(preview.ClientSize.Width / b.Width, preview.ClientSize.Height / b.Height);
            scale = Math.Min(scale, 8f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.TranslateTransform((preview.ClientSize.Width - b.Width * scale) / 2, (preview.ClientSize.Height - b.Height * scale) / 2);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-b.Left, -b.Top);
            foreach (Entity en in Selected.Entities)
                Renderer.DrawEntity(g, en, false, en is WireEntity ? Renderer.WireWidth : Renderer.LineWidth, Color.Black);
        }
    }

    // =====================================================================
    //  PLC I/O pages from a list
    // =====================================================================
    public class PlcIoForm : Form
    {
        private readonly CopyGrid grid = new CopyGrid();
        private readonly TextBox plcTag = new TextBox(), partNo = new TextBox(), strip = new TextBox(), plus = new TextBox(), minus = new TextBox();
        private readonly ComboBox perPage = new ComboBox(), inSym = new ComboBox(), outSym = new ComboBox();
        private readonly CheckBox octal = new CheckBox(), wireNo = new CheckBox(), cards = new CheckBox();
        private readonly Label count = new Label();

        public PlcIoForm(Project p)
        {
            Theme.Apply(this);
            Text = L.T("PLC Inputs / Outputs from a List");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(1020, 640);
            MinimumSize = new Size(860, 520);

            Label intro = new Label
            {
                Text = L.T("Paste the I/O list from Excel into the table (Ctrl+V or the button), or load a CSV file. Columns: address (X0, Y0, I0.0 ...), description, tag (-B1, -S2, -Y3 ...), symbol (optional). An empty address continues from the line above. One page per 8 (or 16) addresses; inputs and outputs get their own pages."),
                Dock = DockStyle.Top, Height = 56, Padding = new Padding(12, 10, 12, 0), ForeColor = Theme.SubText
            };

            grid.Dock = DockStyle.Fill;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.RowHeadersWidth = 30;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.Columns.Add("addr", L.T("Address"));
            grid.Columns.Add("desc", L.T("Description"));
            grid.Columns.Add("tag", L.T("Tag"));
            grid.Columns.Add("sym", L.T("Symbol (optional)"));
            grid.Columns[0].FillWeight = 14; grid.Columns[1].FillWeight = 50; grid.Columns[2].FillWeight = 14; grid.Columns[3].FillWeight = 22;
            grid.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete && !grid.IsCurrentCellInEditMode)
                {
                    foreach (DataGridViewCell c in grid.SelectedCells) c.Value = null;
                    e.Handled = true;
                }
            };
            grid.OwnPaste = delegate { PasteInto(grid.CurrentCell != null ? grid.CurrentCell.RowIndex : 0, grid.CurrentCell != null ? grid.CurrentCell.ColumnIndex : 0); };
            grid.RowsAdded += delegate { UpdateCount(); };
            grid.RowsRemoved += delegate { UpdateCount(); };
            grid.CellEndEdit += delegate { UpdateCount(); };

            // settings on the right
            TableLayoutPanel set = new TableLayoutPanel { Dock = DockStyle.Right, Width = 330, ColumnCount = 2, Padding = new Padding(8, 4, 12, 4), AutoScroll = true };
            set.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            set.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            plcTag.Text = PlcTagSuggestion(p);
            strip.Text = "-X2";
            plus.Text = "24V";
            minus.Text = "0V";
            perPage.DropDownStyle = ComboBoxStyle.DropDownList;
            perPage.Items.AddRange(new object[] { "8", "16" });
            perPage.SelectedIndex = 0;
            List<string> ids = App.Lib.Listed.Where(d => d.ProjectFolder == "" && (d.Pins.Count == 2 || d.Pins.Count == 3) && new[] { "Contacts", "Sensors", "Loads", "Signalling", "Relays", "User" }.Any(g => d.Category.EndsWith("/" + g, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(d => d.Name.Get(App.Lang)).Select(d => d.Id).ToList();
            foreach (ComboBox c in new[] { inSym, outSym })
            {
                c.DropDownStyle = ComboBoxStyle.DropDownList;
                foreach (string id in ids) c.Items.Add(new SymItem(id));
            }
            Select(inSym, "contact_no_s");
            Select(outSym, "relay_coil_24vdc");
            octal.Text = L.T("Mitsubishi addresses (X0..X7, X10 ...)");
            octal.Checked = true;
            octal.AutoSize = true;
            wireNo.Text = L.T("Address as wire number");
            wireNo.Checked = true;
            wireNo.AutoSize = true;
            cards.Text = L.T("Whole PLC cards, as on Kaban's sheets (FX5-16EX / FX5-16EYT, 16 points a page)");
            cards.Checked = App.Lib.FindSymbol("plc_fx5_16ex_es") != null && App.Lib.FindSymbol("plc_fx5_16eyt_ess") != null;
            cards.Visible = cards.Checked;
            cards.AutoSize = true;
            cards.MaximumSize = new Size(300, 0);
            EventHandler byCard = delegate { perPage.Enabled = strip.Enabled = !cards.Checked; };
            cards.CheckedChanged += byCard;
            byCard(null, null);
            set.Controls.Add(cards); set.SetColumnSpan(cards, 2);
            Row(set, L.T("PLC tag:"), plcTag);
            Row(set, L.T("PLC part number:"), partNo);
            Row(set, L.T("Addresses per page:"), perPage);
            Row(set, L.T("Terminal strip (empty = none):"), strip);
            Row(set, L.T("Supply (+):"), plus);
            Row(set, L.T("Supply (0V):"), minus);
            Row(set, L.T("Input symbol:"), inSym);
            Row(set, L.T("Output symbol:"), outSym);
            set.Controls.Add(octal); set.SetColumnSpan(octal, 2);
            set.Controls.Add(wireNo); set.SetColumnSpan(wireNo, 2);
            Label symHint = new Label
            {
                Text = L.T("Without a symbol column the tag letter chooses: -B sensor, -S push button, -K contact; outputs -Y valve coil, -H lamp, -K / -Q contactor coil."),
                AutoSize = true, MaximumSize = new Size(300, 0), ForeColor = Theme.SubText, Margin = new Padding(3, 10, 3, 3)
            };
            set.Controls.Add(symHint); set.SetColumnSpan(symHint, 2);

            Button paste = Ui.Btn(L.T("Paste from Clipboard"), delegate { PasteInto(grid.Rows.Count > 1 ? grid.Rows.Count - 1 : 0, 0); }, 170);
            Button load = Ui.Btn(L.T("Load CSV..."), delegate { LoadCsv(); }, 120);
            Button clear = Ui.Btn(L.T("Clear"), delegate { grid.Rows.Clear(); }, 90);
            Button ok = Ui.Btn(L.T("Draw Pages"), delegate
            {
                if (Rows().Count == 0) { Ui.Error(this, L.T("The list is empty.")); return; }
                DialogResult = DialogResult.OK;
            }, 130);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            count.AutoSize = true;
            count.Margin = new Padding(12, 10, 3, 3);
            count.ForeColor = Theme.SubText;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, ok, cancel, paste, load, clear, count);
            CancelButton = cancel;
            Panel center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 4, 4) };
            center.Controls.Add(grid);
            Controls.Add(center);
            Controls.Add(set);
            Controls.Add(buttons);
            Controls.Add(intro);
            UpdateCount();
        }

        private class SymItem
        {
            public readonly string Id;
            public SymItem(string id) { Id = id; }
            public override string ToString() { SymbolDef d = App.Lib.FindSymbol(Id); return d != null ? d.Name.Get(App.Lang) + "  (" + Id + ")" : Id; }
        }

        private static void Select(ComboBox c, string id)
        {
            for (int i = 0; i < c.Items.Count; i++) if (((SymItem)c.Items[i]).Id == id) { c.SelectedIndex = i; return; }
            if (c.Items.Count > 0) c.SelectedIndex = 0;
        }

        private static void Row(TableLayoutPanel t, string label, Control c)
        {
            Label l = new Label { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(3, 4, 3, 3);
            t.Controls.Add(l);
            t.Controls.Add(c);
        }

        private static string PlcTagSuggestion(Project p)
        {
            // the card after the last one: U31 -> U32
            string card = p.Pages.SelectMany(g => g.Entities.OfType<SymbolEntity>()).Where(x => x.Symbol.StartsWith("plc_fx5", StringComparison.OrdinalIgnoreCase) && x.Tag != "").Select(x => x.Tag).OrderBy(Reports.Natural).LastOrDefault();
            if (card != null) return WireTools.NextLabel(card, null);
            Device plc = DeviceTools.Build(p).FirstOrDefault(d => d.Parts.Any(x => x.Symbol.Symbol == "plc_module"));
            return plc != null ? plc.Tag : p.NextTag("-A");
        }

        private void UpdateCount()
        {
            List<IoRow> rows = Rows();
            count.Text = string.Format(L.T("{0} inputs, {1} outputs"), rows.Count(r => !PlcIo.IsOutput(r)), rows.Count(r => PlcIo.IsOutput(r)));
        }

        private void PasteInto(int row, int col)
        {
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (Exception) { return; }
            if (string.IsNullOrEmpty(text)) return;
            List<IoRow> parsed = PlcIo.Parse(text);
            List<string[]> lines = TableClip.Read(text);
            bool header = parsed.Count < lines.Count(l => l.Any(x => x.Trim() != ""));
            if (header || col == 0) { foreach (IoRow r in parsed) AddRow(r); }
            else
            {
                // plain cells pasted from the current cell on
                foreach (string[] cells in lines)
                {
                    while (row >= grid.Rows.Count - 1) grid.Rows.Add();
                    for (int i = 0; i < cells.Length && col + i < grid.Columns.Count; i++) grid.Rows[row].Cells[col + i].Value = cells[i].Trim();
                    row++;
                }
            }
            UpdateCount();
        }

        private void AddRow(IoRow r)
        {
            grid.Rows.Add(r.Address, r.Description, r.Tag, r.Symbol);
        }

        private void LoadCsv()
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = L.T("I/O list") + " (*.csv;*.txt)|*.csv;*.txt|" + L.T("All files") + "|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string text = File.ReadAllText(d.FileName, Encoding.UTF8);
                    if (text.IndexOf('�') >= 0) text = File.ReadAllText(d.FileName, Encoding.GetEncoding(1254));
                    foreach (IoRow r in PlcIo.Parse(text)) AddRow(r);
                }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
            UpdateCount();
        }

        public List<IoRow> Rows()
        {
            List<IoRow> rows = new List<IoRow>();
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow) continue;
                Func<int, string> v = i => Convert.ToString(r.Cells[i].Value ?? "").Trim();
                IoRow io = new IoRow { Address = v(0), Description = v(1), Tag = v(2), Symbol = v(3) };
                if (io.Address == "" && io.Description == "" && io.Tag == "") continue;
                rows.Add(io);
            }
            return rows;
        }

        public IoSettings Settings()
        {
            return new IoSettings
            {
                PlcTag = plcTag.Text.Trim(), PartNo = partNo.Text.Trim(), PerPage = perPage.SelectedIndex == 1 ? 16 : 8,
                Octal = octal.Checked, TerminalStrip = strip.Text.Trim().TrimEnd(':'), Plus = plus.Text.Trim(), Minus = minus.Text.Trim(),
                AddressAsWireNumber = wireNo.Checked, Cards = cards.Checked, Lang = App.Lang,
                InputSymbol = inSym.SelectedItem is SymItem ? ((SymItem)inSym.SelectedItem).Id : "contact_no_s",
                OutputSymbol = outSym.SelectedItem is SymItem ? ((SymItem)outSym.SelectedItem).Id : "relay_coil_24vdc"
            };
        }
    }

    // =====================================================================
    //  Cables
    // =====================================================================
    /// <summary>The cables of the project: tag, part number, type, cores, length; used cores and pages are counted from the wires.</summary>
    public class CablesForm : Form
    {
        private readonly Project project;
        private readonly CopyGrid grid = new CopyGrid();

        public CablesForm(Project p)
        {
            project = p;
            Theme.Apply(this);
            Text = L.T("Cables");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(940, 480);
            MinimumSize = new Size(700, 360);
            Label intro = new Label
            {
                Text = L.T("One line per cable. Put wires into a cable with the right mouse button (Put Wires in a Cable...) or in Properties (Cable, Core). The cable list (Tools > Generate Lists) shows every core with the devices it connects."),
                Dock = DockStyle.Top, Height = 46, Padding = new Padding(12, 10, 12, 0), ForeColor = Theme.SubText
            };
            grid.Dock = DockStyle.Fill;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.RowHeadersWidth = 30;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.Columns.Add("tag", L.T("Cable tag"));
            grid.Columns.Add("part", L.T("Part number"));
            grid.Columns.Add("type", L.T("Type"));
            grid.Columns.Add("cores", L.T("Cores"));
            grid.Columns.Add("length", L.T("Length"));
            grid.Columns.Add("used", L.T("Used cores"));
            grid.Columns.Add("pages", L.T("Pages"));
            float[] w = { 12, 16, 30, 8, 10, 10, 14 };
            for (int i = 0; i < w.Length; i++) grid.Columns[i].FillWeight = w[i];
            grid.KeyColumns = new[] { "tag" };
            grid.Columns["used"].ReadOnly = true;
            grid.Columns["pages"].ReadOnly = true;
            grid.Columns["used"].DefaultCellStyle.ForeColor = Theme.SubText;
            grid.Columns["pages"].DefaultCellStyle.ForeColor = Theme.SubText;
            // cables that wires name but that are not defined yet are offered too
            HashSet<string> tags = new HashSet<string>(p.Cables.Select(c => c.Tag), StringComparer.OrdinalIgnoreCase);
            List<CableDef> rows = p.Cables.Select(c => new CableDef { Tag = c.Tag, PartNo = c.PartNo, Type = c.Type, Cores = c.Cores, Length = c.Length }).ToList();
            foreach (Page pg in p.Pages)
                foreach (WireEntity wire in pg.Entities.OfType<WireEntity>())
                    if (wire.Cable != "" && tags.Add(wire.Cable)) rows.Add(new CableDef { Tag = wire.Cable });
            foreach (CableDef c in rows)
                grid.Rows.Add(c.Tag, c.PartNo, c.Type, c.Cores > 0 ? c.Cores.ToString() : "", c.Length, Reports.CoresUsed(p, c.Tag), PagesOf(c.Tag));
            Button ok = Ui.Btn(L.T("OK"), delegate { if (Apply()) DialogResult = DialogResult.OK; }, 110);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            Button add = Ui.Btn(L.T("New Cable"), delegate
            {
                int n = 1;
                while (grid.Rows.Cast<DataGridViewRow>().Any(r => string.Equals(Convert.ToString(r.Cells[0].Value), "-W" + n, StringComparison.OrdinalIgnoreCase))) n++;
                grid.Rows.Add("-W" + n, "", "", "", "", 0, "");
            }, 120);
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, ok, cancel, add);
            CancelButton = cancel;
            Panel center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
            center.Controls.Add(grid);
            Controls.Add(center);
            Controls.Add(buttons);
            Controls.Add(intro);
        }

        private string PagesOf(string tag)
        {
            return string.Join(", ", project.Pages.Where(pg => pg.Entities.OfType<WireEntity>().Any(w => string.Equals(w.Cable, tag, StringComparison.OrdinalIgnoreCase))).Select(pg => pg.Id));
        }

        private bool Apply()
        {
            List<CableDef> list = new List<CableDef>();
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow) continue;
                Func<int, string> v = i => Convert.ToString(r.Cells[i].Value ?? "").Trim();
                if (v(0) == "") continue;
                if (list.Any(c => string.Equals(c.Tag, v(0), StringComparison.OrdinalIgnoreCase))) { Ui.Error(this, string.Format(L.T("Cable {0} is in the list twice."), v(0))); return false; }
                int cores;
                int.TryParse(v(3), out cores);
                list.Add(new CableDef { Tag = v(0), PartNo = v(1), Type = v(2), Cores = Math.Max(0, cores), Length = v(4) });
            }
            bool changed = Json.WriteCompact(list.Select(c => (object)c.ToJson()).ToList()) != Json.WriteCompact(project.Cables.Select(c => (object)c.ToJson()).ToList());
            if (changed)
            {
                project.Cables.Clear();
                project.Cables.AddRange(list);
                project.Modified = true;
            }
            return true;
        }
    }
}
