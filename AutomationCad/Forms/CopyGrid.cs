using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>Cells on the clipboard as Excel writes and reads them: columns by tabs, rows by lines, and a cell that has several lines
    /// itself (or a tab) between quotes - so that it stays one cell on both ways.</summary>
    public static class TableClip
    {
        public static string Write(IEnumerable<IEnumerable<string>> rows)
        {
            return string.Join("\r\n", rows.Select(r => string.Join("\t", r.Select(Cell)))) + "\r\n";
        }

        private static string Cell(string s)
        {
            s = (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            return s.IndexOfAny(new[] { '\n', '\t' }) >= 0 || s.StartsWith("\"", StringComparison.Ordinal) ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        public static List<string[]> Read(string text)
        {
            text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            if (text.EndsWith("\n", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 1);
            List<string[]> rows = new List<string[]>();
            List<string> row = new List<string>();
            int i = 0;
            while (true)
            {
                string cell;
                int end = i < text.Length && text[i] == '"' ? Quoted(text, i, out cell) : Plain(text, i, out cell);
                row.Add(cell);
                if (end < text.Length && text[end] == '\t') { i = end + 1; continue; }
                rows.Add(row.ToArray());
                row = new List<string>();
                if (end >= text.Length) return rows;
                i = end + 1;
            }
        }

        private static int Plain(string t, int i, out string cell)
        {
            int e = t.IndexOfAny(new[] { '\t', '\n' }, i);
            if (e < 0) e = t.Length;
            cell = t.Substring(i, e - i);
            return e;
        }

        /// <summary>A cell between quotes; quotes that are only a part of the text (2" pipe, "x" axis) stay as they are.</summary>
        private static int Quoted(string t, int i, out string cell)
        {
            StringBuilder b = new StringBuilder();
            for (int k = i + 1; k < t.Length; k++)
            {
                if (t[k] != '"') { b.Append(t[k]); continue; }
                if (k + 1 < t.Length && t[k + 1] == '"') { b.Append('"'); k++; continue; }
                if (k + 1 == t.Length || t[k + 1] == '\t' || t[k + 1] == '\n') { cell = b.ToString(); return k + 1; }
                break;
            }
            return Plain(t, i, out cell);
        }
    }

    /// <summary>
    /// A table whose cells go to Excel and come back as they are. Ctrl+C: a cell with several lines stays one cell. Ctrl+V: whole rows
    /// find their own rows again (by the columns that cannot be edited, or KeyColumns), a smaller block goes in from the current cell
    /// on, one value fills every selected cell. Cells that cannot be edited stay.
    /// </summary>
    public class CopyGrid : DataGridView
    {
        /// <summary>The columns that tell a row (names); empty: those that cannot be edited.</summary>
        public string[] KeyColumns = new string[0];
        /// <summary>Written between the lines of a text where the table shows it in one line, null: a new line.</summary>
        public string LineBreak;
        public bool Pasting { get; private set; }
        public event Action PasteStarts, PasteEnds;
        /// <summary>Where the program shows how many cells were pasted.</summary>
        public static Action<string> Say = delegate { };

        private List<DataGridViewColumn> Shown { get { return Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToList(); } }

        private static string TextOf(DataGridViewCell c) { return Convert.ToString(c.FormattedValue is string ? c.FormattedValue : c.Value); }

        /// <summary>While the table is put together again: no news about the selection.</summary>
        public bool Quiet;

        protected override void OnSelectionChanged(EventArgs e) { if (!Quiet) base.OnSelectionChanged(e); }

        public void TellSelection() { OnSelectionChanged(EventArgs.Empty); }

        /// <summary>
        /// A text of several lines in a row that shows one: the lines with " / " between them. Windows writes a box or nothing at all for a new line,
        /// and the words of two lines ran together ("Output Conv. FrontClamping Relay"). Only drawn so: the text itself, copied and edited, keeps its lines.
        /// </summary>
        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            base.OnCellPainting(e);
            string s = e.FormattedValue as string;
            if (e.Handled || e.RowIndex < 0 || e.ColumnIndex < 0 || s == null || s.IndexOf('\n') < 0 || e.CellStyle.WrapMode == DataGridViewTriState.True || !(Columns[e.ColumnIndex] is DataGridViewTextBoxColumn)) return;
            e.Paint(e.CellBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
            Padding pad = e.CellStyle.Padding;
            Rectangle r = new Rectangle(e.CellBounds.X + pad.Left, e.CellBounds.Y + pad.Top, e.CellBounds.Width - 1 - pad.Horizontal, e.CellBounds.Height - 1 - pad.Vertical);
            bool right = e.CellStyle.Alignment == DataGridViewContentAlignment.MiddleRight, middle = e.CellStyle.Alignment == DataGridViewContentAlignment.MiddleCenter;
            TextRenderer.DrawText(e.Graphics, s.Replace("\r", "").Replace("\n", " / "), e.CellStyle.Font, r,
                (e.State & DataGridViewElementStates.Selected) != 0 ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
                | (right ? TextFormatFlags.Right : middle ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
            e.Handled = true;
        }

        public override DataObject GetClipboardContent()
        {
            List<DataGridViewCell> cells = SelectedCells.Cast<DataGridViewCell>().Where(c => c.Visible && c.RowIndex >= 0 && !Rows[c.RowIndex].IsNewRow).ToList();
            if (cells.Count == 0) return null;
            HashSet<DataGridViewCell> on = new HashSet<DataGridViewCell>(cells);
            HashSet<int> cols = new HashSet<int>(cells.Select(c => c.ColumnIndex));
            List<DataGridViewColumn> use = Shown.Where(c => cols.Contains(c.Index)).ToList();
            List<List<string>> rows = cells.Select(c => c.RowIndex).Distinct().OrderBy(r => r)
                .Select(r => use.Select(c => on.Contains(Rows[r].Cells[c.Index]) ? TextOf(Rows[r].Cells[c.Index]) : "").ToList()).ToList();
            // several whole rows: with the columns' names
            if (rows.Count > 1 && use.Count == Shown.Count && SelectionMode == DataGridViewSelectionMode.FullRowSelect) rows.Insert(0, use.Select(c => c.HeaderText).ToList());
            DataObject o = new DataObject();
            o.SetText(rows.Count == 1 && use.Count == 1 ? rows[0][0].Replace("\r\n", "\n").Replace("\n", "\r\n") : TableClip.Write(rows), TextDataFormat.UnicodeText);
            return o;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == (Keys.Control | Keys.V) && !ReadOnly && Columns.Cast<DataGridViewColumn>().Any(c => c.Visible && !c.ReadOnly))
            {
                e.Handled = true;
                if (OwnPaste != null) { OwnPaste(); return; }          // the window pastes itself
                string text = "";
                try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
                catch (System.Runtime.InteropServices.ExternalException) { return; }
                if (text != "") Paste(TableClip.Read(text));
                return;
            }
            base.OnKeyDown(e);
        }

        /// <summary>The window's own Ctrl+V, when it has one.</summary>
        public Action OwnPaste;

        /// <summary>Puts the rows in; the number of cells that changed.</summary>
        public int Paste(List<string[]> block)
        {
            if (block.Count == 0 || CurrentCell == null && Rows.Count == 0) return 0;
            if (IsCurrentCellInEditMode) EndEdit();
            List<DataGridViewColumn> shown = Shown;
            int changed = 0, lost = 0;
            Pasting = true;
            if (PasteStarts != null) PasteStarts();
            try
            {
                List<DataGridViewCell> selected = SelectedCells.Cast<DataGridViewCell>().ToList();
                if (block.Count == 1 && block[0].Length == 1 && selected.Count > 1 && SelectionMode != DataGridViewSelectionMode.FullRowSelect)
                {
                    foreach (DataGridViewCell c in selected) if (Put(c, block[0][0])) changed++;
                    return changed;
                }
                List<DataGridViewColumn> to;
                bool heads = block[0].Length > 1 && block[0].All(h => h.Trim() == "" || shown.Any(c => Same(c.HeaderText, h)));
                if (heads)
                {
                    to = block[0].Select(h => h.Trim() == "" ? null : shown.First(c => Same(c.HeaderText, h))).ToList();
                    block = block.Skip(1).ToList();
                }
                else if (block[0].Length >= shown.Count) to = shown;
                else to = shown.SkipWhile(c => CurrentCell != null && c.Index != CurrentCell.ColumnIndex).ToList();
                List<DataGridViewRow> rows = Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow).ToList();
                // whole rows find their own again
                List<int> keys = Enumerable.Range(0, to.Count).Where(i => to[i] != null && (KeyColumns.Length > 0 ? KeyColumns.Contains(to[i].Name) : to[i].ReadOnly)).ToList();
                Dictionary<string, List<DataGridViewRow>> byKey = keys.Count == 0 ? null
                    : rows.GroupBy(r => string.Join("\t", keys.Select(k => Norm(TextOf(r.Cells[to[k].Index]))))).ToDictionary(g => g.Key, g => g.ToList());
                Func<string[], List<DataGridViewRow>> find = cells =>
                {
                    List<DataGridViewRow> l;
                    return byKey != null && byKey.TryGetValue(string.Join("\t", keys.Select(k => k < cells.Length ? Norm(cells[k]) : "")), out l) ? l : null;
                };
                bool own = block.Any(b => find(b) != null);
                int at = CurrentCell == null ? 0 : Math.Max(0, rows.FindIndex(r => r.Index == CurrentCell.RowIndex));
                foreach (string[] cells in block)
                {
                    DataGridViewRow row = null;
                    if (own)
                    {
                        List<DataGridViewRow> l = find(cells);
                        if (l != null && l.Count > 0) { row = l[0]; if (l.Count > 1) l.RemoveAt(0); }
                    }
                    else if (at < rows.Count) row = rows[at++];
                    else if (AllowUserToAddRows) row = Rows[Rows.Add()];
                    if (row == null) { if (cells.Any(x => x.Trim() != "")) lost++; continue; }
                    for (int i = 0; i < cells.Length && i < to.Count; i++)
                        if (to[i] != null && !(own && keys.Contains(i)) && Put(row.Cells[to[i].Index], cells[i])) changed++;
                }
                return changed;
            }
            finally
            {
                Pasting = false;
                if (PasteEnds != null) PasteEnds();
                Say(string.Format(L.T("Pasted: {0} cells changed."), changed) + (lost > 0 ? " " + string.Format(L.T("{0} rows have no row in this table."), lost) : ""));
            }
        }

        private static string Norm(string s) { return System.Text.RegularExpressions.Regex.Replace((s ?? "").Trim(), @"\s*\r?\n\s*|\s+", " "); }
        private static bool Same(string a, string b) { return string.Equals(Norm(a), Norm(b), StringComparison.CurrentCultureIgnoreCase); }

        private bool Put(DataGridViewCell c, string text)
        {
            if (c.ReadOnly || c is DataGridViewButtonCell || c is DataGridViewCheckBoxCell || c is DataGridViewImageCell) return false;
            text = string.Join(LineBreak ?? "\n", (text ?? "").Replace("\r\n", "\n").Split('\n').Select(x => x.Trim())).Trim();
            DataGridViewComboBoxCell list = c as DataGridViewComboBoxCell;
            if (list != null && !list.Items.Cast<object>().Any(x => Convert.ToString(x) == text)) return false;
            if (Convert.ToString(c.Value).Replace("\r\n", "\n") == text) return false;
            c.Value = text;
            OnCellEndEdit(new DataGridViewCellEventArgs(c.ColumnIndex, c.RowIndex));     // as after typing it
            return true;
        }
    }
}
