using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Ai;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>The manual: contents on the left, the text on the right. Stays open beside the main window.</summary>
    public class ManualForm : Form
    {
        private readonly ListBox contents = new ListBox();
        private readonly WebBrowser view = new WebBrowser();
        private readonly List<Markdown.Heading> headings = new List<Markdown.Heading>();
        private string pendingId;

        /// <summary>Opens the "ask an AI" window.</summary>
        public Action AskAi;

        public ManualForm()
        {
            Theme.Apply(this);
            Text = L.T("Manual") + " - AutomationCad";
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Size = new Size(1040, 760);

            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Window, Renderer = new ModernRenderer(), Padding = new Padding(6, 3, 6, 3) };
            bar.Items.Add(new ToolStripButton(L.T("Ask an AI how to do it..."), Icons.Get("ai_help", 20), delegate { if (AskAi != null) AskAi(); })
                { ToolTipText = L.T("Makes a prompt with this manual, so an AI chat can guide you step by step") });
            bar.Items.Add(new ToolStripButton(L.T("Print..."), Icons.Get("print", 20), delegate { try { view.ShowPrintDialog(); } catch (Exception ex) { Ui.Error(this, ex.Message); } }));

            contents.BorderStyle = BorderStyle.None;
            contents.IntegralHeight = false;
            contents.DrawMode = DrawMode.OwnerDrawFixed;
            contents.ItemHeight = 26;
            contents.BackColor = Theme.Window;
            contents.Width = 270;
            contents.DrawItem += DrawContentsItem;
            contents.SelectedIndexChanged += delegate
            {
                Markdown.Heading h = contents.SelectedItem as Markdown.Heading;
                if (h != null) ScrollTo(h.Id);
            };

            view.IsWebBrowserContextMenuEnabled = false;
            view.AllowWebBrowserDrop = false;
            view.ScriptErrorsSuppressed = true;
            view.WebBrowserShortcutsEnabled = true;
            view.Navigating += delegate(object s, WebBrowserNavigatingEventArgs e)
            {
                // the manual has no links to follow: stay on the page
                if (e.Url != null && e.Url.ToString() != "about:blank") e.Cancel = true;
            };
            view.DocumentCompleted += delegate { if (pendingId != null) { string id = pendingId; pendingId = null; ScrollTo(id); } };

            Splitter split = new Splitter { Width = 5, BackColor = Theme.Window };
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, contents, DockStyle.Left);
            Ui.Add(this, split, DockStyle.Left);
            Ui.Add(this, view, DockStyle.Fill);
            view.BringToFront();
            LoadManual();
        }

        private void DrawContentsItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Markdown.Heading h = (Markdown.Heading)contents.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush back = new SolidBrush(Theme.Window)) e.Graphics.FillRectangle(back, e.Bounds);
            if (selected) Theme.FillRound(e.Graphics, Theme.AccentSoft, new RectangleF(e.Bounds.X + 3, e.Bounds.Y + 1, e.Bounds.Width - 6, e.Bounds.Height - 2), 6);
            int indent = h.Level <= 2 ? 10 : 26;
            TextRenderer.DrawText(e.Graphics, h.Text, h.Level <= 2 ? Theme.FontBold : Theme.Font,
                new Rectangle(e.Bounds.X + indent, e.Bounds.Y, e.Bounds.Width - indent - 4, e.Bounds.Height), h.Level <= 2 ? Theme.Text : Theme.SubText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        public void LoadManual()
        {
            headings.Clear();
            string text;
            try { text = File.ReadAllText(App.ManualFile, Encoding.UTF8); }
            catch (Exception ex) { text = "# " + L.T("Manual") + "\n\n" + L.T("File not found:") + " " + App.ManualFile + "\n\n" + ex.Message; }
            view.DocumentText = Markdown.ToPage(text, headings, Theme.IsDark);
            contents.BeginUpdate();
            contents.Items.Clear();
            foreach (Markdown.Heading h in headings) if (h.Level >= 2 && h.Level <= 3) contents.Items.Add(h);
            contents.EndUpdate();
        }

        /// <summary>Shows a chapter whose title contains this text (used by "how do I ..." links of the program).</summary>
        public void ShowChapter(string titlePart)
        {
            foreach (object o in contents.Items)
                if (((Markdown.Heading)o).Text.IndexOf(titlePart, StringComparison.CurrentCultureIgnoreCase) >= 0) { contents.SelectedItem = o; return; }
        }

        private void ScrollTo(string id)
        {
            try
            {
                if (view.Document == null || view.ReadyState != WebBrowserReadyState.Complete) { pendingId = id; return; }
                HtmlElement el = view.Document.GetElementById(id);
                if (el != null) el.ScrollIntoView(true);
            }
            catch (Exception) { /* the page is still loading: nothing to scroll yet */ }
        }
    }

    /// <summary>
    /// "Ask an AI how to do it": the user types what they want to do; the window makes a prompt with the manual and a
    /// summary of the open project. Pasted into an AI chat, the AI guides the user through the program step by step.
    /// </summary>
    public class AiHelpForm : Form
    {
        private readonly TextBox question = new TextBox(), prompt = new TextBox();
        private readonly CheckBox withProject = new CheckBox();
        private readonly Label info = new Label();
        private readonly Project project;

        public AiHelpForm(Project project)
        {
            this.project = project;
            Theme.Apply(this);
            Text = L.T("Ask an AI how to do it");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(820, 640);
            MinimumSize = new Size(560, 420);

            Label intro = new Label
            {
                Text = L.T("Write what you want to do, in your own words (or leave it empty for a general start). The program makes a prompt that contains the manual. Paste it into an AI chat (Claude, ChatGPT ...): the AI then guides you step by step and you can keep asking there."),
                Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 8, 10, 0), ForeColor = Theme.SubText
            };
            question.Multiline = true;
            question.AcceptsReturn = true;
            question.ScrollBars = ScrollBars.Vertical;
            question.Height = 96;
            question.BorderStyle = BorderStyle.FixedSingle;
            Panel qPanel = new Panel { Dock = DockStyle.Top, Height = 104, Padding = new Padding(10, 4, 10, 4) };
            question.Dock = DockStyle.Fill;
            qPanel.Controls.Add(question);

            FlowLayoutPanel examples = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(7, 0, 10, 2), WrapContents = true };
            foreach (string ex in new[]
            {
                "How do I start a new project and draw the first page?",
                "How can an AI create my complete project from an I/O list?",
                "How do I add a machine option that replaces some parts?",
                "How do I translate all texts into another language?"
            })
            {
                string text = L.T(ex);
                LinkLabel link = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(3, 2, 14, 2), LinkColor = Theme.Accent, LinkBehavior = LinkBehavior.HoverUnderline };
                link.Click += delegate { question.Text = text; Build(); };
                examples.Controls.Add(link);
            }

            withProject.Text = L.T("Tell the AI about the open project (name, pages, options)");
            withProject.AutoSize = true;
            withProject.Checked = project != null;
            withProject.Enabled = project != null;
            withProject.CheckedChanged += delegate { Build(); };
            question.TextChanged += delegate { Build(); };

            prompt.Multiline = true;
            prompt.ReadOnly = true;
            prompt.ScrollBars = ScrollBars.Vertical;
            prompt.WordWrap = true;
            prompt.Font = new Font("Consolas", 9f);
            prompt.BackColor = Theme.Window;
            prompt.BorderStyle = BorderStyle.FixedSingle;
            Panel pPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4) };
            prompt.Dock = DockStyle.Fill;
            pPanel.Controls.Add(prompt);

            info.AutoSize = true;
            info.ForeColor = Theme.SubText;
            info.Margin = new Padding(10, 9, 0, 0);
            Button copy = Ui.Btn(L.T("Copy to clipboard"), delegate { Copy(); }, 170);
            Theme.Style(copy, true);
            Button close = Ui.Btn(L.T("Close"), null, 100);
            close.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel options = Ui.Row(DockStyle.Top, withProject);

            Ui.Add(this, intro, DockStyle.Top);
            Ui.Add(this, qPanel, DockStyle.Top);
            Ui.Add(this, examples, DockStyle.Top);
            Ui.Add(this, options, DockStyle.Top);
            Ui.Add(this, Ui.Row(DockStyle.Bottom, copy, close, info), DockStyle.Bottom);
            Ui.Add(this, pPanel, DockStyle.Fill);
            pPanel.BringToFront();
            CancelButton = close;
            Build();
            Shown += delegate { question.Focus(); };
        }

        private void Build()
        {
            string manual;
            try { manual = File.ReadAllText(App.ManualFile, Encoding.UTF8); }
            catch (Exception ex) { manual = "(" + ex.Message + ")"; }
            string language = L.Lang == "tr" ? "Turkish (Türkçe)" : "English";
            string text = HelpPrompt.Build(manual, project, question.Text, language, withProject.Checked);
            prompt.Text = text.Replace("\r", "").Replace("\n", "\r\n");
            info.Text = string.Format(L.T("{0} characters, about {1} tokens."), text.Length.ToString("N0"), (text.Length / 4).ToString("N0"));
        }

        private void Copy()
        {
            try
            {
                Clipboard.SetText(prompt.Text);
                Ui.Info(this, L.T("The prompt is on the clipboard. Paste it into your AI chat."));
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }
    }
}
