using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>File > Save As: the new project's name, where its folder goes, and which of the two stays open.</summary>
    public class SaveAsForm : Form
    {
        private readonly TextBox name = new TextBox(), where = new TextBox();
        private readonly Label result = new Label { AutoSize = false, Height = 44, AutoEllipsis = true };
        private readonly CheckBox stay = new CheckBox { Text = L.T("Only make a copy - I go on working in this project"), Height = 30, AutoSize = false };
        private readonly CheckBox follow = new CheckBox { Height = 30, AutoSize = false, Checked = true, UseMnemonic = false, AutoEllipsis = true };
        public readonly System.Collections.Generic.List<MachineLink> Machines;       // those of the Automation Suite that use this drawing
        private readonly Button ok;
        private readonly Project project;

        public string ProjectName { get { return name.Text.Trim(); } }
        public string Target { get { return Path.Combine(where.Text.Trim(), ProjectLink.SafeName(name.Text)); } }
        public bool Stay { get { return stay.Checked; } }
        public bool Follow { get { return Machines.Count > 0 && follow.Checked && !stay.Checked; } }

        public SaveAsForm(Project p)
        {
            project = p;
            Machines = MachineLink.AllOf(p.Folder);
            Theme.Apply(this);
            Text = L.T("Save Project As");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            ClientSize = new Size(620, Machines.Count > 0 ? 312 : 280);
            Padding = new Padding(16, 12, 16, 10);

            string own = p.Folder.TrimEnd('\\', '/');
            string parent = Path.GetDirectoryName(own);
            where.Text = string.IsNullOrEmpty(parent) ? App.ProjectsDir : parent;
            string first = string.Format(L.T("{0} - copy"), p.Name != "" ? p.Name : Path.GetFileName(own));
            name.Text = first;
            for (int n = 2; Directory.Exists(Target); n++) name.Text = first + " " + n;

            ok = Ui.Btn(L.T("Save"), null, 110, true);
            ok.DialogResult = DialogResult.OK;
            Button cancel = Ui.Btn(L.T("Cancel"), null, 100);
            cancel.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, cancel, ok);
            buttons.FlowDirection = FlowDirection.RightToLeft;

            Button browse = Ui.Btn(L.T("Browse..."), delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog { Description = L.T("Choose the folder in which the project folder is created"), SelectedPath = where.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) where.Text = d.SelectedPath;
            }, 110);
            Panel place = new Panel { Height = 34 };
            Ui.Add(place, browse, DockStyle.Right);
            Ui.Add(place, where, DockStyle.Fill);

            Ui.Add(this, new Label { Text = L.T("New name:"), Height = 24, TextAlign = ContentAlignment.MiddleLeft }, DockStyle.Top);
            Ui.Add(this, name, DockStyle.Top);
            Ui.Add(this, new Label { Text = L.T("Make its folder in:"), Height = 32, TextAlign = ContentAlignment.BottomLeft }, DockStyle.Top);
            Ui.Add(this, place, DockStyle.Top);
            Ui.Add(this, result, DockStyle.Top);
            Ui.Add(this, stay, DockStyle.Top);
            if (Machines.Count > 0)
            {
                follow.Text = string.Format(L.T("The machine {0} in the Automation Suite uses the new project from now on"), string.Join(", ", Machines.Select(x => x.Name)));
                Ui.Add(this, follow, DockStyle.Top);
                bool was = true;
                stay.CheckedChanged += delegate { if (stay.Checked) { was = follow.Checked; follow.Checked = false; } else follow.Checked = was; follow.Enabled = !stay.Checked; };
            }
            Ui.Add(this, buttons, DockStyle.Bottom);
            AcceptButton = ok;
            CancelButton = cancel;
            name.TextChanged += delegate { Check(); };
            where.TextChanged += delegate { Check(); };
            Check();
            Shown += delegate { name.Focus(); name.SelectAll(); };
        }

        /// <summary>Where it will be, or what is in the way.</summary>
        private void Check()
        {
            string wrong = "", to = "";
            try
            {
                if (ProjectLink.SafeName(name.Text) == "") wrong = L.T("The new project needs a name.");
                else if (!Directory.Exists(where.Text.Trim())) wrong = L.T("This folder does not exist.");
                else
                {
                    to = Path.GetFullPath(Target);
                    string own = Path.GetFullPath(project.Folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                    if ((to + Path.DirectorySeparatorChar).StartsWith(own, StringComparison.OrdinalIgnoreCase)) wrong = L.T("Choose a place outside this project's own folder.");
                    else if (File.Exists(to) || (Directory.Exists(to) && Directory.EnumerateFileSystemEntries(to).Any())) wrong = L.T("There is already a folder with this name:") + "\n" + to;
                }
            }
            catch (Exception ex) { wrong = ex.Message; }
            result.ForeColor = wrong == "" ? Theme.SubText : Theme.WarningText;
            result.Text = wrong == "" ? "→  " + to : wrong;
            ok.Enabled = wrong == "";
        }
    }
}
