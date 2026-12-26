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
    /// <summary>Preview of a symbol being created. Click to add a connection point, click a point again to remove it.</summary>
    public class SymbolPreview : Control
    {
        private const float Grid = 2.5f;
        private readonly SymbolDraft draft;
        private float zoom = 8f;
        private PointF origin;           // symbol coordinate at the top-left corner
        private PointF? hover;

        public event EventHandler PinsChanged;
        public event EventHandler HoverChanged;

        public SymbolPreview(SymbolDraft draft)
        {
            this.draft = draft;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Cursor = Cursors.Cross;
        }

        public PointF? HoverPoint { get { return hover; } }

        private void Fit()
        {
            RectangleF b = draft.GraphicsBounds();
            b = RectangleF.Union(b, new RectangleF(0, 0, 0.01f, 0.01f));      // the origin is always shown
            b.Inflate(7, 7);
            zoom = Math.Max(1f, Math.Min(Width / b.Width, Height / b.Height));
            origin = new PointF(b.Left - (Width / zoom - b.Width) / 2, b.Top - (Height / zoom - b.Height) / 2);
        }

        private PointF ToSymbol(Point p)
        {
            float x = p.X / zoom + origin.X, y = p.Y / zoom + origin.Y;
            return new PointF((float)Math.Round(x / Grid) * Grid, (float)Math.Round(y / Grid) * Grid);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            if (Width < 20 || Height < 20) return;
            Fit();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(zoom, zoom);
            g.TranslateTransform(-origin.X, -origin.Y);

            float px = 1f / zoom;
            float x1 = (float)Math.Floor(origin.X / Grid) * Grid, y1 = (float)Math.Floor(origin.Y / Grid) * Grid;
            float x2 = origin.X + Width / zoom, y2 = origin.Y + Height / zoom;
            using (SolidBrush fine = new SolidBrush(Color.FromArgb(205, 205, 212)), coarse = new SolidBrush(Color.FromArgb(150, 150, 160)))
                for (float x = x1; x <= x2; x += Grid)
                    for (float y = y1; y <= y2; y += Grid)
                    {
                        bool major = Math.Abs(Math.IEEERemainder(x, 5)) < 0.01 && Math.Abs(Math.IEEERemainder(y, 5)) < 0.01;
                        float s = (major ? 2.2f : 1.4f) * px;
                        g.FillRectangle(major ? coarse : fine, x - s / 2, y - s / 2, s, s);
                    }

            // origin: the point the symbol is placed with
            using (Pen o = new Pen(Theme.Accent, 1.2f * px))
            {
                g.DrawLine(o, -3, 0, 3, 0);
                g.DrawLine(o, 0, -3, 0, 3);
            }
            foreach (Entity ent in draft.Graphics)
                Renderer.DrawEntity(g, ent, false, Renderer.SymbolWidth, Color.Black);

            Color pinColor = Color.FromArgb(220, 50, 50);
            using (Pen pen = new Pen(pinColor, 2f * px))
                foreach (PinDef p in draft.Pins)
                {
                    float r = 1.1f;
                    g.FillEllipse(Brushes.White, p.X - r, p.Y - r, 2 * r, 2 * r);
                    g.DrawEllipse(pen, p.X - r, p.Y - r, 2 * r, 2 * r);
                    Renderer.DrawText(g, p.Name, p.X + 1.6f, p.Y - 1.2f, 2.4f, HAlign.Left, VAlign.Bottom, 0, true, pinColor);
                }
            if (hover.HasValue)
                using (Pen h = new Pen(Color.FromArgb(150, pinColor), 1f * px))
                {
                    PointF p = hover.Value;
                    g.DrawLine(h, p.X - 2, p.Y, p.X + 2, p.Y);
                    g.DrawLine(h, p.X, p.Y - 2, p.X, p.Y + 2);
                }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = ToSymbol(e.Location);
            if (hover.HasValue && hover.Value == p) return;
            hover = p;
            Invalidate();
            if (HoverChanged != null) HoverChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = null;
            Invalidate();
            if (HoverChanged != null) HoverChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = ToSymbol(e.Location);
            PinDef existing = draft.Pins.FirstOrDefault(x => Geo.Dist(new PointF(x.X, x.Y), p) < 0.1f);
            if (existing != null) draft.Pins.Remove(existing);
            else
            {
                int n = 1;
                while (draft.Pins.Any(x => x.Name == n.ToString())) n++;
                draft.Pins.Add(new PinDef { Name = n.ToString(), X = p.X, Y = p.Y });
            }
            Invalidate();
            if (PinsChanged != null) PinsChanged(this, EventArgs.Empty);
        }
    }

    /// <summary>Saves the selected parts of a page as a new symbol (or saves a changed existing symbol again).</summary>
    public class CreateSymbolForm : Form
    {
        private readonly SymbolDraft draft;
        private readonly SymbolPreview preview;
        private readonly TextBox idBox = new TextBox(), nameBox = new TextBox(), prefixBox = new TextBox();
        private readonly ComboBox categoryBox = new ComboBox();
        private readonly CheckBox pinNamesBox = new CheckBox(), uniqueBox = new CheckBox(), replaceBox = new CheckBox();
        private readonly DataGridView pinGrid = new CopyGrid();
        private readonly Label coords = new Label();
        private bool filling;

        public bool ReplaceSelection { get { return replaceBox.Checked; } }

        public CreateSymbolForm(SymbolDraft draft)
        {
            this.draft = draft;
            Theme.Apply(this);
            Text = draft.FromExplode != null ? L.T("Save Component") + " - " + draft.Id : L.T("Create Component");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(1040, 640);
            MinimumSize = new Size(820, 520);

            // ----- right side: properties and connection points
            Panel right = new Panel { Width = 360, Padding = new Padding(12, 8, 12, 8), BackColor = Theme.Window };
            TableLayoutPanel fields = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 0, 0, 6) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddField(fields, L.T("Component id:"), idBox);
            AddField(fields, L.T("Name:"), nameBox);
            AddField(fields, L.T("Category:"), categoryBox);
            AddField(fields, L.T("Tag prefix:"), prefixBox);
            categoryBox.DropDownStyle = ComboBoxStyle.DropDown;
            foreach (string c in App.Lib.Listed.Select(s => s.Category).Concat(new[] { "Electrical/User", "Pneumatic/User" })
                         .Where(c => c != "").Distinct().OrderBy(c => c))
                categoryBox.Items.Add(c);
            idBox.Text = draft.Id;
            nameBox.Text = draft.Name;
            categoryBox.Text = draft.Category;
            prefixBox.Text = draft.TagPrefix;
            idBox.ReadOnly = false;

            pinNamesBox.Text = L.T("Show the names of the connection points");
            uniqueBox.Text = L.T("Terminal / connector: the tag may exist only once");
            replaceBox.Text = L.T("Replace the selected parts on the page with the new component");
            pinNamesBox.Checked = draft.ShowPinNames;
            uniqueBox.Checked = draft.Unique;
            replaceBox.Checked = true;
            foreach (CheckBox cb in new[] { replaceBox, uniqueBox, pinNamesBox })
            {
                cb.AutoSize = false;
                cb.Height = 26;
            }

            Label pinsLabel = new Label
            {
                Text = L.T("Connection points (click on the drawing to add or remove one):"),
                Height = 36, TextAlign = ContentAlignment.BottomLeft, Font = Theme.FontBold
            };
            pinGrid.AllowUserToAddRows = false;
            pinGrid.AllowUserToDeleteRows = true;
            pinGrid.RowHeadersVisible = false;
            pinGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            pinGrid.BackgroundColor = Theme.Surface;
            pinGrid.BorderStyle = BorderStyle.None;
            pinGrid.GridColor = Theme.Border;
            pinGrid.EnableHeadersVisualStyles = false;
            pinGrid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Window;
            pinGrid.ColumnHeadersDefaultCellStyle.Font = Theme.FontBold;
            pinGrid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            pinGrid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            pinGrid.Columns.Add("name", L.T("Name"));
            pinGrid.Columns.Add("x", "X");
            pinGrid.Columns.Add("y", "Y");
            pinGrid.Columns[1].ReadOnly = pinGrid.Columns[2].ReadOnly = true;
            pinGrid.Columns[0].FillWeight = 160;
            pinGrid.CellEndEdit += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (filling || e.RowIndex < 0 || e.RowIndex >= draft.Pins.Count) return;
                draft.Pins[e.RowIndex].Name = Convert.ToString(pinGrid.Rows[e.RowIndex].Cells[0].Value ?? "").Trim();
                preview.Invalidate();
            };
            pinGrid.UserDeletingRow += delegate(object s, DataGridViewRowCancelEventArgs e)
            {
                if (filling) return;
                int i = e.Row.Index;
                if (i >= 0 && i < draft.Pins.Count) draft.Pins.RemoveAt(i);
                preview.Invalidate();
            };

            Button save = Ui.Btn(L.T("Save"), OnSave, 110);
            Theme.Style(save, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, save);
            buttons.FlowDirection = FlowDirection.RightToLeft;

            // docked in this order: outermost first
            Ui.Add(right, fields, DockStyle.Top);
            Ui.Add(right, pinNamesBox, DockStyle.Top);
            Ui.Add(right, uniqueBox, DockStyle.Top);
            Ui.Add(right, buttons, DockStyle.Bottom);
            Ui.Add(right, replaceBox, DockStyle.Bottom);
            Ui.Add(right, pinsLabel, DockStyle.Top);
            Ui.Add(right, pinGrid, DockStyle.Fill);

            // ----- left side: preview
            preview = new SymbolPreview(draft);
            preview.PinsChanged += delegate { FillPins(); };
            preview.HoverChanged += delegate
            {
                PointF? p = preview.HoverPoint;
                coords.Text = p.HasValue ? "X " + Json.Num(p.Value.X) + "   Y " + Json.Num(p.Value.Y) + " mm" : "";
            };
            Panel left = new Panel { Padding = new Padding(10), BackColor = Theme.Window };
            Label hint = new Label
            {
                Text = L.T("The blue cross is the point the component is placed with. Red rings are connection points: wires connect there."),
                Height = 26, ForeColor = Theme.SubText, TextAlign = ContentAlignment.MiddleLeft
            };
            coords.Height = 22;
            coords.ForeColor = Theme.SubText;
            coords.TextAlign = ContentAlignment.MiddleRight;
            Ui.Add(left, hint, DockStyle.Top);
            Ui.Add(left, coords, DockStyle.Bottom);
            Ui.Add(left, preview, DockStyle.Fill);

            Ui.Add(this, right, DockStyle.Right);
            Ui.Add(this, left, DockStyle.Fill);
            AcceptButton = null;          // Enter edits pin names
            CancelButton = cancel;
            FillPins();
        }

        private static void AddField(TableLayoutPanel t, string label, Control box)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = false, Height = 28, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(3, 4, 3, 4);
            t.Controls.Add(box);
        }

        private void FillPins()
        {
            filling = true;
            pinGrid.Rows.Clear();
            foreach (PinDef p in draft.Pins) pinGrid.Rows.Add(p.Name, Json.Num(p.X), Json.Num(p.Y));
            filling = false;
        }

        private void OnSave(object sender, EventArgs e)
        {
            pinGrid.EndEdit();
            string id = idBox.Text.Trim();
            if (id == "" || !id.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-'))
            {
                Ui.Error(this, L.T("The component id may contain only letters, digits, _ and -."));
                return;
            }
            List<string> names = draft.Pins.Select(p => p.Name).Where(n => n != "").ToList();
            if (names.Count != names.Distinct().Count())
            {
                Ui.Error(this, L.T("Two connection points have the same name."));
                return;
            }
            SymbolDef existing = App.Lib.FindSymbol(id);
            if (existing != null && existing.Retired)
            {
                Ui.Error(this, string.Format(L.T("'{0}' is the id of a component that was taken off the list; older drawings may still use it. Choose another id."), id));
                return;
            }
            if (existing != null)
            {
                int uses = App.Project != null ? App.Project.Pages.Sum(pg => pg.Entities.OfType<SymbolEntity>().Count(s => string.Equals(s.Symbol, id, StringComparison.OrdinalIgnoreCase))) : 0;
                if (!Ui.Confirm(this, string.Format(L.T("Component '{0}' already exists in the library. Replace it? It is used {1} times in this project. Where wires end on connection points that moved, the drawings keep the earlier one."), id, uses)))
                    return;
            }
            draft.Id = id;
            draft.Name = nameBox.Text.Trim();
            draft.Category = categoryBox.Text.Trim();
            draft.TagPrefix = prefixBox.Text.Trim();
            draft.ShowPinNames = pinNamesBox.Checked;
            draft.Unique = uniqueBox.Checked;
            if (existing != null && draft.ExistingName == null) draft.ExistingName = existing.Name.Clone();
            try
            {
                if (existing != null && existing.FilePath != "" && !existing.Retired)
                {
                    List<int> map = existing.Pins.Select(p => draft.Pins.FindIndex(q => p.Name != "" && q.Name == p.Name || p.Name == "" && Math.Abs(p.X - q.X) < 0.01f && Math.Abs(p.Y - q.Y) < 0.01f)).ToList();
                    draft.Rev = existing.Rev;
                    ComponentStore.Save(App.Lib, existing, draft, map, App.Lang);
                }
                else ComponentStore.SaveNew(App.Lib, draft, App.Lang);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                Ui.Error(this, ex.Message);
            }
        }
    }
}
