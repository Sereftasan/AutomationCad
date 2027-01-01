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
    /// A component of the library opened to be changed: its drawing on an empty sheet with the drawing's own tools, its connection
    /// points as red rings that are moved like every other part, its name and group at the right. Saved, the drawings that use
    /// it stay as they are, follow the change, or the change becomes a component of its own (ComponentSaveForm).
    /// </summary>
    public class ComponentEditForm : Form
    {
        private readonly SymbolDef def;
        private readonly Project owner;
        private readonly Project sheet = new Project { SheetWidth = 420, SheetHeight = 297 };
        private readonly Page page = new Page { Id = "1" };
        private readonly PointF at;
        private readonly CadCanvas canvas = new CadCanvas { Bare = true, ShowGrid = true, ShowPins = false };
        private readonly TextBox nameBox = new TextBox(), prefixBox = new TextBox();
        private readonly ComboBox groupBox = new ComboBox();
        private readonly TextBox valueBox = new TextBox();                // what the value under the tag is called; empty: none
        private readonly CheckBox namesBox = new CheckBox();
        private readonly DataGridView pinGrid = new CopyGrid();
        private readonly Dictionary<CadTool, ToolStripButton> tools = new Dictionary<CadTool, ToolStripButton>();
        private readonly List<string> pinIds = new List<string>();        // the entity of each pin the component has now
        private readonly List<Page> uses;
        private bool filling;
        private readonly Dictionary<string, LocText> fieldNames;           // the plain names of its texts to fill in

        /// <summary>The project's drawing changed too (places moved to the earlier or the new drawing).</summary>
        public bool ProjectChanged { get; private set; }
        public string SavedId { get; private set; }
        public string Message { get; private set; }

        public ComponentEditForm(SymbolDef d, Project p)
        {
            def = d;
            owner = p;
            fieldNames = d.FieldNames.ToDictionary(x => x.Key, x => x.Value);
            Message = "";
            Theme.Apply(this);
            Text = L.T("Edit Component") + " - " + d.Name.Get(L.Lang);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = false;
            ClientSize = new Size(1180, 740);
            MinimumSize = new Size(900, 560);
            KeyPreview = true;
            AddPinSymbol();

            // the component stands on the grid in the middle of the sheet
            RectangleF b = d.LocalBounds;
            at = new PointF((float)Math.Round((210 - b.X - b.Width / 2) / 10) * 10, (float)Math.Round((148 - b.Y - b.Height / 2) / 10) * 10);
            foreach (Entity g in d.Graphics)
            {
                if (g is RawEntity) continue;
                Entity c = g.Clone();
                c.Id = "";
                TextEntity t = c as TextEntity;
                if (t != null && t.Field != "" && t.Text == "" && t.Key == "") t.Text = "[" + FieldsForm.Caption(d, t.Field) + "]";
                c.Move(at.X, at.Y);
                c.Id = page.NewId();
                page.Entities.Add(c);
            }
            foreach (PinDef q in d.Pins)
            {
                SymbolEntity s = new SymbolEntity { Symbol = ComponentStore.PinId, X = at.X + q.X, Y = at.Y + q.Y, Tag = q.Name, Id = page.NewId() };
                if (q.Color != "") s.SetColor(0, q.Color);
                page.Entities.Add(s);
                pinIds.Add(s.Id);
            }
            sheet.Pages.Add(page);
            uses = p == null ? new List<Page>() : p.Pages.Where(x => x.LoadError == null).SelectMany(x => x.Entities.OfType<SymbolEntity>().Where(s => string.Equals(s.Symbol, d.Id, StringComparison.OrdinalIgnoreCase)).Select(s => x)).ToList();

            // ----- tools
            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Renderer = new ModernRenderer(), BackColor = Theme.Surface, Padding = new Padding(6, 4, 6, 4), ImageScalingSize = new Size(20, 20) };
            Tool(bar, CadTool.Select, "select", L.T("Select"));
            Tool(bar, CadTool.Line, "line", L.T("Line"));
            Tool(bar, CadTool.Rect, "rect", L.T("Rectangle"));
            Tool(bar, CadTool.Circle, "circle", L.T("Circle"));
            Tool(bar, CadTool.Text, "text", L.T("Text"));
            ToolStripButton pin = new ToolStripButton(L.T("Connection point"), Icons.Get("open_ends", 20), delegate { canvas.StartPlaceSymbol(ComponentStore.PinId); }) { ToolTipText = L.T("A new connection point: click where a wire is to connect") };
            bar.Items.Add(pin);
            tools[CadTool.Symbol] = pin;
            bar.Items.Add(new ToolStripButton(L.T("Text to fill in"), Icons.Get("tag", 20), delegate { AddField(); }) { ToolTipText = L.T("A place for a text that each placed component fills in for itself: its function, its rating, its model") });
            Tool(bar, CadTool.Trim, "trim", L.T("Trim"));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Theme.IconButton("rotate_cw", L.T("Rotate (R)"), delegate { canvas.RotateSelection(true); }, 20));
            bar.Items.Add(Theme.IconButton("mirror", L.T("Mirror (M)"), delegate { canvas.MirrorSelection(); }, 20));
            bar.Items.Add(Theme.IconButton("delete", L.T("Delete"), delegate { canvas.DeleteSelection(); }, 20));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Theme.IconButton("undo", L.T("Undo"), delegate { canvas.Undo(); }, 20));
            bar.Items.Add(Theme.IconButton("redo", L.T("Redo"), delegate { canvas.Redo(); }, 20));
            bar.Items.Add(Theme.IconButton("zoom_fit", L.T("Show all of it"), delegate { ShowAll(); }, 20));

            // ----- the drawing
            canvas.SnapEnabled = true;
            canvas.SnapStep = 0.5f;
            canvas.GridStep = 2.5f;
            canvas.EditText = Ask;
            canvas.NewText = delegate(TextEntity t) { return AskText(t); };
            canvas.ToolChanged += delegate { foreach (var kv in tools) kv.Value.Checked = kv.Key == canvas.Tool; };
            canvas.PageChanged += delegate { NameNewPins(); FillPins(); };
            canvas.SelectionChanged += delegate { MarkPins(); };

            // ----- right side
            Panel right = new Panel { Width = 380, Padding = new Padding(14, 10, 14, 10), BackColor = Theme.Window };
            TableLayoutPanel fields = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(0, 0, 0, 6) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Field(fields, L.T("Name:"), nameBox);
            Field(fields, L.T("Category:"), groupBox);
            Field(fields, L.T("Tag prefix:"), prefixBox);
            Field(fields, L.T("Value:"), valueBox);
            new ToolTip().SetToolTip(valueBox, L.T("What each placed one can say under its tag, e.g. Rated current (10A) or Power (1.5kW). Empty: it has no value."));
            valueBox.Text = d.ValueName != null ? d.ValueName.Get(L.Lang) : "";
            foreach (string c in App.Lib.Listed.Select(s => s.Category).Where(c => c != "").Distinct().OrderBy(c => c)) groupBox.Items.Add(c);
            nameBox.Text = d.Name.Get(L.Lang);
            groupBox.Text = d.Category;
            prefixBox.Text = d.TagPrefix;
            namesBox.Text = L.T("Show the names of the connection points");
            namesBox.AutoSize = false;
            namesBox.Height = 28;
            namesBox.Checked = d.ShowPinNames;

            Label pins = new Label { Text = L.T("Connection points"), Height = 30, TextAlign = ContentAlignment.BottomLeft, Font = Theme.FontBold };
            pinGrid.AllowUserToAddRows = false;
            pinGrid.AllowUserToDeleteRows = false;
            pinGrid.RowHeadersVisible = false;
            pinGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            pinGrid.BackgroundColor = Theme.Surface;
            pinGrid.BorderStyle = BorderStyle.None;
            pinGrid.GridColor = Theme.Border;
            pinGrid.EnableHeadersVisualStyles = false;
            pinGrid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Window;
            pinGrid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            pinGrid.ColumnHeadersDefaultCellStyle.Font = Theme.FontBold;
            pinGrid.DefaultCellStyle.BackColor = Theme.Surface;
            pinGrid.DefaultCellStyle.ForeColor = Theme.Text;
            pinGrid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            pinGrid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            pinGrid.Columns.Add("name", L.T("Name"));
            pinGrid.Columns.Add("color", L.T("Cable colour"));
            pinGrid.Columns.Add("x", "X mm");
            pinGrid.Columns.Add("y", "Y mm");
            pinGrid.Columns[0].FillWeight = 110;
            pinGrid.Columns[1].FillWeight = 130;
            ColorCells.Use(pinGrid, 1, row => PinEdited(pinGrid, new DataGridViewCellEventArgs(1, row)));
            foreach (DataGridViewColumn c in pinGrid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            pinGrid.CellEndEdit += PinEdited;
            pinGrid.CellClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && !filling) canvas.SelectById((string)pinGrid.Rows[e.RowIndex].Tag); };

            List<string> on = uses.Select(x => Xref.Short(x.Id)).Distinct().ToList();
            Label used = new Label
            {
                Height = 44, ForeColor = Theme.SubText, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
                Text = uses.Count == 0 ? L.T("Not used in this project.") : string.Format(L.T("Used {0} times in this project, on page {1}"), uses.Count, string.Join(", ", on.Take(12)) + (on.Count > 12 ? " ..." : ""))
            };
            Button save = Ui.Btn(L.T("Save..."), delegate { Save(); }, 110, true);
            Button cancel = Ui.Btn(L.T("Cancel"), delegate { DialogResult = DialogResult.Cancel; }, 100);
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, save);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(right, fields, DockStyle.Top);
            Ui.Add(right, namesBox, DockStyle.Top);
            Ui.Add(right, pins, DockStyle.Top);
            Ui.Add(right, buttons, DockStyle.Bottom);
            Ui.Add(right, used, DockStyle.Bottom);
            Ui.Add(right, pinGrid, DockStyle.Fill);
            pinGrid.BringToFront();

            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, right, DockStyle.Right);
            Ui.Add(this, canvas, DockStyle.Fill);
            canvas.BringToFront();

            canvas.SetPage(sheet, page);
            tools[CadTool.Select].Checked = true;
            FillPins();
            Shown += delegate { ShowAll(); canvas.Focus(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (DialogResult != DialogResult.OK && page.Undo.Count > 0 && !Ui.Confirm(this, L.T("Close without saving the changes?"))) { e.Cancel = true; DialogResult = DialogResult.None; }
            };
        }

        private static void AddPinSymbol()
        {
            if (App.Lib.FindSymbol(ComponentStore.PinId) != null) return;
            SymbolDef d = new SymbolDef { Id = ComponentStore.PinId, Retired = true, TagX = 1.3f, TagY = -0.8f, TagSize = 2.2f };
            d.Name.Set("en", "Connection point");
            d.Graphics.Add(new CircleEntity { X = 0, Y = 0, R = 0.9f, Color = "#DC3232", Width = 0.35f });
            d.Pins.Add(new PinDef());
            App.Lib.Symbols[d.Id] = d;
        }

        private void Tool(ToolStrip bar, CadTool tool, string icon, string tip)
        {
            ToolStripButton b = Theme.IconButton(icon, tip, delegate { canvas.SetTool(tool); canvas.Focus(); }, 20);
            tools[tool] = b;
            bar.Items.Add(b);
        }

        private static void Field(TableLayoutPanel t, string label, Control box)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = false, Height = 28, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(3, 4, 3, 4);
            t.Controls.Add(box);
        }

        private void ShowAll() { if (page.Entities.Count > 0) canvas.ZoomTo(page.Entities.Select(e => e.Bounds()).Aggregate((a, b) => Geo.Union(a, b, true))); }

        /// <summary>A new text to fill in: which one it is; it lands beside the drawing and is pulled to its place.</summary>
        private void AddField()
        {
            HashSet<string> have = new HashSet<string>(page.Entities.OfType<TextEntity>().Where(t => t.Field != "").Select(t => t.Field), StringComparer.OrdinalIgnoreCase);
            ContextMenuStrip m = new ContextMenuStrip();
            foreach (string f in new[] { "function", "rating", "model", "cable" })
            {
                string field = f;
                if (!have.Contains(f)) m.Items.Add(new ToolStripMenuItem(FieldsForm.Caption(def, f), null, delegate { PutField(field, null); }));
            }
            m.Items.Add(new ToolStripMenuItem(L.T("Other..."), null, delegate
            {
                string v = InputBox.Show(this, L.T("Text to fill in"), L.T("What is the text called? (for example: Setting)"), "");
                if (string.IsNullOrWhiteSpace(v)) return;
                string id = v.Trim().ToLowerInvariant();
                if (have.Contains(id)) return;
                LocText n = new LocText();
                n.Set(L.Lang, v.Trim());
                PutField(id, n);
            }));
            Theme.Roomy(m.Items);
            m.Show(Cursor.Position);
        }

        private void PutField(string field, LocText name)
        {
            if (name != null) fieldNames[field] = name;
            RectangleF b = page.Entities.Select(e => e.Bounds()).Aggregate((a, c) => Geo.Union(a, c, true));
            TextEntity t = new TextEntity { Id = page.NewId(), Field = field, Text = "[" + (name != null ? name.Get(L.Lang) : FieldsForm.Caption(def, field)) + "]", Size = 3, X = (float)Math.Round(b.Right + 2), Y = (float)Math.Round((b.Top + b.Bottom) / 2) };
            page.Entities.Add(t);
            canvas.CommitChange();
            canvas.SetTool(CadTool.Select);
            canvas.SelectById(t.Id);
            canvas.Focus();
        }

        private void Ask(TextEntity t) { if (AskText(t)) canvas.CommitChange(); }

        private bool AskText(TextEntity t)
        {
            string v = InputBox.Show(this, L.T("Text"), t.Field != "" ? L.T("Each placed component fills this text in for itself. What stands here until then:") : L.T("Text:"), t.Text, true);
            if (v == null || v.Trim() == "") return false;
            t.Text = v.TrimEnd();
            t.Key = "";
            return true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (canvas.Focused)
            {
                switch (keyData)
                {
                    case Keys.Control | Keys.Z: canvas.Undo(); return true;
                    case Keys.Control | Keys.Y: canvas.Redo(); return true;
                    case Keys.Control | Keys.A: canvas.SelectAll(); return true;
                    case Keys.Control | Keys.C: canvas.CopySelection(); return true;
                    case Keys.Control | Keys.V: canvas.Paste(); return true;
                }
            }
            if (keyData == (Keys.Control | Keys.S)) { Save(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ------------------------------------------------------------ connection points
        private List<SymbolEntity> Pins()
        {
            List<SymbolEntity> all = page.Entities.OfType<SymbolEntity>().Where(s => s.Symbol == ComponentStore.PinId).ToList();
            return all.OrderBy(s => { int i = pinIds.IndexOf(s.Id); return i < 0 ? int.MaxValue : i; }).ToList();
        }

        private void NameNewPins()
        {
            List<SymbolEntity> pins = Pins();
            bool any = false;
            foreach (SymbolEntity s in pins.Where(s => s.Tag == "" && !pinIds.Contains(s.Id)))
            {
                int n = 1;
                while (pins.Any(x => x.Tag == n.ToString())) n++;
                s.Tag = n.ToString();
                any = true;
            }
            if (any) page.Snapshot = Json.WriteCompact(page.ToJson());
        }

        private void FillPins()
        {
            filling = true;
            pinGrid.Rows.Clear();
            foreach (SymbolEntity s in Pins())
                pinGrid.Rows[pinGrid.Rows.Add(s.Tag, WireColor.Text(s.ColorAt(0), L.Lang), Json.Num(Math.Round(s.X - at.X, 2)), Json.Num(Math.Round(s.Y - at.Y, 2)))].Tag = s.Id;
            pinGrid.ClearSelection();
            filling = false;
            MarkPins();
        }

        private void MarkPins()
        {
            if (pinGrid.IsCurrentCellInEditMode) return;
            HashSet<string> ids = new HashSet<string>(canvas.Selection.Select(e => e.Id));
            foreach (DataGridViewRow r in pinGrid.Rows) foreach (DataGridViewCell c in r.Cells) c.Selected = ids.Contains((string)r.Tag);
        }

        private void PinEdited(object sender, DataGridViewCellEventArgs e)
        {
            if (filling || e.RowIndex < 0) return;
            SymbolEntity s = page.Entities.OfType<SymbolEntity>().FirstOrDefault(x => x.Id == (string)pinGrid.Rows[e.RowIndex].Tag);
            if (s == null) return;
            string v = Convert.ToString(pinGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value ?? "").Trim();
            float n;
            if (e.ColumnIndex == 0) s.Tag = v;
            else if (e.ColumnIndex == 1) s.SetColor(0, WireColor.Keep(v));
            else if (float.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n))
            {
                if (e.ColumnIndex == 2) s.X = at.X + n; else s.Y = at.Y + n;
            }
            BeginInvoke((Action)delegate { canvas.CommitChange(); FillPins(); });
        }

        // ------------------------------------------------------------ saving
        /// <summary>The component as it is drawn now. map: which of its pins each of the present ones is, -1: it was deleted.</summary>
        public SymbolDraft Draft(out List<int> map)
        {
            string value = valueBox.Text.Trim(), had = def.ValueName != null ? def.ValueName.Get(L.Lang) : "";
            if (value != had)
            {
                LocText n = had != "" && value != "" ? def.ValueName.Clone() : new LocText();
                if (value == "") fieldNames.Remove(SymbolEntity.ValueField); else { n.Set(L.Lang, value); fieldNames[SymbolEntity.ValueField] = n; }
            }
            SymbolDraft d = new SymbolDraft
            {
                Id = def.Id, Name = nameBox.Text.Trim(), ExistingName = def.Name.Clone(), Category = groupBox.Text.Trim(), TagPrefix = prefixBox.Text.Trim(), ShowPinNames = namesBox.Checked,
                Unique = def.Unique, FieldNames = fieldNames, HasTagPos = true, TagX = def.TagX, TagY = def.TagY, TagAlign = def.TagAlign, TagSize = def.TagSize, TagBold = def.TagBold, Rev = def.Rev, Card = def.Card, Placings = def.Placings
            };
            foreach (Entity e in page.Entities)
            {
                if (e is SymbolEntity || e is RawEntity) continue;
                Entity c;
                WireEntity w = e as WireEntity;
                if (w != null) { LineEntity l = new LineEntity { Style = w.Style, Width = w.Width, Color = w.Color }; l.Points.AddRange(w.Points); c = l; }
                else c = e.Clone();
                c.Move(-at.X, -at.Y);
                c.Opt = "";
                TextEntity t = c as TextEntity;
                if (t != null && t.Field != "" && t.Text.StartsWith("[") && t.Text.EndsWith("]")) t.Text = "";
                d.Graphics.Add(c);
            }
            List<SymbolEntity> pins = Pins();
            map = pinIds.Select(id => pins.FindIndex(s => s.Id == id)).ToList();
            foreach (SymbolEntity s in pins)
            {
                PinDef p = new PinDef { Color = s.ColorAt(0), Name = s.Tag ?? "", Spare = def.Pins.Any(q => q.Spare && q.Name == (s.Tag ?? "")), X = (float)Math.Round(s.X - at.X, 3), Y = (float)Math.Round(s.Y - at.Y, 3) };
                int i = pinIds.IndexOf(s.Id);
                if (i >= 0 && def.Pins[i].HasLabelPos)
                {
                    // the name goes with its point
                    p.HasLabelPos = true;
                    p.LabelX = def.Pins[i].LabelX + p.X - def.Pins[i].X;
                    p.LabelY = def.Pins[i].LabelY + p.Y - def.Pins[i].Y;
                }
                d.Pins.Add(p);
            }
            return d;
        }

        private void Save()
        {
            pinGrid.EndEdit();
            if (nameBox.Text.Trim() == "") { Ui.Error(this, L.T("The component needs a name.")); nameBox.Focus(); return; }
            List<int> map;
            SymbolDraft d = Draft(out map);
            if (d.Graphics.Count == 0 && d.Pins.Count == 0) { Ui.Error(this, L.T("Nothing is drawn.")); return; }
            List<string> twice = d.Pins.Select(p => p.Name).Where(n => n != "").GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (twice.Count > 0 && twice.Any(n => def.Pins.Count(p => p.Name == n) < 2)) { Ui.Error(this, L.T("Two connection points have the same name.") + " (" + string.Join(", ", twice) + ")"); return; }
            using (ComponentSaveForm f = new ComponentSaveForm(def, d, map, uses))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Store(d, map, f.Choice, f.NewName);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
        }

        /// <summary>Saves it: SaveAs.New = a component of its own; Keep = the drawings keep the earlier one where wires are on moved points;
        /// Update = this project's places get the new one and their wires follow.</summary>
        public void Store(SymbolDraft d, List<int> map, ComponentChoice choice, string newName)
        {
            if (choice == ComponentChoice.New)
            {
                d.Name = newName;
                LocText name = new LocText();
                name.Set(L.Lang, newName);
                d.ExistingName = name;
                d.Placings = new List<Placing>();        // their names are those of the other one
                d.Id = ComponentStore.IdFor(App.Lib, newName);
                ComponentStore.SaveNew(App.Lib, d, L.Lang);
                SavedId = d.Id;
                App.ReloadLibrary();
                Message = string.Format(L.T("{0} is in the list now."), newName);
                return;
            }
            string kept = ComponentStore.Save(App.Lib, def, d, map, L.Lang);
            SavedId = def.Id;
            App.ReloadLibrary();
            if (kept == "" || owner == null) { Message = string.Format(L.T("{0} was saved."), d.Name); return; }
            owner.BeginChanges();
            try
            {
                // where wires are on points that moved: the earlier drawing first, then the new one with the wires led to it
                foreach (Page pg in owner.Pages.Where(x => x.LoadError == null)) SymbolUpdate.KeepEarlier(pg);
                List<OldUse> done = choice == ComponentChoice.Update ? SymbolUpdate.Apply(owner, new[] { kept }) : new List<OldUse>();
                int left = done.Sum(u => u.Left);
                Message = string.Format(L.T("{0} was saved."), d.Name) + (left > 0 ? "  " + string.Format(L.T("{0} places keep the earlier drawing: their wires could not follow. Page {1}"), left,
                    string.Join(", ", done.SelectMany(u => u.At).Where(x => x.Value.Symbol == kept).Select(x => Xref.Short(x.Key.Id)).Distinct())) : "");
            }
            finally { if (owner.EndChanges().Count > 0) owner.Modified = ProjectChanged = true; }
        }
    }

    public enum ComponentChoice { Update, Keep, New }

    /// <summary>What a changed component is to become, with what it means for the drawings that use it.</summary>
    public class ComponentSaveForm : Form
    {
        private readonly RadioButton update = new RadioButton(), keep = new RadioButton(), another = new RadioButton();
        private readonly TextBox name = new TextBox();
        public string NewName { get { return name.Text.Trim(); } }
        public ComponentChoice Choice { get { return another.Checked ? ComponentChoice.New : keep.Checked ? ComponentChoice.Keep : ComponentChoice.Update; } }

        public ComponentSaveForm(SymbolDef old, SymbolDraft now, List<int> map, List<Page> uses)
        {
            bool stay = ComponentStore.PinsStay(old, now, map);
            List<string> changed = Enumerable.Range(0, old.Pins.Count).Where(i => map[i] < 0 || Math.Abs(now.Pins[map[i]].X - old.Pins[i].X) > 0.01f || Math.Abs(now.Pins[map[i]].Y - old.Pins[i].Y) > 0.01f)
                .Select(i => old.Pins[i].Name == "" ? "#" + (i + 1) : old.Pins[i].Name).ToList();
            Theme.Apply(this);
            Text = L.T("Save Component");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            Padding = new Padding(18, 14, 18, 10);
            string pages = string.Join(", ", uses.Select(p => Xref.Short(p.Id)).Distinct());

            Label head = new Label { Height = stay ? 46 : 62, Font = Theme.FontBold, UseMnemonic = false };
            head.Text = stay
                ? (uses.Count == 0 ? L.T("The connection points are where they were: every drawing that uses it stays connected.") : string.Format(L.T("The connection points are where they were: its {0} places in this project (page {1}) stay connected."), uses.Count, pages))
                : string.Format(L.T("Connection points moved or deleted: {0}."), string.Join(", ", changed.Take(8)) + (changed.Count > 8 ? " ..." : "")) + "\n" +
                  (uses.Count == 0 ? L.T("This project does not use it.") : string.Format(L.T("This project uses it {0} times, on page {1}."), uses.Count, pages));
            Ui.Add(this, head, DockStyle.Top);

            if (stay || uses.Count == 0)
            {
                Option(update, L.T("Save the change"), stay ? L.T("It looks new wherever it is used.") : L.T("Drawings made before keep the earlier one; what is placed from now on is the new one."));
            }
            else
            {
                Option(update, L.T("Save and bring this project along"), L.T("Its places get the new component and their wires are led to the new points. Other projects keep the earlier one until you update them."));
                Option(keep, L.T("Save, but leave the drawings as they are"), L.T("What is placed already keeps the earlier one; what is placed from now on is the new one."));
            }
            Option(another, L.T("Save as another component"), L.T("The present one stays as it is; this one goes into the list beside it, named:"));
            update.Checked = true;
            for (int n = 2; ; n++)
            {
                name.Text = now.Name != old.Name.Get(L.Lang) ? now.Name : now.Name + " " + n;
                if (now.Name != old.Name.Get(L.Lang) || !App.Lib.Listed.Any(x => x.Name.Get(L.Lang) == name.Text)) break;
            }
            Panel row = new Panel { Height = 32, Padding = new Padding(22, 2, 0, 2) };
            Ui.Add(row, name, DockStyle.Fill);
            Ui.Add(this, row, DockStyle.Top);
            name.Enter += delegate { another.Checked = true; };

            Button ok = Ui.Btn(L.T("Save"), delegate
            {
                if (another.Checked && NewName == "") { Ui.Error(this, L.T("The component needs a name.")); return; }
                DialogResult = DialogResult.OK;
            }, 110, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, buttons, DockStyle.Bottom);
            AcceptButton = ok;
            CancelButton = cancel;
            ClientSize = new Size(560, 14 + 10 + Controls.Cast<Control>().Sum(c => c.Height) + 14);
        }

        private void Option(RadioButton b, string title, string what)
        {
            b.Text = title;
            b.Font = Theme.FontBold;
            b.AutoSize = false;
            b.Height = 28;
            b.UseMnemonic = false;
            Label l = new Label { Text = what, ForeColor = Theme.SubText, Height = 42, Padding = new Padding(20, 0, 0, 0), UseMnemonic = false };
            l.Click += delegate { b.Checked = true; };
            Ui.Add(this, b, DockStyle.Top);
            Ui.Add(this, l, DockStyle.Top);
        }
    }

    /// <summary>The old components of a project beside what takes their place: ticked, they are replaced with their wires.</summary>
    public class ComponentUpdateForm : Form
    {
        private const int RowH = 74;
        private readonly Project project;
        private readonly List<OldUse> all;
        private readonly HashSet<string> off = new HashSet<string>();
        private readonly Panel list = new BufferedPanel { AutoScroll = true };
        public List<OldUse> Done { get; private set; }

        private class BufferedPanel : Panel { public BufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; } }

        public ComponentUpdateForm(Project p)
        {
            project = p;
            all = SymbolUpdate.Find(p);
            Theme.Apply(this);
            Text = L.T("Update Components");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = false;
            ClientSize = new Size(760, 620);
            MinimumSize = new Size(560, 360);
            Padding = new Padding(14, 10, 14, 8);
            Label head = new Label
            {
                Height = 44, UseMnemonic = false,
                Text = string.Format(L.T("{0} components of this drawing were replaced in the library. The new ones are put in their place, with the wires led to them; what is connected with what stays the same."), all.Count)
            };
            list.BackColor = Theme.Surface;
            list.AutoScrollMinSize = new Size(0, all.Count * RowH);
            list.Paint += PaintRows;
            list.MouseClick += delegate(object s, MouseEventArgs e)
            {
                int i = (e.Y - list.AutoScrollPosition.Y) / RowH;
                if (i < 0 || i >= all.Count) return;
                if (!off.Remove(all[i].Old.Id)) off.Add(all[i].Old.Id);
                list.Invalidate();
            };
            list.Cursor = Cursors.Hand;
            Button ok = Ui.Btn(L.T("Update"), delegate
            {
                project.BeginChanges();
                try { Done = SymbolUpdate.Apply(project, all.Select(u => u.Old.Id).Where(x => !off.Contains(x)).ToList()); }
                finally { if (project.EndChanges().Count > 0) project.Modified = true; }
                DialogResult = DialogResult.OK;
            }, 120, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, head, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, list, DockStyle.Fill);
            list.BringToFront();
            CancelButton = cancel;
        }

        private void PaintRows(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            for (int i = 0; i < all.Count; i++)
            {
                Rectangle r = new Rectangle(4, i * RowH + list.AutoScrollPosition.Y + 3, list.ClientSize.Width - 8, RowH - 6);
                if (r.Bottom < e.ClipRectangle.Top || r.Top > e.ClipRectangle.Bottom) continue;
                OldUse u = all[i];
                bool on = !off.Contains(u.Old.Id);
                Theme.FillRound(g, on ? Theme.Surface2 : Theme.Surface, r, 8);
                CheckBoxRenderer.DrawCheckBox(g, new Point(r.X + 12, r.Y + r.Height / 2 - 7), on ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal);
                Rectangle a = new Rectangle(r.X + 40, r.Y + 6, 96, r.Height - 12), b = new Rectangle(r.X + 176, r.Y + 6, 96, r.Height - 12);
                SymbolThumb.Draw(g, u.Old, a, Theme.SubText);
                Glyphs.Draw(g, "right", new RectangleF(a.Right + 10, r.Y + r.Height / 2f - 10, 20, 20), Theme.Accent);
                SymbolThumb.Draw(g, u.New, b, Theme.Text);
                List<string> pages = u.At.Select(x => Xref.Short(x.Key.Id)).Distinct().ToList();
                int x0 = b.Right + 18;
                TextRenderer.DrawText(g, u.New.Name.Get(L.Lang), Theme.FontBold, new Rectangle(x0, r.Y + 13, r.Right - x0 - 8, 20), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, string.Format(L.T("{0} places, page {1}"), u.At.Count, string.Join(", ", pages.Take(14)) + (pages.Count > 14 ? " ..." : "")), Theme.FontSmall,
                    new Rectangle(x0, r.Y + 35, r.Right - x0 - 8, 18), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
