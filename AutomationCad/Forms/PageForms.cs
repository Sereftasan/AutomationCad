using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// Duplicate a page as an option variant: same number with a letter (005B). The copy belongs to an option and the
    /// original can be printed only without it. (A plain copy of a page is made with Copy Page / Paste Page.)
    /// </summary>
    public class DuplicatePageForm : Form
    {
        private readonly Project project;
        private readonly ComboBox copyOption = new ComboBox(), sourceOption = new ComboBox();
        private readonly Page src;

        public string CopyOption { get { return (copyOption.Text ?? "").Trim(); } }
        /// <summary>New option expression of the original page, or null to leave it unchanged.</summary>
        public string SourceOption { get; private set; }

        public DuplicatePageForm(Project project, Page src)
        {
            this.project = project;
            this.src = src;
            Theme.Apply(this);
            Text = string.Format(L.T("Variant of page {0}"), src.Id);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ClientSize = new Size(460, 150);

            Label lCopy = new Label { Text = L.T("The copy is for option:"), TextAlign = ContentAlignment.MiddleLeft };
            lCopy.SetBounds(16, 16, 180, 26);
            copyOption.SetBounds(200, 17, 244, 26);
            copyOption.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (OptionDef o in project.Options) copyOption.Items.Add(o.Id);
            Label lSource = new Label { Text = string.Format(L.T("Page {0}:"), src.Id), TextAlign = ContentAlignment.MiddleLeft };
            lSource.SetBounds(16, 54, 180, 26);
            sourceOption.SetBounds(200, 55, 244, 26);
            sourceOption.DropDownStyle = ComboBoxStyle.DropDownList;

            copyOption.SelectedIndexChanged += delegate { FillSource(); };

            Button ok = Ui.Btn(L.T("OK"), delegate { OnOk(); }, 90);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 90);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            foreach (Control c in new Control[] { lCopy, copyOption, lSource, sourceOption }) Controls.Add(c);
            Ui.Add(this, buttons, DockStyle.Bottom);
            AcceptButton = ok;
            CancelButton = cancel;
            // the first option the page does not have yet
            string first = project.Options.Select(o => o.Id).FirstOrDefault(id => OptionExpr.Parse(src.Opt).All(t => !string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)));
            if (copyOption.Items.Count > 0) copyOption.SelectedItem = first ?? copyOption.Items[0];
            FillSource();
        }

        private void FillSource()
        {
            string opt = CopyOption;
            sourceOption.Items.Clear();
            if (opt != "") sourceOption.Items.Add(string.Format(L.T("is printed only without {0}"), opt));
            OptionDef od = project.FindOption(opt);
            if (od != null && od.Group != "")
                foreach (OptionDef other in project.Options.Where(o => o.Group == od.Group && o != od))
                    sourceOption.Items.Add(string.Format(L.T("belongs to option {0}"), other.Id));
            sourceOption.Items.Add(L.T("stays as it is"));
            sourceOption.SelectedIndex = 0;
        }

        private void OnOk()
        {
            SourceOption = null;
            string opt = CopyOption;
            if (opt == "") { Ui.Error(this, L.T("Choose the option the copy is for.")); return; }
            string choice = Convert.ToString(sourceOption.SelectedItem);
            if (choice == string.Format(L.T("is printed only without {0}"), opt)) SourceOption = OptionExpr.With(src.Opt, opt, false);
            else if (choice != L.T("stays as it is"))
            {
                OptionDef od = project.FindOption(opt);
                OptionDef other = od == null ? null : project.Options.FirstOrDefault(o => o.Group == od.Group && choice == string.Format(L.T("belongs to option {0}"), o.Id));
                if (other != null) SourceOption = other.Id;
            }
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Tools > Generate Lists: which list pages the project should have. Existing lists are made again.</summary>
    public class ListsForm : Form
    {
        private readonly Dictionary<string, CheckBox> boxes = new Dictionary<string, CheckBox>();
        private readonly List<string> had;

        public List<string> Kinds { get { return boxes.Where(b => b.Value.Checked).Select(b => b.Key).ToList(); } }
        /// <summary>Lists the project has now and that were unticked: their pages are removed.</summary>
        public List<string> Remove { get { return had.Where(k => !boxes[k].Checked).ToList(); } }

        public ListsForm(Project project)
        {
            had = Reports.Existing(project);
            Theme.Apply(this);
            Text = L.T("Generate Lists");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ClientSize = new Size(520, 362);

            Label intro = new Label
            {
                Text = L.T("The program writes these pages from the drawings (shown options, drawing language). The contents page becomes page 000, the other lists follow the last page. Lists are not updated by themselves: use Update Lists (F9) after changes."),
                Dock = DockStyle.Top, Height = 74, Padding = new Padding(14, 12, 14, 0), ForeColor = Theme.SubText
            };
            Controls.Add(intro);
            string[] hints =
            {
                "all pages with their titles", "parts with quantity and tags (from the Component field of the symbols)", "every device tag with its part and places",
                "terminals with the wires and devices on both sides", "wire numbers with the device pins they connect",
                "cables with their type and the device pins each core connects"
            };
            int y = 86;
            for (int i = 0; i < Reports.Kinds.Length; i++)
            {
                string kind = Reports.Kinds[i];
                int rows = 0;
                try { rows = Reports.RowCount(project, App.Lib, kind); } catch (Exception) { rows = 0; }
                CheckBox box = new CheckBox
                {
                    Text = Reports.TitleOf(kind, L.Lang) + "  -  " + L.T(hints[i]) + "  (" + rows + ")",
                    AutoSize = false, Checked = had.Count == 0 ? rows > 0 && kind != "devices" && kind != "wires" : had.Contains(kind), Enabled = rows > 0 || had.Contains(kind)
                };
                box.SetBounds(18, y, 490, 26);
                y += 32;
                boxes[kind] = box;
                Controls.Add(box);
            }
            Button ok = Ui.Btn(had.Count == 0 ? L.T("Generate") : L.T("Update"), delegate { DialogResult = DialogResult.OK; }, 110);
            Theme.Style(ok, true);
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Ui.Add(this, buttons, DockStyle.Bottom);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
