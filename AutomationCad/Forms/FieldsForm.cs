using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The window of a placed component (double-click): its tag - on the device's other parts too -, part number, description and
    /// option; and its texts in one table (the function of each terminal of a PLC card, a drive's model and axis), a column for each
    /// language of the project.
    /// </summary>
    public class FieldsForm : Form
    {
        private readonly SymbolEntity symbol;
        private readonly Project project;
        private readonly CopyGrid grid = new CopyGrid();
        private readonly TextBox tag = new TextBox(), description = new TextBox();
        private readonly ComboBox part = new ComboBox(), option = new ComboBox();
        private readonly CheckBox others = new CheckBox();
        private readonly Label partInfo = new Label();
        private readonly List<Device> devices;
        private readonly Device device;
        private readonly List<string> langs;

        /// <summary>Whether a symbol has texts to fill in.</summary>
        public static bool Has(SymbolEntity s) { return s != null && s.Def != null && s.Def.Graphics.OfType<TextEntity>().Any(t => t.Field != ""); }

        public FieldsForm(Project p, Page page, SymbolEntity s)
        {
            project = p;
            symbol = s;
            langs = p.Languages.Count > 0 ? p.Languages.ToList() : new List<string> { App.Lang };
            Theme.Apply(this);
            Text = L.T("Component") + (s.Tag != "" ? "  " + s.Tag : "");
            devices = DeviceTools.Build(p);
            device = s.Tag == "" ? null : devices.FirstOrDefault(d => string.Equals(d.Tag, s.Tag, StringComparison.OrdinalIgnoreCase));
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            List<TextEntity> fields = s.Def == null ? new List<TextEntity>() : s.Def.Graphics.OfType<TextEntity>().Where(t => t.Field != "").GroupBy(t => t.Field).Select(g => g.First()).ToList();
            foreach (TextEntity own in s.Fields) if (own.OwnPlace && fields.All(t => t.Field != own.Field)) fields.Add(own);
            // the cores: at a terminal's own text where it has one, the other connection points below
            bool cores = HasCores(s);
            List<int> pins = !cores ? new List<int>() : Enumerable.Range(0, s.Def.Pins.Count).Where(i => fields.All(t => t.Field != s.Def.Pins[i].Name)).ToList();
            int rows = fields.Count + pins.Count;
            PropertiesHeader head = new PropertiesHeader();
            head.Set(p, page, new List<Entity> { s });
            Panel top = BuildTop();
            int width = Math.Max(620, rows == 0 ? 0 : 340 + 240 * langs.Count), height = 20 + head.Height + top.Height + 50 + (rows == 0 ? 0 : 40 + 40 + 34 * rows);
            ClientSize = new Size(width, Math.Min(Math.Min(860, Screen.PrimaryScreen.WorkingArea.Height - 80), height));
            MinimumSize = new Size(560, Math.Min(height, 420));
            Padding = new Padding(14, 10, 14, 10);

            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Theme.Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Theme.Border;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.SubText;
            grid.DefaultCellStyle.BackColor = Theme.Surface;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Terminal / text"), ReadOnly = true, FillWeight = 40, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Cable colour"), FillWeight = 46, SortMode = DataGridViewColumnSortMode.NotSortable, Visible = cores });
            ColorCells.Use(grid, 1, null);
            foreach (string l in langs) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = l.ToUpperInvariant(), FillWeight = 100, SortMode = DataGridViewColumnSortMode.NotSortable });
            foreach (TextEntity t in fields)
            {
                TextEntity f = s.FieldText(t.Field) ?? t;
                LocText tr = App.FindTranslationIn(p, App.Lib, f.Key);
                int pin = !cores ? -1 : s.Def.Pins.FindIndex(q => q.Name == t.Field);
                List<object> row = new List<object> { Caption(s.Def, t.Field), pin < 0 ? "" : WireColor.Text(s.ColorAt(pin), L.Lang) };
                foreach (string l in langs) row.Add(tr != null ? tr.GetExact(l) : l == langs[0] ? f.Text : "");
                DataGridViewRow made = grid.Rows[grid.Rows.Add(row.ToArray())];
                made.Tag = new Line { Field = t.Field, Pin = pin };
                if (pin < 0) Closed(made.Cells[1]);
            }
            foreach (int i in pins)
            {
                string name = s.PinName(i);
                DataGridViewRow made = grid.Rows[grid.Rows.Add(new object[] { name != "" ? name : string.Format(L.T("Connection {0}"), i + 1), WireColor.Text(s.ColorAt(i), L.Lang) })];
                made.Tag = new Line { Field = "", Pin = i };
                for (int k = 2; k < grid.Columns.Count; k++) Closed(made.Cells[k]);
            }
            grid.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete) foreach (DataGridViewCell c in grid.SelectedCells) if (!c.ReadOnly) c.Value = "";
            };

            Label hint = new Label { Height = 40, ForeColor = Theme.SubText, TextAlign = ContentAlignment.MiddleLeft,
                Text = L.T("Shift+Enter starts a new line in a text. Ctrl+C and Ctrl+V take the cells to Excel and back.") };
            Button ok = Ui.Btn(L.T("OK"), delegate { Apply(); }, 100);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AcceptButton = ok;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, head, DockStyle.Top);
            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            if (rows > 0)
            {
                Ui.Add(this, hint, DockStyle.Bottom);
                Ui.Add(this, grid, DockStyle.Fill);
                grid.BringToFront();
                grid.CurrentCell = grid[fields.Count > 0 ? 2 : 1, 0];
            }
            Shown += delegate { if (rows > 0) grid.Focus(); else { tag.Focus(); tag.SelectAll(); } };
        }

        /// <summary>A row of the table: a text, a connection point, or both (a card's terminal).</summary>
        private class Line { public string Field = ""; public int Pin = -1; }

        private static void Closed(DataGridViewCell c) { c.ReadOnly = true; c.Style.BackColor = c.Style.SelectionBackColor = Theme.Window; }

        /// <summary>Devices have wires of their own colours; strip terminals, arrows and contacts do not.</summary>
        private static bool HasCores(SymbolEntity s)
        {
            if (s.Def == null || s.Def.Pins.Count == 0) return false;
            if (s.Colors.Count > 0) return true;
            return !Xref.IsReference(s) && !Drawing.Labels.IsTerminal(s) && new[] { "Connection", "Contacts", "Reference", "Pneumatic" }.All(c => s.Def.Category.IndexOf(c, StringComparison.OrdinalIgnoreCase) < 0);
        }

        /// <summary>Tag, part number, description, option.</summary>
        private Panel BuildTop()
        {
            const int left = 124;
            Panel top = new Panel();
            int y = 12;
            Action<string> caption = t => top.Controls.Add(new Label { Text = L.T(t), AutoSize = true, Location = new Point(2, y + 4), ForeColor = Theme.SubText });
            int more = device == null ? 0 : device.Parts.Count(x => x.Symbol != symbol);

            caption("Tag");
            tag.SetBounds(left, y, 140, 26);
            tag.Text = symbol.Tag;
            others.AutoSize = true;
            others.Location = new Point(left + 156, y + 3);
            others.Visible = more > 0;
            others.Text = string.Format(L.T("also on its other parts: {0}"), more == 0 ? "" : Places(device.Parts.Where(x => x.Symbol != symbol)));
            // a potential's arrows stand on many pages: only when asked
            bool all = more > 0 && !device.IsReference;
            others.Checked = all;
            // the tag of another device: this part goes to it, the others stay
            tag.TextChanged += delegate { others.Checked = all && !Exists(tag.Text.Trim()); };
            top.Controls.Add(tag);
            if (Numbers.IsTerminal(symbol))
            {
                // a connection number that stands somewhere already is seen at once
                others.Visible = others.Checked = false;
                Label used = new Label { AutoSize = false, Bounds = new Rectangle(left + 150, y, 400, 26), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoEllipsis = true };
                List<NumberSet> sets = Numbers.Of(project);
                Action tell = delegate
                {
                    string strip, no, now = tag.Text.Trim();
                    Numbers.Split(now, out strip, out no);
                    List<NumberUse> there = now == "" ? new List<NumberUse>() : Numbers.Others(project, now, symbol);
                    NumberSet set = sets.FirstOrDefault(s => s.Strip != "" && string.Equals(s.Strip, strip != "" ? strip : now.TrimEnd(':'), StringComparison.OrdinalIgnoreCase)) ?? sets[0];
                    string next = set.Strip == "" ? "" : "   " + string.Format(L.T("next free: {0}"), set.Strip + ":" + set.NextFree(set.Highest + 1));
                    used.Text = there.Count > 0 ? string.Format(L.T("also at {0}"), string.Join(", ", there.Take(5).Select(u => u.Label)) + (there.Count > 5 ? " ... (" + there.Count + ")" : "")) + next : no != "" ? L.T("only here") + next : next.Trim();
                    used.ForeColor = there.Count > 0 ? Theme.WarningText : Theme.SubText;
                };
                tag.TextChanged += delegate { tell(); };
                tell();
                top.Controls.Add(used);
            }
            top.Controls.Add(others);
            y += 36;

            caption("Part number");
            part.SetBounds(left, y, 260, 26);
            List<string> numbers = App.Lib.Components.Where(c => string.Equals(c.Symbol, symbol.Symbol, StringComparison.OrdinalIgnoreCase)).Select(c => c.PartNo).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            if (numbers.Count == 0) numbers = App.Lib.Components.Select(c => c.PartNo).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            part.Items.AddRange(numbers.Cast<object>().ToArray());
            part.DropDownStyle = ComboBoxStyle.DropDown;
            part.AutoCompleteSource = AutoCompleteSource.ListItems;
            part.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            part.Text = symbol.Component;
            partInfo.SetBounds(left, y + 30, 480, 20);
            partInfo.AutoEllipsis = true;
            partInfo.ForeColor = Theme.SubText;
            part.TextChanged += delegate { ShowPart(); };
            ShowPart();
            top.Controls.Add(part);
            top.Controls.Add(partInfo);
            y += 58;

            caption("Description");
            description.Multiline = true;
            description.AcceptsReturn = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.SetBounds(left, y, 440, 46);
            description.Text = (symbol.Description ?? "").Replace("\r", "").Replace("\n", "\r\n");
            top.Controls.Add(description);
            y += 56;

            if (project.Options.Count > 0 || symbol.Opt != "")
            {
                caption("Option");
                option.SetBounds(left, y, 260, 26);
                option.DropDownStyle = ComboBoxStyle.DropDown;
                option.Items.Add("");
                foreach (OptionDef o in project.Options) { option.Items.Add(o.Id); option.Items.Add("!" + o.Id); }
                option.Text = symbol.Opt;
                top.Controls.Add(option);
                y += 36;
            }
            else option.Text = symbol.Opt;
            top.Height = y + 6;
            return top;
        }

        private static string Places(IEnumerable<Xref.Place> parts)
        {
            List<string> l = parts.Select(x => x.Label).Distinct().ToList();
            return string.Join(", ", l.Take(4)) + (l.Count > 4 ? " ..." : "");
        }

        private bool Exists(string t) { return t != "" && !string.Equals(t, symbol.Tag, StringComparison.OrdinalIgnoreCase) && devices.Any(d => string.Equals(d.Tag, t, StringComparison.OrdinalIgnoreCase)); }

        /// <summary>What the part number is; without one, where the device's number stands.</summary>
        private void ShowPart()
        {
            string no = part.Text.Trim();
            Core.Component c = no == "" ? null : App.Lib.FindComponent(no);
            Xref.Place at = no != "" || device == null ? null : device.Parts.FirstOrDefault(x => x.Symbol != symbol && !string.IsNullOrEmpty(x.Symbol.Component));
            partInfo.Text = c != null ? string.Join("  \u00b7  ", new[] { c.Manufacturer, c.Description.Get(L.Lang) }.Where(x => !string.IsNullOrEmpty(x)))
                : no != "" ? L.T("Not in the component database.")
                : at != null ? string.Format(L.T("{0}'s number is {1}, at {2}."), device.Tag, at.Symbol.Component, at.Label) : "";
        }

        /// <summary>The plain name of a component's text.</summary>
        public static string Caption(SymbolDef d, string field)
        {
            LocText n;
            if (d != null && d.FieldNames.TryGetValue(field, out n) && n.Get(L.Lang) != "") return n.Get(L.Lang);
            if (field.StartsWith("text ")) return L.T("Text") + field.Substring(4);
            switch (field)
            {
                case "model": return L.T("Model");
                case "axis": return L.T("Axis / function");
                case "encoder cable": return L.T("Encoder cable");
                case "rating": return L.T("Rating");
                case "cable": return L.T("Cable");
                case "function": return L.T("Function");
                default: return field;
            }
        }

        /// <summary>How a text given in several languages is kept: in one language as it is, in more under a key of the project's translations.</summary>
        public static void TextFor(Project project, List<string> langs, List<string> now, out string first, out string key)
        {
            first = now.FirstOrDefault(x => x != "") ?? "";
            key = "";
            if (now.Count(x => x != "") <= 1 && now[0] != "" || first == "") return;
            // the key of the project that has exactly these texts, else a new one (the old key may stand elsewhere too, with its texts)
            key = project.Translations.Where(kv => langs.Select((l, i) => kv.Value.GetExact(l) == now[i]).All(x => x)).Select(kv => kv.Key).FirstOrDefault();
            if (key != null) return;
            string stem = TranslationsPanel.CleanKey(first);
            if (stem == "") stem = "TEXT";
            if (stem.Length > 40) stem = stem.Substring(0, 40);
            key = stem;
            for (int n = 2; App.FindTranslationIn(project, App.Lib, key) != null; n++) key = stem + "_" + n;
            LocText t = new LocText();
            for (int i = 0; i < langs.Count; i++) if (now[i] != "") t.Set(langs[i], now[i]);
            project.Translations[key] = t;
            project.TranslationsModified = true;
        }

        private void Apply()
        {
            grid.EndEdit();
            string was0 = symbol.Tag, now0 = tag.Text.Trim();
            if (now0 != was0 && others.Visible && others.Checked && was0 != "" && now0 != "") DeviceTools.Rename(project, was0, now0);
            symbol.Tag = now0;
            symbol.Component = part.Text.Trim();
            symbol.Description = description.Text.Replace("\r", "").Trim();
            symbol.Opt = option.Text.Trim();
            foreach (DataGridViewRow r in grid.Rows)
            {
                Line line = (Line)r.Tag;
                if (line.Pin >= 0) symbol.SetColor(line.Pin, WireColor.Keep(Convert.ToString(r.Cells[1].Value)));
                string field = line.Field;
                if (field == "") continue;
                TextEntity was = symbol.FieldText(field) ?? symbol.Def.Graphics.OfType<TextEntity>().First(t => t.Field == field);
                LocText old = App.FindTranslationIn(project, App.Lib, was.Key);
                List<string> now = langs.Select((l, i) => Convert.ToString(r.Cells[i + 2].Value).Replace("\r", "").Trim()).ToList();
                bool same = langs.Select((l, i) => (old != null ? old.GetExact(l) : i == 0 ? was.Text : "") == now[i]).All(x => x);
                if (same) continue;
                string first, key;
                TextFor(project, langs, now, out first, out key);
                if (first == "" && was.OwnPlace) symbol.Fields.Remove(was);          // emptied: it is gone
                else symbol.SetField(field, first, key);
            }
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>A table's column with cable colours: a small piece of core before the word, a click offers the colours, typing works too.</summary>
    public static class ColorCells
    {
        public static void Use(DataGridView grid, int column, Action<int> changed)
        {
            DataGridViewColumn c = grid.Columns[column];
            c.DefaultCellStyle.Padding = new Padding(24, 0, 0, 0);
            grid.CellPainting += delegate(object s, DataGridViewCellPaintingEventArgs e)
            {
                if (e.ColumnIndex != column || e.RowIndex < 0) return;
                e.Paint(e.CellBounds, DataGridViewPaintParts.All);
                WireColor w = WireColor.Find(Convert.ToString(e.Value));
                if (w != null) w.Paint(e.Graphics, new Rectangle(e.CellBounds.X + 6, e.CellBounds.Y + e.CellBounds.Height / 2 - 4, 16, 9));
                e.Handled = true;
            };
            grid.CellEndEdit += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.ColumnIndex == column && e.RowIndex >= 0) grid[column, e.RowIndex].Value = WireColor.Text(WireColor.Keep(Convert.ToString(grid[column, e.RowIndex].Value)), L.Lang);
            };
            grid.CellMouseClick += delegate(object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.ColumnIndex != column || e.RowIndex < 0 || e.Button != MouseButtons.Left || grid[column, e.RowIndex].ReadOnly || grid.IsCurrentCellInEditMode || (Control.ModifierKeys & (Keys.Shift | Keys.Control)) != 0) return;
                int row = e.RowIndex;
                Rectangle r = grid.GetCellDisplayRectangle(column, row, false);
                Menu(v => { grid[column, row].Value = WireColor.Text(v, L.Lang); if (changed != null) changed(row); }).Show(grid, new Point(r.Left, r.Bottom));
            };
        }

        public static ContextMenuStrip Menu(Action<string> pick)
        {
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
            foreach (WireColor c in WireColor.All)
            {
                string code = c.Code;
                m.Items.Add(new ToolStripMenuItem(c.Word(L.Lang), c.Picture(16), delegate { pick(code); }) { ShortcutKeyDisplayString = code });
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem(L.T("No colour"), null, delegate { pick(""); }));
            return m;
        }
    }

    /// <summary>
    /// The window of a text (double-click): what it says in each language of the project, its size, how it is turned, its option.
    /// A text that stands in several places changes here only, unless the tick for the others is set.
    /// </summary>
    public class TextForm : Form
    {
        private readonly Project project;
        private readonly TextEntity text;
        private readonly List<string> langs;
        private readonly List<TextBox> boxes = new List<TextBox>();
        private readonly NumericUpDown size = new NumericUpDown();
        private readonly ComboBox turned = new ComboBox(), option = new ComboBox();
        private readonly CheckBox bold = new CheckBox(), others = new CheckBox();
        private readonly int uses;

        public TextForm(Project p, Page page, TextEntity t)
        {
            project = p;
            text = t;
            langs = p.Languages.Count > 0 ? p.Languages.ToList() : new List<string> { App.Lang };
            // the language on the screen first: that is the text that was clicked
            int now = langs.IndexOf(App.Lang);
            Theme.Apply(this);
            Text = L.T("Text");
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Padding = new Padding(14, 10, 14, 10);
            PropertiesHeader head = new PropertiesHeader();
            head.Set(p, page, new List<Entity> { t });
            Panel body = new Panel();
            const int left = 124;
            int y = 12;
            LocText tr = App.FindTranslationIn(p, App.Lib, t.Key);
            foreach (string l in langs)
            {
                body.Controls.Add(new Label { Text = l.ToUpperInvariant(), AutoSize = true, Location = new Point(2, y + 4), ForeColor = Theme.SubText });
                TextBox b = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Bounds = new Rectangle(left, y, 440, 62) };
                b.Text = (tr != null ? tr.GetExact(l) : l == langs[0] ? t.Text ?? "" : "").Replace("\r", "").Replace("\n", "\r\n");
                boxes.Add(b);
                body.Controls.Add(b);
                y += 70;
            }
            uses = t.Key == "" ? 0 : Usage.InProject(p, t.Key).Count;
            others.AutoSize = true;
            others.Location = new Point(left, y);
            others.Visible = uses > 1;
            others.Text = string.Format(L.T("also at the other places with this text ({0})"), uses - 1);
            body.Controls.Add(others);
            if (uses > 1) y += 34;

            body.Controls.Add(new Label { Text = L.T("Size (mm)"), AutoSize = true, Location = new Point(2, y + 4), ForeColor = Theme.SubText });
            size.DecimalPlaces = 2;
            size.Minimum = 0.5m;
            size.Maximum = 50;
            size.Increment = 0.5m;
            size.SetBounds(left, y, 80, 26);
            size.Value = Math.Max(size.Minimum, Math.Min(size.Maximum, (decimal)Math.Round(t.Size, 2)));
            bold.Text = L.T("Bold");
            bold.AutoSize = true;
            bold.Location = new Point(left + 96, y + 3);
            bold.Checked = t.Bold;
            Label turn = new Label { Text = L.T("Turned"), AutoSize = true, Location = new Point(left + 210, y + 4), ForeColor = Theme.SubText };
            turned.SetBounds(left + 290, y, 90, 26);
            turned.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (int d in new[] { 0, 90, 180, 270 }) turned.Items.Add(d + "\u00b0");
            string mine = t.Rot.ToString("0.##") + "\u00b0";
            if (!turned.Items.Contains(mine)) turned.Items.Add(mine);
            turned.SelectedItem = mine;
            body.Controls.AddRange(new Control[] { size, bold, turn, turned });
            y += 36;
            option.Text = t.Opt;
            if (p.Options.Count > 0 || t.Opt != "")
            {
                body.Controls.Add(new Label { Text = L.T("Option"), AutoSize = true, Location = new Point(2, y + 4), ForeColor = Theme.SubText });
                option.SetBounds(left, y, 260, 26);
                option.DropDownStyle = ComboBoxStyle.DropDown;
                option.Items.Add("");
                foreach (OptionDef o in p.Options) { option.Items.Add(o.Id); option.Items.Add("!" + o.Id); }
                body.Controls.Add(option);
                y += 36;
            }
            body.Height = y;

            Button ok = Ui.Btn(L.T("OK"), delegate { Apply(); }, 100);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, head, DockStyle.Top);
            Ui.Add(this, body, DockStyle.Fill);
            Ui.Add(this, buttons, DockStyle.Bottom);
            body.BringToFront();
            ClientSize = new Size(610, 20 + head.Height + y + 54);
            Shown += delegate { TextBox b = boxes[Math.Max(0, now)]; b.Focus(); b.SelectAll(); };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter)) { Apply(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Apply()
        {
            List<string> now = boxes.Select(b => b.Text.Replace("\r", "").Trim()).ToList();
            if (now.All(x => x == "")) { boxes[0].Focus(); return; }           // an empty text could not be found again on the sheet
            LocText tr = App.FindTranslationIn(project, App.Lib, text.Key);
            bool same = langs.Select((l, i) => (tr != null ? tr.GetExact(l) : i == 0 ? text.Text ?? "" : "").Replace("\r", "").Trim() == now[i]).All(x => x);
            if (!same)
            {
                LocText own;
                if (text.Key != "" && (uses <= 1 || others.Checked) && project.Translations.TryGetValue(text.Key, out own))
                {
                    for (int i = 0; i < langs.Count; i++) own.Set(langs[i], now[i]);
                    text.Text = now.First(x => x != "");
                    project.TranslationsModified = true;
                }
                else
                {
                    string first, key, was = text.Key;
                    FieldsForm.TextFor(project, langs, now, out first, out key);
                    if (others.Checked && was != "")
                        foreach (Page pg in project.Pages)
                            foreach (TextEntity t in pg.Entities.SelectMany(e => e.OwnTexts).Where(t => t.Key == was)) { t.Key = key; t.Text = first; pg.Modified = true; }
                    text.Text = first;
                    text.Key = key;
                }
            }
            text.Size = (float)size.Value == (float)Math.Round(text.Size, 2) ? text.Size : (float)size.Value;
            text.Bold = bold.Checked;
            text.Rot = float.Parse(((string)turned.SelectedItem).TrimEnd('\u00b0'));
            text.Opt = option.Text.Trim();
            DialogResult = DialogResult.OK;
        }
    }
}
