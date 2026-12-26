using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    /// <summary>
    /// A PLC input or output changed from another program (the Automation Suite's Signals page) without a window:
    /// AutomationCad.exe --change "request.json". The request names the drawing, the terminal, what the other program believes
    /// stands there and what it is to be; "try" only lists what would change. The answer is written to the request's "answer" file.
    /// The changes are those of the Inputs / Outputs page, saved as a version of the project.
    /// With "check" the answer is what the Problems page finds in the drawing ("lang": its language); nothing is changed.
    /// </summary>
    public static class SignalChange
    {
        public static int Run(string requestFile)
        {
            JsonObject answer = new JsonObject();
            List<object> changes = new List<object>(), notes = new List<object>();
            string to = "";
            try
            {
                JsonObject q = Json.ParseObject(File.ReadAllText(requestFile, Encoding.UTF8));
                to = q.Str("answer");
                if (q.Bool("check")) answer["issues"] = Check(q); else Make(q, changes, notes);
                answer["ok"] = true;
            }
            catch (Exception ex) { answer["ok"] = false; answer["error"] = ex.Message; }
            answer["changes"] = changes;
            answer["notes"] = notes;
            if (to == "") return 1;
            File.WriteAllText(to, Json.Write(answer), new UTF8Encoding(false));
            return answer["ok"] is bool && (bool)answer["ok"] ? 0 : 1;
        }

        /// <summary>The errors and warnings of the Problems page, without those that wait for the next revision.</summary>
        private static List<object> Check(JsonObject q)
        {
            if (q.Str("lang") != "" && q.Str("lang") != L.Lang) L.Load(q.Str("lang"));
            Project p = Project.Load(q.Str("drawing"));
            App.Project = p;
            OptionView.Restore(p);                              // with the options it is shown with, like in the window
            List<object> r = new List<object>();
            foreach (Issue i in Verifier.Run(p, App.Lib).Where(x => !x.Waits(p)))
            {
                JsonObject o = new JsonObject();
                o["error"] = i.Error; o["page"] = i.PageId; o["part"] = i.EntityId; o["text"] = i.Message;
                r.Add(o);
            }
            return r;
        }

        private static string One(string s) { return (s ?? "").Replace("\r", "").Replace("\n", " ").Trim(); }

        private static void Make(JsonObject q, List<object> changes, List<object> notes)
        {
            Project p = Project.Load(q.Str("drawing"));
            App.Project = p;
            string address = q.Str("address");
            int plc = (int)q.Num("plc", 1);
            IoLine l = IoMap.Build(p, MachineLink.Of(p.Folder)).FirstOrDefault(x => x.Plc == plc && x.Address == address);
            if (l == null) throw new Exception(string.Format(L.T("The drawing has no terminal {0} of PLC {1}."), address, plc));
            Action<string, string, string, string> add = (where, what, old, now) =>
            {
                JsonObject o = new JsonObject();
                o["where"] = where; o["what"] = what; o["old"] = old; o["new"] = now;
                changes.Add(o);
            };
            string device = l.Device == null ? "" : l.Device.Tag;
            if (q.Has("device"))
            {
                string now = q.Str("device").Trim();
                if (device == "") throw new Exception(string.Format(L.T("Nothing is drawn at {0} yet: draw its device in AutomationCad first."), address));
                if (!string.Equals(device, q.Str("deviceWas"), StringComparison.OrdinalIgnoreCase)) throw new Exception(string.Format(L.T("The drawing has {0} there now, not {1}. Sync first."), device, q.Str("deviceWas")));
                if (now == "") throw new Exception(L.T("The device needs a tag."));
                List<Device> all = DeviceTools.Build(p);
                Device same = all.FirstOrDefault(d => string.Equals(d.Tag, now, StringComparison.OrdinalIgnoreCase) && !string.Equals(d.Tag, device, StringComparison.OrdinalIgnoreCase));
                if (same != null) throw new Exception(string.Format(L.T("{0} is another device already (page {1})."), now, same.Parts[0].Page.Id));
                Device mine = all.FirstOrDefault(d => string.Equals(d.Tag, device, StringComparison.OrdinalIgnoreCase));
                foreach (IGrouping<string, Xref.Place> g in (mine == null ? new List<Xref.Place>() : mine.Parts).GroupBy(x => x.Page.Id)) add(g.Key, "device", device, now + (g.Count() > 1 ? "  \u00d7" + g.Count() : ""));
                DeviceTools.Rename(p, device, now);
            }
            if (q.Has("wire"))
            {
                string now = q.Str("wire").Trim(), old = l.Wire;
                if (!string.Equals(old, q.Str("wireWas"), StringComparison.OrdinalIgnoreCase)) throw new Exception(string.Format(L.T("The drawing has wire {0} there now, not {1}. Sync first."), old, q.Str("wireWas")));
                if (l.Free) throw new Exception(string.Format(L.T("Nothing is drawn at {0} yet: draw its device in AutomationCad first."), address));
                List<string> also = now == "" ? new List<string>() : p.Pages.Where(g => g.LoadError == null && g.Generated == "" && g.Entities.OfType<WireEntity>().Any(w => !l.Wires.Contains(w) && string.Equals(w.Label, now, StringComparison.OrdinalIgnoreCase))).Select(g => g.Id).ToList();
                if (also.Count > 0) notes.Add(string.Format(L.T("Wire {0} is also on page {1}."), now, string.Join(", ", also.Take(6))));
                add(l.Page.Id, "wire", old, now);
                IoMap.SetWire(l, now);
            }
            JsonObject texts = q.Obj("texts");
            if (texts != null)
                foreach (string lang in texts.Keys)
                {
                    if (!p.Languages.Contains(lang)) { notes.Add(string.Format(L.T("The drawing has no texts in {0}."), lang.ToUpperInvariant())); continue; }
                    string old = One(l.Text(p, lang)), now = One(texts.Str(lang));
                    if (old == now) continue;
                    add(l.Page.Id, "text " + lang, old, now);
                    IoMap.SetText(p, l, lang, texts.Str(lang));
                }
            if (q["try"] is bool && (bool)q["try"] || changes.Count == 0) return;
            foreach (Page g in p.Pages) g.Modified = true;
            // only the pages that are different now are written
            foreach (Page g in p.Pages.Where(x => x.LoadError == null && x.FileId == x.Id))
            {
                string f = Path.Combine(p.PagesFolder, g.Id + ".json");
                if (File.Exists(f) && Same(g, f)) g.Modified = false;
            }
            p.Save();
            try { History.Save(p, string.Format(L.T("{0} changed in the Automation Suite"), address + (plc > 1 ? "@" + plc : "")), false); } catch (Exception) { }
        }

        /// <summary>The page reads the same as its file (written the same way by this program or not).</summary>
        private static bool Same(Page g, string file)
        {
            Page was = new Page { Id = g.Id, FileId = g.Id };
            was.LoadJson(Json.ParseObject(File.ReadAllText(file, Encoding.UTF8)), true);
            return Json.Write(was.ToJson()) == Json.Write(g.ToJson());
        }
    }
}
