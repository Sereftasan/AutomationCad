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

        public readonly DataGridView Grid = new FastGrid();

        /// <summary>A DataGridView drawn into a buffer first: Windows' own one draws every cell straight to the screen, a
        /// quarter of a second or more a scroll step on a full page of a long list.</summary>
        private sealed class FastGrid : CopyGrid
        {
            public FastGrid()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, IntPtr lp);

        /// <summary>The grid not drawn while many rows change (Windows only; elsewhere nothing happens).</summary>
        public void Redraw(bool on)
        {
            if (!Grid.IsHandleCreated || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                SendMessage(Grid.Handle, 0x000B, on ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
                if (on) Grid.Invalidate(true);
            }
            catch (Exception) { }
        }
        private readonly Panel footer = new Panel { Height = 26, BackColor = Theme.Window };
        private readonly Label count = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        private readonly LinkLabel clear = new LinkLabel { AutoSize = true, Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleRight };
        private readonly Dictionary<DataGridViewColumn, TextBox> filters = new Dictionary<DataGridViewColumn, TextBox>();
        private const int CaptionHeight = 30, FilterHeight = 26;

        /// <summary>
        /// A filter box without a frame: on the header colour it is only a faint "filter" hint; it gets a frame when the mouse
        /// is over it or it has the focus, and a blue background when it filters.
        /// </summary>
        private class FilterBox : Panel
        {
            public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None, Font = Theme.FontSmall };
            private bool hover;
            private List<KeyValuePair<string, int>> choices;
            public event Action OpenList;

            /// <summary>The column's values when it has few (a list to pick from), null when it has many.</summary>
            public List<KeyValuePair<string, int>> Choices
            {
                get { return choices; }
                set
                {
                    choices = value;
                    Padding = new Padding(5, 4, choices != null ? 18 : 3, 0);
                    Cursor = choices != null ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            }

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
                MouseDown += delegate { Box.Focus(); if (choices != null && OpenList != null) OpenList(); };
                Box.MouseDown += delegate(object s, MouseEventArgs e) { if (choices != null && Box.Text == "" && e.Button == MouseButtons.Left && OpenList != null) OpenList(); };
                Box.KeyDown += delegate(object s, KeyEventArgs e) { if (choices != null && (e.KeyCode == Keys.Down && e.Alt || e.KeyCode == Keys.F4) && OpenList != null) { OpenList(); e.SuppressKeyPress = true; } };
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
                Color border = Used ? Theme.Accent : Box.Focused ? Theme.SubText : hover ? Theme.Border : Color.Empty;
                if (choices != null)
                {
                    // a combo's arrow: the column's values are a click away
                    int cx = Width - 10, cy = Height / 2;
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (Pen a = new Pen(Used ? Theme.AccentText : Theme.SubText, 1.4f))
                        e.Graphics.DrawLines(a, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
                    if (border.IsEmpty) border = Theme.Border;
                }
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

        /// <summary>What the empty table says in its middle (why it is empty, what to do), and its line under it.</summary>
        public string EmptyText = "", EmptyHint = "";
        public string EmptyIcon = "check";

        private void PaintEmpty(object sender, PaintEventArgs e)
        {
            if (EmptyText == "" || Grid.Rows.GetRowCount(DataGridViewElementStates.Visible) > 0) return;
            Graphics g = e.Graphics;
            int top = Grid.ColumnHeadersVisible ? Grid.ColumnHeadersHeight : 0;
            Rectangle area = new Rectangle(0, top, Grid.ClientSize.Width, Math.Max(160, Grid.ClientSize.Height - top));
            int cy = area.Y + Math.Min(area.Height / 2 - 40, 160);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Blend(Theme.Surface, Theme.Accent, Theme.IsDark ? 0.2f : 0.1f))) g.FillEllipse(b, area.Width / 2 - 32, cy - 32, 64, 64);
            Image img = Icons.Get(EmptyIcon, 32);
            if (img != null) g.DrawImage(img, area.Width / 2 - 16, cy - 16, 32, 32);
            TextRenderer.DrawText(g, EmptyText, Theme.Heading, new Rectangle(20, cy + 44, area.Width - 40, 26), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (EmptyHint != "")
                TextRenderer.DrawText(g, EmptyHint, Theme.Font, new Rectangle(area.Width / 2 - 320, cy + 74, 640, 60), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        public SmartGrid()
        {
            BackColor = Theme.Surface;
            Grid.BackgroundColor = Theme.Surface;
            Grid.BorderStyle = BorderStyle.None;
            // a table as on Chrome's pages: white, lines between the rows only, the column names grey and bold
            Grid.GridColor = Theme.Divider;
            Looks.RowLines(Grid);
            Grid.EnableHeadersVisualStyles = false;
            Grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            Grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            Grid.ColumnHeadersHeight = 34;
            Grid.CellPainting += PaintHeader;
            Grid.Paint += PaintEmpty;
            Grid.HandleCreated += delegate { LayoutColumns(); };
            Grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
            Grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.SubText;
            Grid.ColumnHeadersDefaultCellStyle.Font = Theme.FontBold;
            Grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Surface;
            Grid.RowHeadersDefaultCellStyle.BackColor = Theme.Surface;
            Grid.RowHeadersWidth = 28;
            Grid.RowTemplate.Height = 30;
            Grid.DefaultCellStyle.BackColor = Theme.Surface;          // else white rows when the program starts dark
            Grid.DefaultCellStyle.ForeColor = Theme.Text;
            Grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            Grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            Grid.DefaultCellStyle.Padding = new Padding(4, 0, 2, 0);
            Grid.AlternatingRowsDefaultCellStyle.BackColor = Theme.Surface;
            // the columns are laid out here (LayoutColumns), not by the grid's own Fill mode: a column made wider there took the
            // room from the others until their shares went below nothing and they disappeared
            Grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            Grid.AllowUserToOrderColumns = true;        // a caption dragged left or right moves its column
            Grid.ColumnWidthChanged += delegate(object s, DataGridViewColumnEventArgs e) { if (layingOut) return; if (!restoring) { TakeWidths(); FillGapSoon(e.Column); } LayoutFilters(); KeepLayoutSoon(); };
            Grid.ColumnStateChanged += delegate(object s, DataGridViewColumnStateChangedEventArgs e) { if (e.StateChanged == DataGridViewElementStates.Visible) ShownOrHidden(e.Column); };
            Grid.ColumnHeaderMouseClick += delegate(object s, DataGridViewCellMouseEventArgs e) { if (e.Button == MouseButtons.Right && e.ColumnIndex >= 0) ShowColumnsMenu(Grid.Columns[e.ColumnIndex], Grid.PointToClient(Cursor.Position), Grid); };
            Grid.ColumnAdded += delegate(object s, DataGridViewColumnEventArgs e) { AddFilterBox(e.Column); defaultWeights[e.Column.Name] = e.Column.FillWeight; RestoreColumn(e.Column); LayoutSoon(); };
            Grid.ColumnRemoved += delegate(object s, DataGridViewColumnEventArgs e) { RemoveFilterBox(e.Column); };
            Grid.ColumnDisplayIndexChanged += delegate { LayoutFilters(); if (!restoring) { orderByHand = true; KeepLayoutSoon(); } };
            Grid.Scroll += delegate(object s, ScrollEventArgs e) { if (e.ScrollOrientation == ScrollOrientation.HorizontalScroll) LayoutFilters(); };
            Grid.RowHeadersWidthChanged += delegate { LayoutFilters(); };
            Grid.Resize += delegate { LayoutColumns(); };
            Grid.RowsAdded += delegate { CountLater(); ChoicesLater(); };
            Grid.RowsRemoved += delegate { CountLater(); ChoicesLater(); };
            Grid.CellValueChanged += delegate { if (!fillingRows) touched = true; ChoicesLater(); };
            VisibleChanged += delegate { if (choicesDirty && Visible) ChoicesLater(); };
            HandleCreated += delegate { if (choicesDirty) ChoicesLater(); };
            WatchDrags();
            Grid.DataError += delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };

            clear.Text = L.T("Clear filters");
            clear.LinkColor = Theme.AccentText;
            clear.Padding = new Padding(0, 5, 8, 0);
            clear.LinkClicked += delegate { ClearFilters(); };
            count.ForeColor = Theme.SubText;
            count.Padding = new Padding(8, 0, 0, 0);
            columnsLink.Text = L.T("Columns...");
            columnsLink.LinkColor = Theme.AccentText;
            columnsLink.Padding = new Padding(0, 5, 8, 0);
            columnsLink.Visible = false;
            columnsLink.LinkClicked += delegate { ShowColumnsMenu(null, new Point(0, 0), columnsLink); };
            footer.Controls.Add(count);
            footer.Controls.Add(clear);
            footer.Controls.Add(columnsLink);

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
            host.OpenList += delegate { ShowChoices(col, host); };
            box.HandleCreated += delegate { try { SendMessage(box.Handle, EM_SETCUEBANNER, (IntPtr)1, "⌕ " + L.T("filter")); } catch (Exception) { /* no Windows: no hint */ } };
            string hint = L.T("Shows the rows that contain this text. =text: exactly this text, =a|b: exactly one of them, !text: does not contain it, = alone: empty cells.");
            tip.SetToolTip(box, hint);
            tip.SetToolTip(host, hint);
            filters[col] = box;
            Grid.Controls.Add(host);
            Grid.ColumnHeadersHeight = CaptionHeight + FilterHeight + 2;
            LayoutFilters();
        }

        /// <summary>Puts the cursor into the first filter box (Ctrl+F). False: it is there already, or there is none.</summary>
        public bool FocusFilter()
        {
            if (filters.Values.Any(f => f.Focused)) return false;
            TextBox box = filters.OrderBy(f => f.Key.DisplayIndex).Where(f => f.Key.Visible).Select(f => f.Value).FirstOrDefault();
            if (box == null) return false;
            box.Focus();
            box.SelectAll();
            return true;
        }

        private void RemoveFilterBox(DataGridViewColumn col)
        {
            TextBox box;
            if (!filters.TryGetValue(col, out box)) return;
            filters.Remove(col);
            Control host = box.Parent;
            Grid.Controls.Remove(host);
            host.Dispose();
            if (filters.Count == 0) Grid.ColumnHeadersHeight = 34;
        }

        private void LayoutFilters()
        {
            if (Grid.Columns.Count == 0 || !Grid.IsHandleCreated || dragging) return;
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

        // while a caption or a column's edge is dragged the filter boxes are out of the way: the grid draws its moving marks by
        // inverting the screen, and on the boxes (windows of their own) those marks stayed
        private bool dragging;
        private Point pressed = Point.Empty;

        private void WatchDrags()
        {
            Grid.MouseDown += delegate(object s, MouseEventArgs e)
            {
                pressed = Point.Empty;
                if (e.Button != MouseButtons.Left || e.Y > Grid.ColumnHeadersHeight) return;
                pressed = e.Location;
                if (Cursor.Current == Cursors.SizeWE || Grid.Cursor == Cursors.SizeWE) HideBoxes();
            };
            Grid.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (dragging && (Control.MouseButtons & MouseButtons.Left) == 0) DragDone();
                if (!dragging && pressed != Point.Empty && e.Button == MouseButtons.Left && Math.Abs(e.X - pressed.X) + Math.Abs(e.Y - pressed.Y) > 2) HideBoxes();
            };
            Grid.MouseUp += delegate { pressed = Point.Empty; DragDone(); };
            Grid.MouseCaptureChanged += delegate { if (!Grid.Capture) DragDone(); };
        }

        private void HideBoxes()
        {
            if (dragging) return;
            dragging = true;
            foreach (TextBox f in filters.Values) f.Parent.Visible = false;
            Grid.Update();
        }

        private void DragDone()
        {
            if (!dragging) return;
            // after the grid has moved the column or set its width
            if (IsHandleCreated) BeginInvoke(new Action(delegate { dragging = false; if (IsDisposed) return; LayoutFilters(); Grid.Invalidate(true); }));
            else dragging = false;
        }

        /// <summary>No narrower than its caption, at first (a column made narrower by hand may be).</summary>
        private int LeastOf(DataGridViewColumn c)
        {
            int cap = TextRenderer.MeasureText(c.HeaderText, Theme.FontBold).Width + 26;
            return Math.Max(Math.Max(LeastWidth, c.MinimumWidth), Math.Min(cap, 130));
        }

        /// <summary>Caption in the upper part of the header cell (the filter box is in the lower part).</summary>
        private void PaintHeader(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0) return;
            DataGridViewColumn col = Grid.Columns[e.ColumnIndex];
            TextBox box;
            bool hasBox = filters.TryGetValue(col, out box);
            // white, the name grey and bold, a line under the row and a short one between the columns
            using (SolidBrush b = new SolidBrush(Theme.Surface)) e.Graphics.FillRectangle(b, e.CellBounds);
            using (Pen p = new Pen(Theme.Divider))
            {
                e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
                e.Graphics.DrawLine(p, e.CellBounds.Right - 1, e.CellBounds.Top + 8, e.CellBounds.Right - 1, e.CellBounds.Top + (filters.Count > 0 ? CaptionHeight : e.CellBounds.Height) - 8);
            }
            bool used = hasBox && box.Text.Trim() != "";
            Rectangle cap = new Rectangle(e.CellBounds.X + 8, e.CellBounds.Y, e.CellBounds.Width - 24, filters.Count > 0 ? CaptionHeight : e.CellBounds.Height);
            TextRenderer.DrawText(e.Graphics, col.HeaderText, Theme.FontBold, cap, used ? Theme.AccentText : Theme.SubText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            SortOrder so = col.HeaderCell.SortGlyphDirection;
            if (so != SortOrder.None)
            {
                int cx = e.CellBounds.Right - 12, cy = e.CellBounds.Y + (filters.Count > 0 ? CaptionHeight : e.CellBounds.Height) / 2;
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
            if (filter.StartsWith("=", StringComparison.Ordinal) && filter.IndexOf('|') > 0)
            {
                // picked from the column's list: one of these exactly
                foreach (string alt in filter.Substring(1).Split('|'))
                {
                    string w = alt.Trim();
                    if (string.Equals(cell.Trim(), w, StringComparison.CurrentCultureIgnoreCase) || string.Equals(cell.Trim(), w, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            if (filter.StartsWith("=", StringComparison.Ordinal))
            {
                string want = filter.Substring(1).Trim();
                return string.Equals(cell.Trim(), want, StringComparison.CurrentCultureIgnoreCase) || string.Equals(cell.Trim(), want, StringComparison.OrdinalIgnoreCase);
            }
            if (filter.StartsWith("!", StringComparison.Ordinal) && filter.Length > 1) return !Has(cell, filter.Substring(1));
            return Has(cell, filter);
        }

        /// <summary>The filters that say something now, with their texts: read once for a whole table. Windows is asked for the text of a box
        /// each time - seventeen boxes for each of 2400 rows held the Signals page up for seconds.</summary>
        private List<KeyValuePair<int, string>> FiltersNow()
        {
            return filters.Where(f => f.Key.Index >= 0).Select(f => new KeyValuePair<int, string>(f.Key.Index, f.Value.Text.Trim())).Where(f => f.Value != "").ToList();
        }

        private bool RowMatches(DataGridViewRow row, List<KeyValuePair<int, string>> now)
        {
            if (ExtraFilter != null && !ExtraFilter(row)) return false;
            foreach (KeyValuePair<int, string> f in now)
                if (!Matches(Convert.ToString(row.Cells[f.Key].FormattedValue ?? row.Cells[f.Key].Value), f.Value)) return false;
            return true;
        }

        private List<object[]> filled;                       // what Fill put in last, in its order
        private List<DataGridViewRow> filledRows;
        private bool touched, fillingRows;                   // a cell was changed since (by hand)

        /// <summary>
        /// Puts the rows in, all at once and only when they are others than the ones that stand there: a page that is opened again
        /// is there at once, with its place, its order and its filters. style: colours of a new row. True: the rows are new.
        /// </summary>
        public bool Fill(IList<object[]> data, IList<object> tags, Action<DataGridViewRow, int> style = null)
        {
            if (filled != null && !touched && filled.Count == data.Count && Grid.Rows.Count == data.Count && Enumerable.Range(0, data.Count).All(i => filled[i].SequenceEqual(data[i])))
            {
                for (int i = 0; i < tags.Count; i++) filledRows[i].Tag = tags[i];
                return false;
            }
            DataGridViewColumn by = Grid.SortedColumn;
            System.ComponentModel.ListSortDirection way = Grid.SortOrder == SortOrder.Descending ? System.ComponentModel.ListSortDirection.Descending : System.ComponentModel.ListSortDirection.Ascending;
            List<DataGridViewRow> rows = new List<DataGridViewRow>(data.Count);
            for (int i = 0; i < data.Count; i++)
            {
                DataGridViewRow r = new DataGridViewRow { Height = Grid.RowTemplate.Height };
                r.CreateCells(Grid, data[i]);
                r.Tag = tags[i];
                if (style != null) style(r, i);
                rows.Add(r);
            }
            fillingRows = true;
            Redraw(false);
            try
            {
                Grid.Rows.Clear();
                Grid.Rows.AddRange(rows.ToArray());
                if (by != null && Grid.Columns.Contains(by)) Grid.Sort(by, way);
            }
            finally { fillingRows = false; Redraw(true); }
            filled = data.ToList();
            filledRows = rows;
            touched = false;
            return true;
        }

        /// <summary>Many rows shown or hidden: a table lays itself out again for each row it shows - out of the table and back in, all
        /// at once, two thousand rows take a moment instead of seconds.</summary>
        private void ShowAtOnce(List<DataGridViewRow> other)
        {
            CopyGrid g = (CopyGrid)Grid;
            DataGridViewRow at = g.CurrentCell == null ? null : g.CurrentCell.OwningRow;
            int col = g.CurrentCell == null ? 0 : g.CurrentCell.ColumnIndex;
            List<DataGridViewCell> picked = g.SelectionMode != DataGridViewSelectionMode.FullRowSelect ? g.SelectedCells.Cast<DataGridViewCell>().ToList() : new List<DataGridViewCell>();
            List<DataGridViewRow> pickedRows = g.SelectedRows.Cast<DataGridViewRow>().ToList();
            DataGridViewRow[] all = g.Rows.Cast<DataGridViewRow>().ToArray();
            bool was = fillingRows;
            g.Quiet = fillingRows = true;
            try
            {
                g.CurrentCell = null;
                g.Rows.Clear();
                foreach (DataGridViewRow r in other) r.Visible = !r.Visible;
                g.Rows.AddRange(all);
                if (at != null && at.Visible && g.Columns[col].Visible) g.CurrentCell = at.Cells[col];
                g.ClearSelection();
                foreach (DataGridViewRow r in pickedRows) if (r.Visible) r.Selected = true;
                foreach (DataGridViewCell c in picked) if (c.OwningRow.Visible) c.Selected = true;
            }
            finally { g.Quiet = false; fillingRows = was; }
            if (g.CurrentCell == null || g.CurrentCell.OwningRow != at) g.TellSelection();       // the row that was open is not shown any more
        }

        public void ApplyFilter()
        {
            applying = true;
            Redraw(false);
            try
            {
                Grid.EndEdit();
                List<KeyValuePair<int, string>> now = FiltersNow();
                if (Grid.CurrentRow != null && !Grid.CurrentRow.IsNewRow && !RowMatches(Grid.CurrentRow, now)) Grid.CurrentCell = null;
                List<DataGridViewRow> other = Grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow && r.Visible != RowMatches(r, now)).ToList();
                if (other.Count > 80 && !Grid.AllowUserToAddRows) ShowAtOnce(other);
                else foreach (DataGridViewRow row in other) row.Visible = !row.Visible;
            }
            finally { applying = false; Redraw(true); }
            UpdateCount();
            if (FilterChanged != null) FilterChanged(this, EventArgs.Empty);
        }

        /// <summary>Removes all columns (and their filter boxes), e.g. before the columns are built again.</summary>
        public void ClearColumns()
        {
            foreach (DataGridViewColumn c in filters.Keys.ToList()) RemoveFilterBox(c);
            filled = null;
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

        // ------------------------------------------------------------------ a column's values to pick from

        private const int MaxChoices = 14;
        private Timer choicesTimer;

        private bool choicesDirty;

        private void ChoicesLater()
        {
            choicesDirty = true;
            if (!IsHandleCreated || !Visible) return;
            if (choicesTimer == null)
            {
                choicesTimer = new Timer { Interval = 400 };
                choicesTimer.Tick += delegate { choicesTimer.Stop(); if (!IsDisposed) { choicesDirty = false; FindChoices(); } };
                Disposed += delegate { choicesTimer.Dispose(); };
            }
            choicesTimer.Stop();
            choicesTimer.Start();
        }

        /// <summary>The columns whose cells have only a few different values (and repeat them) get the list of those values
        /// in their filter box: a click picks one or more, as a combo would.</summary>
        private void FindChoices()
        {
            List<DataGridViewColumn> open = filters.Keys.Where(c => c.Index >= 0 && c.Visible).ToList();
            Dictionary<DataGridViewColumn, Dictionary<string, int>> seen = open.ToDictionary(c => c, c => new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase));
            int rows = 0;
            foreach (DataGridViewRow r in Grid.Rows)
            {
                if (r.IsNewRow) continue;
                rows++;
                for (int k = open.Count - 1; k >= 0; k--)
                {
                    DataGridViewColumn col = open[k];
                    string v = (Convert.ToString(r.Cells[col.Index].Value) ?? "").Trim();
                    Dictionary<string, int> d = seen[col];
                    int n;
                    d.TryGetValue(v, out n);
                    d[v] = n + 1;
                    if (d.Count > MaxChoices) { open.RemoveAt(k); seen[col] = null; }
                }
                if (open.Count == 0) break;
            }
            foreach (KeyValuePair<DataGridViewColumn, TextBox> f in filters)
            {
                FilterBox host = f.Value.Parent as FilterBox;
                if (host == null) continue;
                Dictionary<string, int> d;
                bool few = seen.TryGetValue(f.Key, out d) && d != null && d.Count >= 2 && d.Count < rows && (d.Count * 2 <= rows || rows >= 60);
                List<KeyValuePair<string, int>> list = null;
                if (few)
                {
                    double num;
                    bool numbers = d.Keys.Where(k => k != "").All(k => double.TryParse(k, out num));
                    list = d.OrderBy(x => x.Key == "" ? 1 : 0)
                            .ThenBy(x => numbers && x.Key != "" ? double.Parse(x.Key) : 0)
                            .ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
                }
                host.Choices = list;
            }
        }

        /// <summary>A column's values as a list under its filter box: ticking some shows the rows with one of them.</summary>
        private void ShowChoices(DataGridViewColumn col, FilterBox host)
        {
            if (host.Choices == null) return;
            TextBox box = host.Box;
            string t = box.Text.Trim();
            HashSet<string> picked = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            if (t.StartsWith("=")) foreach (string a in t.Substring(1).Split('|')) picked.Add(a.Trim());
            ContextMenuStrip menu = new ContextMenuStrip { Renderer = new ModernRenderer(), ShowCheckMargin = true, ShowImageMargin = false };
            bool closing = false;
            ToolStripMenuItem all = new ToolStripMenuItem(L.T("Everything")) { Checked = t == "" };
            all.Click += delegate { closing = true; box.Text = ""; menu.Close(); };
            menu.Items.Add(all);
            menu.Items.Add(new ToolStripSeparator());
            List<ToolStripMenuItem> items = new List<ToolStripMenuItem>();
            foreach (KeyValuePair<string, int> c in host.Choices)
            {
                string v = c.Key;
                ToolStripMenuItem it = new ToolStripMenuItem(v == "" ? L.T("(empty)") : v) { Checked = t != "" && picked.Contains(v), CheckOnClick = true, Tag = v, ShortcutKeyDisplayString = c.Value.ToString() };
                it.CheckedChanged += delegate
                {
                    List<string> on = items.Where(x => x.Checked).Select(x => (string)x.Tag).ToList();
                    // one value: =value (= alone: the empty cells); more: =a|b
                    box.Text = on.Count == 0 ? "" : "=" + string.Join("|", on);
                    all.Checked = on.Count == 0;
                };
                items.Add(it);
                menu.Items.Add(it);
            }
            // the menu stays open while values are ticked; a click outside (or Esc) closes it
            menu.Closing += delegate(object s, ToolStripDropDownClosingEventArgs e) { if (!closing && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
            menu.Closed += delegate { BeginInvoke(new Action(delegate { menu.Dispose(); })); };
            menu.Show(host, new Point(0, host.Height));
        }

        // ================================================================== the columns: shown or hidden, their widths

        // kept per table in the settings ("tables" > the table's key > a column's name: its width, hidden) - a table with
        // no key keeps nothing; a right click on a column's caption (or Columns... under the table) shows or hides columns
        private string layoutKey;
        private readonly Dictionary<string, float> defaultWeights = new Dictionary<string, float>();
        private readonly LinkLabel columnsLink = new LinkLabel { AutoSize = true, Dock = DockStyle.Right };
        private bool restoring;
        private Timer keepTimer;
        private readonly HashSet<string> userHidden = new HashSet<string>();      // the columns hidden by hand

        /// <summary>A column the user hid (its table shows it no more, even where the program would).</summary>
        public bool HiddenByUser(string column) { return userHidden.Contains(column); }

        /// <summary>A column shown or hidden: its filter emptied when hidden (it would hide rows for a reason no longer shown),
        /// the columns laid out again.</summary>
        private void ShownOrHidden(DataGridViewColumn c)
        {
            TextBox fb;
            if (!c.Visible && filters.TryGetValue(c, out fb) && fb.Text != "") fb.Text = "";
            LayoutFilters();
            if (IsHandleCreated) BeginInvoke(new Action(Refill));
        }

        private void SetShown(DataGridViewColumn c, bool shown)
        {
            if (shown) userHidden.Remove(c.Name); else userHidden.Add(c.Name);
            if (c.Visible == shown) return;
            c.Visible = shown;
            ShownOrHidden(c);
            KeepLayoutSoon();
        }

        /// <summary>The name the table's columns (shown or hidden, their widths) are kept by; set once the columns are added.</summary>
        public string LayoutKey
        {
            get { return layoutKey; }
            set
            {
                layoutKey = value;
                columnsLink.Visible = value != null;
                foreach (DataGridViewColumn c in Grid.Columns) RestoreColumn(c);
                orderKept = true;
                LayoutColumns();
            }
        }

        private JsonObject Kept(bool make)
        {
            if (layoutKey == null) return null;
            JsonObject all = App.Settings.Obj("tables");
            if (all == null) { if (!make) return null; App.Settings["tables"] = all = new JsonObject(); }
            JsonObject t = all.Obj(layoutKey);
            if (t == null && make) all[layoutKey] = t = new JsonObject();
            return t;
        }

        /// <summary>The filling columns laid out again across the table (a column shown or hidden), the filter boxes on them.</summary>
        private void Refill()
        {
            // widths set by hand: a column gone leaves its room to the others
            double sum = shares.Count == 0 ? 1 : Laid().Sum(c => ShareOf(c));
            if (shares.Count > 0 && sum > 0 && sum < 1) foreach (DataGridViewColumn c in Laid().ToList()) shares[c.Name] = ShareOf(c) / sum;
            LayoutColumns();
        }

        /// <summary>False: the table's page sets its columns' widths itself.</summary>
        public bool FitColumns = true;

        // each column's width as a part of the table's: by its FillWeight, until a column is made wider or narrower by hand -
        // from then on as they were left (all of them together may be wider than the table: it scrolls sideways)
        private readonly Dictionary<string, double> shares = new Dictionary<string, double>();
        private bool layingOut, orderKept, orderByHand, layoutPending;
        private const int LeastWidth = 34;

        private IEnumerable<DataGridViewColumn> Laid()
        {
            return Grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && c.AutoSizeMode != DataGridViewAutoSizeColumnMode.None);
        }

        private double ShareOf(DataGridViewColumn c)
        {
            double s;
            if (shares.TryGetValue(c.Name, out s)) return s;
            double all = Grid.Columns.Cast<DataGridViewColumn>().Sum(x => (double)x.FillWeight);
            return all <= 0 ? 0.1 : c.FillWeight / all;
        }

        /// <summary>The room the columns share: the table less its row captions and the scroll bar (kept free for it always, so
        /// the columns do not jump when it comes).</summary>
        private int Room
        {
            get
            {
                int w = Grid.ClientSize.Width - (Grid.RowHeadersVisible ? Grid.RowHeadersWidth : 0) - SystemInformation.VerticalScrollBarWidth - 2;
                return w - Grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && c.AutoSizeMode == DataGridViewAutoSizeColumnMode.None).Sum(c => c.Width);
            }
        }

        private void LayoutSoon()
        {
            if (layoutPending || !IsHandleCreated) return;
            layoutPending = true;
            BeginInvoke(new Action(delegate { layoutPending = false; if (!IsDisposed) LayoutColumns(); }));
        }

        private void LayoutColumns()
        {
            if (!FitColumns || layingOut || Grid.Columns.Count == 0) { LayoutFilters(); return; }
            int room = Room;
            if (room < 100) return;
            layingOut = true;
            try
            {
                if (orderKept) { orderKept = false; RestoreOrder(); }
                List<DataGridViewColumn> cols = Laid().ToList();
                Dictionary<DataGridViewColumn, int> want = new Dictionary<DataGridViewColumn, int>();
                if (shares.Count > 0)
                {
                    foreach (DataGridViewColumn c in cols) want[c] = Math.Max(Math.Max(LeastWidth, c.MinimumWidth), (int)Math.Round(ShareOf(c) * room));
                    int gap = room - want.Values.Sum();
                    if (gap > 0 && cols.Count > 0) want[Widest(cols, null)] += gap;
                }
                else
                {
                    // by their weights; those that would be narrower than they may be get that, the others share the rest
                    List<DataGridViewColumn> free = cols.ToList();
                    double left = room;
                    for (bool again = true; again && free.Count > 0; )
                    {
                        again = false;
                        double sum = free.Sum(c => (double)c.FillWeight);
                        foreach (DataGridViewColumn c in free.ToList())
                        {
                            int least = LeastOf(c);
                            if (left * c.FillWeight / sum >= least) continue;
                            want[c] = least;
                            left -= least;
                            free.Remove(c);
                            again = true;
                            break;
                        }
                    }
                    double all = free.Sum(c => (double)c.FillWeight);
                    foreach (DataGridViewColumn c in free) want[c] = Math.Max(LeastWidth, (int)(left * c.FillWeight / all));
                }
                foreach (KeyValuePair<DataGridViewColumn, int> w in want) if (w.Key.Width != w.Value) w.Key.Width = w.Value;
            }
            finally { layingOut = false; }
            LayoutFilters();
        }

        /// <summary>A column was made wider or narrower by hand: every column stays as wide as it is now.</summary>
        private void TakeWidths()
        {
            if (!FitColumns || !Grid.IsHandleCreated) return;
            int room = Room;
            if (room < 100) return;
            foreach (DataGridViewColumn c in Laid()) shares[c.Name] = (double)c.Width / room;
        }

        /// <summary>A column made narrower by hand: the room it left goes to the column with the longest texts, so the table
        /// still reaches its right end.</summary>
        private void FillGapSoon(DataGridViewColumn by)
        {
            if (!FitColumns || !IsHandleCreated) return;
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || by.Index < 0) return;
                List<DataGridViewColumn> cols = Laid().OrderBy(c => c.DisplayIndex).ToList();
                int gap = Room - cols.Sum(c => c.Width);
                if (gap <= 4 || cols.Count < 2) return;
                DataGridViewColumn to = Widest(cols, by);
                layingOut = true;
                try { to.Width += gap; }
                finally { layingOut = false; }
                TakeWidths();
                LayoutFilters();
                KeepLayoutSoon();
            }));
        }

        private static DataGridViewColumn Widest(List<DataGridViewColumn> cols, DataGridViewColumn but)
        {
            return cols.Where(c => c != but || cols.Count == 1).OrderByDescending(c => c.FillWeight).First();
        }

        private void RestoreOrder()
        {
            JsonObject t = Kept(false);
            if (t == null) return;
            restoring = true;
            try
            {
                List<DataGridViewColumn> cols = Grid.Columns.Cast<DataGridViewColumn>().ToList();
                if (!cols.Any(c => t.Obj(c.Name) != null && t.Obj(c.Name).Num("i", -1) >= 0)) return;
                // a column the kept order does not know stays after the one it follows
                Dictionary<DataGridViewColumn, double> at = new Dictionary<DataGridViewColumn, double>();
                double last = -1;
                foreach (DataGridViewColumn c in cols)
                {
                    JsonObject o = t.Obj(c.Name);
                    double i = o == null ? -1 : o.Num("i", -1);
                    at[c] = last = i >= 0 ? i : last + 0.001;
                }
                int n = 0;
                foreach (DataGridViewColumn c in cols.OrderBy(x => at[x]).ToList()) c.DisplayIndex = n++;
                orderByHand = true;
            }
            catch (Exception) { }
            finally { restoring = false; }
        }

        private void RestoreColumn(DataGridViewColumn c)
        {
            JsonObject t = Kept(false);
            JsonObject o = t == null ? null : t.Obj(c.Name);
            if (o == null) return;
            restoring = true;
            try
            {
                if (o.Bool("hidden"))
                {
                    userHidden.Add(c.Name);
                    if (Grid.Columns.Cast<DataGridViewColumn>().Count(x => x.Visible) > 1) c.Visible = false;
                }
                double s = o.Num("s", 0);
                if (s > 0.005 && s < 5) shares[c.Name] = s;
            }
            catch (Exception) { }
            finally { restoring = false; }
        }

        private void KeepLayoutSoon()
        {
            if (restoring || layoutKey == null || !Grid.IsHandleCreated) return;
            if (keepTimer == null)
            {
                keepTimer = new Timer { Interval = 700 };
                keepTimer.Tick += delegate { keepTimer.Stop(); KeepLayout(); };
            }
            keepTimer.Stop();
            keepTimer.Start();
        }

        private void KeepLayout()
        {
            if (layoutKey == null || Grid.Columns.Count == 0) return;
            JsonObject t = new JsonObject();
            foreach (DataGridViewColumn c in Grid.Columns)
            {
                JsonObject o = new JsonObject();
                double s;
                if (shares.TryGetValue(c.Name, out s)) o["s"] = Math.Round(s, 4);
                if (orderByHand) o["i"] = (double)c.DisplayIndex;
                if (userHidden.Contains(c.Name)) o["hidden"] = true;
                t[c.Name] = o;
            }
            JsonObject was = Kept(false);
            if (was != null && Json.WriteCompact(was) == Json.WriteCompact(t)) return;
            Kept(true);
            App.Settings.Obj("tables")[layoutKey] = t;
            App.SaveSettings();
        }

        /// <summary>The columns to show or hide (ticked: shown), the clicked one's Hide, Show all, and the widths as they were.</summary>
        private void ShowColumnsMenu(DataGridViewColumn at, Point where, Control on)
        {
            ContextMenuStrip menu = new ContextMenuStrip { Renderer = new ModernRenderer(), ShowCheckMargin = true, ShowImageMargin = false };
            bool closing = false;
            Func<int> shown = () => Grid.Columns.Cast<DataGridViewColumn>().Count(x => x.Visible);
            if (at != null)
            {
                ToolStripMenuItem hide = new ToolStripMenuItem(L.F("Hide \"{0}\"", at.HeaderText)) { Enabled = shown() > 1 };
                hide.Click += delegate { closing = true; SetShown(at, false); menu.Close(); };
                menu.Items.Add(hide);
                List<DataGridViewColumn> row = Grid.Columns.Cast<DataGridViewColumn>().Where(x => x.Visible).OrderBy(x => x.DisplayIndex).ToList();
                int here = row.IndexOf(at);
                ToolStripMenuItem toLeft = new ToolStripMenuItem(L.T("Move it left (or drag its caption)")) { Enabled = here > 0 };
                toLeft.Click += delegate { closing = true; at.DisplayIndex = row[here - 1].DisplayIndex; menu.Close(); };
                menu.Items.Add(toLeft);
                ToolStripMenuItem toRight = new ToolStripMenuItem(L.T("Move it right (or drag its caption)")) { Enabled = here >= 0 && here < row.Count - 1 };
                toRight.Click += delegate { closing = true; at.DisplayIndex = row[here + 1].DisplayIndex; menu.Close(); };
                menu.Items.Add(toRight);
                menu.Items.Add(new ToolStripSeparator());
            }
            foreach (DataGridViewColumn c0 in Grid.Columns.Cast<DataGridViewColumn>().OrderBy(x => x.DisplayIndex))
            {
                DataGridViewColumn c = c0;
                if (c.HeaderText.Trim() == "") continue;
                ToolStripMenuItem it = new ToolStripMenuItem(c.HeaderText) { Checked = c.Visible, CheckOnClick = true };
                it.CheckedChanged += delegate
                {
                    if (!it.Checked && shown() <= 1 && c.Visible) { it.Checked = true; return; }      // one column stays
                    SetShown(c, it.Checked);
                };
                menu.Items.Add(it);
            }
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem all = new ToolStripMenuItem(L.T("Show all columns"));
            all.Click += delegate { closing = true; foreach (DataGridViewColumn c in Grid.Columns) if (userHidden.Contains(c.Name)) SetShown(c, true); menu.Close(); };
            menu.Items.Add(all);
            ToolStripMenuItem reset = new ToolStripMenuItem(L.T("The columns as they were at first"));
            reset.Click += delegate
            {
                closing = true;
                restoring = true;
                try
                {
                    foreach (DataGridViewColumn c in Grid.Columns)
                    {
                        if (userHidden.Remove(c.Name)) { c.Visible = true; ShownOrHidden(c); }
                        float w;
                        if (defaultWeights.TryGetValue(c.Name, out w)) c.FillWeight = w;
                    }
                    shares.Clear();
                    orderByHand = false;
                    int n = 0;
                    foreach (DataGridViewColumn c in Grid.Columns.Cast<DataGridViewColumn>().OrderBy(x => x.Index).ToList()) c.DisplayIndex = n++;
                }
                finally { restoring = false; }
                JsonObject tables = App.Settings.Obj("tables");
                if (tables != null && layoutKey != null) { tables.Remove(layoutKey); App.SaveSettings(); }
                LayoutColumns();
                menu.Close();
            };
            menu.Items.Add(reset);
            if (layoutKey == null) { reset.Visible = false; }
            // the menu stays open while columns are ticked; a click outside (or Esc) closes it
            menu.Closing += delegate(object s, ToolStripDropDownClosingEventArgs e) { if (!closing && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
            menu.Closed += delegate { BeginInvoke(new Action(delegate { menu.Dispose(); })); };
            menu.Show(on, where);
        }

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
