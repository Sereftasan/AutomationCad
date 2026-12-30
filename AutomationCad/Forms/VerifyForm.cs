using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// Result list of the verification with suggested corrections. Select a line to see its corrections as buttons;
    /// "Apply all safe fixes" applies the first safe correction of every line. Double-click a line to go to the part.
    /// It is shown in a tool window (floating over the drawing or docked).
    /// </summary>
    public class VerifyPanel : UserControl, IPageKeys
    {
        public FlowLayoutPanel Keys { get; private set; }

        private readonly SmartGrid table = new SmartGrid();
        private readonly Label summary = new Label();
        private readonly Label detail = new Label();
        private readonly FlowLayoutPanel fixButtons = new FlowLayoutPanel();
        private readonly Button applyAll, oneByOne;
        private List<Issue> issues = new List<Issue>();
        private readonly CheckBox showAside = new CheckBox { AutoSize = true, Margin = new Padding(12, 9, 3, 3), Visible = false };

        public Func<List<Issue>> Check;
        public Action<Issue> GoTo;
        /// <summary>Called after corrections changed the project (redraw, refresh the page list).</summary>
        public Action Changed;
        /// <summary>Opens a window of the program (corrections like "Open wire numbering...").</summary>
        public Action<string> RunCommand;
        /// <summary>The checked project: corrections are recorded as undo steps on its pages.</summary>
        public Func<Project> GetProject;
        /// <summary>The problems one after the other on their sheets, from the given one on (Forms\Spotlight.cs).</summary>
        public Action<Issue> OneByOne;
        /// <summary>The Close button was pressed.</summary>
        public Action CloseRequested;
        /// <summary>Called after every check with the number of problems found (the count badge of the panel tab).</summary>
        public Action<int> Ran;

        private void Change(Action apply)
        {
            Project p = GetProject != null ? GetProject() : null;
            if (p != null) p.BeginChanges();
            try { apply(); }
            finally { if (p != null) p.EndChanges(); }
        }

        public VerifyPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;

            DataGridView g = table.Grid;
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            g.Columns.Add(new DataGridViewImageColumn { Name = "icon", HeaderText = "", FillWeight = 4, MinimumWidth = 28, ImageLayout = DataGridViewImageCellLayout.Normal });
            table.AddColumn("kind", L.T("Kind"), 9);
            table.AddColumn("page", L.T("Page"), 7);
            table.AddColumn("problem", L.T("Problem"), 60);
            table.AddColumn("fix", L.T("Suggested correction"), 40);
            table.LayoutKey = "problems";
            g.SelectionChanged += delegate { ShowFixes(); };
            g.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                Issue i = IssueAt(e.RowIndex);
                if (i != null && GoTo != null) GoTo(i);
            };

            Panel bottom = new Panel { Height = 92, BackColor = Theme.Surface2, Padding = new Padding(8, 6, 8, 0) };
            detail.Dock = DockStyle.Top;
            detail.Height = 22;
            detail.Font = Theme.FontBold;
            detail.AutoEllipsis = true;
            fixButtons.Dock = DockStyle.Fill;
            fixButtons.WrapContents = true;
            fixButtons.AutoScroll = true;
            Ui.Add(bottom, detail, DockStyle.Top);
            Ui.Add(bottom, fixButtons, DockStyle.Fill);

            summary.AutoSize = true;
            summary.Margin = new Padding(12, 10, 3, 3);
            applyAll = Ui.IconBtn("check", L.T("Apply all safe fixes"), delegate { ApplyAllSafe(); }, 230, true);
            showAside.CheckedChanged += delegate { Run(); };
            oneByOne = Ui.IconBtn("find", L.T("One by one"), delegate { if (OneByOne != null) OneByOne(table.Grid.CurrentRow != null ? table.Grid.CurrentRow.Tag as Issue : null); }, 120);
            Keys = Ui.Row(DockStyle.Bottom, oneByOne, applyAll, showAside, summary);
            Keys.AutoSize = true;
            Keys.WrapContents = true;
            Ui.Add(this, Keys, DockStyle.Bottom);
            Ui.Add(this, bottom, DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
        }

        private Issue IssueAt(int row)
        {
            return row >= 0 && row < table.Grid.Rows.Count ? table.Grid.Rows[row].Tag as Issue : null;
        }

        public void Run()
        {
            Issue selected = table.Grid.CurrentRow != null ? table.Grid.CurrentRow.Tag as Issue : null;
            issues = Check != null ? Check() : new List<Issue>();
            Project prj = GetProject != null ? GetProject() : null;
            int aside = prj == null ? 0 : issues.Count(i => IsAside(prj, i));
            showAside.Visible = aside > 0;
            showAside.Text = string.Format(L.T("Show the {0} that wait for the next revision"), aside);
            if (aside > 0 && !showAside.Checked) issues = issues.Where(i => !IsAside(prj, i)).ToList();
            DataGridView g = table.Grid;
            List<object[]> data = new List<object[]>();
            Image err = Icons.Get("error", 16), warn = Icons.Get("warning", 16);
            foreach (Issue i in issues)
            {
                IssueFix f = i.Primary;
                data.Add(new object[] { i.Error ? err : warn, i.Error ? L.T("Error") : L.T("Warning"), i.PageId, i.Message,
                    f == null ? "" : (f.Safe ? "✓ " : "") + f.Text + (i.Fixes.Count > 1 ? "  (+" + (i.Fixes.Count - 1) + ")" : "") });
            }
            if (table.Fill(data, issues.Cast<object>().ToList(), delegate(DataGridViewRow r, int n)
            {
                if (prj != null && IsAside(prj, issues[n])) r.DefaultCellStyle.ForeColor = Theme.SubText;
                else if (issues[n].Error) r.DefaultCellStyle.ForeColor = Theme.ErrorColor;
            })) table.ApplyFilter();
            // keep the selection on the same kind of problem
            if (selected != null)
                foreach (DataGridViewRow row in g.Rows)
                {
                    Issue i = (Issue)row.Tag;
                    if (row.Visible && i.PageId == selected.PageId && i.EntityId == selected.EntityId) { g.CurrentCell = row.Cells[1]; break; }
                }
            int errors = issues.Count(i => i.Error);
            int safe = issues.Count(i => i.Fixes.Any(f => f.Safe && f.Apply != null));
            summary.Text = issues.Count == 0 ? L.T("No problems found.")
                : string.Format(L.T("{0} error(s), {1} warning(s)"), errors, issues.Count - errors);
            summary.ForeColor = errors > 0 ? Theme.ErrorColor : Theme.SubText;
            applyAll.Text = string.Format(L.T("Apply all safe fixes ({0})"), safe);
            applyAll.Width = TextRenderer.MeasureText(applyAll.Text, applyAll.Font).Width + 64;
            applyAll.Enabled = safe > 0;
            oneByOne.Enabled = issues.Any(i => prj == null || !IsAside(prj, i));
            ShowFixes();
            if (Ran != null) Ran(issues.Count);
        }

        private void ShowFixes()
        {
            fixButtons.Controls.Clear();
            Issue i = table.Grid.CurrentRow != null ? table.Grid.CurrentRow.Tag as Issue : null;
            if (i == null) { detail.Text = ""; return; }
            detail.Text = (i.PageId != "" ? L.T("Page") + " " + i.PageId + ":  " : "") + i.Message;
            foreach (IssueFix f in i.Fixes)
            {
                IssueFix fix = f;
                Button b = Ui.Btn(f.Text, delegate { Apply(fix); }, 0);
                b.AutoSize = true;
                b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                b.Padding = new Padding(8, 0, 8, 0);
                b.Image = Icons.Get(f.Command != "" ? "settings" : f.Safe ? "verify" : "edit", 16);
                b.ImageAlign = ContentAlignment.MiddleLeft;
                b.TextImageRelation = TextImageRelation.ImageBeforeText;
                if (f == i.Primary) Theme.Style(b, true);
                fixButtons.Controls.Add(b);
            }
            Button go = Ui.Btn(L.T("Go to the part"), delegate { if (GoTo != null) GoTo(i); }, 0);
            go.AutoSize = true;
            go.Padding = new Padding(8, 0, 8, 0);
            go.Enabled = i.PageId != "";
            fixButtons.Controls.Add(go);
            Project prj = GetProject != null ? GetProject() : null;
            if (prj == null) return;
            bool aside = IsAside(prj, i);
            Button wait = Ui.Btn(aside ? L.T("Show it again") : L.T("Wait for the next revision"), delegate
            {
                if (aside) prj.Aside.Remove(i.Key); else prj.Aside[i.Key] = prj.Revision;
                prj.Modified = true;
                if (Changed != null) Changed();
                Run();
            }, 0);
            wait.AutoSize = true;
            wait.Padding = new Padding(8, 0, 8, 0);
            fixButtons.Controls.Add(wait);
        }

        private static bool IsAside(Project p, Issue i) { return i.Waits(p); }

        private void Apply(IssueFix f)
        {
            try
            {
                if (f.Command != "") { if (RunCommand != null) RunCommand(f.Command); }
                else if (f.Apply != null) Change(f.Apply);
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
            if (Changed != null) Changed();
            Run();
        }

        private void ApplyAllSafe()
        {
            List<IssueFix> fixes = issues.Select(i => i.Fixes.FirstOrDefault(f => f.Safe && f.Apply != null)).Where(f => f != null).ToList();
            if (fixes.Count == 0) return;
            if (!Ui.Confirm(this, string.Format(L.T("Apply {0} safe correction(s)? Changes on the pages can be undone with Ctrl+Z."), fixes.Count))) return;
            int failed = 0;
            Change(delegate
            {
                foreach (IssueFix f in fixes)
                {
                    try { f.Apply(); }
                    catch { failed++; }
                }
            });
            if (Changed != null) Changed();
            Run();
            if (failed > 0) Ui.Error(this, string.Format(L.T("{0} correction(s) could not be applied."), failed));
        }
    }
}
