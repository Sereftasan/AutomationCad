using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The PLC inputs and outputs of the drawing as one table: what is typed here is written on the sheets (the device's tag and
    /// part, the wire number, the function text in every language), a device typed at a free terminal is drawn there. Beside
    /// it what the PLC program and the HMI have, and what changed there since the drawing was last compared with them.
    /// </summary>
    public class IoPanel : UserControl
    {
        private readonly SmartGrid table = new SmartGrid();
        private readonly Label status = new Label { AutoSize = true, Margin = new Padding(12, 10, 3, 3) };
        private readonly Label machineLine = new Label { Dock = DockStyle.Top, Height = 30, Padding = new Padding(10, 7, 10, 0), AutoEllipsis = true };
        private readonly CheckBox onlyChanged = new CheckBox { AutoSize = true, Margin = new Padding(12, 9, 3, 3) }, freeToo = new CheckBox { AutoSize = true, Margin = new Padding(12, 9, 3, 3), Checked = true };
        private Button take, right;
        private List<IoLine> lines = new List<IoLine>();
        private List<IoChange> changes = new List<IoChange>();
        private MachineLink machine;
        private IoState state;
        private Project shown;
        private bool filling;

        public Func<Project> GetProject;
        public Action<Page, List<Entity>> ShowParts;
        /// <summary>The drawing was changed from here.</summary>
        public Action Changed;
        /// <summary>The number of changes in the PLC / HMI that the drawing does not have yet.</summary>
        public Action<int> Counted;
        public Action CloseRequested;

        public IoPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            DataGridView g = table.Grid;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = true;
            g.SelectionChanged += delegate { if (!filling) Buttons(); };
            g.CellEndEdit += delegate(object s, DataGridViewCellEventArgs e) { if (!filling) CellChanged(e.RowIndex, e.ColumnIndex); };
            g.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && g.Columns[e.ColumnIndex].ReadOnly) Go(LineAt(e.RowIndex)); };
            g.CellMouseClick += Menu;
            CopyGrid cg = (CopyGrid)g;
            cg.KeyColumns = new[] { "plc", "address" };
            cg.LineBreak = " / ";
            cg.PasteStarts += delegate { Project p = GetProject != null ? GetProject() : null; if (p != null) p.BeginChanges(); };
            cg.PasteEnds += delegate { Project p = GetProject != null ? GetProject() : null; if (p == null) return; p.EndChanges(); if (Changed != null) Changed(); BeginInvoke((Action)Fill); };

            onlyChanged.Text = L.T("Only the changes");
            onlyChanged.CheckedChanged += delegate { Fill(); };
            freeToo.Text = L.T("Free terminals");
            freeToo.CheckedChanged += delegate { Fill(); };
            take = Ui.IconBtn("check", L.T("Draw the changes"), delegate { Take(true); }, 190, true);
            right = Ui.Btn(L.T("The drawing is right"), delegate { Take(false); }, 180);
            Button refresh = Ui.Btn(L.T("Refresh"), delegate { Fill(); }, 100);
            FlowLayoutPanel buttons = Ui.Row(DockStyle.Bottom, take, right, refresh, onlyChanged, freeToo, status);
            buttons.AutoSize = true;
            buttons.WrapContents = true;
            status.ForeColor = machineLine.ForeColor = Theme.SubText;
            machineLine.BackColor = Theme.Window;
            Ui.Add(this, machineLine, DockStyle.Top);
            Ui.Add(this, buttons, DockStyle.Bottom);
            Ui.Add(this, table, DockStyle.Fill);
            table.BringToFront();
            VisibleChanged += delegate { if (Visible && !Held) Fill(); };
        }

        private string[] langs = new string[0];

        private void Columns(Project p)
        {
            string[] want = p == null ? new[] { "en" } : p.Languages.ToArray();
            if (langs.SequenceEqual(want) && table.Grid.Columns.Count > 0) return;
            langs = want;
            table.ClearColumns();
            table.AddColumn("plc", L.T("PLC"), 5, true);
            table.AddColumn("address", L.T("Address"), 8, true);
            table.AddColumn("place", L.T("Page.column"), 8, true);
            table.AddColumn("terminal", L.T("Card terminal"), 12, true);
            table.AddColumn("device", L.T("Device"), 11);
            table.AddColumn("part", L.T("Part number"), 18);
            table.AddColumn("wire", L.T("Wire"), 8);
            foreach (string l in langs) table.AddColumn("text." + l, L.T("Function") + " " + l.ToUpperInvariant(), 34);
            table.AddColumn("opt", L.T("Option"), 9, true);
            table.AddColumn("label", L.T("PLC label"), 26, true);
            table.AddColumn("change", L.T("Changed in the PLC, the HMI or the plan"), 44, true);
            table.LayoutKey = "io." + string.Join(".", langs);
        }

        private IoLine LineAt(int row) { return row < 0 || row >= table.Grid.Rows.Count ? null : table.Grid.Rows[row].Tag as IoLine ?? (table.Grid.Rows[row].Tag is IoChange ? ((IoChange)table.Grid.Rows[row].Tag).Line : null); }

        /// <summary>Reads the drawing and the machine's file again. Without showing the table: only the count (background).</summary>
        public void Compare(Project p)
        {
            lines = new List<IoLine>(); changes = new List<IoChange>(); machine = null; state = null; shown = p;
            if (p != null)
            {
                machine = MachineLink.Of(p.Folder);
                lines = IoMap.Build(p, machine);
                if (machine != null)
                {
                    state = p.IoState ?? (p.IoState = IoState.Load(p));      // written when the drawing is saved
                    changes = state.Compare(p, lines, machine);
                    if (!state.Exists && lines.Count > 0)
                    {
                        // the first look: what the PLC and the HMI have now is known from here on; only what is missing is shown
                        HashSet<string> open = new HashSet<string>(changes.Select(c => c.Key));
                        state.TakeAll(machine);
                        foreach (string k in open) state.Known.Remove(k);
                        try { state.Save(p); } catch (Exception) { /* read only: asked again the next time */ }
                    }
                }
            }
            if (Counted != null) Counted(changes.Count);
        }

        /// <summary>The main window shows the page first and fills it then: not a second time by itself.</summary>
        public bool Held;

        public void Fill()
        {
            Project p = GetProject != null ? GetProject() : null;
            int keep = table.Grid.CurrentRow != null ? table.Grid.CurrentRow.Index : -1, first = table.Grid.FirstDisplayedScrollingRowIndex, col = table.Grid.CurrentCell != null ? table.Grid.CurrentCell.ColumnIndex : 0;
            Compare(p);
            filling = true;
            Columns(p);
            DataGridView g = table.Grid;
            List<object[]> data = new List<object[]>();
            List<object> tags = new List<object>();
            List<IoChange> marks = new List<IoChange>();
            int ch = g.Columns["change"].Index;
            Dictionary<string, IoChange> by = new Dictionary<string, IoChange>();
            foreach (IoChange c in changes) if (!by.ContainsKey(c.Key)) by[c.Key] = c;
            foreach (IoLine l in lines)
            {
                IoChange c;
                by.TryGetValue(l.Key, out c);
                if (onlyChanged.Checked && c == null || !freeToo.Checked && l.Free && c == null) continue;
                MachineSignal s = machine == null ? null : machine.Signal(l.Plc, l.Address);
                List<object> v = new List<object> { l.Plc, l.Address, Xref.Short(l.Page.Id) + "." + Xref.ColumnOf(p, l.Pin.X), (l.Card.Tag + " " + l.Terminal).Trim(), l.Device == null ? "" : l.Device.Tag, l.Device == null ? "" : l.Device.Component, l.Wire };
                foreach (string lang in langs) v.Add(l.Text(p, lang).Replace("\n", " / "));
                v.Add(l.Opt); v.Add(s == null ? "" : s.Label); v.Add(c == null ? "" : c.Message);
                data.Add(v.ToArray()); tags.Add(l); marks.Add(c);
            }
            foreach (IoChange c in changes.Where(x => x.Line == null))
            {
                List<object> v = new List<object> { c.Signal.Plc, c.Signal.Address, "", "", c.Signal.Device, "", c.Signal.HmiWire };
                foreach (string lang in langs) v.Add(c.Signal.Text(lang));
                v.Add(""); v.Add(c.Signal.Label); v.Add(c.Message);
                data.Add(v.ToArray()); tags.Add(c); marks.Add(null);
            }
            bool other = table.Fill(data, tags, delegate(DataGridViewRow r, int i)
            {
                IoLine l = tags[i] as IoLine;
                if (l == null) { r.ReadOnly = true; r.DefaultCellStyle.ForeColor = Theme.AccentText; return; }
                if (l.Free) r.DefaultCellStyle.ForeColor = Theme.SubText;
                if (marks[i] != null) { r.Cells[ch].Style.ForeColor = Theme.AccentText; r.Cells[ch].Style.Font = Theme.FontBold; r.Cells[ch].ToolTipText = marks[i].Action; }
            });
            filling = false;
            if (other) table.ApplyFilter();
            filling = true;
            if (other && keep >= 0 && keep < g.Rows.Count && g.Rows[keep].Visible) g.CurrentCell = g.Rows[keep].Cells[Math.Min(col, g.Columns.Count - 1)];
            if (other && first >= 0 && first < g.Rows.Count && g.Rows[first].Visible) try { g.FirstDisplayedScrollingRowIndex = first; } catch (InvalidOperationException) { }
            filling = false;
            machineLine.Text = p == null ? "" : machine == null
                ? L.T("Type in the table: it is written on the sheets. To see the PLC and the HMI here too, open the machine with this drawing in the Automation Suite once.")
                : string.Format(L.T("Machine {0}, read by the Automation Suite {1}. Type in the table: it is written on the sheets; a device typed at a free terminal is drawn there."), machine.Name, machine.Synced);
            status.Text = string.Format(L.T("{0} terminals, {1} used, {2} free"), lines.Count, lines.Count(l => !l.Free), lines.Count(l => l.Free)) + (changes.Count > 0 ? "  \u00b7  " + string.Format(L.T("{0} changes"), changes.Count) : "");
            Buttons();
        }

        private List<IoChange> Selected()
        {
            HashSet<string> keys = new HashSet<string>();
            foreach (DataGridViewRow r in table.Grid.SelectedRows)
            {
                IoLine l = r.Tag as IoLine;
                IoChange c = r.Tag as IoChange;
                if (l != null) keys.Add(l.Key); else if (c != null) keys.Add(c.Key);
            }
            List<IoChange> some = changes.Where(c => keys.Contains(c.Key)).ToList();
            return some.Count > 0 ? some : changes;
        }

        private void Buttons()
        {
            take.Visible = right.Visible = onlyChanged.Visible = changes.Count > 0 || onlyChanged.Checked;
            List<IoChange> sel = Selected();
            bool all = sel.Count == changes.Count;
            take.Enabled = sel.Any(c => c.Apply != null);
            right.Enabled = sel.Count > 0;
            take.Text = all ? string.Format(L.T("Draw all the changes ({0})"), sel.Count(c => c.Apply != null)) : sel.Count == 1 && sel[0].Action != "" ? sel[0].Action : string.Format(L.T("Draw the changes ({0})"), sel.Count(c => c.Apply != null));
            take.Width = Math.Max(190, TextRenderer.MeasureText(take.Text, Theme.FontBold).Width + 64);
            right.Text = all && sel.Count > 1 ? L.T("The drawing is right (all)") : L.T("The drawing is right");
            right.Width = Math.Max(150, TextRenderer.MeasureText(right.Text, Theme.FontBold).Width + 40);
        }

        /// <summary>Draws the chosen changes (or keeps the drawing as it is); either way they are not shown again.</summary>
        private void Take(bool draw)
        {
            Project p = GetProject != null ? GetProject() : null;
            if (p == null || state == null) return;
            List<IoChange> sel = Selected().Where(c => !draw || c.Apply != null).ToList();
            if (sel.Count == 0) return;
            if (sel.Count > 1 && !Ui.Confirm(this, string.Format(draw ? L.T("Draw these {0} changes? Ctrl+Z on a page takes them back there.") : L.T("Keep the drawing as it is and do not show these {0} changes again?"), sel.Count))) return;
            List<string> failed = new List<string>();
            HashSet<string> keys = new HashSet<string>(sel.Select(c => c.Key));
            p.BeginChanges();
            try
            {
                foreach (string key in keys)
                {
                    // each change is worked out again on the drawing as the ones before it left it
                    List<IoLine> now = IoMap.Build(p, machine);
                    IoChange c = state.Compare(p, now, machine).FirstOrDefault(x => x.Key == key);
                    if (c == null) continue;
                    try { if (draw && c.Apply != null) c.Apply(p, now); state.Take(c, draw); }
                    catch (InvalidOperationException ex) { failed.Add(ex.Message); }
                }
            }
            finally { p.EndChanges(); }
            if (!draw) try { state.Save(p); } catch (Exception ex) { Ui.Error(this, ex.Message); }
            if (draw && Changed != null) Changed();
            Fill();
            if (failed.Count > 0) Ui.Error(this, string.Join("\n", failed.Take(12)));
        }

        private void CellChanged(int row, int col)
        {
            Project p = GetProject != null ? GetProject() : null;
            IoLine l = LineAt(row);
            if (p == null || l == null) return;
            string name = table.Grid.Columns[col].Name, value = Convert.ToString(table.Grid.Rows[row].Cells[col].Value ?? "").Trim();
            string old = name == "device" ? l.Device == null ? "" : l.Device.Tag : name == "part" ? l.Device == null ? "" : l.Device.Component : name == "wire" ? l.Wire : name.StartsWith("text.") ? l.Text(p, name.Substring(5)).Replace("\n", " / ") : value;
            if (value == old) return;
            bool changed = true, one = !((CopyGrid)table.Grid).Pasting;      // a pasted block is one step to undo
            if (one) p.BeginChanges();
            try
            {
                if (name == "device") changed = Device(p, l, value);
                else if (name == "part") { if (l.Device != null) l.Device.Component = value; else changed = false; }
                else if (name == "wire") { if (l.Free) changed = false; else IoMap.SetWire(l, value); }
                else if (name.StartsWith("text.")) IoMap.SetText(p, l, name.Substring(5), value);
            }
            finally { if (one) p.EndChanges(); }
            if (!one) return;
            if (changed && Changed != null) Changed();
            BeginInvoke((Action)Fill);
        }

        private bool Device(Project p, IoLine l, string tag)
        {
            if (l.Device == null)
            {
                if (IoMap.Add(p, l, lines, tag)) return true;
                Ui.Info(this, l.Free ? L.T("This card has no device yet to copy the drawing from: draw the first one on the sheet.") : L.T("There is a wire at this terminal but no device the program finds: look at it on the sheet."));
                return false;
            }
            if (tag == "")
            {
                if (l.DevicePage != null) { Go(l); return false; }        // on another page: shown, taken away by hand
                if (!Ui.Confirm(this, string.Format(L.T("Take {0} off {1}? The device, its terminal and its wires are removed from the sheet."), l.Device.Tag, l.Address))) return false;
                IoMap.Clear(l);
                return true;
            }
            List<Device> all = DeviceTools.Build(p);
            int parts = all.Where(d => string.Equals(d.Tag, l.Device.Tag, StringComparison.OrdinalIgnoreCase)).Sum(d => d.Parts.Count);
            if (all.Any(d => string.Equals(d.Tag, tag, StringComparison.OrdinalIgnoreCase)) && !Ui.Confirm(this, string.Format(L.T("{0} already exists. Make the parts of {1} parts of {0} too?"), tag, l.Device.Tag))) return false;
            if (parts > 1) DeviceTools.Rename(p, l.Device.Tag, tag); else l.Device.Tag = tag;
            return true;
        }

        private void Go(IoLine l)
        {
            if (l == null || ShowParts == null) return;
            ShowParts(l.DevicePage ?? l.Page, l.Device != null ? new List<Entity> { l.Device } : new List<Entity> { l.Card });
        }

        /// <summary>Selects an input or output (asked for by the Automation Suite).</summary>
        public void Select(int plc, string address)
        {
            table.ClearFilters();
            onlyChanged.Checked = false;
            freeToo.Checked = true;
            foreach (DataGridViewRow r in table.Grid.Rows)
            {
                IoLine l = r.Tag as IoLine;
                if (l == null || l.Plc != plc || l.Address != address || !r.Visible) continue;
                table.Grid.ClearSelection();
                table.Grid.CurrentCell = r.Cells["device"];
                r.Selected = true;
                return;
            }
        }

        /// <summary>Whether the suite has read the machine again since the table was filled.</summary>
        public bool Stale(Project p) { return p != shown || (machine == null ? p != null && MachineLink.Of(p.Folder) != null : machine.Stale); }

        private void Menu(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            IoLine l = LineAt(e.RowIndex);
            IoChange c = table.Grid.Rows[e.RowIndex].Tag as IoChange;
            Project p = GetProject();
            ContextMenuStrip m = new ContextMenuStrip();
            if (l != null)
            {
                m.Items.Add(new ToolStripMenuItem(L.T("Show on the sheet"), Icons.Get("pages", 16), delegate { Go(l); }));
                if (l.Device != null)
                    foreach (Xref.Place pl in Xref.Others(Xref.Build(p), l.Device).Take(12))
                    {
                        Xref.Place place = pl;
                        m.Items.Add(string.Format(L.T("Go to {0} ({1})"), place.Label, place.Symbol.Def != null ? place.Symbol.Def.Name.Get(L.Lang) : place.Symbol.Symbol), null, delegate { ShowParts(place.Page, new List<Entity> { place.Symbol }); });
                    }
                if (l.Device != null) m.Items.Add(new ToolStripMenuItem(L.T("Take the device off this terminal"), Icons.Get("delete", 16), delegate { table.Grid.Rows[e.RowIndex].Cells["device"].Value = ""; CellChanged(e.RowIndex, table.Grid.Columns["device"].Index); }));
                if (l.Free) m.Items.Add(new ToolStripMenuItem(L.T("Draw a device here like the one beside it"), Icons.Get("add", 16), delegate
                {
                    p.BeginChanges();
                    bool ok;
                    try { ok = IoMap.Add(p, l, lines, ""); } finally { p.EndChanges(); }
                    if (!ok) Ui.Info(this, L.T("This card has no device yet to copy the drawing from: draw the first one on the sheet."));
                    else if (Changed != null) Changed();
                    Fill();
                }));
            }
            if (machine != null && machine.Suite != "")
            {
                int plc = l != null ? l.Plc : c.Signal.Plc;
                string address = l != null ? l.Address : c.Signal.Address;
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(new ToolStripMenuItem(L.T("Show in the Automation Suite (PLC program, HMI)"), Icons.Get("plc", 16), delegate
                {
                    try { machine.ShowInSuite(plc, address); } catch (Exception ex) { Ui.Error(this, ex.Message); }
                }));
            }
            Theme.Roomy(m.Items);
            m.Show(Cursor.Position);
        }
    }
}
