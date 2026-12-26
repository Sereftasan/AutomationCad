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
    /// The symbol library as a side panel (the toolbox): a search box, the symbols by category (double-click or drag onto the
    /// page to place), Favorites at the top and Recent at the bottom, and "Find uses": where the selected symbol is placed in this
    /// project and in other projects (click a use to open its page). The favorites can be put into groups (FavoriteList): dragged there,
    /// or by the menu of the right button.
    /// </summary>
    public class SymbolsPanel : UserControl
    {
        private const int RecentCount = 12;

        public readonly TreeView Tree = new TreeView();
        private readonly SearchBox searchBox = new SearchBox();
        private TextBox search { get { return searchBox.Box; } }
        private readonly ComponentPreview preview = new ComponentPreview { Visible = false };
        private readonly SmartGrid uses = new SmartGrid();
        private readonly Panel usesPanel = new Panel { Height = 200, Visible = false };
        private readonly Splitter split = new Splitter { Dock = DockStyle.Bottom, Height = 5, BackColor = Theme.Surface, Visible = false };
        private readonly Label usesTitle = new Label();
        private readonly Label oldStrip = new Label { Height = 34, Visible = false, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 6, 0), AutoEllipsis = true, UseMnemonic = false };
        private bool showRetired;
        private string usesOf = "";
        private TreeNode hoverNode;
        private bool doubleClicking;

        /// <summary>The groups before and after the library's own (they are not library categories).</summary>
        private sealed class SpecialGroup
        {
            public readonly string Kind;
            public SpecialGroup(string kind) { Kind = kind; }
        }

        /// <summary>A group of the favorites.</summary>
        private sealed class FavGroup
        {
            public readonly string Name;
            public FavGroup(string name) { Name = name; }
        }

        /// <summary>Starts placing a symbol (double-click, Enter or the Place button).</summary>
        public Action<string> Place;
        /// <summary>Opens a use: project folder, page number, entity id.</summary>
        public Action<string, string, string> GoTo;
        /// <summary>The active project (for "this project").</summary>
        public Func<Project> GetProject;
        /// <summary>Opens a component to be changed.</summary>
        public Action<string> Edit;
        /// <summary>Opens the window that puts the present components in the place of this drawing's old ones.</summary>
        public Action UpdateOld;
        /// <summary>Takes a component off the list, or puts a retired one back.</summary>
        public Action<string, bool> Retire;
        /// <summary>Folders of other projects to search (open and recent projects).</summary>
        public Func<IEnumerable<string>> ExtraFolders;

        public SymbolsPanel()
        {
            Font = Theme.Font;
            BackColor = Theme.Surface;

            // ----- search box and buttons
            Panel top = new Panel { Height = 42, BackColor = Theme.Surface, Padding = new Padding(8, 4, 8, 6) };
            searchBox.Dock = DockStyle.Fill;
            searchBox.Placeholder = L.T("Search components…");
            search.TextChanged += delegate { Fill(); };
            search.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { search.Text = ""; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down && Tree.Nodes.Count > 0) { Tree.Focus(); if (Tree.SelectedNode == null) Tree.SelectedNode = FirstSymbol(Tree.Nodes); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { TreeNode n = Tree.SelectedNode ?? FirstSymbol(Tree.Nodes); if (n != null) PlaceNode(n); e.SuppressKeyPress = true; }
            };
            top.Controls.Add(searchBox);
            ToolStrip bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Surface, Renderer = new ModernRenderer(), Padding = new Padding(4, 0, 4, 2) };
            bar.Items.Add(new ToolStripButton(L.T("Place"), Icons.Get("symbols", 16), delegate { PlaceNode(Tree.SelectedNode); })
                { ToolTipText = L.T("Place the selected component on the page (or double-click it, or drag it onto the page)") });
            bar.Items.Add(new ToolStripButton(L.T("Edit..."), Icons.Get("edit", 16), delegate { EditSelected(); }) { ToolTipText = L.T("Change the selected component: its lines, texts and connection points") });
            bar.Items.Add(Theme.IconButton("find", L.T("Where is it used? This project first, then the earlier ones"), delegate { FindUses(); }, 16));
            ToolStripButton star = Theme.IconButton("star", L.T("Favorite: add the selected component, put it into a group"), null, 16);
            star.Text = "";
            star.Image = Glyphs.Get("star", 16, Theme.Star);
            star.DisplayStyle = ToolStripItemDisplayStyle.Image;
            star.Click += delegate { if (SelectedKey() == "") { Ui.Info(this, L.T("Select a component first.")); return; } FavoriteMenu(SelectedKey()).Show(bar, new Point(star.Bounds.Left, star.Bounds.Bottom)); };
            bar.Items.Add(star);

            Tree.BorderStyle = BorderStyle.None;
            Tree.HideSelection = false;
            Tree.ShowLines = false;
            Tree.ShowPlusMinus = false;
            Tree.ShowRootLines = false;
            Tree.FullRowSelect = true;
            Tree.ItemHeight = 30;
            Tree.Indent = 18;
            Tree.ShowNodeToolTips = true;
            Tree.DrawMode = TreeViewDrawMode.OwnerDrawAll;
            Tree.DrawNode += DrawNode;
            Theme.ExplorerStyle(Tree);
            Tree.NodeMouseDoubleClick += delegate(object s, TreeNodeMouseClickEventArgs e) { PlaceNode(e.Node); };
            Tree.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { PlaceNode(Tree.SelectedNode); e.Handled = true; }
                else if (FavoriteKey(e.KeyData)) { e.Handled = true; e.SuppressKeyPress = true; }
            };
            Tree.ItemDrag += delegate(object s, ItemDragEventArgs e)
            {
                TreeNode n = e.Item as TreeNode;
                if (n == null || e.Button != MouseButtons.Left) return;
                if (n.Tag is string) Tree.DoDragDrop(new DataObject(CadCanvas.DragSymbol, (string)n.Tag), DragDropEffects.Copy | DragDropEffects.Move);
                else if (n.Tag is FavGroup) Tree.DoDragDrop(new DataObject(DragGroup, ((FavGroup)n.Tag).Name), DragDropEffects.Move);
                EndDrag();
            };
            // into the favorites, into a group of theirs, before one of them
            Tree.AllowDrop = true;
            Tree.DragOver += DragOverFavorites;
            Tree.DragLeave += delegate { EndDrag(); };
            Tree.DragDrop += DropOnFavorites;
            Tree.AfterCollapse += delegate { KeepFolded(); };
            Tree.AfterExpand += delegate { KeepFolded(); };
            Tree.AfterSelect += delegate { ShowPreview(); };
            Resize += delegate { ShowPreview(); };
            preview.DoubleClick += delegate { PlaceNode(Tree.SelectedNode); };
            preview.UsesClicked += delegate { FindUses(); };
            oldStrip.Click += delegate { if (UpdateOld != null) UpdateOld(); };
            Tree.AfterSelect += delegate { if (usesPanel.Visible && SelectedId() != "" && SelectedKey() != usesOf) FindUses(); };
            // a click on a group row folds or opens it; the double-click of Windows would toggle it a second time
            Tree.MouseDown += delegate(object s, MouseEventArgs e)
            {
                TreeNode n = Tree.GetNodeAt(e.Location);
                doubleClicking = e.Clicks > 1;
                if (n == null) return;
                if (e.Button == MouseButtons.Right) { Tree.SelectedNode = n; NodeMenu(n).Show(Tree, e.Location); return; }
                if (e.Button == MouseButtons.Left && e.Clicks == 1 && !(n.Tag is string))
                {
                    if (n.IsExpanded) n.Collapse(); else n.Expand();
                }
            };
            Tree.MouseUp += delegate { doubleClicking = false; };
            Tree.BeforeExpand += delegate(object s, TreeViewCancelEventArgs e) { if (doubleClicking) e.Cancel = true; };
            Tree.BeforeCollapse += delegate(object s, TreeViewCancelEventArgs e) { if (doubleClicking) e.Cancel = true; };
            Tree.MouseMove += delegate(object s, MouseEventArgs e)
            {
                TreeNode n = Tree.GetNodeAt(e.Location);
                if (n == hoverNode) return;
                InvalidateRow(hoverNode);
                hoverNode = n;
                InvalidateRow(n);
            };
            Tree.MouseLeave += delegate { InvalidateRow(hoverNode); hoverNode = null; };

            // ----- uses
            usesTitle.Dock = DockStyle.Top;
            usesTitle.Height = 26;
            usesTitle.Font = Theme.FontBold;
            usesTitle.Padding = new Padding(6, 5, 0, 0);
            usesTitle.BackColor = Theme.Surface2;
            usesTitle.AutoEllipsis = true;
            Label closeUses = new Label { Text = "×", Dock = DockStyle.Right, Width = 24, TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand, ForeColor = Theme.SubText, BackColor = Theme.Surface2 };
            closeUses.Click += delegate { usesPanel.Visible = split.Visible = false; preview.Visible = previewOf != "" && SelectedId() != "" && Height >= 360; };
            usesTitle.Controls.Add(closeUses);
            uses.Grid.ReadOnly = true;
            uses.Grid.AllowUserToAddRows = false;
            uses.Grid.RowHeadersVisible = false;
            uses.Grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            uses.Grid.MultiSelect = false;
            uses.AddColumn("project", L.T("Project"), 34);
            uses.AddColumn("page", L.T("Page"), 16);
            uses.AddColumn("tag", L.T("Tag"), 24);
            uses.LayoutKey = "symbolUses";
            uses.Grid.CellClick += delegate(object s, DataGridViewCellEventArgs e) { OpenUse(e.RowIndex); };
            Ui.Add(usesPanel, usesTitle, DockStyle.Top);
            Ui.Add(usesPanel, uses, DockStyle.Fill);
            uses.BringToFront();

            Ui.Add(this, top, DockStyle.Top);
            Ui.Add(this, bar, DockStyle.Top);
            Ui.Add(this, oldStrip, DockStyle.Top);
            Ui.Add(this, preview, DockStyle.Bottom);
            Ui.Add(this, usesPanel, DockStyle.Bottom);
            Ui.Add(this, split, DockStyle.Bottom);
            Ui.Add(this, Tree, DockStyle.Fill);
            Tree.BringToFront();
        }

        /// <summary>Shows a place in an earlier project beside the drawing (its use, the component).</summary>
        public Action<KeyUsage, string> LookAt;

        private void EditSelected()
        {
            string id = SelectedId();
            if (id == "") { Ui.Info(this, L.T("Select a component first.")); return; }
            if (Edit != null) Edit(id);
        }

        /// <summary>After a change of the drawing or the library: the picture and its count are read again.</summary>
        public void Refill() { previewOf = ""; Fill(); ShowPreview(); }

        private string previewOf = "";

        /// <summary>The picked component's picture under the list (when there is room for it).</summary>
        private void ShowPreview()
        {
            string id = SelectedId();
            string now = SelectedKey() + "|" + (Height >= 360) + "|" + (GetProject != null && GetProject() != null ? GetProject().Folder : "");
            if (now == previewOf) return;
            previewOf = now;
            preview.ShowSymbol(id == "" || Height < 360 ? null : App.Lib.FindSymbol(id), GetProject != null ? GetProject() : null, SelectedKey());
            if (usesPanel.Visible) preview.Visible = false;
        }

        /// <summary>Puts the cursor into the search box.</summary>
        public void FocusSearch()
        {
            search.Focus();
            search.SelectAll();
        }

        private void InvalidateRow(TreeNode n)
        {
            if (n == null || n.TreeView != Tree) return;
            Rectangle b = n.Bounds;
            Tree.Invalidate(new Rectangle(0, b.Y, Tree.ClientSize.Width, b.Height));
        }

        private static TreeNode FirstSymbol(TreeNodeCollection nodes)
        {
            foreach (TreeNode n in nodes)
            {
                if (n.Tag is string) return n;
                TreeNode f = FirstSymbol(n.Nodes);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>The picked row: a component, with the direction it stands there in (Placing.Key).</summary>
        private string SelectedKey() { return Tree.SelectedNode != null && Tree.SelectedNode.Tag is string ? (string)Tree.SelectedNode.Tag : ""; }
        private string SelectedId() { return Placing.IdOf(SelectedKey()); }

        // ----------------------------------------------------------- favorites and recent symbols (kept in the settings)
        private static List<string> Recent { get { return App.GetList("recentSymbols"); } }

        /// <summary>A symbol was placed: it goes to the top of Recent (the last 12 symbols).</summary>
        public void NoteRecent(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            List<string> list = Recent.Where(x => x != id).ToList();
            list.Insert(0, id);
            App.SetList("recentSymbols", list.Take(RecentCount));
            App.SaveSettings();
            RefreshRecent();
        }

        /// <summary>Makes only the Recent group again (placing symbols must not rebuild the whole list).</summary>
        private void RefreshRecent()
        {
            TreeNode group = Tree.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is SpecialGroup && ((SpecialGroup)n.Tag).Kind == "recent");
            if (group == null || search.Text.Trim() != "") { Fill(); return; }
            bool open = group.IsExpanded;
            Tree.BeginUpdate();
            TreeNode keep = Tree.SelectedNode != null && Tree.SelectedNode.Parent == group ? null : Tree.SelectedNode;
            group.Nodes.Clear();
            foreach (string id in Recent)
            {
                SymbolDef d = App.Lib.FindSymbol(Placing.IdOf(id));
                if (d != null && !d.Retired) group.Nodes.Add(SymbolNode(d, id));
            }
            if (open || group.Nodes.Count == 1) group.Expand();
            if (keep != null && keep.TreeView == Tree) Tree.SelectedNode = keep;
            Tree.EndUpdate();
        }

        // ----------------------------------------------------------- the favorites and their groups
        private const string DragGroup = "AutomationCad.FavoriteGroup";

        /// <summary>The favorites changed: kept, the list made again, the component (or the group) picked in them.</summary>
        private void KeepFavorites(FavoriteList f, string key, string group = null)
        {
            f.Save();
            // the group it went into is open
            string name = group ?? (f.Of(key) != null ? f.Of(key).Name : "");
            List<string> folded = App.GetList("foldedGroups");
            if (App.Settings.Has("foldedGroups")) { folded.Remove("/#favorites"); if (group == null) folded.Remove("/#favorites/*" + name); App.SetList("foldedGroups", folded); }
            Fill();
            TreeNode top = Tree.Nodes.Cast<TreeNode>().FirstOrDefault(IsFavorites);
            if (top == null) return;
            if (!top.IsExpanded) top.Expand();
            TreeNode n = group != null ? top.Nodes.Cast<TreeNode>().FirstOrDefault(x => x.Tag is FavGroup && ((FavGroup)x.Tag).Name == group) : Find(top.Nodes, key);
            if (n == null) return;
            Tree.SelectedNode = n;
            n.EnsureVisible();
        }

        private static bool IsFavorites(TreeNode n) { SpecialGroup g = n.Tag as SpecialGroup; return g != null && g.Kind == "favorites"; }
        private static bool InFavorites(TreeNode n) { while (n != null && !IsFavorites(n)) n = n.Parent; return n != null; }

        /// <summary>The favorite group of a row ("": without a group).</summary>
        private static string GroupOf(TreeNode n)
        {
            for (; n != null; n = n.Parent) if (n.Tag is FavGroup) return ((FavGroup)n.Tag).Name;
            return "";
        }

        private string AskGroup(string title, string value)
        {
            string s = InputBox.Show(FindForm(), title, L.T("Name of the group"), value);
            return s == null || s.Trim() == "" ? null : s.Trim().TrimStart('#');
        }

        /// <summary>Add to the favorites / put into another group / take out - the star button's menu, also in the right button's.</summary>
        private ContextMenuStrip FavoriteMenu(string key)
        {
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
            foreach (ToolStripItem i in FavoriteItems(key, true)) m.Items.Add(i);
            Theme.Roomy(m.Items);
            return m;
        }

        private List<ToolStripItem> FavoriteItems(string key, bool all)
        {
            FavoriteList f = FavoriteList.Load();
            FavoriteList.Group now = f.Of(key);
            List<ToolStripItem> r = new List<ToolStripItem>();
            Action<string> put = name => { FavoriteList x = FavoriteList.Load(); x.Put(key, x.Add(name)); KeepFavorites(x, key); };
            Func<string, string, ToolStripMenuItem> to = (text, name) => new ToolStripMenuItem(text, name == "" ? Glyphs.Get("star", 16, Theme.Star) : Icons.Get("folder", 16), delegate { put(name); })
                { Checked = now != null && now.Name == name };
            ToolStripMenuItem fresh = new ToolStripMenuItem(L.T("New group..."), Icons.Get("add", 16), delegate { string n = AskGroup(L.T("New group"), ""); if (n != null) put(n); });
            List<ToolStripItem> places = new List<ToolStripItem> { to(now == null ? L.T("Favorites") : L.T("Without a group"), "") };
            places.AddRange(f.Named.Select(g => (ToolStripItem)to(g.Name.Replace("&", "&&"), g.Name)));
            places.Add(new ToolStripSeparator());
            places.Add(fresh);
            if (all) r.AddRange(places);
            else if (now == null && !f.Named.Any()) r.Add(new ToolStripMenuItem(L.T("Add to favorites"), Glyphs.Get("star", 16, Theme.Star), delegate { put(""); }));
            else
            {
                ToolStripMenuItem sub = new ToolStripMenuItem(now == null ? L.T("Add to favorites") : L.T("Put into a group"), Glyphs.Get("star", 16, Theme.Star));
                foreach (ToolStripItem i in places) sub.DropDownItems.Add(i);
                r.Add(sub);
            }
            if (now != null)
            {
                if (all) r.Add(new ToolStripSeparator());
                r.Add(new ToolStripMenuItem(L.T("Remove from favorites"), Glyphs.Get("star_outline", 16, Theme.Star), delegate { FavoriteList x = FavoriteList.Load(); x.Remove(key); x.Save(); Fill(); }));
            }
            return r;
        }

        private void RenameGroup(string name)
        {
            string n = AskGroup(L.T("Rename the group"), name);
            if (n == null || n == name) return;
            FavoriteList f = FavoriteList.Load();
            if (!f.Rename(f.Find(name), n)) { Ui.Info(this, L.T("There is a group of this name already.")); return; }
            KeepFavorites(f, null, n);
        }

        private void DeleteGroup(string name)
        {
            FavoriteList f = FavoriteList.Load();
            f.Delete(f.Find(name));
            f.Save();
            Fill();
        }

        private void MoveFavorite(TreeNode n, int by)
        {
            FavoriteList f = FavoriteList.Load();
            FavGroup g = n.Tag as FavGroup;
            string key = n.Tag as string;
            if (g != null ? f.Move(f.Find(g.Name), by) : key != null && f.Move(key, by)) KeepFavorites(f, key, g != null ? g.Name : null);
        }

        /// <summary>On a row of the favorites: Alt+Up / Down moves it, Delete takes it out, F2 renames a group.</summary>
        private bool FavoriteKey(Keys k)
        {
            TreeNode n = Tree.SelectedNode;
            if (n == null || !InFavorites(n) || IsFavorites(n)) return false;
            FavGroup g = n.Tag as FavGroup;
            if (k == (Keys.Alt | Keys.Up) || k == (Keys.Alt | Keys.Down)) { MoveFavorite(n, k == (Keys.Alt | Keys.Up) ? -1 : 1); return true; }
            if (k == Keys.F2 && g != null) { RenameGroup(g.Name); return true; }
            if (k != Keys.Delete) return false;
            if (g != null) DeleteGroup(g.Name);
            else { FavoriteList f = FavoriteList.Load(); f.Remove((string)n.Tag); f.Save(); Fill(); }
            return true;
        }

        // ----- dragged: a component from anywhere in the list (or its picture) into the favorites, a group to another place
        private TreeNode dropNode;
        private int dropWhere;              // -1 above the row, 0 into it, 1 below it

        private void EndDrag()
        {
            if (dropNode == null) return;
            TreeNode n = dropNode;
            dropNode = null;
            InvalidateRow(n);
        }

        private void DragOverFavorites(object sender, DragEventArgs e)
        {
            Point p = Tree.PointToClient(new Point(e.X, e.Y));
            TreeNode n = Tree.GetNodeAt(p);
            bool symbol = e.Data.GetDataPresent(CadCanvas.DragSymbol), group = e.Data.GetDataPresent(DragGroup);
            // the list goes on at its edges
            if (n != null && p.Y < Tree.ItemHeight && n.PrevVisibleNode != null) n.PrevVisibleNode.EnsureVisible();
            else if (n != null && p.Y > Tree.ClientSize.Height - Tree.ItemHeight && n.NextVisibleNode != null) n.NextVisibleNode.EnsureVisible();
            int where = 0;
            if (n == null || !InFavorites(n) || !symbol && !group) n = null;
            else
            {
                bool upper = p.Y - n.Bounds.Y < Tree.ItemHeight / 2;
                if (group) { while (n != null && !(n.Tag is FavGroup) && !IsFavorites(n)) n = n.Parent ?? n; where = n.Tag is FavGroup ? (upper ? -1 : 1) : 0; }
                else if (n.Tag is string) where = upper ? -1 : 1;
            }
            e.Effect = n == null ? DragDropEffects.None : (e.AllowedEffect & DragDropEffects.Move) != 0 && (group || FavoriteList.Load().Of((string)e.Data.GetData(CadCanvas.DragSymbol)) != null) ? DragDropEffects.Move : DragDropEffects.Copy;
            if (n == dropNode && where == dropWhere) return;
            EndDrag();
            dropNode = n;
            dropWhere = where;
            InvalidateRow(n);
        }

        private void DropOnFavorites(object sender, DragEventArgs e)
        {
            TreeNode n = dropNode;
            int where = dropWhere;
            EndDrag();
            if (n == null) return;
            FavoriteList f = FavoriteList.Load();
            if (e.Data.GetDataPresent(DragGroup))
            {
                FavoriteList.Group g = f.Find((string)e.Data.GetData(DragGroup)), at = n.Tag is FavGroup ? f.Find(((FavGroup)n.Tag).Name) : null;
                if (at != null && where > 0) at = f.Groups.ElementAtOrDefault(f.Groups.IndexOf(at) + 1);
                f.Put(g, at);
                KeepFavorites(f, null, g.Name);
                return;
            }
            string key = (string)e.Data.GetData(CadCanvas.DragSymbol), before = n.Tag as string;
            FavoriteList.Group to = f.Find(GroupOf(n));
            if (before != null && where > 0) before = to.Items.ElementAtOrDefault(to.Items.IndexOf(before) + 1);
            f.Put(key, to, before);
            KeepFavorites(f, key);
        }

        private ContextMenuStrip NodeMenu(TreeNode n)
        {
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
            string key = n.Tag as string, id = Placing.IdOf(key);
            if (key != null)
            {
                m.Items.Add(new ToolStripMenuItem(L.T("Place on the page"), Icons.Get("symbols", 16), delegate { PlaceNode(n); }));
                foreach (ToolStripItem i in FavoriteItems(key, false)) m.Items.Add(i);
                if (InFavorites(n))
                {
                    m.Items.Add(new ToolStripMenuItem(L.T("Move Up"), Icons.Get("up", 16), delegate { MoveFavorite(n, -1); }) { ShortcutKeyDisplayString = "Alt+\u2191" });
                    m.Items.Add(new ToolStripMenuItem(L.T("Move Down"), Icons.Get("down", 16), delegate { MoveFavorite(n, 1); }) { ShortcutKeyDisplayString = "Alt+\u2193" });
                }
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(new ToolStripMenuItem(L.T("Find uses"), Icons.Get("find", 16), delegate { FindUses(); }));
                SymbolDef d = App.Lib.FindSymbol(id);
                m.Items.Add(new ToolStripSeparator());
                if (d != null && !d.Retired) m.Items.Add(new ToolStripMenuItem(L.T("Edit..."), Icons.Get("edit", 16), delegate { EditSelected(); }));
                if (d != null && d.ProjectFolder == "" && d.ReplacedBy == null)
                    m.Items.Add(new ToolStripMenuItem(d.Retired ? L.T("Put back on the list") : L.T("Take off the list"), null, delegate { if (Retire != null) Retire(id, !d.Retired); }));
            }
            else
            {
                FavGroup fg = n.Tag as FavGroup;
                if (InFavorites(n))
                {
                    m.Items.Add(new ToolStripMenuItem(L.T("New group..."), Icons.Get("add", 16), delegate
                    {
                        string name = AskGroup(L.T("New group"), "");
                        if (name == null) return;
                        FavoriteList f = FavoriteList.Load();
                        f.Add(name);
                        KeepFavorites(f, null, name);
                    }));
                    if (fg != null)
                    {
                        m.Items.Add(new ToolStripMenuItem(L.T("Rename..."), Icons.Get("edit", 16), delegate { RenameGroup(fg.Name); }) { ShortcutKeyDisplayString = "F2" });
                        m.Items.Add(new ToolStripMenuItem(L.T("Move Up"), Icons.Get("up", 16), delegate { MoveFavorite(n, -1); }) { ShortcutKeyDisplayString = "Alt+\u2191" });
                        m.Items.Add(new ToolStripMenuItem(L.T("Move Down"), Icons.Get("down", 16), delegate { MoveFavorite(n, 1); }) { ShortcutKeyDisplayString = "Alt+\u2193" });
                        m.Items.Add(new ToolStripMenuItem(L.T("Delete the group, its components stay"), Icons.Get("delete", 16), delegate { DeleteGroup(fg.Name); }));
                    }
                    m.Items.Add(new ToolStripSeparator());
                }
                m.Items.Add(new ToolStripMenuItem(n.IsExpanded ? L.T("Fold") : L.T("Open"), null, delegate { if (n.IsExpanded) n.Collapse(); else n.Expand(); }));
                m.Items.Add(new ToolStripMenuItem(L.T("Fold all groups"), null, delegate { FoldAll(true); }));
                m.Items.Add(new ToolStripMenuItem(L.T("Open all groups"), null, delegate { FoldAll(false); }));
                m.Items.Add(new ToolStripMenuItem(L.T("Show those taken off the list too"), null, delegate { showRetired = !showRetired; Fill(); }) { Checked = showRetired });
                SpecialGroup sg = n.Tag as SpecialGroup;
                if (sg != null && sg.Kind == "recent" && Recent.Count > 0)
                    m.Items.Add(new ToolStripMenuItem(L.T("Clear the list"), Icons.Get("delete", 16), delegate { App.SetList("recentSymbols", new string[0]); App.SaveSettings(); Fill(); }));
            }
            Theme.Roomy(m.Items);
            return m;
        }

        // ----------------------------------------------------------- the list
        /// <summary>Fills the tree with the library symbols that match the search text (name, id, category).</summary>
        public void Fill()
        {
            string keep = SelectedKey();
            object keepParent = Tree.SelectedNode != null && Tree.SelectedNode.Parent != null ? Tree.SelectedNode.Parent.Tag : null;
            HashSet<string> folded = new HashSet<string>();
            string q = search.Text.Trim();
            // which groups are folded is kept for the next start (KeepFolded); at first all are. A search opens them for as long as it lasts
            bool first = !App.Settings.Has("foldedGroups");
            foreach (string k in App.GetList("foldedGroups")) folded.Add(k);
            searched = q != "";
            filling = true;
            Tree.BeginUpdate();
            Tree.Nodes.Clear();
            TreeNode select = null;
            // the favorites first: they are what is reached for most (at the bottom while there are none)
            FavoriteList favorites = FavoriteList.Load();
            bool any = favorites.Count > 0 || favorites.Named.Any();
            if (any) AddFavorites(q, keep, keepParent, ref select);
            foreach (SymbolDef d in App.Lib.Listed.Where(s => s.ProjectFolder == "").OrderBy(GroupOrder).ThenBy(s => s.Category).ThenBy(s => s.Name.Get(L.Lang)))
            {
                List<TreeNode> rows = Rows(d, q);
                if (rows.Count == 0) continue;
                TreeNodeCollection nodes = Tree.Nodes;
                foreach (string part in (d.Category == "" ? L.T("Other") : d.Category.StartsWith("Kaban/", StringComparison.OrdinalIgnoreCase) ? d.Category.Substring(6) : d.Category).Split('/'))
                {
                    string name = part.Trim();
                    TreeNode found = nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag == null && n.Name == name);
                    if (found == null) { found = new TreeNode(L.T(name)) { Name = name }; nodes.Add(found); }
                    nodes = found.Nodes;
                }
                foreach (TreeNode node in rows)
                {
                    nodes.Add(node);
                    if ((string)node.Tag == keep && select == null && keepParent == null) select = node;
                }
            }
            int old = GetProject == null || GetProject() == null ? 0 : SymbolUpdate.Find(GetProject()).Count;
            oldStrip.Visible = old > 0;
            oldStrip.BackColor = Theme.WarningBack;
            oldStrip.ForeColor = Theme.WarningText;
            oldStrip.Text = string.Format(L.T("{0} old components - update..."), old);
            List<string> own = OwnOnes();
            if (own.Count > 0) AddSpecial("own", L.T("Only in this drawing"), own, q, keep, keepParent, ref select);
            if (showRetired) AddSpecial("retired", L.T("Taken off the list"), App.Lib.Symbols.Values.Where(d => d.Retired && d.ProjectFolder == "" && d.Id != ComponentStore.PinId && d.Id.IndexOf('@') < 0).OrderBy(d => d.Name.Get(L.Lang)).Select(d => d.Id).ToList(), q, keep, keepParent, ref select);
            if (!any) AddFavorites(q, keep, keepParent, ref select);
            AddSpecial("recent", L.T("Recent"), Recent, q, keep, keepParent, ref select);
            if (!first || q != "") ExpandAll(Tree.Nodes, "", folded, q != "");
            if (select == null && keep != "") select = Find(Tree.Nodes, keep);
            if (select != null) Tree.SelectedNode = select;
            else if (Tree.Nodes.Count > 0) Tree.Nodes[0].EnsureVisible();
            Tree.EndUpdate();
            filling = false;
        }

        private bool searched, filling;

        private void KeepFolded()
        {
            if (filling || searched) return;
            HashSet<string> folded = new HashSet<string>();
            CollectFolded(Tree.Nodes, "", folded);
            App.SetList("foldedGroups", folded);
        }

        /// <summary>
        /// What the open drawing uses and the library does not have (a converted drawing brought it along): each name once. Those of
        /// other open drawings, those no page uses any more and those the library has a component for are not listed.
        /// </summary>
        private List<string> OwnOnes()
        {
            Project p = GetProject == null ? null : GetProject();
            if (p == null) return new List<string>();
            return p.Pages.SelectMany(x => x.Entities.OfType<SymbolEntity>()).Select(s => s.Def).Where(d => d != null && d.ProjectFolder != "" && !d.Retired)
                .GroupBy(d => d.Name.Get(L.Lang)).OrderBy(g => g.Key).Select(g => g.GroupBy(d => d.Id).OrderByDescending(x => x.Count()).First().Key).ToList();
        }

        private void FoldAll(bool fold)
        {
            Tree.BeginUpdate();
            if (fold) Tree.CollapseAll(); else Tree.ExpandAll();
            Tree.EndUpdate();
            KeepFolded();
            if (Tree.Nodes.Count > 0) Tree.Nodes[0].EnsureVisible();
        }

        /// <summary>A component's rows: one, or one for each direction it can be placed in at once.</summary>
        private List<TreeNode> Rows(SymbolDef d, string q)
        {
            if (d.Placings.Count == 0) return Matches(d, q) ? new List<TreeNode> { SymbolNode(d, d.Id) } : new List<TreeNode>();
            bool all = Matches(d, q);
            return d.Placings.Where(x => all || Contains(x.Name.Get(L.Lang), q)).Select(x => SymbolNode(d, Placing.Key(d.Id, x.Rot, x.Mirror))).ToList();
        }

        /// <summary>The company's real components first, then the general symbols, what a converted project brought along last.</summary>
        private static int GroupOrder(SymbolDef s) { return s.Category.StartsWith("Kaban/", StringComparison.OrdinalIgnoreCase) ? 0 : s.Category.StartsWith("Caddy", StringComparison.OrdinalIgnoreCase) ? 2 : 1; }

        private bool Matches(SymbolDef d, string q)
        {
            if (q == "") return true;
            string title = d.Name.Get(L.Lang);
            return Contains(title, q) || Contains(d.Id, q) || Contains(d.Category, q) || Contains(d.Name.Get("en"), q) || Contains(d.TagPrefix, q);
        }

        private static TreeNode SymbolNode(SymbolDef d, string key)
        {
            Placing way = d.Placings.FirstOrDefault(x => Placing.Key(d.Id, x.Rot, x.Mirror) == key);
            string title = (way != null ? way.Name : d.Name).Get(L.Lang);
            return new TreeNode(title == "" ? d.Id : title) { Tag = key, ToolTipText = d.Id + "  -  " + L.T("double-click to place, or drag it onto the page") };
        }

        private void AddSpecial(string kind, string title, List<string> ids, string q, string keep, object keepParent, ref TreeNode select)
        {
            SpecialGroup g = new SpecialGroup(kind);
            TreeNode group = new TreeNode(title) { Tag = g };
            group.ToolTipText = kind == "own" ? L.T("Components that came with this drawing and are not in the library") : kind == "favorites" ? L.T("Right-click a component > Add to favorites") : L.T("The last components placed");
            foreach (string id in ids)
            {
                SymbolDef d = App.Lib.FindSymbol(Placing.IdOf(id));
                if (d == null || d.Retired && kind != "retired" || !Matches(d, q)) continue;
                TreeNode n = SymbolNode(d, id);
                group.Nodes.Add(n);
                SpecialGroup kp = keepParent as SpecialGroup;
                if (id == keep && kp != null && kp.Kind == kind) select = n;
            }
            if (q != "" && group.Nodes.Count == 0) return;
            Tree.Nodes.Add(group);
        }

        /// <summary>The favorites: their groups (also an empty one: something is to be put into it), then the ones without a group.</summary>
        private void AddFavorites(string q, string keep, object keepParent, ref TreeNode select)
        {
            FavoriteList f = FavoriteList.Load();
            SpecialGroup g = new SpecialGroup("favorites");
            TreeNode top = new TreeNode(L.T("Favorites")) { Tag = g, ToolTipText = L.T("Drag a component here, or right-click it > Add to favorites. Right-click here: a new group") };
            SpecialGroup kp = keepParent as SpecialGroup;
            foreach (FavoriteList.Group x in f.Named.Concat(new[] { f.Loose }))
            {
                TreeNode at = x == f.Loose ? top : new TreeNode(x.Name) { Name = "*" + x.Name, Tag = new FavGroup(x.Name), ToolTipText = L.T("Drag components into the group; drag the group to another place") };
                foreach (string id in x.Items)
                {
                    SymbolDef d = App.Lib.FindSymbol(Placing.IdOf(id));
                    if (d == null || d.Retired || !Matches(d, q) && !(at != top && Contains(x.Name, q))) continue;
                    TreeNode n = SymbolNode(d, id);
                    at.Nodes.Add(n);
                    if (id == keep && (kp != null && kp.Kind == "favorites" || keepParent is FavGroup)) select = n;
                }
                if (at != top && (q == "" || at.Nodes.Count > 0)) top.Nodes.Add(at);
            }
            if (q != "" && top.Nodes.Count == 0) return;
            Tree.Nodes.Add(top);
        }

        private static int CountOf(TreeNode n) { return n.Nodes.Cast<TreeNode>().Sum(x => x.Tag is string ? 1 : CountOf(x)); }

        private static string KeyOf(TreeNode n, string path)
        {
            SpecialGroup sg = n.Tag as SpecialGroup;
            return path + "/" + (sg != null ? "#" + sg.Kind : n.Name);
        }

        private static void CollectFolded(TreeNodeCollection nodes, string path, HashSet<string> folded)
        {
            foreach (TreeNode n in nodes)
            {
                if (n.Tag is string) continue;
                string key = KeyOf(n, path);
                if (!n.IsExpanded && n.Nodes.Count > 0) folded.Add(key);
                CollectFolded(n.Nodes, key, folded);
            }
        }

        private static void ExpandAll(TreeNodeCollection nodes, string path, HashSet<string> folded, bool searching)
        {
            foreach (TreeNode n in nodes)
            {
                if (n.Tag is string) continue;
                string key = KeyOf(n, path);
                if (searching || !folded.Contains(key)) n.Expand();
                ExpandAll(n.Nodes, key, folded, searching);
            }
        }

        private static TreeNode Find(TreeNodeCollection nodes, string id)
        {
            foreach (TreeNode n in nodes)
            {
                if (n.Tag as string == id) return n;
                TreeNode f = Find(n.Nodes, id);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>
        /// Rows of 30 px. Groups: a chevron, an icon and the name (semibold at the top level). Symbols: a small picture of the
        /// symbol and its name. The selected row has a soft-green background, an accent bar at the left edge and accent text.
        /// </summary>
        private void DrawNode(object sender, DrawTreeNodeEventArgs e)
        {
            if (e.Bounds.Height <= 0 || e.Bounds.Y < -e.Bounds.Height) return;
            Graphics g = e.Graphics;
            TreeNode n = e.Node;
            Rectangle row = new Rectangle(0, e.Bounds.Y, Tree.ClientSize.Width, e.Bounds.Height);
            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, row);
            bool selected = n.IsSelected;
            if (selected)
            {
                Theme.FillRound(g, Theme.AccentSoft, new RectangleF(2, row.Y + 1, row.Width - 4, row.Height - 2), 7);
                Theme.FillRound(g, Theme.Accent, new RectangleF(2, row.Y + 6, 3, row.Height - 12), 1.5f);
            }
            else if (n == hoverNode) Theme.FillRound(g, Theme.Hover, new RectangleF(2, row.Y + 1, row.Width - 4, row.Height - 2), 7);
            if (n == dropNode)
            {
                // where what is dragged goes: into the group, or between two rows
                if (dropWhere == 0) Theme.FillRound(g, Theme.AccentSoft, new RectangleF(2, row.Y + 1, row.Width - 4, row.Height - 2), 7);
                using (Pen pen = new Pen(Theme.Accent, 2f))
                    if (dropWhere == 0) g.DrawRectangle(pen, 4, row.Y + 2, row.Width - 9, row.Height - 5);
                    else g.DrawLine(pen, 10 + n.Level * 18, dropWhere < 0 ? row.Y + 1 : row.Bottom - 2, row.Right - 8, dropWhere < 0 ? row.Y + 1 : row.Bottom - 2);
            }

            int x = 10 + n.Level * 18;
            Color fg = selected ? Theme.AccentText : Theme.Text;
            string id = n.Tag as string;
            if (id == null)
            {
                Glyphs.Draw(g, n.IsExpanded ? "down" : "right", new RectangleF(x - 2, row.Y + (row.Height - 14) / 2f, 14, 14), Theme.SubText);
                x += 16;
                SpecialGroup sg = n.Tag as SpecialGroup;
                Image icon = sg == null ? Icons.Get(n.Level == 0 ? "symbols" : "folder", n.Level == 0 ? 18 : 16)
                    : sg.Kind == "own" ? Icons.Get("folder", 16) : Glyphs.Get(sg.Kind == "favorites" ? "star" : "clock", 18, sg.Kind == "favorites" ? Theme.Star : Theme.SubText);
                int isz = icon != null ? icon.Width : 0;
                if (icon != null) g.DrawImage(icon, x, row.Y + (row.Height - isz) / 2, isz, isz);
                x += isz + 8;
                Font f = n.Level == 0 ? Theme.FontBold : Theme.Font;
                string text = n.Text + (n.Tag is FavGroup || sg != null && n.Nodes.Count > 0 ? "  (" + CountOf(n) + ")" : "");
                TextRenderer.DrawText(g, text, f, new Rectangle(x, row.Y, Math.Max(0, row.Right - x - 6), row.Height), fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }
            x += 4;
            int rot;
            bool mirror;
            SymbolDef d = App.Lib.FindSymbol(Placing.Split(id, out rot, out mirror));
            Image thumb = SymbolThumb.Icon(d, 18, selected ? Theme.AccentText : Theme.IconNeutral, rot, mirror);
            if (thumb != null) g.DrawImage(thumb, x, row.Y + (row.Height - 18) / 2, 18, 18);
            x += 18 + 8;
            TextRenderer.DrawText(g, n.Text, Theme.Font, new Rectangle(x, row.Y, Math.Max(0, row.Right - x - 6), row.Height), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // both comparisons: with Turkish Windows "i" and "I" are different letters, but ids and part numbers are plain ASCII
        private static bool Contains(string text, string q)
        {
            return !string.IsNullOrEmpty(text) && (text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void PlaceNode(TreeNode n)
        {
            if (n != null && n.Tag is string && Place != null) Place((string)n.Tag);
        }

        /// <summary>Shows where the selected symbol is used: this project first, then the earlier ones.</summary>
        public void FindUses()
        {
            if (SelectedId() == "") { Ui.Info(this, L.T("Select a component first.")); return; }
            ShowUses(SelectedKey());
        }

        /// <summary>A component was picked on the sheet: its row - in the direction it stands in - is the marked one. A folded group stays folded, unless its uses are shown.</summary>
        public void Mark(SymbolEntity s)
        {
            if (s == null || !Visible) return;
            string key = Usage.RowOf(s.Symbol, s.Rot, s.Mirror);
            if (key == SelectedKey()) return;
            TreeNode n = Find(Tree.Nodes, key);
            if (n == null || !usesPanel.Visible && n.Parent != null && !n.Parent.IsExpanded) return;
            Tree.SelectedNode = n;
        }

        private int search_;                    // counts the searches: an answer that comes late is for an older one

        /// <summary>key: the component in one of its directions (Placing.Key); only those places are listed.</summary>
        public void ShowUses(string key)
        {
            string id = Placing.IdOf(key);
            SymbolDef d = App.Lib.FindSymbol(id);
            Placing way = d == null ? null : d.Placings.FirstOrDefault(x => Placing.Key(d.Id, x.Rot, x.Mirror) == key);
            string row = way != null ? key : null;
            Project p = GetProject != null ? GetProject() : null;
            List<KeyUsage> list = p != null ? Usage.SymbolInProject(p, id, row) : new List<KeyUsage>();
            usesOf = key;
            uses.Grid.Rows.Clear();
            AddUses(list, true);
            string name = way != null ? way.Name.Get(L.Lang) : d != null && d.Name.Get(L.Lang) != "" ? d.Name.Get(L.Lang) : id;
            Action<int> title = others => usesTitle.Text = string.Format(L.T("{1} here, {2} in earlier projects  \u00b7  {0}"), name, list.Count, others < 0 ? "..." : others.ToString());
            title(-1);
            // the list of places takes the picture's room
            preview.Visible = false;
            usesPanel.Height = Math.Max(200, Height * 45 / 100);
            usesPanel.Visible = split.Visible = true;

            // the other projects are read beside the work
            int mine = ++search_;
            List<string> extra = ExtraFolders != null ? ExtraFolders().ToList() : new List<string>();
            string own = p != null ? p.Folder : null;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<KeyUsage> more;
                try { more = Usage.SymbolInOtherProjects(id, Usage.ProjectFolders(extra), own != null ? new[] { own } : new string[0], () => mine != search_, row); }
                catch (Exception) { more = new List<KeyUsage>(); }
                if (mine != search_ || IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (mine != search_) return;
                        AddUses(more.OrderBy(u => u.ProjectName, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.PageId, StringComparer.OrdinalIgnoreCase).ToList(), false);
                        title(more.Count);
                    });
                }
                catch (InvalidOperationException) { }                   // the window was closed meanwhile
            });
        }

        private void AddUses(List<KeyUsage> list, bool here)
        {
            foreach (KeyUsage u in list)
            {
                DataGridViewRow r = uses.Grid.Rows[uses.Grid.Rows.Add(here ? L.T("this project") : u.ProjectName, Xref.Short(u.PageId), u.Text)];
                r.Tag = u;
                if (!here) r.DefaultCellStyle.ForeColor = Theme.SubText;
            }
            uses.ApplyFilter();
            uses.Grid.CurrentCell = null;
        }

        private void OpenUse(int rowIndex)
        {
            if (rowIndex < 0 || GoTo == null) return;
            KeyUsage u = uses.Grid.Rows[rowIndex].Tag as KeyUsage;
            if (u == null) return;
            Project p = GetProject != null ? GetProject() : null;
            if (p != null && string.Equals(p.Folder, u.ProjectFolder, StringComparison.OrdinalIgnoreCase) || LookAt == null) GoTo(u.ProjectFolder, u.PageId, u.EntityId);
            else LookAt(u, Placing.IdOf(usesOf));
        }
    }
}
