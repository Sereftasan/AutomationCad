using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Ai;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>The request tool: the user describes what is needed and the program builds the full AI prompt.</summary>
    public class AiRequestForm : Form
    {
        private readonly Project project;
        private readonly TabControl tabs = new TabControl();
        private readonly TextBox requestBox = new TextBox();
        private readonly TextBox promptBox = new TextBox();
        private readonly RadioButton modeChange = new RadioButton();
        private readonly RadioButton modeNew = new RadioButton();
        private readonly CheckBox incFormat = new CheckBox();
        private readonly CheckBox incComponents = new CheckBox();
        private readonly CheckBox incTranslations = new CheckBox();
        private readonly CheckBox incProject = new CheckBox(), incMachine = new CheckBox();
        private readonly TextBox pagesBox = new TextBox();
        private readonly MachineLink machine;
        private readonly ComboBox symbolDetail = new ComboBox();
        private readonly ListBox attachments = new ListBox();
        private readonly ListBox samples = new ListBox();
        private readonly Label info = new Label();

        public AiRequestForm(Project current)
        {
            project = current;
            machine = current == null ? null : MachineLink.Of(current.Folder);
            Theme.Apply(this);
            Text = L.T("AI Request");
            EscKey.Ask(this);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(1100, 720);
            MinimumSize = new Size(800, 600);

            TabPage pageRequest = new TabPage(L.T("Request"));
            TabPage pagePrompt = new TabPage(L.T("Prompt"));
            tabs.TabPages.Add(pageRequest);
            tabs.TabPages.Add(pagePrompt);
            Ui.Add(this, tabs, DockStyle.Fill);

            // ----- right side: options
            Panel right = new Panel { Width = 400, Padding = new Padding(8, 4, 4, 4) };

            GroupBox gMode = new GroupBox { Text = L.T("What should the AI do?"), Height = 76 };
            modeChange.Text = L.T("Change / extend the open project");
            modeNew.Text = L.T("Create a new project");
            modeChange.SetBounds(12, 20, 370, 22);
            modeNew.SetBounds(12, 46, 370, 22);
            modeChange.Enabled = project != null;
            modeChange.Checked = project != null;
            modeNew.Checked = project == null;
            modeChange.CheckedChanged += delegate { incProject.Enabled = modeChange.Checked; };
            gMode.Controls.Add(modeChange);
            gMode.Controls.Add(modeNew);

            GroupBox gInc = new GroupBox { Text = L.T("Include in the prompt"), Height = 212 };
            incFormat.Text = L.T("File format description");
            incComponents.Text = L.T("Component database");
            incTranslations.Text = L.T("Translations");
            incProject.Text = L.T("Open project, its pages:");
            incMachine.Text = machine == null ? L.T("Inputs and outputs of the PLC and the HMI (open the machine in the suite once)") : string.Format(L.T("Inputs and outputs of {0} (PLC program, HMI)"), machine.Name);
            incMachine.Enabled = incMachine.Checked = machine != null;
            incFormat.Checked = incComponents.Checked = incTranslations.Checked = incProject.Checked = true;
            incProject.Enabled = modeChange.Checked;
            incFormat.SetBounds(12, 20, 370, 22);
            incComponents.SetBounds(12, 44, 370, 22);
            incTranslations.SetBounds(12, 68, 370, 22);
            incProject.SetBounds(12, 92, 180, 22);
            pagesBox.SetBounds(196, 91, 186, 24);
            new ToolTip().SetToolTip(pagesBox, L.T("Empty: all pages. For example 1-5, 12: only these pages whole, the others as a list (a shorter request)."));
            Label pagesHint = new Label { Text = L.T("empty = all, or 1-5, 12"), ForeColor = Theme.SubText, TextAlign = ContentAlignment.TopLeft };
            pagesHint.SetBounds(196, 118, 186, 20);
            incMachine.SetBounds(12, 140, 370, 22);
            Label lSym = new Label { Text = L.T("Component library:"), TextAlign = ContentAlignment.MiddleLeft };
            lSym.SetBounds(12, 172, 130, 24);
            symbolDetail.DropDownStyle = ComboBoxStyle.DropDownList;
            symbolDetail.Items.AddRange(new object[] { L.T("Not included"), L.T("Summary (ids and pins)"), L.T("Full component files") });
            symbolDetail.SelectedIndex = 1;
            symbolDetail.SetBounds(146, 172, 236, 24);
            gInc.Controls.AddRange(new Control[] { incFormat, incComponents, incTranslations, incProject, pagesBox, pagesHint, incMachine, lSym, symbolDetail });

            GroupBox gAtt = new GroupBox { Text = L.T("Related documents (I/O lists, specifications, ...)"), Height = 170 };
            attachments.IntegralHeight = false;
            attachments.HorizontalScrollbar = true;
            Ui.Add(gAtt, Ui.Row(DockStyle.Bottom, Ui.Btn(L.T("Add files..."), AddAttachment), Ui.Btn(L.T("Remove"), delegate { RemoveSelected(attachments); })), DockStyle.Bottom);
            Ui.Add(gAtt, attachments, DockStyle.Fill);

            GroupBox gSam = new GroupBox { Text = L.T("Sample projects (show your preferences to the AI)") };
            samples.IntegralHeight = false;
            samples.HorizontalScrollbar = true;
            Ui.Add(gSam, Ui.Row(DockStyle.Bottom, Ui.Btn(L.T("Add project..."), AddSample), Ui.Btn(L.T("Remove"), delegate { RemoveSelected(samples); })), DockStyle.Bottom);
            Ui.Add(gSam, samples, DockStyle.Fill);
            foreach (string s in App.GetList("sampleProjects")) if (Directory.Exists(s)) samples.Items.Add(s);

            Ui.Add(right, gMode, DockStyle.Top);
            Ui.Add(right, gInc, DockStyle.Top);
            Ui.Add(right, gAtt, DockStyle.Top);
            Ui.Add(right, gSam, DockStyle.Fill);

            // ----- left side: request text
            Panel left = new Panel { Padding = new Padding(4) };
            Label lReq = new Label
            {
                Text = L.T("Describe what you need (a new project or a change to the open one). Write in any language."),
                Height = 26, TextAlign = ContentAlignment.MiddleLeft
            };
            requestBox.Multiline = true;
            requestBox.AcceptsReturn = true;
            requestBox.ScrollBars = ScrollBars.Vertical;
            requestBox.Font = new Font("Segoe UI", 10f);
            Ui.Add(left, lReq, DockStyle.Top);
            Ui.Add(left, requestBox, DockStyle.Fill);

            Button generate = Ui.Btn(L.T("Create prompt"), Generate, 160);
            Theme.Style(generate, true);
            Ui.Add(pageRequest, Ui.Row(DockStyle.Bottom, generate), DockStyle.Bottom);
            Ui.Add(pageRequest, right, DockStyle.Right);
            Ui.Add(pageRequest, left, DockStyle.Fill);

            // ----- prompt tab
            promptBox.Multiline = true;
            promptBox.ScrollBars = ScrollBars.Both;
            promptBox.WordWrap = false;
            promptBox.ReadOnly = true;
            promptBox.BackColor = SystemColors.Window;
            promptBox.Font = new Font("Consolas", 9.5f);
            promptBox.MaxLength = 0;
            info.AutoSize = true;
            info.Margin = new Padding(12, 9, 3, 3);
            Ui.Add(pagePrompt, Ui.Row(DockStyle.Bottom,
                Ui.Btn(L.T("Copy to clipboard"), CopyPrompt, 160), Ui.Btn(L.T("Save as file..."), SavePrompt, 140), info), DockStyle.Bottom);
            Ui.Add(pagePrompt, promptBox, DockStyle.Fill);
        }

        private static void RemoveSelected(ListBox list)
        {
            if (list.SelectedIndex >= 0) list.Items.RemoveAt(list.SelectedIndex);
        }

        private void AddAttachment(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Title = L.T("Related documents") })
                if (d.ShowDialog(this) == DialogResult.OK)
                    foreach (string f in d.FileNames) if (!attachments.Items.Contains(f)) attachments.Items.Add(f);
        }

        private void AddSample(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = L.T("Select the project.json of a sample project"),
                Filter = "AutomationCad project (project.json)|project.json",
                InitialDirectory = App.ProjectsDir
            })
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    string folder = Path.GetDirectoryName(d.FileName);
                    if (!samples.Items.Contains(folder)) samples.Items.Add(folder);
                }
        }

        private void Generate(object sender, EventArgs e)
        {
            PromptOptions opt = new PromptOptions
            {
                Request = requestBox.Text,
                NewProject = modeNew.Checked,
                IncludeFormat = incFormat.Checked,
                IncludeComponents = incComponents.Checked,
                IncludeTranslations = incTranslations.Checked,
                IncludeCurrentProject = incProject.Checked,
                Symbols = (SymbolDetail)symbolDetail.SelectedIndex,
                SampleFolders = samples.Items.Cast<string>().ToList(),
                Attachments = attachments.Items.Cast<string>().ToList()
            };
            if (incMachine.Checked) opt.Machine = machine;
            if (!opt.NewProject && project != null && pagesBox.Text.Trim() != "")
            {
                List<Page> some = PrintJob.Range(project.Pages, pagesBox.Text);
                if (some == null) { Ui.Error(this, L.T("Type the pages as they are numbered on the sheets, for example 1-5, 12.")); pagesBox.Focus(); return; }
                opt.Pages = some.Select(p => p.Id).ToList();
            }
            // A project that is also the open project is not repeated as a sample.
            if (!opt.NewProject && project != null)
                opt.SampleFolders = opt.SampleFolders.Where(s => !string.Equals(s.TrimEnd('\\'), project.Folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).ToList();

            App.SetList("sampleProjects", samples.Items.Cast<string>());
            App.SaveSettings();
            try
            {
                string prompt = PromptBuilder.Build(opt, project, App.Lib);
                promptBox.Text = prompt;
                List<string> binary = opt.Attachments.Where(a => !PromptBuilder.IsTextFile(a)).Select(Path.GetFileName).ToList();
                info.Text = string.Format(L.T("{0} characters, about {1} tokens."), prompt.Length.ToString("N0"), (prompt.Length / 4).ToString("N0")) +
                            (binary.Count > 0 ? "  " + L.T("Attach these files to the AI chat yourself:") + " " + string.Join(", ", binary) : "");
                tabs.SelectedIndex = 1;
            }
            catch (Exception ex)
            {
                Ui.Error(this, ex.Message);
            }
        }

        private void CopyPrompt(object sender, EventArgs e)
        {
            if (promptBox.Text == "") return;
            try { Clipboard.SetText(promptBox.Text); Ui.Info(this, L.T("The prompt is on the clipboard. Paste it into your AI chat.")); }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void SavePrompt(object sender, EventArgs e)
        {
            if (promptBox.Text == "") return;
            using (SaveFileDialog d = new SaveFileDialog { Filter = "Markdown (*.md)|*.md|Text (*.txt)|*.txt", FileName = "ai-request.md" })
                if (d.ShowDialog(this) == DialogResult.OK)
                    File.WriteAllText(d.FileName, promptBox.Text, new UTF8Encoding(false));
        }
    }

    /// <summary>Takes the AI answer (pasted or from a file), checks the files in it and writes them into the project/library.</summary>
    public class AiImportForm : Form
    {
        private readonly TextBox folderBox = new TextBox();
        private readonly TextBox responseBox = new TextBox();
        private readonly ListView list = new ListView();
        private readonly Button applyButton;
        private List<ResponseFile> files = new List<ResponseFile>();

        /// <summary>Project folder the files were written to (set after a successful import).</summary>
        public string ImportedFolder { get; private set; }

        public AiImportForm(Project current)
        {
            Theme.Apply(this);
            Text = L.T("Import AI Response");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(1000, 700);

            Panel top = new Panel { Height = 62, Padding = new Padding(6) };
            Label lFolder = new Label
            {
                Text = L.T("Project folder to write to (choose a new, empty folder for a new project):"),
                Height = 22, TextAlign = ContentAlignment.MiddleLeft
            };
            Button browse = Ui.Btn(L.T("Browse..."), Browse, 100);
            folderBox.Text = current != null ? current.Folder : "";
            Ui.Add(top, lFolder, DockStyle.Top);
            Ui.Add(top, browse, DockStyle.Right);
            Ui.Add(top, folderBox, DockStyle.Fill);

            responseBox.Multiline = true;
            responseBox.ScrollBars = ScrollBars.Both;
            responseBox.WordWrap = false;
            responseBox.Font = new Font("Consolas", 9.5f);
            responseBox.MaxLength = 0;
            responseBox.AcceptsReturn = true;

            list.View = View.Details;
            list.FullRowSelect = true;
            list.GridLines = true;
            list.Columns.Add(L.T("File"), 320);
            list.Columns.Add(L.T("Status"), 100);
            list.Columns.Add(L.T("Details"), 520);

            SplitContainer split = new SplitContainer { Orientation = Orientation.Horizontal };
            Label lPaste = new Label { Text = L.T("Paste the complete AI answer here:"), Height = 22, TextAlign = ContentAlignment.MiddleLeft };
            Ui.Add(split.Panel1, lPaste, DockStyle.Top);
            Ui.Add(split.Panel1, responseBox, DockStyle.Fill);
            Ui.Add(split.Panel2, list, DockStyle.Fill);

            applyButton = Ui.Btn(L.T("Write files"), Apply, 140);
            Theme.Style(applyButton, true);
            applyButton.Enabled = false;
            Button close = Ui.Btn(L.T("Close"), null, 100);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;

            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, Ui.Row(DockStyle.Bottom,
                Ui.Btn(L.T("Load from file..."), LoadFile, 150), Ui.Btn(L.T("Paste"), PasteClipboard, 100),
                Ui.Btn(L.T("Check"), Analyze, 100), applyButton, close), DockStyle.Bottom);
            Ui.Add(this, split, DockStyle.Fill);
            Load += delegate { split.SplitterDistance = Math.Max(100, split.Height * 55 / 100); };
        }

        private void Browse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog { SelectedPath = Directory.Exists(folderBox.Text) ? folderBox.Text : App.ProjectsDir })
                if (d.ShowDialog(this) == DialogResult.OK) folderBox.Text = d.SelectedPath;
        }

        private void LoadFile(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = "Text (*.txt;*.md)|*.txt;*.md|All files (*.*)|*.*" })
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    responseBox.Text = File.ReadAllText(d.FileName, Encoding.UTF8);
                    Analyze(sender, e);
                }
        }

        private void PasteClipboard(object sender, EventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                responseBox.Text = Clipboard.GetText().Replace("\r", "").Replace("\n", "\r\n");
                Analyze(sender, e);
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void Analyze(object sender, EventArgs e)
        {
            string folder = folderBox.Text.Trim();
            files = AiResponse.Parse(responseBox.Text, folder, App.LibraryPath);
            list.Items.Clear();
            foreach (ResponseFile f in files)
            {
                string status = f.Status == "New" ? L.T("New") : f.Status == "Replace" ? L.T("Replace") : L.T("Error");
                ListViewItem item = new ListViewItem(new[] { f.Path, status, f.Ok ? f.Target : f.Error });
                if (!f.Ok) item.ForeColor = Color.Firebrick;
                list.Items.Add(item);
            }
            if (files.Count == 0)
                list.Items.Add(new ListViewItem(new[] { "", L.T("Error"), L.T("No '=== FILE: ... ===' blocks found in the answer.") }) { ForeColor = Color.Firebrick });
            applyButton.Enabled = files.Any(f => f.Ok);
        }

        private void Apply(object sender, EventArgs e)
        {
            string folder = folderBox.Text.Trim();
            if (folder == "") { Ui.Error(this, L.T("Choose the project folder first.")); return; }
            Analyze(sender, e);
            List<ResponseFile> ok = files.Where(f => f.Ok).ToList();
            if (ok.Count == 0) return;

            bool hasProjectFile = File.Exists(Path.Combine(folder, "project.json")) ||
                                  ok.Any(f => f.Path.Equals("project.json", StringComparison.OrdinalIgnoreCase));
            bool projectFiles = ok.Any(f => !f.Path.StartsWith("library/", StringComparison.OrdinalIgnoreCase));
            if (projectFiles && !hasProjectFile)
            {
                Ui.Error(this, L.T("The folder has no project.json and the answer does not contain one. Choose an existing project folder."));
                return;
            }
            int bad = files.Count - ok.Count;
            string question = string.Format(L.T("Write {0} file(s)? Existing files are copied to a _backup folder first."), ok.Count) +
                              (bad > 0 ? "\n" + string.Format(L.T("{0} file(s) with errors are skipped."), bad) : "");
            if (!Ui.Confirm(this, question)) return;
            try
            {
                Directory.CreateDirectory(folder);
                AiResponse.Apply(files, folder, App.LibraryPath);
                ImportedFolder = folder;
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                Ui.Error(this, ex.Message);
            }
        }
    }
}
