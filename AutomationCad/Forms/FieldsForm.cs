using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The texts of a placed component in one table - the function text of each terminal of a PLC card, a drive's model and axis -
    /// a column for each language of the project. A block copied from Excel is pasted with Ctrl+V.
    /// </summary>
    public class FieldsForm : Form
    {
        private readonly SymbolEntity symbol;
        private readonly Project project;
        private readonly DataGridView grid = new DataGridView();
        private readonly TextBox tag = new TextBox();
        private readonly List<string> langs;

        /// <summary>Whether a symbol has texts to fill in.</summary>
        public static bool Has(SymbolEntity s) { return s != null && s.Def != null && s.Def.Graphics.OfType<TextEntity>().Any(t => t.Field != ""); }

        public FieldsForm(Project p, SymbolEntity s)
        {
            project = p;
            symbol = s;
            langs = p.Languages.Count > 0 ? p.Languages.ToList() : new List<string> { App.Lang };
            Theme.Apply(this);
            Text = s.Def.Name.Get(L.Lang) + (s.Tag != "" ? "  " + s.Tag : "");
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            List<TextEntity> fields = s.Def.Graphics.OfType<TextEntity>().Where(t => t.Field != "").ToList();
            ClientSize = new Size(260 + 260 * langs.Count, Math.Min(760, 190 + 34 * fields.Count));
            Padding = new Padding(14, 10, 14, 10);

            Label tl = new Label { Text = L.T("Tag"), AutoSize = true, Location = new Point(0, 8), ForeColor = Theme.SubText };
            Panel top = new Panel { Height = 40 };
            tag.SetBounds(110, 4, 140, 26);
            tag.Text = s.Tag;
            top.Controls.Add(tl);
            top.Controls.Add(tag);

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
                if (e.Control && e.KeyCode == Keys.V) { Paste(); e.Handled = true; }
                else if (e.KeyCode == Keys.Delete) foreach (DataGridViewCell c in grid.SelectedCells) if (!c.ReadOnly) c.Value = "";
            };

            Label hint = new Label { Height = 40, ForeColor = Theme.SubText, TextAlign = ContentAlignment.MiddleLeft,
                Text = L.T("Shift+Enter starts a new line in a text. A block copied from Excel is pasted with Ctrl+V.") };
            Button ok = Ui.Btn(L.T("OK"), delegate { Apply(); }, 100);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, hint, DockStyle.Bottom);
            Ui.Add(this, grid, DockStyle.Fill);
            grid.BringToFront();
            if (grid.Rows.Count > 0) grid.CurrentCell = grid[1, 0];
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

        private void Paste()
        {
            string text;
            try { text = Clipboard.GetText(); } catch (Exception) { return; }
            if (string.IsNullOrEmpty(text) || grid.CurrentCell == null) return;
            int r = grid.CurrentCell.RowIndex, c0 = Math.Max(1, grid.CurrentCell.ColumnIndex);
            foreach (string line in text.Replace("\r", "").TrimEnd('\n').Split('\n'))
            {
                if (r >= grid.Rows.Count) break;
                string[] cells = line.Split('\t');
                for (int i = 0; i < cells.Length && c0 + i < grid.Columns.Count; i++) grid[c0 + i, r].Value = cells[i].Trim();
                r++;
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
            symbol.Tag = tag.Text.Trim();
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
