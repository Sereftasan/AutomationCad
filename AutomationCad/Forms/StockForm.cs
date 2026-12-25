using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The company's stock list: words typed at the top find a part (40A 230VAC, FX5-16EX, 55774). Opened from a component's window a
    /// double-click takes it. The list is taken in by pasting it from the ERP or Excel (code and text), or from a file.
    /// </summary>
    public class StockForm : Form
    {
        private readonly TextBox search = new TextBox();
        private readonly SmartGrid table = new SmartGrid();
        private readonly Label status = new Label { AutoSize = false, Height = 26, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        private readonly bool pick;
        private readonly Timer wait = new Timer { Interval = 180 };
        public StockItem Picked;

        public StockForm(bool pick, string find)
        {
            this.pick = pick;
            Theme.Apply(this);
            Text = L.T("Stock list");
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = ShowInTaskbar = false;
            ClientSize = new Size(980, 620);
            MinimumSize = new Size(640, 400);
            Padding = new Padding(14, 10, 14, 10);

            search.Font = new Font(Theme.Font.FontFamily, Theme.Font.Size + 2);
            search.Text = find ?? "";
            search.TextChanged += delegate { wait.Stop(); wait.Start(); };
            search.KeyDown += delegate(object s, KeyEventArgs e)
            {
                DataGridView g = table.Grid;
                if (e.KeyCode == Keys.Down && g.Rows.Count > 0) { g.Focus(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { wait.Stop(); ShowList(); Take(); e.Handled = e.SuppressKeyPress = true; }
            };
            wait.Tick += delegate { wait.Stop(); ShowList(); };

            table.AddColumn("code", L.T("Stock code"), 16, true);
            table.AddColumn("vendor", L.T("Vendor code"), 34, pick);
            table.AddColumn("maker", L.T("Manufacturer"), 22, pick);
            table.AddColumn("text", L.T("Description"), 90, true);
            table.Grid.AllowUserToAddRows = table.Grid.AllowUserToDeleteRows = table.Grid.RowHeadersVisible = false;
            if (pick) table.Grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            table.Grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && this.pick) Take(); };
            table.Grid.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && this.pick) { Take(); e.Handled = true; } };
            table.Grid.CellValueChanged += delegate(object s, DataGridViewCellEventArgs e)
            {
                StockItem i = e.RowIndex < 0 || filling ? null : table.Grid.Rows[e.RowIndex].Tag as StockItem;
                if (i == null) return;
                i.Vendor = Convert.ToString(table.Grid["vendor", e.RowIndex].Value).Trim();
                i.Maker = Convert.ToString(table.Grid["maker", e.RowIndex].Value).Trim();
                Keep(delegate { Stock.Save(Stock.Items.ToList()); });
            };

            Button ok = Ui.Btn(L.T(pick ? "Use this one" : "Close"), delegate { if (pick) Take(); else Close(); }, 130, true);
            Button paste = Ui.Btn(L.T("Paste the list"), delegate { Paste(); }, 150);
            Button file = Ui.Btn(L.T("From a file..."), delegate { FromFile(); }, 130);
            Button folder = Ui.Btn(L.T("Open in Excel"), delegate { if (File.Exists(Stock.FilePath)) try { System.Diagnostics.Process.Start(Stock.FilePath); } catch (Exception x) { Ui.Info(this, x.Message); } }, 130);
            FlowLayoutPanel right = Ui.Row(DockStyle.Right, ok);
            FlowLayoutPanel left = Ui.Row(DockStyle.Fill, paste, file, folder);
            Panel buttons = new Panel { Height = 46 };
            right.Width = 150;
            Ui.Add(buttons, right, DockStyle.Right);
            Ui.Add(buttons, left, DockStyle.Fill);
            left.BringToFront();
            Ui.Add(this, search, DockStyle.Top);
            Ui.Add(this, new Panel { Height = 8 }, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, status, DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            table.BringToFront();
            Shown += delegate { ShowList(); search.Focus(); search.SelectAll(); };
            FormClosed += delegate { wait.Dispose(); };
        }

        private bool filling;

        private static string Plain(string s) { return new string((s ?? "").ToUpperInvariant().Replace('\u0130', 'I').Replace('\u0131', 'I').Normalize(NormalizationForm.FormD).Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()); }

        /// <summary>The parts that have all the typed words, in any order; Turkish letters or plain ones.</summary>
        public static List<StockItem> Search(string text)
        {
            string[] words = Plain(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string whole = Stock.Norm(Plain(text));
            return Stock.Items.Select(i => new { i, all = Plain(i.Code + " " + i.Vendor + " " + i.Maker + " " + i.Text) })
                .Where(x => words.All(w => x.all.Contains(w)) || whole.Length > 3 && Stock.Norm(x.all).Contains(whole))
                .OrderBy(x => string.Equals(x.i.Code, text.Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(x => x.i.Vendor != "" ? 0 : 1).Select(x => x.i).ToList();
        }

        private void ShowList()
        {
            List<StockItem> all = Search(search.Text), hits = all.Take(400).ToList();
            filling = true;
            try { table.Fill(hits.Select(i => new object[] { i.Code, i.Vendor, i.Maker, i.Text }).ToList(), hits.Cast<object>().ToList()); }
            finally { filling = false; }
            status.Text = Stock.Items.Count == 0 ? L.T("No list yet: copy it in the ERP or Excel (code and name) and press \"Paste the list\".")
                : all.Count > hits.Count ? string.Format(L.T("{0} parts; the first {1} are shown - type more words"), all.Count, hits.Count) : string.Format(L.T("{0} of {1} parts"), all.Count, Stock.Items.Count);
        }

        private void Take()
        {
            DataGridViewRow r = table.Grid.CurrentRow;
            if (!pick || r == null || !r.Visible || !(r.Tag is StockItem)) return;
            Picked = (StockItem)r.Tag;
            DialogResult = DialogResult.OK;
        }

        private void Keep(Action save)
        {
            try { save(); }
            catch (Exception x) { if (!(x is IOException) && !(x is UnauthorizedAccessException)) throw; Ui.Info(this, L.T("The list could not be saved. Is it open in Excel?") + "\n" + x.Message); }
        }

        private void Paste()
        {
            string t = null;
            try { if (Clipboard.ContainsText()) t = Clipboard.GetText(); } catch (System.Runtime.InteropServices.ExternalException) { }
            TakeIn(t);
        }

        private void FromFile()
        {
            using (OpenFileDialog d = new OpenFileDialog { Title = L.T("Stock list"), Filter = "CSV, TXT|*.csv;*.txt;*.tsv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    byte[] b = File.ReadAllBytes(d.FileName);
                    string t;
                    try { t = new UTF8Encoding(false, true).GetString(b); }
                    catch (DecoderFallbackException) { t = Encoding.GetEncoding(1254).GetString(b); }        // a CSV saved by a Turkish Excel
                    TakeIn(t);
                }
                catch (IOException x) { Ui.Info(this, x.Message); }
            }
        }

        private void TakeIn(string t)
        {
            List<StockItem> list = Stock.Parse(t);
            if (list.Count == 0) { Ui.Info(this, L.T("Copy the list first: a column with the stock code and one with the name.")); return; }
            Keep(delegate
            {
                KeyValuePair<int, int> n = Stock.Merge(list);
                ShowList();
                status.Text = string.Format(L.T("{0} new parts, {1} changed; {2} in the list"), n.Key, n.Value, Stock.Items.Count);
            });
        }
    }
}
