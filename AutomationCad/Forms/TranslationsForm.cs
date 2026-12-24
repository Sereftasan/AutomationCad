using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    /// <summary>
    /// Translation manager, a side panel (by default under the drawing). Keys are either shared (library, used by many
    /// projects) or belong to this project only (project translations.json, they come first). Shows where a key is used,
    /// in this and in other projects: click a use to open its page. Drag a key onto the drawing (or use "Place on the page")
    /// to put its text there.
    /// </summary>
    public class TranslationsPanel : UserControl
    {
        private class Row
        {
            public string OriginalKey = "";       // "" for a new key
            public bool OriginalShared;
        }

        private Project project;
        private List<string> langs = new List<string> { "en" };
        private readonly SmartGrid table = new SmartGrid();
        private readonly SmartGrid uses = new SmartGrid();
        private readonly ComboBox scopeFilter = new ComboBox();
        private readonly CheckBox missingOnly = new CheckBox(), unusedOnly = new CheckBox(), sameOnly = new CheckBox();
        private Dictionary<string, int> textCount;          // how many keys have each text (for "same text as another key")
        private readonly Label usesTitle = new Label();
        private Dictionary<string, int> usedHere = new Dictionary<string, int>();
        private Dictionary<string, SortedSet<string>> usedElsewhere;         // null until the other projects were searched
        private List<string> otherFolders;
        private readonly string shared, mine;
        private readonly Panel usesPanel = new Panel();
        private readonly Splitter split = new Splitter { BackColor = Theme.Window };
        private readonly ToolStripButton saveButton, discardButton;
        private bool dirty, loading, stale;
        private string dragKey;
        private Point dragFrom;

        /// <summary>Called on a click on a use: project folder, page number, entity id.</summary>
        public Action<string, string, string> GoTo;
        /// <summary>Called after the texts were saved (redraw, languages).</summary>
        public Action Saved;
        /// <summary>Starts placing a text with this key (key, text of the drawing language).</summary>
        public Action<string, string> PlaceKey;
        /// <summary>Folders of other projects to search (open and recent projects).</summary>
        public Func<IEnumerable<string>> ExtraFolders;

        public TranslationsPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            shared = L.T("Shared");
            mine = L.T("This project");

            // ----- toolbar
            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Window, Renderer = new ModernRenderer(), Padding = new Padding(6, 2, 6, 2) };
            bar.Items.Add(new ToolStripButton(L.T("Place on the page"), Icons.Get("text", 16), delegate { PlaceSelected(); })
                { ToolTipText = L.T("Puts the selected key on the page with each click (you can also drag a key onto the page)") });
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Theme.IconButton("add", L.T("Add a key"), delegate { AddKey(); }, 16));
            bar.Items.Add(Theme.IconButton("delete", L.T("Delete the selected keys"), delegate { DeleteKeys(); }, 16));
            bar.Items.Add(Theme.IconButton("database", L.T("Make shared: move the selected keys to the shared translations (all projects can use them)"), delegate { SetScope(true); }, 16));
            bar.Items.Add(Theme.IconButton("folder", L.T("Only this project: move the selected keys to this project's own translations"), delegate { SetScope(false); }, 16));
            bar.Items.Add(Theme.IconButton("language", L.T("Add language"), delegate { AddLanguage(); }, 16));
            bar.Items.Add(Theme.IconButton("find", L.T("Search other projects: finds where the keys are used in the other projects on this computer"), delegate { SearchOthers(); }, 16));
            bar.Items.Add(new ToolStripSeparator());
            ToolStripControlHost scope = new ToolStripControlHost(scopeFilter) { AutoSize = false, Width = 130 };
            scopeFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            scopeFilter.Items.AddRange(new object[] { L.T("All keys"), shared, mine });
            scopeFilter.SelectedIndex = 0;
            scopeFilter.SelectedIndexChanged += delegate { table.ApplyFilter(); };
            bar.Items.Add(scope);
            missingOnly.Text = L.T("Missing translations");
            unusedOnly.Text = L.T("Not used in this project");
            sameOnly.Text = L.T("Same text as another key");
            foreach (CheckBox c in new[] { missingOnly, unusedOnly, sameOnly }) { c.AutoSize = true; c.BackColor = Theme.Window; }
            missingOnly.CheckedChanged += delegate { table.ApplyFilter(); };
            unusedOnly.CheckedChanged += delegate { table.ApplyFilter(); };
            sameOnly.CheckedChanged += delegate { textCount = null; table.ApplyFilter(); };
            bar.Items.Add(new ToolStripControlHost(missingOnly) { Margin = new Padding(8, 0, 0, 0) });
            bar.Items.Add(new ToolStripControlHost(unusedOnly) { Margin = new Padding(6, 0, 0, 0) });
            bar.Items.Add(new ToolStripControlHost(sameOnly) { Margin = new Padding(6, 0, 0, 0), ToolTipText = L.T("Keys whose text (in any language) is the same as the text of another key: candidates to merge, so a text is translated only once.") });
            discardButton = new ToolStripButton(L.T("Discard"), Icons.Get("undo", 16), delegate { if (!dirty || Ui.Confirm(this, L.T("Discard the changes of the translations?"))) Reload(); })
                { Alignment = ToolStripItemAlignment.Right, ToolTipText = L.T("Forget the changes that were not saved") };
            saveButton = new ToolStripButton(L.T("Save"), Icons.Get("save", 16), delegate { SaveAll(); })
                { Alignment = ToolStripItemAlignment.Right, ToolTipText = L.T("Save the translations (shared texts and this project's texts)") };
            bar.Items.Add(discardButton);
            bar.Items.Add(saveButton);

            // ----- main table
            DataGridView g = table.Grid;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.SelectionMode = DataGridViewSelectionMode.CellSelect;
            table.ExtraFilter = RowFilter;
            ((CopyGrid)g).KeyColumns = new[] { "key" };          // a list back from Excel finds its keys, in any order
            g.SelectionChanged += delegate { if (!loading) ShowUses(); };
            g.CellValueChanged += delegate { if (!loading) SetDirty(); };
            g.CellEndEdit += delegate(object s, DataGridViewCellEventArgs e)
            {
                textCount = null;
                if (g.Columns[e.ColumnIndex].Name == "key")
                {
                    DataGridViewCell c = g.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    c.Value = CleanKey(Convert.ToString(c.Value));
                }
            };
            g.CurrentCellDirtyStateChanged += delegate { if (g.IsCurrentCellDirty && g.CurrentCell is DataGridViewComboBoxCell) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            // drag a key (from its key cell or the row header) onto the drawing
            g.CellMouseDown += delegate(object s, DataGridViewCellMouseEventArgs e)
            {
                dragKey = null;
                if (e.Button != MouseButtons.Left || e.RowIndex < 0) return;
                if (e.ColumnIndex >= 0 && g.Columns[e.ColumnIndex].Name != "key") return;
                dragKey = Convert.ToString(g.Rows[e.RowIndex].Cells["key"].Value);
                dragFrom = Cursor.Position;
            };
            g.CellMouseMove += delegate(object s, DataGridViewCellMouseEventArgs e)
            {
                if (dragKey == null || e.Button != MouseButtons.Left || g.IsCurrentCellInEditMode) return;
                Size d = SystemInformation.DragSize;
                Point now = Cursor.Position;
                if (Math.Abs(now.X - dragFrom.X) < d.Width * 2 && Math.Abs(now.Y - dragFrom.Y) < d.Height * 2) return;
                DataGridViewRow row = g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => Convert.ToString(r.Cells["key"].Value) == dragKey);
                string key = dragKey;
                dragKey = null;
                if (row == null || key == "") return;
                g.DoDragDrop(new DataObject(CadCanvas.DragKey, key + "\n" + DrawingText(row)), DragDropEffects.Copy);
            };
            g.CellMouseUp += delegate { dragKey = null; };

            // ----- uses of the selected key
            usesTitle.Dock = DockStyle.Top;
            usesTitle.Height = 26;
            usesTitle.Font = Theme.FontBold;
            usesTitle.Padding = new Padding(6, 6, 0, 0);
            usesTitle.BackColor = Theme.Window;
            usesTitle.AutoEllipsis = true;
            uses.Grid.ReadOnly = true;
            uses.Grid.AllowUserToAddRows = false;
            uses.Grid.RowHeadersVisible = false;
            uses.Grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            uses.Grid.MultiSelect = false;
            uses.AddColumn("project", L.T("Project"), 30);
            uses.AddColumn("page", L.T("Page"), 12);
            uses.AddColumn("text", L.T("Text on the drawing (fallback)"), 50);
            uses.LayoutKey = "keyUses";
            // a click opens the page and selects the text (in another project: double-click, it opens that project)
            uses.Grid.CellClick += delegate(object s, DataGridViewCellEventArgs e) { OpenUse(e.RowIndex, false); };
            uses.Grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { OpenUse(e.RowIndex, true); };
            Ui.Add(usesPanel, usesTitle, DockStyle.Top);
            Ui.Add(usesPanel, uses, DockStyle.Fill);
            uses.BringToFront();

            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, usesPanel, DockStyle.Right);
            Ui.Add(this, split, DockStyle.Right);
            Ui.Add(this, table, DockStyle.Fill);
            table.BringToFront();
            usesPanel.Width = 380;
            Resize += delegate { ArrangeUses(); };
            // the drawings may have changed while the panel was hidden: count the uses again
            VisibleChanged += delegate { if (!Visible) return; if (stale) Reload(); else RefreshUsage(); };
            Enter += delegate { if (!stale) RefreshUsage(); };
            UpdateButtons();
        }

        /// <summary>Wide (under the drawing): the uses are on the right; narrow (side panel): under the table.</summary>
        private void ArrangeUses()
        {
            bool wide = Width > 820;
            DockStyle want = wide ? DockStyle.Right : DockStyle.Bottom;
            if (usesPanel.Dock == want) return;
            SuspendLayout();
            usesPanel.Dock = want;
            split.Dock = want;
            if (wide) { usesPanel.Width = Math.Max(260, Width / 3); split.Width = 5; }
            else { usesPanel.Height = Math.Max(140, Height / 3); split.Height = 5; }
            ResumeLayout();
        }

        public bool Dirty { get { return dirty; } }

        private void SetDirty()
        {
            if (dirty) return;
            dirty = true;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            saveButton.Enabled = discardButton.Enabled = dirty;
            saveButton.Font = dirty ? Theme.FontBold : Theme.Font;
        }

        /// <summary>Shows the texts for this project. Unsaved changes are saved or discarded first (asks).</summary>
        public bool SetProject(Project p)
        {
            if (p != project && !ConfirmLeave(false)) return false;
            project = p;
            if (!dirty) ReloadWhenShown();
            return true;
        }

        /// <summary>Asks what to do with unsaved changes. False = the user cancelled (or saving failed).</summary>
        public bool ConfirmLeave(bool allowCancel)
        {
            if (!dirty) return true;
            DialogResult r = MessageBox.Show(this, L.T("The translations have changes that are not saved. Save them now?"), "AutomationCad",
                allowCancel ? MessageBoxButtons.YesNoCancel : MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) return SaveAll();
            dirty = false;
            UpdateButtons();
            return true;
        }

        /// <summary>Lists only the keys without a text in one of the languages.</summary>
        public void ShowMissing() { missingOnly.Checked = true; }

        /// <summary>Reads the texts again (after a key was made on the drawing, an AI import ...) when nothing is being edited.</summary>
        public void ReloadIfClean()
        {
            if (!dirty) ReloadWhenShown();
        }

        /// <summary>The panel has just been put on the screen (as a page or beside the drawing): its table is filled when it is not up to date.</summary>
        public void Refill() { if (stale && !dirty) Reload(); }

        /// <summary>A hidden panel is filled when it is shown the next time (filling the table takes time).</summary>
        private void ReloadWhenShown()
        {
            if (Visible && IsHandleCreated) Reload(); else stale = true;
        }

        /// <summary>Builds the table again from the shared and project texts.</summary>
        public void Reload()
        {
            string currentKey = CurrentKey();
            stale = false;
            loading = true;
            try
            {
                otherFolders = Usage.ProjectFolders(ExtraFolders != null ? ExtraFolders() : new string[0]);
                usedElsewhere = null;
                usedHere = project != null ? Usage.CountKeys(project) : new Dictionary<string, int>();
                // languages: English, the project languages, and every language that has a text somewhere
                langs = new List<string> { "en" };
                if (project != null) foreach (string l in project.Languages) if (!langs.Contains(l)) langs.Add(l);
                IEnumerable<LocText> all = App.Lib.Translations.Values.Concat(project != null ? project.Translations.Values.ToList() : new List<LocText>());
                foreach (LocText t in all) foreach (string l in t.Map.Keys) if (!langs.Contains(l)) langs.Add(l);

                DataGridView g = table.Grid;
                table.ClearColumns();
                table.AddColumn("key", L.T("Key"), 22);
                DataGridViewComboBoxColumn sc = new DataGridViewComboBoxColumn { Name = "scope", HeaderText = L.T("Scope"), FillWeight = 12, FlatStyle = FlatStyle.Flat };
                sc.Items.AddRange(shared, mine);
                g.Columns.Add(sc);
                foreach (string l in langs) table.AddColumn("lang_" + l, l, 30);
                table.AddColumn("used", L.T("Used here"), 8, true);
                table.AddColumn("others", L.T("Other projects"), 16, true);
                table.LayoutKey = "translations";
                List<DataGridViewRow> rows = App.Lib.Translations.Select(kv => MakeRow(kv.Key, true, kv.Value)).ToList();
                if (project != null) rows.AddRange(project.Translations.Select(kv => MakeRow(kv.Key, false, kv.Value)));
                table.Redraw(false);
                try { g.Rows.AddRange(rows.ToArray()); }
                finally { table.Redraw(true); }
                g.Sort(g.Columns["key"], System.ComponentModel.ListSortDirection.Ascending);
                textCount = null;
            }
            finally { loading = false; }
            dirty = false;
            UpdateButtons();
            table.ApplyFilter();
            if (currentKey != "") FocusKey(currentKey);
            ShowUses();
        }

        /// <summary>Counts the uses in this project again (the drawings may have changed).</summary>
        public void RefreshUsage()
        {
            if (project == null || stale || table.Grid.IsCurrentCellInEditMode) return;
            Dictionary<string, int> now = Usage.CountKeys(project);
            if (now.Count == usedHere.Count && now.All(kv => { int n; return usedHere.TryGetValue(kv.Key, out n) && n == kv.Value; })) return;   // nothing changed
            usedHere = now;
            bool was = loading;
            loading = true;
            try
            {
                foreach (DataGridViewRow r in table.Grid.Rows)
                {
                    int n;
                    string key = Convert.ToString(r.Cells["key"].Value);
                    string v = key != "" && usedHere.TryGetValue(key, out n) ? n.ToString() : "";
                    if (Convert.ToString(r.Cells["used"].Value) != v) r.Cells["used"].Value = v;
                }
            }
            finally { loading = was; }
            if (unusedOnly.Checked) table.ApplyFilter();
            ShowUses();
        }

        private string CurrentKey()
        {
            DataGridViewRow row = table.Grid.CurrentRow;
            return row != null && table.Grid.Columns.Contains("key") ? Convert.ToString(row.Cells["key"].Value) : "";
        }

        /// <summary>The text of the row in the drawing language (fallback English).</summary>
        private string DrawingText(DataGridViewRow row)
        {
            string l = langs.Contains(App.Lang) ? App.Lang : "en";
            string t = Convert.ToString(row.Cells["lang_" + l].Value).Trim();
            if (t == "" && l != "en") t = Convert.ToString(row.Cells["lang_en"].Value).Trim();
            return t;
        }

        private void PlaceSelected()
        {
            DataGridViewRow row = table.Grid.CurrentRow;
            string key = row != null ? Convert.ToString(row.Cells["key"].Value) : "";
            if (key == "") { Ui.Info(this, L.T("Select a key first.")); return; }
            if (PlaceKey != null) PlaceKey(key, DrawingText(row));
        }

        private void OpenUse(int rowIndex, bool anyProject)
        {
            if (rowIndex < 0 || GoTo == null) return;
            KeyUsage u = uses.Grid.Rows[rowIndex].Tag as KeyUsage;
            if (u == null) return;
            bool here = project != null && u.ProjectFolder == project.Folder;
            if (here || anyProject) GoTo(u.ProjectFolder, u.PageId, u.EntityId);
        }

        public static string CleanKey(string text)
        {
            string s = (text ?? "").Trim().ToUpperInvariant();
            StringBuilder sb = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                char x = c == 'I' || c == 'İ' ? 'I' : c == 'ı' ? 'I' : c;
                if (char.IsLetterOrDigit(x) && x < 128) sb.Append(x);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        private void AddRow(string key, bool isShared, LocText texts) { table.Grid.Rows.Add(MakeRow(key, isShared, texts)); }

        private DataGridViewRow MakeRow(string key, bool isShared, LocText texts)
        {
            int n;
            List<object> v = new List<object> { key, isShared ? shared : mine };
            foreach (string l in langs) v.Add(texts != null ? texts.GetExact(l) : "");
            v.Add(key != "" && usedHere.TryGetValue(key, out n) ? n.ToString() : "");
            v.Add(OthersText(key));
            DataGridViewRow row = new DataGridViewRow { Height = table.Grid.RowTemplate.Height, Tag = new Row { OriginalKey = key, OriginalShared = isShared } };
            row.CreateCells(table.Grid, v.ToArray());
            if (!isShared) row.Cells[1].Style.ForeColor = Theme.Accent;
            return row;
        }

        private string OthersText(string key)
        {
            if (usedElsewhere == null) return "";
            SortedSet<string> set;
            return usedElsewhere.TryGetValue(key, out set) ? set.Count + ": " + string.Join(", ", set) : "-";
        }

        private bool RowFilter(DataGridViewRow row)
        {
            bool isShared = Convert.ToString(row.Cells["scope"].Value) == shared;
            if (scopeFilter.SelectedIndex == 1 && !isShared) return false;
            if (scopeFilter.SelectedIndex == 2 && isShared) return false;
            if (missingOnly.Checked && langs.All(l => Convert.ToString(row.Cells["lang_" + l].Value).Trim() != "")) return false;
            if (unusedOnly.Checked && Convert.ToString(row.Cells["used"].Value) != "") return false;
            if (sameOnly.Checked)
            {
                if (textCount == null)
                {
                    textCount = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
                    foreach (DataGridViewRow r in table.Grid.Rows)
                        foreach (string t in TextsForCompare(r))
                        {
                            int n;
                            textCount.TryGetValue(t, out n);
                            textCount[t] = n + 1;
                        }
                }
                if (!TextsForCompare(row).Any(t => textCount[t] > 1)) return false;
            }
            return true;
        }

        /// <summary>The texts of a row, one per language ("lang|text"), so the same word in two languages does not count.</summary>
        private IEnumerable<string> TextsForCompare(DataGridViewRow row)
        {
            return langs.Select(l => new { l, t = Convert.ToString(row.Cells["lang_" + l].Value).Trim() })
                        .Where(x => x.t != "").Select(x => x.l + "|" + x.t).Distinct();
        }

        /// <summary>Selects the row of a key (filters are cleared when it is hidden by them).</summary>
        public void FocusKey(string key)
        {
            if (stale && !dirty) Reload();
            if (FocusKeyIn(key) || dirty || loading) return;
            Reload();                       // a key made on the drawing since the table was filled
            FocusKeyIn(key);
        }

        private bool FocusKeyIn(string key)
        {
            foreach (DataGridViewRow row in table.Grid.Rows)
                if (string.Equals(Convert.ToString(row.Cells["key"].Value), key, StringComparison.Ordinal))
                {
                    if (!row.Visible) { table.ClearFilters(); scopeFilter.SelectedIndex = 0; missingOnly.Checked = unusedOnly.Checked = false; table.ApplyFilter(); }
                    try
                    {
                        table.Grid.CurrentCell = row.Cells["lang_" + (langs.Contains(App.Lang) ? App.Lang : "en")];
                        table.Grid.FirstDisplayedScrollingRowIndex = row.Index;
                    }
                    catch (InvalidOperationException) { /* row could not be shown */ }
                    return true;
                }
            return false;
        }

        private List<DataGridViewRow> SelectedRows()
        {
            return table.Grid.SelectedCells.Cast<DataGridViewCell>().Select(c => c.OwningRow).Distinct().Where(r => r.Visible).ToList();
        }

        private void ShowUses()
        {
            uses.Grid.Rows.Clear();
            string key = CurrentKey();
            if (key == "") { usesTitle.Text = L.T("Uses"); return; }
            List<KeyUsage> list = project != null ? Usage.InProject(project, key) : new List<KeyUsage>();
            if (usedElsewhere != null) list.AddRange(Usage.InOtherProjects(key, otherFolders, project != null ? new[] { project.Folder } : new string[0]));
            foreach (KeyUsage u in list)
            {
                int r = uses.Grid.Rows.Add(u.ProjectName + (project != null && u.ProjectFolder == project.Folder ? "  (" + L.T("this project") + ")" : ""), u.PageId, u.Text);
                uses.Grid.Rows[r].Tag = u;
            }
            uses.ApplyFilter();
            usesTitle.Text = string.Format(L.T("Uses of {0}: {1}"), key, list.Count) + (usedElsewhere == null ? "   (" + L.T("other projects not searched yet") + ")" : "");
            uses.Grid.CurrentCell = null;
        }

        private void AddKey()
        {
            string key = CleanKey(InputBox.Show(this, L.T("Add a key"), L.T("Key (letters, digits and _):"), ""));
            if (key == "") return;
            if (table.Grid.Rows.Cast<DataGridViewRow>().Any(r => Convert.ToString(r.Cells["key"].Value) == key))
            {
                FocusKey(key);
                Ui.Info(this, L.T("This key already exists."));
                return;
            }
            AddRow(key, project == null, null);
            SetDirty();
            textCount = null;
            table.ApplyFilter();
            FocusKey(key);
        }

        private void DeleteKeys()
        {
            List<DataGridViewRow> rows = SelectedRows();
            if (rows.Count == 0) return;
            int used = rows.Count(r => Convert.ToString(r.Cells["used"].Value) != "");
            string q = string.Format(L.T("Delete {0} key(s)?"), rows.Count) + (used > 0 ? "\n" + string.Format(L.T("{0} of them are used in this project; those texts then show their fallback text."), used) : "");
            if (!Ui.Confirm(this, q)) return;
            foreach (DataGridViewRow r in rows) table.Grid.Rows.Remove(r);
            SetDirty();
            textCount = null;
            table.RefreshCount();
        }

        private void SetScope(bool toShared)
        {
            foreach (DataGridViewRow r in SelectedRows())
            {
                r.Cells["scope"].Value = toShared ? shared : mine;
                r.Cells["scope"].Style.ForeColor = toShared ? Theme.Text : Theme.Accent;
            }
            SetDirty();
            table.ApplyFilter();
        }

        private void AddLanguage()
        {
            string code = (InputBox.Show(this, L.T("Add language"), L.T("Language code (e.g. de, fr, ru, es):"), "") ?? "").Trim().ToLowerInvariant();
            if (code == "" || code.Length > 8 || !code.All(c => char.IsLetter(c) || c == '-')) return;
            if (langs.Contains(code)) { Ui.Info(this, L.T("This language is already in the table.")); return; }
            langs.Add(code);
            loading = true;
            DataGridViewTextBoxColumn col = table.AddColumn("lang_" + code, code, 30);
            col.DisplayIndex = table.Grid.Columns["used"].DisplayIndex;
            foreach (DataGridViewRow r in table.Grid.Rows) r.Cells[col.Index].Value = "";
            loading = false;
            if (project != null && !project.Languages.Contains(code) &&
                Ui.Confirm(this, string.Format(L.T("Add '{0}' to the drawing languages of the project too?"), code)))
            {
                project.Languages.Add(code);
                project.Modified = true;
            }
        }

        private void SearchOthers()
        {
            Cursor = Cursors.WaitCursor;
            bool was = loading;
            loading = true;
            try
            {
                usedElsewhere = Usage.KeysOfOtherProjects(otherFolders, project != null ? new[] { project.Folder } : new string[0]);
                foreach (DataGridViewRow r in table.Grid.Rows) r.Cells["others"].Value = OthersText(Convert.ToString(r.Cells["key"].Value));
            }
            finally { Cursor = Cursors.Default; loading = was; }
            ShowUses();
        }

        private LocText TextsOf(DataGridViewRow r)
        {
            LocText t = new LocText();
            foreach (string l in langs) t.Set(l, Convert.ToString(r.Cells["lang_" + l].Value).Trim());
            return t;
        }

        public bool SaveAll()
        {
            table.Grid.EndEdit();
            Dictionary<string, LocText> newShared = new Dictionary<string, LocText>(StringComparer.Ordinal);
            Dictionary<string, LocText> newMine = new Dictionary<string, LocText>(StringComparer.Ordinal);
            Dictionary<string, string> renamed = new Dictionary<string, string>();
            foreach (DataGridViewRow r in table.Grid.Rows)
            {
                string key = CleanKey(Convert.ToString(r.Cells["key"].Value));
                if (key == "") continue;
                bool isShared = Convert.ToString(r.Cells["scope"].Value) == shared || project == null;
                Dictionary<string, LocText> target = isShared ? newShared : newMine;
                if (target.ContainsKey(key))
                {
                    Ui.Error(this, string.Format(L.T("The key '{0}' is in the table twice with the same scope."), key));
                    return false;
                }
                // keep languages that are not shown
                LocText old;
                Row info = (Row)r.Tag;
                LocText texts = TextsOf(r);
                if (info.OriginalKey != "" && (info.OriginalShared ? App.Lib.Translations : project.Translations).TryGetValue(info.OriginalKey, out old))
                    foreach (KeyValuePair<string, string> kv in old.Map) if (!langs.Contains(kv.Key)) texts.Set(kv.Key, kv.Value);
                target[key] = texts;
                if (info.OriginalKey != "" && info.OriginalKey != key) renamed[info.OriginalKey] = key;
            }

            // shared keys that get a new name while other projects still use the old name: those projects would lose the text
            List<string> renamedShared = table.Grid.Rows.Cast<DataGridViewRow>()
                .Select(r => (Row)r.Tag).Where(info => info.OriginalShared && renamed.ContainsKey(info.OriginalKey)).Select(info => info.OriginalKey).ToList();
            if (renamedShared.Count > 0)
            {
                if (usedElsewhere == null) SearchOthers();
                List<string> broken = renamedShared.Where(k => usedElsewhere.ContainsKey(k)).ToList();
                if (broken.Count > 0)
                {
                    string list = string.Join("\n", broken.Take(12).Select(k => "  " + k + " -> " + renamed[k] + "  (" + string.Join(", ", usedElsewhere[k].Take(4)) + (usedElsewhere[k].Count > 4 ? ", ..." : "") + ")"));
                    if (!Ui.Confirm(this, L.T("These shared keys get a new name, but other projects still use the old name. Those projects will then show their fallback text:") +
                                          "\n\n" + list + "\n\n" + L.T("Rename them anyway?")))
                        return false;
                }
            }

            // shared texts that change while other projects use them: ask first
            List<string> changedShared = newShared.Where(kv =>
            {
                LocText old;
                return App.Lib.Translations.TryGetValue(kv.Key, out old) && Json.WriteCompact(old.ToJson()) != Json.WriteCompact(kv.Value.ToJson());
            }).Select(kv => kv.Key).ToList();
            if (changedShared.Count > 0)
            {
                if (usedElsewhere == null) SearchOthers();
                List<string> elsewhere = changedShared.Where(k => usedElsewhere.ContainsKey(k)).ToList();
                if (elsewhere.Count > 0 && project != null)
                {
                    string list = string.Join("\n", elsewhere.Take(12).Select(k => "  " + k + "  (" + string.Join(", ", usedElsewhere[k].Take(4)) + (usedElsewhere[k].Count > 4 ? ", ..." : "") + ")"));
                    DialogResult a = MessageBox.Show(this,
                        L.T("These shared texts are also used in other projects:") + "\n\n" + list + "\n\n" +
                        L.T("Yes: change them for all projects.\nNo: keep the shared texts and use the new texts only in this project.\nCancel: go back."),
                        "AutomationCad", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (a == DialogResult.Cancel) return false;
                    if (a == DialogResult.No)
                        foreach (string k in elsewhere)
                        {
                            newMine[k] = newShared[k];                  // project copy with the new texts
                            newShared[k] = App.Lib.Translations[k];      // shared texts unchanged
                        }
                }
            }

            try
            {
                App.Lib.Translations.Clear();
                foreach (KeyValuePair<string, LocText> kv in newShared) App.Lib.Translations[kv.Key] = kv.Value;
                App.Lib.SaveTranslations();
                if (project != null)
                {
                    project.Translations.Clear();
                    foreach (KeyValuePair<string, LocText> kv in newMine) project.Translations[kv.Key] = kv.Value;
                    project.TranslationsModified = true;
                    project.SaveTranslations();
                    // renamed keys: the texts of this project follow
                    if (renamed.Count > 0)
                        foreach (Page pg in project.Pages)
                        {
                            pg.BeginChange();
                            foreach (TextEntity t in pg.AllTexts())
                            {
                                string nk;
                                if (t.Key != "" && renamed.TryGetValue(t.Key, out nk)) t.Key = nk;
                            }
                            pg.EndChange();
                        }
                }
            }
            catch (Exception ex)
            {
                Ui.Error(this, ex.Message);
                return false;
            }
            dirty = false;
            Reload();
            if (Saved != null) Saved();
            return true;
        }
    }
}
