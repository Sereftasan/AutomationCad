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
        private readonly ComboBox coil = new ComboBox(), part = new ComboBox(), option = new ComboBox(), value = new ComboBox();
        private readonly CheckBox others = new CheckBox(), places = new CheckBox();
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
            int width = Math.Max(620, rows == 0 ? 0 : 340 + 240 * langs.Count + (cores ? 150 : 0)), height = 20 + head.Height + top.Height + 50 + (rows == 0 ? 0 : 40 + 40 + 34 * rows);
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
            // where the wire of each connection point leads, with the mark the sheet shows there
            List<PinPoint> points = page == null || page.Generated != "" ? new List<PinPoint>() : Connections.Of(page, e => p.Visible(e.Opt));
            List<List<WireEntity>> nets = points.Count == 0 ? null : Connections.Nets(page, e => p.Visible(e.Opt));
            Func<int, string> leads = pin =>
            {
                PinPoint q = points.FirstOrDefault(x => x.Symbol == s && x.Index == pin);
                if (q == null) return "";
                if (!q.Held && q.Twin) q = points.First(x => x.Symbol == s && x.Held && s.Def.SameTerminal(x.Index, pin));
                return q.Held ? "\u25CF  " + Connections.Leads(points, nets, q) : "\u25CB";
            };
            foreach (string l in langs) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = l.ToUpperInvariant(), FillWeight = 100, SortMode = DataGridViewColumnSortMode.NotSortable });
            int wireColumn = grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Connected to"), ReadOnly = true, FillWeight = 90, SortMode = DataGridViewColumnSortMode.NotSortable, Visible = cores && points.Count > 0 });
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
                made.Cells[wireColumn].Value = pin < 0 ? "" : leads(pin);
                Closed(made.Cells[wireColumn]);
            }
            foreach (int i in pins)
            {
                string name = s.PinName(i);
                DataGridViewRow made = grid.Rows[grid.Rows.Add(new object[] { name != "" ? name : string.Format(L.T("Connection {0}"), i + 1), WireColor.Text(s.ColorAt(i), L.Lang) })];
                made.Tag = new Line { Field = "", Pin = i };
                for (int k = 2; k < grid.Columns.Count; k++) Closed(made.Cells[k]);
                made.Cells[wireColumn].Value = leads(i);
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
            Shown += delegate { if (symbol.HasValue && fields.Count == 0) { value.Focus(); value.SelectAll(); } else if (rows > 0) grid.Focus(); else if (!tag.Visible) coil.Focus(); else { tag.Focus(); tag.SelectAll(); } };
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
            bool contact = Contacts.OfRelay(symbol);
            if (contact)
            {
                // a contact: whose it is, chosen from the coils of the project. The part number stands there.
                List<KeyValuePair<Page, SymbolEntity>> coils = Contacts.Coils(project);
                coil.SetBounds(left, y, 140, 26);
                coil.DropDownStyle = ComboBoxStyle.DropDown;
                coil.MaxDropDownItems = 20;
                coil.AutoCompleteSource = AutoCompleteSource.ListItems;
                coil.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                coil.Items.AddRange(coils.Select(c => (object)c.Value.Tag).ToArray());
                coil.Text = symbol.Tag;
                Label at = new Label { Bounds = new Rectangle(left, y + 32, 480, 22), AutoEllipsis = true, UseMnemonic = false };
                Action tell = delegate
                {
                    KeyValuePair<Page, SymbolEntity> c = coils.FirstOrDefault(x => string.Equals(x.Value.Tag, coil.Text.Trim(), StringComparison.OrdinalIgnoreCase));
                    at.ForeColor = c.Value == null ? Theme.WarningText : Theme.SubText;
                    at.Text = c.Value == null ? L.T("No coil has this tag yet.") : string.Join("  \u00b7  ", new[] { L.T("Coil at") + " " + Xref.Short(c.Key.Id) + "." + Xref.ColumnOf(project, c.Value.X), c.Value.Component, OneLine(c.Value.Description) }.Where(t => !string.IsNullOrEmpty(t)));
                };
                coil.TextChanged += delegate { tag.Text = coil.Text; tell(); };
                tell();
                top.Controls.Add(coil);
                top.Controls.Add(at);
                tag.Visible = false;
            }
            others.AutoSize = true;
            others.Location = new Point(left + 156, y + 3);
            others.Visible = more > 0 && !contact;
            others.Text = string.Format(L.T("also on its other parts: {0}"), more == 0 ? "" : Places(device.Parts.Where(x => x.Symbol != symbol)));
            // a potential's arrows stand on many pages: only when asked
            bool all = more > 0 && !device.IsReference && !contact;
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
            y += contact ? 66 : 36;

            if (symbol.HasValue)
            {
                // what stands under the tag; the ones this kind of component has elsewhere in the project are offered
                top.Controls.Add(new Label { Text = symbol.Def.ValueName.Get(L.Lang), AutoSize = false, Bounds = new Rectangle(2, y, left - 6, 26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.SubText, AutoEllipsis = true });
                value.SetBounds(left, y, 260, 26);
                value.DropDownStyle = ComboBoxStyle.DropDown;
                value.Items.AddRange(project.Pages.SelectMany(p => p.Entities.OfType<SymbolEntity>()).Where(s => string.Equals(s.Symbol, symbol.Symbol, StringComparison.OrdinalIgnoreCase) && s.Value != "")
                    .GroupBy(s => OneLine(s.Value)).OrderByDescending(g => g.Count()).Take(20).Select(g => (object)g.Key).ToArray());
                value.Text = OneLine(symbol.Value);
                top.Controls.Add(value);
                top.Controls.Add(new Label { Text = L.T("shown under the tag"), AutoSize = true, Location = new Point(left + 270, y + 4), ForeColor = Theme.SubText });
                y += 36;
            }

            part.Text = symbol.Component;
            description.Text = (symbol.Description ?? "").Replace("\r", "").Replace("\n", "\r\n");
            if (contact && symbol.Component == "" && symbol.Description == "") { AddOption(top, caption, left, ref y); top.Height = y + 6; return top; }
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
            Button stock = Ui.Btn(L.T("Stock list..."), delegate
            {
                string find = part.Text.Trim();
                if (find != "" && Stock.Find(find) == null) find = "";
                using (StockForm f = new StockForm(true, find))
                {
                    if (f.ShowDialog(this) != DialogResult.OK || f.Picked == null) return;
                    // without a maker's number the stock code stands for it
                    part.Text = f.Picked.Vendor != "" ? f.Picked.Vendor : f.Picked.Code;
                    if (description.Text.Trim() == "") description.Text = f.Picked.Text;
                }
            }, 130);
            stock.Location = new Point(left + 270, y - 2);
            top.Controls.Add(stock);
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

            AddOption(top, caption, left, ref y);
            top.Height = y + 6;
            return top;
        }

        private void AddOption(Panel top, Action<string> caption, int left, ref int y)
        {
            // the blue list of the other places: only where there are any
            if (symbol.HidePlaces || !Xref.IsReference(symbol) && Xref.Others(Xref.Build(project), symbol).Count > 0)
            {
                places.Text = L.T("Write its other places beside it");
                places.AutoSize = true;
                places.Checked = !symbol.HidePlaces;
                places.Location = new Point(left, y);
                top.Controls.Add(places);
                y += 32;
            }
            else places.Checked = true;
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
        }

        /// <summary>A value of two lines in a box of one: 60 ohm / 400W.</summary>
        private static string OneLine(string v) { return (v ?? "").Replace("\r", "").Replace("\n", " / "); }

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
                : no != "" && Stock.Find(no) != null ? string.Format(L.T("Stock {0}"), Stock.Find(no).Code) + "  \u00b7  " + Stock.Find(no).Text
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
            if (symbol.HasValue && value.Text.Trim() != OneLine(symbol.Value)) symbol.Value = value.Text.Trim().Replace(" / ", "\n");
            symbol.Component = part.Text.Trim();
            symbol.Description = description.Text.Replace("\r", "").Trim();
            symbol.Opt = option.Text.Trim();
            symbol.HidePlaces = !places.Checked;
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

    /// <summary>
    /// The window of a wire (double-click): its number, a description along it in every language of the project, the cable and core.
    /// Several wires at once: what they have in common; only what is changed is written.
    /// </summary>
    public class WireForm : Form
    {
        private readonly Project project;
        private readonly List<WireEntity> wires;
        private readonly List<string> langs;
        private readonly TextBox number = new TextBox(), core = new TextBox();
        private readonly ComboBox cable = new ComboBox();
        private readonly CheckBox none = new CheckBox();
        private readonly List<TextBox> notes = new List<TextBox>();
        private readonly Label used = new Label();
        private readonly string number0, cable0, core0;
        private readonly CheckBox level = new CheckBox();
        private readonly bool level0;
        private readonly List<string> notes0;

        private static string Common(IEnumerable<string> v) { List<string> l = v.Distinct().ToList(); return l.Count == 1 ? l[0] : ""; }

        public WireForm(Project p, List<WireEntity> list)
        {
            project = p;
            wires = list;
            langs = p.Languages.Count > 0 ? p.Languages.ToList() : new List<string> { App.Lang };
            Theme.Apply(this);
            Text = list.Count == 1 ? L.T("Wire") : string.Format(L.T("{0} wires"), list.Count);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Padding = new Padding(14, 10, 14, 10);
            const int left = 124;
            Panel body = new Panel();
            int y = 8;
            Action<string> caption = t => body.Controls.Add(new Label { Text = t, AutoSize = true, Location = new Point(2, y + 4), ForeColor = Theme.SubText });

            number0 = Common(list.Select(w => w.Label ?? ""));
            caption(L.T("Wire number:").TrimEnd(':'));
            number.SetBounds(left, y, 140, 26);
            number.Text = number0;
            used.SetBounds(left + 150, y, 320, 26);
            used.TextAlign = ContentAlignment.MiddleLeft;
            used.UseMnemonic = false;
            used.AutoEllipsis = true;
            body.Controls.AddRange(new Control[] { number, used });
            NumberSet set = Numbers.Of(p).First(s => s.Strip == "");
            Action tell = delegate
            {
                string now = number.Text.Trim();
                int n;
                List<NumberUse> there = now == "" ? new List<NumberUse>() : int.TryParse(now, out n) && set.Used.ContainsKey(n) ? set.Used[n] : set.Names.ContainsKey(now) ? set.Names[now] : new List<NumberUse>();
                there = there.Where(u => !u.Wires.All(wires.Contains)).ToList();
                string next = string.Format(L.T("next free: {0}"), set.NextFree(set.Highest + 1));
                used.Text = there.Count > 0 ? string.Format(L.T("also at {0}"), string.Join(", ", there.Take(4).Select(u => u.Label)) + (there.Count > 4 ? " ... (" + there.Count + ")" : "")) + "   " + next : next;
                used.ForeColor = there.Count > 0 ? Theme.WarningText : Theme.SubText;
            };
            number.TextChanged += delegate { tell(); if (number.Text.Trim() != "") none.Checked = false; };
            tell();
            y += 32;
            none.Text = L.T("No number needed");
            none.AutoSize = true;
            none.Location = new Point(left, y);
            none.Checked = list.All(w => w.NoNumber);
            body.Controls.Add(none);
            level.Text = L.T("Written level, not along the wire");
            level.AutoSize = true;
            level.Location = new Point(left + 200, y);
            level.Checked = level0 = list.All(w => w.LevelNumber);
            body.Controls.Add(level);
            y += 32;

            notes0 = langs.Select((l, i) => Common(list.Select(w => { LocText tr = App.FindTranslationIn(p, App.Lib, w.Note.Key); return tr != null ? tr.GetExact(l) : i == 0 ? w.Note.Text : ""; }))).ToList();
            for (int i = 0; i < langs.Count; i++)
            {
                caption(L.T("Description") + (langs.Count > 1 ? " (" + langs[i].ToUpperInvariant() + ")" : ""));
                TextBox b = new TextBox { Bounds = new Rectangle(left, y, 440, 26), Text = notes0[i] };
                notes.Add(b);
                body.Controls.Add(b);
                y += 32;
            }
            body.Controls.Add(new Label { Text = L.T("The description stands along the wire, on the other side of its number."), AutoSize = true, Location = new Point(left, y), ForeColor = Theme.SubText });
            y += 30;

            cable0 = Common(list.Select(w => w.Cable));
            core0 = Common(list.Select(w => w.Core));
            caption(L.T("Cable"));
            cable.SetBounds(left, y, 140, 26);
            cable.DropDownStyle = ComboBoxStyle.DropDown;
            cable.Items.AddRange(p.Cables.Select(c => (object)c.Tag).ToArray());
            cable.Text = cable0;
            body.Controls.Add(new Label { Text = L.T("Core"), AutoSize = true, Location = new Point(left + 160, y + 4), ForeColor = Theme.SubText });
            core.SetBounds(left + 220, y, 90, 26);
            core.Text = core0;
            body.Controls.AddRange(new Control[] { cable, core });
            y += 36;

            Button ok = Ui.Btn(L.T("OK"), delegate { Apply(); }, 100);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AcceptButton = ok;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, body, DockStyle.Fill);
            Ui.Add(this, buttons, DockStyle.Bottom);
            body.BringToFront();
            ClientSize = new Size(610, 20 + y + 54);
            Shown += delegate { number.Focus(); number.SelectAll(); };
        }

        private void Apply()
        {
            string no = number.Text.Trim(), cb = cable.Text.Trim(), cr = core.Text.Trim(), first = "", key = "";
            List<string> now = notes.Select(b => b.Text.Trim()).ToList();
            bool noted = !now.SequenceEqual(notes0);
            if (noted) FieldsForm.TextFor(project, langs, now, out first, out key);
            foreach (WireEntity w in wires)
            {
                if (no != number0) w.Label = no;
                if (level.Checked != level0) w.LevelNumber = level.Checked;
                if (none.Checked != w.NoNumber) w.NoNumber = none.Checked && w.Label == "";
                if (noted) { w.Note.Text = first; w.Note.Key = key; }
                if (cb != cable0) w.Cable = cb;
                if (cr != core0) w.Core = cr;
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
