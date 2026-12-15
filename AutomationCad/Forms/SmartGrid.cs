using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The standard table of the program: a quiet filter box under the caption of every text column (it only stands out
    /// when something is typed in it), click a caption to sort, and a line
    /// that says how many rows are shown. Filter: text = contains, "=text" = exactly, "!text" = does not contain,
    /// "=" alone = empty cells.
    /// </summary>
    public class SmartGrid : UserControl
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, string lp);
        private const int EM_SETCUEBANNER = 0x1501;

        public readonly DataGridView Grid = new DataGridView();
        private readonly Panel footer = new Panel { Height = 26, BackColor = Theme.Surface2 };
        private readonly Label count = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        private readonly LinkLabel clear = new LinkLabel { AutoSize = true, Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleRight };
        private readonly Dictionary<DataGridViewColumn, TextBox> filters = new Dictionary<DataGridViewColumn, TextBox>();
        private const int CaptionHeight = 26, FilterHeight = 24;

        /// <summary>
        /// A filter box without a frame: on the header colour it is only a faint "filter" hint; it gets a frame when the mouse
        /// is over it or it has the focus, and a blue background when it filters.
        /// </summary>
        private class FilterBox : Panel
        {
            public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None, Font = Theme.FontSmall };
            private bool hover;

            public FilterBox()
            {
                DoubleBuffered = true;
                Padding = new Padding(5, 4, 3, 0);
                Box.Dock = DockStyle.Fill;
                Controls.Add(Box);
                Box.MouseEnter += delegate { hover = true; Restyle(); };
                Box.MouseLeave += delegate { hover = false; Restyle(); };
                Box.GotFocus += delegate { Restyle(); };
                Box.LostFocus += delegate { Restyle(); };
                Box.TextChanged += delegate { Restyle(); };
                MouseEnter += delegate { hover = true; Restyle(); };
                MouseLeave += delegate { hover = Box.ClientRectangle.Contains(Box.PointToClient(Cursor.Position)); Restyle(); };
                MouseDown += delegate { Box.Focus(); };
                Restyle();
            }

            public bool Used { get { return Box.Text.Trim() != ""; } }

            private Color Back { get { return Used ? Theme.AccentSoft : (hover || Box.Focused) ? Theme.Surface : Theme.Surface2; } }

            private void Restyle()
            {
                BackColor = Back;
                Box.BackColor = Back;
                Box.ForeColor = Used ? Theme.AccentText : Theme.Text;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Color border = Used ? Theme.Accent : Box.Focused ? Theme.Accent : hover ? Theme.Border : Color.Empty;
                if (border.IsEmpty) return;
                using (Pen pen = new Pen(border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }
        private readonly ToolTip tip = new ToolTip();
        private bool applying;

        /// <summary>Raised after the filter changed (the visible rows changed).</summary>
        public event EventHandler FilterChanged;

        /// <summary>Extra condition a row must meet to be shown (quick filters of a window), or null.</summary>
        public Func<DataGridViewRow, bool> ExtraFilter;

        public SmartGrid()
        {
            BackColor = Theme.Surface;
            Grid.BackgroundColor = Theme.Surface;
            Grid.BorderStyle = BorderStyle.None;
            Grid.GridColor = Theme.Border;
            Grid.EnableHeadersVisualStyles = false;
            Grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            Grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            Grid.ColumnHeadersHeight = 30;
            Grid.CellPainting += PaintHeader;
            Grid.HandleCreated += delegate { LayoutFilters(); };
            Grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface2;
            Grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            Grid.ColumnHeadersDefaultCellStyle.Font = Theme.FontBold;
            Grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Surface2;
            Grid.RowHeadersDefaultCellStyle.BackColor = Theme.Surface2;
            Grid.RowHeadersWidth = 28;
            Grid.RowTemplate.Height = 28;
            Grid.DefaultCellStyle.BackColor = Theme.Surface;
            Grid.DefaultCellStyle.ForeColor = Theme.Text;
            Grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            Grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            Grid.AlternatingRowsDefaultCellStyle.BackColor = Theme.RowAlt;
            Grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Grid.ColumnWidthChanged += delegate { LayoutFilters(); };
            Grid.ColumnAdded += delegate(object s, DataGridViewColumnEventArgs e) { AddFilterBox(e.Column); };
            Grid.ColumnRemoved += delegate(object s, DataGridViewColumnEventArgs e) { RemoveFilterBox(e.Column); };
            Grid.ColumnDisplayIndexChanged += delegate { LayoutFilters(); };
            Grid.Scroll += delegate(object s, ScrollEventArgs e) { if (e.ScrollOrientation == ScrollOrientation.HorizontalScroll) LayoutFilters(); };
            Grid.RowHeadersWidthChanged += delegate { LayoutFilters(); };
            Grid.Resize += delegate { LayoutFilters(); };
            Grid.RowsAdded += delegate { CountLater(); };
            Grid.RowsRemoved += delegate { CountLater(); };
            Grid.DataError += delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };

            clear.Text = L.T("Clear filters");
            clear.LinkColor = Theme.Accent;
            clear.Padding = new Padding(0, 5, 8, 0);
            clear.LinkClicked += delegate { ClearFilters(); };
            count.ForeColor = Theme.SubText;
            count.Padding = new Padding(8, 0, 0, 0);
            footer.Controls.Add(count);
            footer.Controls.Add(clear);

            Ui.Add(this, footer, DockStyle.Bottom);
            Ui.Add(this, Grid, DockStyle.Fill);
            UpdateCount();
        }

        public DataGridViewTextBoxColumn AddColumn(string name, string header, float fillWeight = 100, bool readOnly = false)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = fillWeight, ReadOnly = readOnly, SortMode = DataGridViewColumnSortMode.Automatic };
            Grid.Columns.Add(c);
            return c;
        }

        private void AddFilterBox(DataGridViewColumn col)
        {
            if (!(col is DataGridViewTextBoxColumn) && !(col is DataGridViewComboBoxColumn)) return;
            FilterBox host = new FilterBox { Tag = col };
            TextBox box = host.Box;
            box.Tag = col;
            box.TextChanged += delegate { FilterSoon(); Grid.InvalidateColumn(col.Index); };
            box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape && box.Text != "") { box.Text = ""; e.SuppressKeyPress = true; } };
            box.HandleCreated += delegate { SendMessage(box.Handle, EM_SETCUEBANNER, (IntPtr)1, "⌕ " + L.T("filter")); };
            string hint = L.T("Shows the rows that contain this text. =text: exactly this text, !text: does not contain it, = alone: empty cells.");
            tip.SetToolTip(box, hint);
            tip.SetToolTip(host, hint);
            filters[col] = box;
            Grid.Controls.Add(host);
            Grid.ColumnHeadersHeight = CaptionHeight + FilterHeight + 2;
            LayoutFilters();
        }

        private void RemoveFilterBox(DataGridViewColumn col)
        {
            TextBox box;
            if (!filters.TryGetValue(col, out box)) return;
            filters.Remove(col);
            Control host = box.Parent;
            Grid.Controls.Remove(host);
            host.Dispose();
            if (filters.Count == 0) Grid.ColumnHeadersHeight = 30;
        }

        private void LayoutFilters()
        {
            if (Grid.Columns.Count == 0 || !Grid.IsHandleCreated) return;
            foreach (KeyValuePair<DataGridViewColumn, TextBox> f in filters)
            {
                Control host = f.Value.Parent;
                // the part of the caption cell that is on the screen (cut at the row headers and the right edge)
                Rectangle r = f.Key.Visible && f.Key.Index >= 0 ? Grid.GetCellDisplayRectangle(f.Key.Index, -1, true) : Rectangle.Empty;
                if (r.Width < 14) { host.Visible = false; continue; }
                host.SetBounds(r.X + 2, r.Y + CaptionHeight, r.Width - 5, FilterHeight - 1);
                host.Visible = true;
            }
        }

        /// <summary>Caption in the upper part of the header cell (the filter box is in the lower part).</summary>
        private void PaintHeader(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0) return;
            DataGridViewColumn col = Grid.Columns[e.ColumnIndex];
            TextBox box;
            bool hasBox = filters.TryGetValue(col, out box);
            if (!hasBox && filters.Count == 0) return;                       // ordinary header
            e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
            bool used = hasBox && box.Text.Trim() != "";
            Rectangle cap = new Rectangle(e.CellBounds.X + 6, e.CellBounds.Y, e.CellBounds.Width - 22, CaptionHeight);
            TextRenderer.DrawText(e.Graphics, col.HeaderText, Theme.FontBold, cap, used ? Theme.AccentText : Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            SortOrder so = col.HeaderCell.SortGlyphDirection;
            if (so != SortOrder.None)
            {
                int cx = e.CellBounds.Right - 12, cy = e.CellBounds.Y + CaptionHeight / 2;
                Point[] tri = so == SortOrder.Ascending
                    ? new[] { new Point(cx - 4, cy + 2), new Point(cx + 4, cy + 2), new Point(cx, cy - 3) }
                    : new[] { new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3) };
                using (SolidBrush b = new SolidBrush(Theme.SubText))
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.FillPolygon(b, tri);
                }
            }
            e.Handled = true;
        }

        private static bool Has(string cell, string part)
        {
            return cell.IndexOf(part, StringComparison.CurrentCultureIgnoreCase) >= 0 || cell.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool Matches(string cell, string filter)
        {
            if (filter == "") return true;
            cell = cell ?? "";
            if (filter == "=") return cell.Trim() == "";
            // both comparisons: with Turkish Windows "i" and "I" are different letters, but ids and part numbers are plain ASCII
            if (filter.StartsWith("=", StringComparison.Ordinal))
            {
                string want = filter.Substring(1).Trim();
                return string.Equals(cell.Trim(), want, StringComparison.CurrentCultureIgnoreCase) || string.Equals(cell.Trim(), want, StringComparison.OrdinalIgnoreCase);
            }
            if (filter.StartsWith("!", StringComparison.Ordinal) && filter.Length > 1) return !Has(cell, filter.Substring(1));
            return Has(cell, filter);
        }

        public bool RowMatches(DataGridViewRow row)
        {
            if (ExtraFilter != null && !ExtraFilter(row)) return false;
            foreach (KeyValuePair<DataGridViewColumn, TextBox> f in filters)
            {
                string text = f.Value.Text.Trim();
                if (text == "") continue;
                object v = row.Cells[f.Key.Index].FormattedValue ?? row.Cells[f.Key.Index].Value;
                if (!Matches(Convert.ToString(v), text)) return false;
            }
            return true;
        }

        public void ApplyFilter()
        {
            applying = true;
            try
            {
                Grid.EndEdit();
                if (Grid.CurrentRow != null && !Grid.CurrentRow.IsNewRow && !RowMatches(Grid.CurrentRow)) Grid.CurrentCell = null;
                foreach (DataGridViewRow row in Grid.Rows)
                {
                    if (row.IsNewRow) continue;
                    bool show = RowMatches(row);
                    if (row.Visible != show) row.Visible = show;        // changing a row is slow, most stay as they are
                }
            }
            finally { applying = false; }
            UpdateCount();
            if (FilterChanged != null) FilterChanged(this, EventArgs.Empty);
        }

        /// <summary>Removes all columns (and their filter boxes), e.g. before the columns are built again.</summary>
        public void ClearColumns()
        {
            foreach (DataGridViewColumn c in filters.Keys.ToList()) RemoveFilterBox(c);
            Grid.Rows.Clear();
            Grid.Columns.Clear();
        }

        // Typing in a filter box of a large table: filter when the typing pauses, not after every letter.
        private Timer filterTimer;
        private void FilterSoon()
        {
            if (Grid.Rows.Count < 400) { ApplyFilter(); return; }
            if (filterTimer == null)
            {
                filterTimer = new Timer { Interval = 180 };
                filterTimer.Tick += delegate { filterTimer.Stop(); if (!IsDisposed) ApplyFilter(); };
                Disposed += delegate { filterTimer.Dispose(); };
            }
            filterTimer.Stop();
            filterTimer.Start();
        }

        public void ClearFilters()
        {
            foreach (TextBox b in filters.Values) b.Text = "";
            if (filterTimer != null) filterTimer.Stop();
            ApplyFilter();
        }

        /// <summary>Puts a text into the filter box of a column.</summary>
        public void SetFilter(string column, string text)
        {
            DataGridViewColumn col = Grid.Columns[column];
            TextBox box;
            if (col != null && filters.TryGetValue(col, out box)) box.Text = text;
        }

        public bool Filtered { get { return filters.Values.Any(b => b.Text.Trim() != "") || ExtraFilter != null; } }

        private void UpdateCount()
        {
            int total = Grid.Rows.Cast<DataGridViewRow>().Count(r => !r.IsNewRow);
            int shown = Grid.Rows.Cast<DataGridViewRow>().Count(r => !r.IsNewRow && r.Visible);
            bool hidden = shown < total || filters.Values.Any(b => b.Text.Trim() != "");
            count.Text = hidden ? string.Format(L.T("{0} of {1} rows"), shown, total) : string.Format(L.T("{0} rows"), total);
            clear.Visible = filters.Values.Any(b => b.Text.Trim() != "");
        }

        public void RefreshCount() { UpdateCount(); }

        // Filling a table adds rows one by one: count once afterwards instead of after every row.
        private bool countPending;
        private void CountLater()
        {
            if (applying || countPending) return;
            if (!IsHandleCreated) { UpdateCount(); return; }
            countPending = true;
            BeginInvoke(new Action(delegate { countPending = false; UpdateCount(); }));
        }
    }
}
