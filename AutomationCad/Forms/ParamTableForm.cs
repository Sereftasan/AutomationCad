using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>A parameter table's title, its parameters and how many columns it has.</summary>
    public class ParamTableForm : Form
    {
        private readonly Project project;
        private readonly ParamTableEntity table;
        private readonly List<string> langs;
        private readonly List<TextBox> titles = new List<TextBox>();
        private readonly TextBox device = new TextBox();
        private readonly NumericUpDown columns = new NumericUpDown { Minimum = 1, Maximum = 12 };
        private readonly NumericUpDown size = new NumericUpDown { Minimum = 1.5m, Maximum = 8, DecimalPlaces = 1, Increment = 0.5m };
        private readonly CopyGrid grid = new CopyGrid();
        private readonly PictureBox preview = new PictureBox();

        public ParamTableForm(Project p, ParamTableEntity t)
        {
            project = p;
            table = t;
            langs = p.Languages.Count > 0 ? p.Languages.ToList() : new List<string> { App.Lang };
            Theme.Apply(this);
            Text = L.T("Parameter table");
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(900, 620);
            Padding = new Padding(14, 10, 14, 10);

            Panel top = new Panel { Height = 40 + 34 * langs.Count };
            LocText known = App.FindTranslationIn(p, App.Lib, t.Title.Key);
            int y = 4;
            foreach (string l in langs)
            {
                Caption(top, langs.Count > 1 ? L.T("Title") + " (" + l.ToUpperInvariant() + ")" : L.T("Title"), 0, y);
                TextBox b = new TextBox { Text = known != null ? known.GetExact(l) : t.Items.Count == 0 && t.Title.Text == "" ? (l == "tr" ? "Parametreler" : l == "en" ? "Parameters" : "") : l == langs[0] ? t.Title.Text : "" };
                b.SetBounds(120, y, 480, 26);
                b.TextChanged += delegate { ShowPreview(); };
                titles.Add(b);
                top.Controls.Add(b);
                y += 34;
            }
            Caption(top, L.T("Device"), 0, y);
            device.SetBounds(120, y, 110, 26);
            device.Text = t.Device;
            Caption(top, L.T("Columns"), 260, y);
            columns.SetBounds(340, y, 60, 26);
            columns.Value = Math.Max(1, Math.Min(12, t.Columns));
            Caption(top, L.T("Text height (mm)"), 430, y);
            size.SetBounds(590, y, 60, 26);
            size.Value = Math.Max(1.5m, Math.Min(8, (decimal)t.Size));
            top.Controls.AddRange(new Control[] { device, columns, size });
            device.TextChanged += delegate { ShowPreview(); };
            columns.ValueChanged += delegate { ShowPreview(); };
            size.ValueChanged += delegate { ShowPreview(); };

            grid.Dock = DockStyle.Fill;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersWidth = 28;
            grid.BackgroundColor = Theme.Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Theme.Border;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = grid.RowHeadersDefaultCellStyle.BackColor = Theme.Surface;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.SubText;
            grid.DefaultCellStyle.BackColor = Theme.Surface;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.RowHeaderSelect;
            foreach (string h in new[] { "Parameter", "Value", "Note" })
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T(h), FillWeight = h == "Note" ? 160 : 100, SortMode = DataGridViewColumnSortMode.NotSortable });
            // a colour code (BN-WH) as the word it is
            foreach (ParamItem i in t.Items) grid.Rows.Add(i.Name, WireColor.Shown(i.Value, L.Lang) ?? i.Value, WireColor.Shown(i.Note, L.Lang) ?? i.Note);
            grid.CellValueChanged += delegate { ShowPreview(); };
            grid.RowsRemoved += delegate { ShowPreview(); };
            grid.OwnPaste = Paste;
            grid.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)) { MoveRow(e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Delete && grid.SelectedRows.Count == 0) foreach (DataGridViewCell c in grid.SelectedCells) c.Value = "";
            };

            preview.BackColor = Color.White;
            preview.Dock = DockStyle.Right;
            preview.Width = 430;
            preview.SizeChanged += delegate { ShowPreview(); };

            Label hint = new Label { Height = 40, ForeColor = Theme.SubText, TextAlign = ContentAlignment.MiddleLeft,
                Text = L.T("Ctrl+V pastes a list copied from Excel, or lines like P7 = 0.1. Alt+Up / Alt+Down moves a row, Del removes a selected one.") };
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
            Ui.Add(this, preview, DockStyle.Right);
            Ui.Add(this, grid, DockStyle.Fill);
            grid.BringToFront();
            ShowPreview();
            Shown += delegate { ShowPreview(); };
        }

        private static void Caption(Control on, string text, int x, int y)
        {
            on.Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(x, y + 4), ForeColor = Theme.SubText });
        }

        private static string Value(DataGridViewRow r, int i) { return Convert.ToString(r.Cells[i].Value ?? "").Trim(); }

        private void Fill(ParamTableEntity t)
        {
            t.Device = device.Text.Trim();
            t.Columns = (int)columns.Value;
            t.Size = (float)size.Value;
            t.Items.Clear();
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow) continue;
                ParamItem i = new ParamItem { Name = Value(r, 0), Value = WireColor.KeepWord(Value(r, 1)), Note = WireColor.KeepWord(Value(r, 2)) };
                if (i.Name != "" || i.Value != "" || i.Note != "") t.Items.Add(i);
            }
        }

        private void ShowPreview()
        {
            if (preview.Width < 20 || preview.Height < 20) return;
            ParamTableEntity t = new ParamTableEntity();
            Fill(t);
            int lang = Math.Max(0, langs.IndexOf(App.Lang));
            t.Title.Text = titles[lang].Text != "" ? titles[lang].Text : titles[0].Text;
            t.Title.Size = table.Title.Size;
            Bitmap b = new Bitmap(preview.Width, preview.Height);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.White);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                RectangleF r = t.Bounds();
                float k = Math.Min(5f, Math.Min((b.Width - 24) / Math.Max(1, r.Width), (b.Height - 24) / Math.Max(1, r.Height)));
                g.TranslateTransform(12, 12);
                g.ScaleTransform(k, k);
                AutomationCad.Drawing.Renderer.DrawEntity(g, t, false, 0.25f, Color.Black);
            }
            Image old = preview.Image;
            preview.Image = b;
            if (old != null) old.Dispose();
        }

        private void MoveRow(int by)
        {
            if (grid.CurrentCell == null) return;
            int r = grid.CurrentCell.RowIndex, c = grid.CurrentCell.ColumnIndex, to = r + by, last = grid.Rows.Count - (grid.AllowUserToAddRows ? 2 : 1);
            if (r > last || to < 0 || to > last) return;
            for (int i = 0; i < 3; i++) { object v = grid[i, r].Value; grid[i, r].Value = grid[i, to].Value; grid[i, to].Value = v; }
            grid.CurrentCell = grid[c, to];
        }

        private void Paste()
        {
            string text;
            try { text = Clipboard.GetText(); } catch (Exception) { return; }
            if (string.IsNullOrEmpty(text)) return;
            int r = grid.CurrentCell == null ? grid.Rows.Count - 1 : grid.CurrentCell.RowIndex, c0 = grid.CurrentCell == null ? 0 : grid.CurrentCell.ColumnIndex;
            grid.EndEdit();
            foreach (string[] cells in Parse(text, c0))
            {
                while (r >= grid.Rows.Count - 1) grid.Rows.Add();
                for (int i = 0; i < cells.Length && c0 + i < 3; i++) grid[c0 + i, r].Value = cells[i];
                r++;
            }
            ShowPreview();
        }

        /// <summary>Rows of a copied list: columns by tabs, or "P7 = 0.1" / "P7: 0.1" lines (also several in one row).</summary>
        public static List<string[]> Parse(string text, int firstColumn)
        {
            List<string[]> rows = new List<string[]>();
            foreach (string[] line in TableClip.Read(text))
            {
                string[] cells = line.Select(x => x.Trim()).ToArray();
                if (firstColumn == 0 && cells.Any(x => x != "") && cells.Where(x => x != "").All(x => Regex.IsMatch(x, @"^[^=:]+[=:].*$")))
                    foreach (string x in cells.Where(q => q != "")) { int at = x.IndexOfAny(new[] { '=', ':' }); rows.Add(new[] { x.Substring(0, at).Trim(), x.Substring(at + 1).Trim() }); }
                else rows.Add(cells);
            }
            return rows;
        }

        private void Apply()
        {
            grid.EndEdit();
            Fill(table);
            List<string> now = titles.Select(b => b.Text.Trim()).ToList();
            string first, key;
            FieldsForm.TextFor(project, langs, now, out first, out key);
            LocText old = App.FindTranslationIn(project, App.Lib, table.Title.Key);
            bool same = langs.Select((l, i) => (old != null ? old.GetExact(l) : i == 0 ? table.Title.Text : "") == now[i]).All(x => x);
            if (!same) { table.Title.Text = first; table.Title.Key = key; }
            DialogResult = DialogResult.OK;
        }
    }
}
