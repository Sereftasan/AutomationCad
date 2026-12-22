using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;
using FrameStyle = AutomationCad.Core.FrameStyle;

namespace AutomationCad.Forms
{
    /// <summary>Editable copy of an option for the property dialog.</summary>
    public class OptionProps
    {
        [Category("Option"), Description("Short name used in the files, e.g. COOLING or 3PH. Letters, digits, _ and - only.")]
        public string Id { get; set; }

        [Category("Option"), Description("Description in the current drawing language.")]
        public string Name { get; set; }

        [Category("Option"), Description("Options with the same group exclude each other (e.g. group SUPPLY for 1PH and 3PH). Empty = independent option.")]
        public string Group { get; set; }

        [Category("Option"), DisplayName("Active by default"), Description("Active when the project is opened. In a group, the default option makes the group mandatory (one of them is always active).")]
        public bool Default { get; set; }

        [Category("Appearance"), Description("Colour the parts of this option are drawn and printed in. Empty = black.")]
        public Color Color { get; set; }

        [Category("Appearance"), Description("Line style of the frame around the parts of this option (None = no frame).")]
        public FrameStyle Frame { get; set; }
    }

    /// <summary>Side panel that lists the options of the project: activate, edit, assign.</summary>
    public class OptionsPanel : Panel
    {
        private static readonly string[] Palette = { "#0A84FF", "#E0245E", "#2E9E4F", "#F08C00", "#A259E6", "#009E9E", "#8B5E3C" };

        private readonly ToolStrip bar = new ToolStrip();
        private readonly ListBox list = new ListBox();
        private readonly Label hint = new Label();
        private readonly Label owner = new Label();          // the project these options belong to
        private readonly CadCanvas canvas;
        private bool editWasActive;
        private ToolStripButton editButton, showAllButton;

        public Func<Project> GetProject;
        public Action Verify, Export;
        /// <summary>Opens a page (from the option usage list).</summary>
        public Action<Page> GoToPage;
        private ToolStripButton highlightButton;
        public event EventHandler OptionsChanged;

        public OptionsPanel(CadCanvas canvas)
        {
            this.canvas = canvas;
            BackColor = Theme.Surface;
            bar.GripStyle = ToolStripGripStyle.Hidden;
            bar.BackColor = Theme.Surface;
            bar.Renderer = new ModernRenderer();
            bar.Padding = new Padding(4, 2, 4, 2);

            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 34;
            list.IntegralHeight = false;
            list.BorderStyle = BorderStyle.None;
            list.DrawItem += DrawItem;
            list.MouseDown += ListMouseDown;
            list.DoubleClick += delegate { ToggleEdit(); };
            list.SelectedIndexChanged += delegate { UpdateButtons(); };

            hint.Height = 54;
            hint.ForeColor = Theme.SubText;
            hint.Font = Theme.FontSmall;
            hint.Padding = new Padding(8, 4, 8, 4);
            hint.BackColor = Theme.Window;

            owner.Height = 30;
            owner.Font = Theme.FontBold;
            owner.ForeColor = Theme.Accent;
            owner.BackColor = Theme.AccentSoft;
            owner.AutoEllipsis = true;
            owner.TextAlign = ContentAlignment.MiddleLeft;
            owner.ImageAlign = ContentAlignment.MiddleLeft;
            owner.Padding = new Padding(8, 0, 4, 0);

            Ui.Add(this, owner, DockStyle.Top);
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, hint, DockStyle.Bottom);
            Ui.Add(this, list, DockStyle.Fill);
            Rebuild();
        }

        private Project Prj { get { return GetProject != null ? GetProject() : null; } }
        private OptionDef Selected { get { return list.SelectedItem as OptionDef; } }

        private ToolStripButton Small(string icon, string tip, EventHandler click)
        {
            return Theme.IconButton(icon, L.T(tip), click, 20);
        }

        /// <summary>Recreates the buttons (after a language change).</summary>
        public void Rebuild()
        {
            bar.Items.Clear();
            bar.Items.Add(Small("add", "New option", delegate { AddOption(); }));
            bar.Items.Add(Small("settings", "Option properties", delegate { EditProperties(); }));
            bar.Items.Add(Small("delete", "Delete option", delegate { DeleteOption(); }));
            bar.Items.Add(new ToolStripSeparator());
            editButton = Small("edit", "Edit the selected option (draw its parts). Click again when done.", delegate { ToggleEdit(); });
            showAllButton = Small("show_all", "Show the parts of all options at once", delegate { ToggleShowAll(); });
            highlightButton = Small("highlight", "Highlight the parts of the selected option on the drawing", delegate { ToggleHighlight(); });
            bar.Items.Add(editButton);
            bar.Items.Add(showAllButton);
            bar.Items.Add(highlightButton);
            bar.Items.Add(Small("table", "Where is the selected option used? (list of pages)", delegate { ShowUsage(); }));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Small("assign", "Put the selected parts into the selected option", delegate { Assign(true); }));
            bar.Items.Add(Small("switch_off", "Switch the selected parts off when the selected option is active", delegate { Assign(false); }));
            bar.Items.Add(Small("make_common", "Remove the selected option from the selected parts (common again)", delegate { Assign(null); }));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Small("verify", "Verify the project", delegate { if (Verify != null) Verify(); }));
            bar.Items.Add(Small("export", "Export the shown combination as a project without options", delegate { if (Export != null) Export(); }));
            hint.Text = L.T("Tick = shown and printed. Double-click = edit the option. Options of one group exclude each other.");
            UpdateButtons();
        }

        /// <summary>Refills the list from the project.</summary>
        public void Reload()
        {
            OptionDef sel = Selected;
            list.BeginUpdate();
            list.Items.Clear();
            Project p = Prj;
            owner.Image = Icons.Get("folder", 20);
            owner.Text = "        " + (p == null ? L.T("No project is open") : string.Format(L.T("Options of {0}"), p.Name != "" ? p.Name : System.IO.Path.GetFileName(p.Folder)));
            bar.Enabled = list.Enabled = p != null;
            if (p != null) foreach (OptionDef o in p.Options.OrderBy(o => o.Group == "" ? 1 : 0).ThenBy(o => o.Group)) list.Items.Add(o);
            if (sel != null && list.Items.Contains(sel)) list.SelectedItem = sel;
            list.EndUpdate();
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            Project p = Prj;
            if (editButton != null) editButton.Checked = p != null && p.EditOption != "";
            if (showAllButton != null) showAllButton.Checked = p != null && p.ShowAllOptions;
            list.Invalidate();
        }

        private void Changed()
        {
            UpdateButtons();
            if (OptionsChanged != null) OptionsChanged(this, EventArgs.Empty);
        }

        // ----------------------------------------------------------- list
        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Project p = Prj;
            OptionDef o = (OptionDef)list.Items[e.Index];
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.Bounds;
            using (SolidBrush back = new SolidBrush(Theme.Surface)) g.FillRectangle(back, r);
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool editing = p != null && string.Equals(p.EditOption, o.Id, StringComparison.OrdinalIgnoreCase);
            if (selected) Theme.FillRound(g, Theme.AccentSoft, new RectangleF(r.X + 3, r.Y + 2, r.Width - 6, r.Height - 4), 7);

            // check box (independent option) or radio button (option of a group)
            bool active = p != null && p.ActiveOptions.Contains(o.Id);
            Rectangle box = new Rectangle(r.X + 11, r.Y + 9, 16, 16);
            using (Pen pen = new Pen(active ? Theme.Accent : Theme.SubText, 1.4f))
            using (SolidBrush fill = new SolidBrush(Theme.Accent))
            {
                if (o.Group != "")
                {
                    g.DrawEllipse(pen, box);
                    if (active) g.FillEllipse(fill, box.X + 4, box.Y + 4, 8, 8);
                }
                else
                {
                    using (GraphicsPath path = Theme.RoundRect(box, 4))
                    {
                        if (active) g.FillPath(fill, path);
                        g.DrawPath(pen, path);
                    }
                    if (active)
                        using (Pen tick = new Pen(Theme.OnAccent, 2f))
                            g.DrawLines(tick, new[] { new Point(box.X + 4, box.Y + 8), new Point(box.X + 7, box.Y + 11), new Point(box.X + 12, box.Y + 5) });
                }
            }

            // colour / frame sample
            Color c = Renderer.ParseColor(o.Color, Color.Black);
            using (Pen sample = new Pen(c, 2f))
            {
                if (o.Frame == FrameStyle.Dashed) sample.DashPattern = new[] { 3f, 2f };
                else if (o.Frame == FrameStyle.Dotted) sample.DashPattern = new[] { 1f, 2f };
                else if (o.Frame == FrameStyle.DashDot) sample.DashPattern = new[] { 4f, 2f, 1f, 2f };
                g.DrawRectangle(sample, r.X + 36, r.Y + 10, 20, 14);
            }

            string name = o.Name.Get(App.Lang);
            string text = o.Id + (o.Group != "" ? "  [" + o.Group + "]" : "") + (name != "" ? "  -  " + name : "");
            Rectangle tr = new Rectangle(r.X + 64, r.Y, r.Width - 64 - (editing ? 30 : 4), r.Height);
            TextRenderer.DrawText(g, text, editing ? Theme.FontBold : Theme.Font, tr, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (editing)
            {
                Image pen = Icons.Get("edit", 20);
                if (pen != null) g.DrawImage(pen, r.Right - 28, r.Y + (r.Height - 20) / 2, 20, 20);
            }
        }

        private void ListMouseDown(object sender, MouseEventArgs e)
        {
            int index = list.IndexFromPoint(e.Location);
            Project p = Prj;
            if (index < 0 || p == null || e.Button != MouseButtons.Left || e.X > 32) return;
            OptionDef o = (OptionDef)list.Items[index];
            if (string.Equals(p.EditOption, o.Id, StringComparison.OrdinalIgnoreCase)) return;     // stays active while it is edited
            p.SetOptionActive(o.Id, !p.ActiveOptions.Contains(o.Id));
            Changed();
        }

        // ----------------------------------------------------------- commands
        private bool EditProps(OptionProps props, OptionDef existing)
        {
            Project p = Prj;
            while (true)
            {
                if (!PropertyDialog.Show(FindForm(), L.T("Option"), props)) return false;
                props.Id = (props.Id ?? "").Trim();
                props.Group = (props.Group ?? "").Trim();
                if (props.Id == "" || !props.Id.All(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-'))
                {
                    Ui.Error(FindForm(), L.T("The option id may contain only letters, digits, _ and -."));
                    continue;
                }
                if (p.Options.Any(o => o != existing && string.Equals(o.Id, props.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    Ui.Error(FindForm(), L.T("This option id is already used."));
                    continue;
                }
                return true;
            }
        }

        private static string ToHtml(Color c)
        {
            return c.IsEmpty || c.A == 0 ? "" : string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        private void AddOption()
        {
            Project p = Prj;
            if (p == null) return;
            OptionProps props = new OptionProps
            {
                Id = "", Name = "", Group = "", Frame = FrameStyle.Dashed,
                Color = Renderer.ParseColor(Palette[p.Options.Count % Palette.Length], Color.Black)
            };
            if (!EditProps(props, null)) return;
            OptionDef o = new OptionDef { Id = props.Id, Group = props.Group, Color = ToHtml(props.Color), Frame = props.Frame, Default = props.Default };
            o.Name.Set(App.Lang, props.Name);
            p.Options.Add(o);
            if (o.Default) p.SetOptionActive(o.Id, true);
            p.Modified = true;
            Reload();
            list.SelectedItem = o;
            Changed();
        }

        private void EditProperties()
        {
            Project p = Prj;
            OptionDef o = Selected;
            if (p == null || o == null) return;
            OptionProps props = new OptionProps
            {
                Id = o.Id, Name = o.Name.Get(App.Lang), Group = o.Group, Default = o.Default, Frame = o.Frame,
                Color = o.Color == "" ? Color.Empty : Renderer.ParseColor(o.Color, Color.Black)
            };
            if (!EditProps(props, o)) return;
            if (!string.Equals(props.Id, o.Id, StringComparison.Ordinal)) { string old = o.Id; o.Id = props.Id; p.RenameOption(old, props.Id); }
            o.Name.Set(App.Lang, props.Name);
            o.Group = props.Group;
            o.Default = props.Default;
            o.Frame = props.Frame;
            o.Color = ToHtml(props.Color);
            if (o.Group != "" && p.ActiveOptions.Contains(o.Id)) p.SetOptionActive(o.Id, true);     // enforce the group rule
            p.Modified = true;
            Reload();
            Changed();
        }

        private void DeleteOption()
        {
            Project p = Prj;
            OptionDef o = Selected;
            if (p == null || o == null) return;
            int used = p.Pages.Sum(pg => pg.Entities.Count(e => OptionExpr.Parse(e.Opt).Any(t => string.Equals(t.Id, o.Id, StringComparison.OrdinalIgnoreCase))));
            string q = string.Format(L.T("Delete option {0}? {1} part(s) refer to it; they become common parts. Parts drawn only for this option are NOT deleted."), o.Id, used);
            if (!Ui.Confirm(FindForm(), q)) return;
            p.Options.Remove(o);
            p.RenameOption(o.Id, "");
            p.Modified = true;
            Reload();
            Changed();
        }

        private void ToggleHighlight()
        {
            if (canvas.HighlightOption != "") canvas.HighlightOption = "";
            else
            {
                OptionDef o = Selected;
                if (o == null) { Ui.Info(FindForm(), L.T("Select an option in the list first.")); return; }
                canvas.HighlightOption = o.Id;
            }
            highlightButton.Checked = canvas.HighlightOption != "";
            canvas.Invalidate();
        }

        private void ShowUsage()
        {
            Project p = Prj;
            OptionDef o = Selected;
            if (p == null || o == null) { Ui.Info(FindForm(), L.T("Select an option in the list first.")); return; }
            using (OptionUsageForm f = new OptionUsageForm(p, o))
            {
                f.GoToPage = delegate(Page pg)
                {
                    if (GoToPage != null) GoToPage(pg);
                    canvas.HighlightOption = o.Id;
                    highlightButton.Checked = true;
                    canvas.Invalidate();
                };
                f.ShowDialog(FindForm());
            }
        }

        private void ToggleEdit()
        {
            Project p = Prj;
            if (p == null) return;
            if (p.EditOption != "")
            {
                // Done: the option goes back to how it was before editing (passive if it was passive).
                string id = p.EditOption;
                p.EditOption = "";
                if (!editWasActive) p.SetOptionActive(id, false);
            }
            else
            {
                OptionDef o = Selected;
                if (o == null) { Ui.Info(FindForm(), L.T("Select an option in the list first.")); return; }
                editWasActive = p.ActiveOptions.Contains(o.Id);
                p.ShowAllOptions = false;
                p.SetOptionActive(o.Id, true);
                p.EditOption = o.Id;
            }
            canvas.ClearSelection();
            Changed();
        }

        private void ToggleShowAll()
        {
            Project p = Prj;
            if (p == null || p.EditOption != "") return;
            p.ShowAllOptions = !p.ShowAllOptions;
            Changed();
        }

        private void Assign(bool? state)
        {
            Project p = Prj;
            if (p == null) return;
            OptionDef o = p.EditOption != "" ? p.FindOption(p.EditOption) : Selected;
            if (o == null) { Ui.Info(FindForm(), L.T("Select an option in the list first.")); return; }
            if (canvas.Selection.Count == 0) { Ui.Info(FindForm(), L.T("Select the parts on the drawing first.")); return; }
            canvas.SetSelectionOption(o.Id, state);
            canvas.ClearSelection();
            Changed();
        }
    }

    /// <summary>Pages on which an option has parts: how many it adds and how many it switches off.</summary>
    public class OptionUsageForm : Form
    {
        private readonly SmartGrid table = new SmartGrid();
        public Action<Page> GoToPage;

        public OptionUsageForm(Project p, OptionDef o)
        {
            Theme.Apply(this);
            Text = L.T("Where is the option used?") + " - " + o.Id;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(760, 440);
            DataGridView g = table.Grid;
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            table.AddColumn("page", L.T("Page"), 10);
            table.AddColumn("title", L.T("Title"), 40);
            table.AddColumn("added", L.T("Added parts"), 15);
            table.AddColumn("removed", L.T("Removed parts"), 15);
            table.AddColumn("whole", L.T("Whole page"), 20);
            table.LayoutKey = "optionPages";
            foreach (OptionUse u in Usage.OfOption(p, o.Id))
            {
                int r = g.Rows.Add(u.Page.Id, u.Page.Title.Get(App.Lang), u.Added, u.Removed,
                    u.PageLevel ? (Usage.Mentions(u.Page.Opt, o.Id) > 0 ? L.T("only with the option") : L.T("only without the option")) : "");
                g.Rows[r].Tag = u.Page;
            }
            table.ApplyFilter();
            g.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex < 0 || GoToPage == null) return;
                GoToPage((Page)g.Rows[e.RowIndex].Tag);
                Close();
            };
            Label hint = new Label { Text = L.T("Double-click a page to open it with the parts of the option highlighted."), AutoSize = true, Margin = new Padding(12, 9, 3, 3), ForeColor = Theme.SubText };
            Button close = Ui.Btn(L.T("Close"), delegate { Close(); }, 100);
            Ui.Add(this, Ui.Row(DockStyle.Bottom, close, hint), DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
        }
    }
}
