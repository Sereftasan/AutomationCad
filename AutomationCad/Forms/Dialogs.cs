using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    public static class Ui
    {
        /// <summary>Adds a docked control so that controls appear in the order they are added (top to bottom).</summary>
        public static T Add<T>(Control parent, T child, DockStyle dock) where T : Control
        {
            child.Dock = dock;
            parent.Controls.Add(child);
            child.BringToFront();
            return child;
        }

        public static Button Btn(string text, EventHandler click, int width = 110, bool primary = false)
        {
            Button b = new Button { Text = text, Width = width, Height = 30, Margin = new Padding(3) };
            Theme.Style(b, primary);
            if (click != null) b.Click += click;
            return b;
        }

        public static Button IconBtn(string icon, string text, EventHandler click, int width = 150, bool primary = false)
        {
            Button b = Btn(text, click, width, primary);
            Image img = Icons.Get(icon, 20);
            if (img != null)
            {
                b.Image = img;
                b.ImageAlign = ContentAlignment.MiddleLeft;
                b.TextAlign = ContentAlignment.MiddleRight;
                b.TextImageRelation = TextImageRelation.ImageBeforeText;
                b.Padding = new Padding(6, 0, 6, 0);
                b.Width = Math.Max(b.Width, TextRenderer.MeasureText(b.Text, b.Font).Width + 64);   // a longer translation fits
            }
            return b;
        }

        public static FlowLayoutPanel Row(DockStyle dock, params Control[] controls)
        {
            FlowLayoutPanel p = new FlowLayoutPanel
            {
                Dock = dock, Height = 44, Padding = new Padding(4), WrapContents = false, BackColor = Theme.Window,
                FlowDirection = FlowDirection.LeftToRight
            };
            p.Controls.AddRange(controls);
            return p;
        }

        public static void Error(IWin32Window owner, string message)
        {
            MessageBox.Show(owner, message, "AutomationCad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public static void Info(IWin32Window owner, string message)
        {
            MessageBox.Show(owner, message, "AutomationCad", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static bool Confirm(IWin32Window owner, string message)
        {
            return MessageBox.Show(owner, message, "AutomationCad", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }
    }

    /// <summary>Simple "enter a text" dialog.</summary>
    public class InputBox : Form
    {
        private readonly TextBox box;

        private InputBox(string title, string prompt, string value, bool multiline)
        {
            Theme.Apply(this);
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(460, multiline ? 220 : 120);
            Padding = new Padding(10);

            Button ok = Ui.Btn(L.T("OK"), null, 90);
            Theme.Style(ok, true);
            ok.DialogResult = DialogResult.OK;
            Button cancel = Ui.Btn(L.T("Cancel"), null, 90);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;

            Label label = new Label { Text = prompt, Height = 24, TextAlign = ContentAlignment.MiddleLeft };
            box = new TextBox { Text = (value ?? "").Replace("\r", "").Replace("\n", "\r\n"), Multiline = multiline, AcceptsReturn = multiline };
            if (multiline) box.ScrollBars = ScrollBars.Vertical;

            Ui.Add(this, label, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, box, multiline ? DockStyle.Fill : DockStyle.Top);
            if (!multiline) AcceptButton = ok;
            CancelButton = cancel;
        }

        /// <summary>Returns the entered text, or null when cancelled.</summary>
        public static string Show(IWin32Window owner, string title, string prompt, string value, bool multiline = false)
        {
            using (InputBox f = new InputBox(title, prompt, value, multiline))
            {
                f.box.SelectAll();
                return f.ShowDialog(owner) == DialogResult.OK ? f.box.Text.Replace("\r", "") : null;
            }
        }
    }

    /// <summary>Shows any object in a property grid.</summary>
    public class PropertyDialog : Form
    {
        private PropertyDialog(string title, object target, bool allowCancel)
        {
            Theme.Apply(this);
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(480, 440);

            Button ok = Ui.Btn(L.T("OK"), null, 90);
            Theme.Style(ok, true);
            ok.DialogResult = DialogResult.OK;
            FlowLayoutPanel buttons;
            if (allowCancel)
            {
                Button cancel = Ui.Btn(L.T("Cancel"), null, 90);
                cancel.DialogResult = DialogResult.Cancel;
                buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
                CancelButton = cancel;
            }
            else buttons = Ui.Row(DockStyle.Bottom, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;

            PropertyGrid grid = new PropertyGrid { SelectedObject = target };
            Theme.Style(grid);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, grid, DockStyle.Fill);
            AcceptButton = ok;
        }

        public static bool Show(IWin32Window owner, string title, object target, bool allowCancel = true)
        {
            using (PropertyDialog f = new PropertyDialog(title, target, allowCancel))
                return f.ShowDialog(owner) == DialogResult.OK;
        }
    }

    public enum PageType { Electrical, Pneumatic, Other }

    /// <summary>Editable copy of the page header shown in the page properties dialog.</summary>
    public class PageProps
    {
        [Category("Page"), DisplayName("Page No"), Description("Page number; also the file name (pages/<no>.json).")]
        public string Id { get; set; }

        [Category("Page"), Description("Page title in the current drawing language.")]
        public string Title { get; set; }

        [Category("Page")]
        public PageType Type { get; set; }

        [Category("Option"), Description("Empty = the page always exists. With an option (e.g. VENDOR_A) the whole page exists only when that option is active.")]
        [TypeConverter(typeof(OptionExprConverter))]
        public string Option { get; set; }
    }

    /// <summary>Generic table editor (used for the component database and the translations).</summary>
    public class TableEditorForm : Form
    {
        private readonly SmartGrid table = new SmartGrid();
        private DataGridView grid { get { return table.Grid; } }

        public List<string[]> Rows { get; private set; }

        public TableEditorForm(string title, string[] headers, List<string[]> rows)
        {
            Theme.Apply(this);
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(1000, 560);
            Rows = rows;

            grid.AllowUserToAddRows = true;
            grid.AllowUserToDeleteRows = true;
            foreach (string h in headers) table.AddColumn(h, h);
            table.LayoutKey = "table_" + string.Join("_", headers.Take(2));
            foreach (string[] r in rows)
            {
                object[] cells = new object[headers.Length];
                for (int i = 0; i < headers.Length; i++) cells[i] = i < r.Length ? r[i] : "";
                grid.Rows.Add(cells);
            }

            Button ok = Ui.Btn(L.T("Save"), OnSave, 100);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            Label hint = new Label
            {
                Text = L.T("Type in the last row to add an entry. Select a row and press Delete to remove it."),
                AutoSize = true, Margin = new Padding(12, 9, 3, 3)
            };
            Ui.Add(this, Ui.Row(DockStyle.Bottom, ok, cancel, hint), DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            table.RefreshCount();
            CancelButton = cancel;
        }

        private void OnSave(object sender, EventArgs e)
        {
            grid.EndEdit();
            List<string[]> result = new List<string[]>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow) continue;
                string[] cells = new string[grid.Columns.Count];
                bool any = false;
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i] = Convert.ToString(row.Cells[i].Value ?? "").Trim();
                    if (cells[i] != "") any = true;
                }
                if (any) result.Add(cells);
            }
            Rows = result;
            DialogResult = DialogResult.OK;
        }
    }
}
