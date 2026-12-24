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
            List<TextEntity> fields = s.Def == null ? new List<TextEntity>() : s.Def.Graphics.OfType<TextEntity>().Where(t => t.Field != "").ToList();
            PropertiesHeader head = new PropertiesHeader();
            head.Set(p, page, new List<Entity> { s });
            Panel top = BuildTop();
            int width = Math.Max(620, fields.Count == 0 ? 0 : 260 + 260 * langs.Count), height = 20 + head.Height + top.Height + 50 + (fields.Count == 0 ? 0 : 40 + 40 + 34 * fields.Count);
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
            foreach (string l in langs) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = l.ToUpperInvariant(), FillWeight = 100, SortMode = DataGridViewColumnSortMode.NotSortable });
            foreach (TextEntity t in fields)
            {
                TextEntity f = s.FieldText(t.Field) ?? t;
                LocText tr = App.FindTranslationIn(p, App.Lib, f.Key);
                List<object> row = new List<object> { Caption(t.Field) };
                foreach (string l in langs) row.Add(tr != null ? tr.GetExact(l) : l == langs[0] ? f.Text : "");
                grid.Rows[grid.Rows.Add(row.ToArray())].Tag = t.Field;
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
            if (fields.Count > 0)
            {
                Ui.Add(this, hint, DockStyle.Bottom);
                Ui.Add(this, grid, DockStyle.Fill);
                grid.BringToFront();
                grid.CurrentCell = grid[1, 0];
            }
            Shown += delegate { if (fields.Count > 0) grid.Focus(); else { tag.Focus(); tag.SelectAll(); } };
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

        private static string Caption(string field)
        {
            switch (field)
            {
                case "model": return L.T("Model");
                case "axis": return L.T("Axis / function");
                case "encoder cable": return L.T("Encoder cable");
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
                string field = (string)r.Tag;
                TextEntity was = symbol.FieldText(field) ?? symbol.Def.Graphics.OfType<TextEntity>().First(t => t.Field == field);
                LocText old = App.FindTranslationIn(project, App.Lib, was.Key);
                List<string> now = langs.Select((l, i) => Convert.ToString(r.Cells[i + 1].Value).Replace("\r", "").Trim()).ToList();
                bool same = langs.Select((l, i) => (old != null ? old.GetExact(l) : i == 0 ? was.Text : "") == now[i]).All(x => x);
                if (same) continue;
                string first, key;
                TextFor(project, langs, now, out first, out key);
                symbol.SetField(field, first, key);
            }
            DialogResult = DialogResult.OK;
        }
    }
}
