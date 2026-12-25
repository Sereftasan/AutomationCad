using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    /// <summary>
    /// A page of an earlier project beside the drawing, to look at and to copy from: how a component was used there. The component
    /// and what is wired to it are marked already; other parts are marked with the mouse.
    /// </summary>
    public class UseViewForm : Form
    {
        private readonly CadCanvas canvas = new CadCanvas { ReadOnly = true, ShowGrid = false, ShowPins = false, ShowOpenEnds = false, AllowDrop = false };
        private readonly Label where = new Label(), hint = new Label();
        private readonly Dictionary<string, Project> loaded = new Dictionary<string, Project>(StringComparer.OrdinalIgnoreCase);
        private Project project;
        private Page page;
        private string entity = "";

        /// <summary>Opens the page in its project (folder, page, part).</summary>
        public Action<string, string, string> Open;
        public Action<string> Say = delegate { };

        public UseViewForm()
        {
            Theme.Apply(this);
            Text = L.T("From an earlier project");
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(860, 640);
            MinimumSize = new Size(560, 420);
            StartPosition = FormStartPosition.Manual;
            where.Height = 34;
            where.Font = Theme.FontBold;
            where.TextAlign = ContentAlignment.MiddleLeft;
            where.Padding = new Padding(12, 0, 0, 0);
            where.AutoEllipsis = true;
            where.UseMnemonic = false;
            hint.Height = 26;
            hint.ForeColor = Theme.SubText;
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.Padding = new Padding(12, 0, 0, 0);
            hint.Text = L.T("Blue is copied. Click or draw a box to mark something else, with Shift to add to it.");
            Button parts = Ui.Btn(L.T("Copy the marked parts"), delegate { canvas.CopySelection(); Say(L.T("Copied. Ctrl+V puts it on your page.")); }, 190, true);
            Button whole = Ui.Btn(L.T("Copy the whole page"), delegate { CopyPage(); }, 180);
            Button open = Ui.Btn(L.T("Open that project"), delegate { if (Open != null && project != null) Open(project.Folder, page.Id, entity); }, 160);
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, parts, whole, open);
            Ui.Add(this, where, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, hint, DockStyle.Bottom);
            Ui.Add(this, canvas, DockStyle.Fill);
            canvas.BringToFront();
            FormClosing += delegate(object s, FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape && canvas.Selection.Count == 0) Hide(); };
        }

        /// <summary>Shows the place; false when it cannot be read.</summary>
        public bool ShowUse(KeyUsage u, string symbol, Project open)
        {
            Project p = open;
            if (p == null && !loaded.TryGetValue(u.ProjectFolder, out p))
            {
                Cursor = Cursors.WaitCursor;
                try { p = Project.Load(u.ProjectFolder); }
                catch (Exception) { return false; }
                finally { Cursor = Cursors.Default; }
                p.ShowAllOptions = p.Options.Count > 0;
                if (loaded.Count > 5) loaded.Clear();
                loaded[u.ProjectFolder] = p;
            }
            Page g = p.Pages.FirstOrDefault(x => x.Id == u.PageId);
            if (g == null) return false;
            project = p;
            page = g;
            entity = u.EntityId;
            where.Text = p.Name + "   \u00b7   " + g.DisplayName;
            canvas.SetPage(p, g);
            SymbolEntity s = g.Entities.OfType<SymbolEntity>().FirstOrDefault(x => x.Id == u.EntityId);
            if (s != null) canvas.SelectEntities(Around(g, s));
            canvas.ZoomFit();
            return true;
        }

        /// <summary>A component with its wires and what they lead to: on through terminals and contacts, not along the supply lines.</summary>
        public static List<Entity> Around(Page g, SymbolEntity start)
        {
            List<Entity> found = new List<Entity> { start };
            List<WireEntity> wires = g.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            Func<WireEntity, bool> supply = w => w.Rail != "" || w.Points.Count == 2 && Math.Abs(w.Points[0].Y - w.Points[1].Y) < 0.05f && Math.Abs(w.Points[0].X - w.Points[1].X) > 150;
            List<SymbolEntity> all = g.Entities.OfType<SymbolEntity>().Where(s => s.Def != null).ToList();
            Queue<SymbolEntity> next = new Queue<SymbolEntity>();
            next.Enqueue(start);
            while (next.Count > 0 && found.Count < 60)
            {
                SymbolEntity s = next.Dequeue();
                List<PointF> pins = s.PinPositions();
                foreach (WireEntity w in wires.Where(w => !found.Contains(w) && !supply(w) && pins.Any(q => w.Hit(q, 0.06f))).ToList())
                {
                    found.Add(w);
                    foreach (SymbolEntity o in all.Where(o => !found.Contains(o) && o.PinPositions().Any(q => Geo.Dist(q, w.Points[0]) < 0.06f || Geo.Dist(q, w.Points[w.Points.Count - 1]) < 0.06f)).ToList())
                    {
                        if (o.Def.Pins.Count > 8) continue;                          // a card: the wire ends there
                        found.Add(o);
                        if (o.Def.Pins.Count <= 3) next.Enqueue(o);
                    }
                }
            }
            return found;
        }

        private void CopyPage()
        {
            if (project == null || page == null) return;
            try { Clipboard.SetText(PageClip.Export(project, new[] { page })); Say(L.T("Page copied. Ctrl+V puts it behind the page you are on.")); hint.Text = L.T("Page copied. Ctrl+V puts it behind the page you are on."); }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }
    }
}
