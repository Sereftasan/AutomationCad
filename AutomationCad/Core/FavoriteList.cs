using System;
using System.Collections.Generic;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// The favorite components and their groups (Components panel). Kept in the settings as one list (favoriteSymbols): the ones without a
    /// group first, then for each group a line "#name" and its components. A version of the program from before the groups reads the same
    /// list and only passes over the "#" lines.
    /// </summary>
    public sealed class FavoriteList
    {
        private const string Setting = "favoriteSymbols";

        public sealed class Group
        {
            /// <summary>"": the ones without a group.</summary>
            public string Name = "";
            /// <summary>The components, each with the direction it is placed in (Placing.Key).</summary>
            public readonly List<string> Items = new List<string>();
        }

        /// <summary>The first one is always the one without a name.</summary>
        public readonly List<Group> Groups = new List<Group> { new Group() };
        public Group Loose { get { return Groups[0]; } }
        public IEnumerable<Group> Named { get { return Groups.Skip(1); } }
        public int Count { get { return Groups.Sum(g => g.Items.Count); } }

        public static FavoriteList Load() { return Read(App.GetList(Setting)); }

        public static FavoriteList Read(IEnumerable<string> lines)
        {
            FavoriteList f = new FavoriteList();
            Group g = f.Loose;
            HashSet<string> seen = new HashSet<string>();
            foreach (string line in lines)
            {
                if (string.IsNullOrEmpty(line)) continue;
                if (line[0] == '#') g = f.Add(line.Substring(1));
                else if (seen.Add(line)) g.Items.Add(line);
            }
            return f;
        }

        public List<string> Lines()
        {
            List<string> r = new List<string>(Loose.Items);
            foreach (Group g in Named) { r.Add("#" + g.Name); r.AddRange(g.Items); }
            return r;
        }

        public void Save() { App.SetList(Setting, Lines()); App.SaveSettings(); }

        /// <summary>The group a component is in; null: it is no favorite.</summary>
        public Group Of(string key) { return Groups.FirstOrDefault(g => g.Items.Contains(key)); }

        public Group Find(string name)
        {
            string n = (name ?? "").Trim();
            return n == "" ? Loose : Named.FirstOrDefault(g => string.Equals(g.Name, n, StringComparison.CurrentCultureIgnoreCase));
        }

        /// <summary>A new group (or the one of that name).</summary>
        public Group Add(string name)
        {
            Group g = Find(name);
            if (g == null) Groups.Add(g = new Group { Name = name.Trim() });
            return g;
        }

        /// <summary>Puts a component into a group: added, or moved from where it is. <paramref name="before"/>: the one it goes in front of (null: the end).</summary>
        public void Put(string key, Group to, string before = null)
        {
            if (string.IsNullOrEmpty(key) || to == null || key == before) return;
            Remove(key);
            int at = before == null ? -1 : to.Items.IndexOf(before);
            if (at < 0) to.Items.Add(key); else to.Items.Insert(at, key);
        }

        public void Remove(string key) { foreach (Group g in Groups) g.Items.Remove(key); }

        /// <summary>The group goes, its components stay favorites without a group.</summary>
        public void Delete(Group g)
        {
            if (g == null || g == Loose || !Groups.Remove(g)) return;
            Loose.Items.AddRange(g.Items);
        }

        /// <summary>False: there is a group of that name already, or it is empty.</summary>
        public bool Rename(Group g, string name)
        {
            string n = (name ?? "").Trim();
            Group same = Find(n);
            if (g == null || g == Loose || n == "" || same != null && same != g) return false;
            g.Name = n;
            return true;
        }

        /// <summary>A group in front of another one (null: the last).</summary>
        public void Put(Group g, Group before)
        {
            if (g == null || g == Loose || g == before || before == Loose) return;
            Groups.Remove(g);
            int at = before == null ? -1 : Groups.IndexOf(before);
            if (at < 1) Groups.Add(g); else Groups.Insert(at, g);
        }

        /// <summary>One place up (-1) or down (1) among its own.</summary>
        public bool Move(Group g, int by) { return g != Loose && Shift(Groups, g, by, 1); }
        public bool Move(string key, int by) { Group g = Of(key); return g != null && Shift(g.Items, key, by, 0); }

        private static bool Shift<T>(List<T> list, T what, int by, int first)
        {
            int i = list.IndexOf(what), to = i + by;
            if (i < first || to < first || to >= list.Count) return false;
            list.RemoveAt(i);
            list.Insert(to, what);
            return true;
        }
    }
}
