using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AutomationCad.Core;

namespace AutomationCad.Ai
{
    public enum SymbolDetail { None, Summary, Full }

    public class PromptOptions
    {
        public string Request = "";
        public bool NewProject;                         // true: create a new project, false: change the open project
        public bool IncludeFormat = true;
        public SymbolDetail Symbols = SymbolDetail.Summary;
        public bool IncludeComponents = true;
        public bool IncludeTranslations = true;
        public bool IncludeCurrentProject = true;
        public List<string> SampleFolders = new List<string>();
        public List<string> Attachments = new List<string>();
        public List<string> Pages = new List<string>();     // the pages sent whole (empty: all); the others as one line each
        public MachineLink Machine;                     // the machine's inputs and outputs from the PLC program and the HMI (null: none)
    }

    /// <summary>Builds the complete prompt text the user gives to an AI assistant.</summary>
    public static class PromptBuilder
    {
        private static readonly string[] TextExtensions =
            { ".txt", ".md", ".csv", ".json", ".xml", ".ini", ".tsv", ".log", ".st", ".il", ".gx3", ".html", ".htm", ".yaml", ".yml" };

        public const int MaxAttachmentChars = 200000;

        public static bool IsTextFile(string path)
        {
            return TextExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        }

        public static string Build(PromptOptions opt, Project current, Library lib)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# AutomationCad AI request");
            sb.AppendLine();
            sb.AppendLine("You are helping a machine-automation engineer with the electrical and pneumatic drawings of a machine.");
            sb.AppendLine("The drawings are made with the CAD program \"AutomationCad\", which stores a project as plain JSON text files.");
            sb.AppendLine("You do not draw anything yourself: you write the JSON files, and the program displays them.");
            sb.AppendLine();
            sb.AppendLine(opt.NewProject
                ? "**Task type: create a NEW project** (project.json plus all of its pages)."
                : "**Task type: CHANGE the existing project** shown in the section \"Current project\".");
            sb.AppendLine();

            sb.AppendLine("## How you must answer");
            sb.AppendLine();
            sb.AppendLine("1. First write a short summary (at most 10 lines) of what you create or change, and list every assumption you made.");
            sb.AppendLine("2. Then output every file that is new or changed, each one COMPLETE, in exactly this form:");
            sb.AppendLine();
            sb.AppendLine("```");
            sb.AppendLine("=== FILE: pages/003.json ===");
            sb.AppendLine("{ ...the complete content of the file... }");
            sb.AppendLine("=== END FILE ===");
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("Rules:");
            sb.AppendLine("- File paths are relative to the project folder: `project.json`, `pages/<pageNo>.json`.");
            sb.AppendLine("- Library files use the prefix `library/`: `library/symbols/<symbolId>.json`, `library/components.json`, `library/translations.json`.");
            sb.AppendLine("- Output only files that are new or changed. Never abbreviate a file with \"...\" or \"unchanged\"; the program replaces the whole file.");
            sb.AppendLine("- When you add, remove or reorder pages, also output `project.json` with the updated \"pages\" list.");
            sb.AppendLine("- When you change `library/components.json`, `library/translations.json` or the project's `translations.json`, output the whole file including all existing entries.");
            sb.AppendLine("- Before you add a translation key, look for an existing key with the same meaning in the shared and project translations and use it. New keys that only this project needs go into the project's `translations.json`; keys that other projects will need too go into `library/translations.json`.");
            sb.AppendLine("- Use only symbol ids that exist in the library below. If a symbol is missing, create it and output its `library/symbols/<id>.json` file too.");
            sb.AppendLine("- Prefer components from the component database. Add new components to the database only when nothing suitable exists.");
            sb.AppendLine("- Every wire end must lie exactly on a pin position or on another wire. Pin position = symbol x,y + pin offset (after mirror and rotation).");
            sb.AppendLine("- Use coordinates that are multiples of 2.5 mm and keep everything inside the drawing area described in the file format.");
            sb.AppendLine("- Give every text in all project languages where the format allows it (page titles, translations).");
            sb.AppendLine("- Machine options: one project contains all variants. Never copy a project or a page just to make a variant; use the \"opt\" field as described under \"Options\". Keep the existing \"opt\" values of parts you do not change. New options must be added to the \"options\" list of project.json.");
            sb.AppendLine("- Every option combination must be a complete drawing: no open wire ends, no duplicate terminal numbers, no device with two different components.");
            sb.AppendLine("- Every part is ONE symbol of the library (a drive, a motor, a PLC card, a relay, a sensor): never draw a device from lines and loose texts. Its own texts (a terminal's function, a model) go into the symbol's \"fields\".");
            sb.AppendLine("- A wire is one entity with corners from pin to pin; its number is its \"label\". A line that goes on to another page ends in an arrow symbol with the potential's name as its tag; the program writes the page and column itself.");
            sb.AppendLine("- Page numbers stay as they are (the machine's HMI points to page and column): a new page between two others gets a letter (012A).");
            sb.AppendLine("- Follow the layout habits, tag naming and page structure of the sample projects as closely as you can.");
            sb.AppendLine("- The files must be strict, valid JSON (no comments, no trailing commas).");
            sb.AppendLine("- If something essential is unclear, make a reasonable engineering assumption and state it in the summary instead of asking.");
            sb.AppendLine();

            if (opt.IncludeFormat)
            {
                sb.AppendLine("## File format");
                sb.AppendLine();
                sb.AppendLine(File.Exists(App.FormatDocFile)
                    ? File.ReadAllText(App.FormatDocFile, Encoding.UTF8).Trim()
                    : "(File format description not found: " + App.FormatDocFile + ")");
                sb.AppendLine();
            }

            if (opt.Symbols != SymbolDetail.None)
            {
                sb.AppendLine("## Library: symbols");
                sb.AppendLine();
                List<SymbolDef> libSymbols = lib.Symbols.Values.Where(d => d.ProjectFolder == "").OrderBy(d => d.Category).ThenBy(d => d.Id).ToList();
                AppendSymbols(sb, libSymbols, opt.Symbols, "library/symbols/");
                if (lib.Macros.Count > 0)
                {
                    sb.AppendLine("## Library: circuit macros");
                    sb.AppendLine();
                    sb.AppendLine("Circuits the user saved for reuse (library/macros). To draw one of them, copy its entities from the file into the page, move them to the place, and give the symbols new tags. One line per macro: id | name | category | symbols.");
                    sb.AppendLine();
                    foreach (MacroDef m in lib.Macros.Values.OrderBy(x => x.Category).ThenBy(x => x.Id))
                        sb.AppendLine("- " + m.Id + " | " + m.Name.Get("en") + " | " + m.Category + " | " +
                                      string.Join(" ", m.Entities.OfType<SymbolEntity>().Select(x => x.Symbol + (x.Tag != "" ? "(" + x.Tag + ")" : ""))));
                    sb.AppendLine();
                    if (opt.Symbols != SymbolDetail.Summary)
                        foreach (MacroDef m in lib.Macros.Values.OrderBy(x => x.Category).ThenBy(x => x.Id))
                            if (m.FilePath != "") AppendFile(sb, "library/macros/" + Path.GetFileName(m.FilePath), m.FilePath);
                }
                // symbols that only the current project uses (its symbols folder, e.g. symbols converted from Caddy++)
                if (current != null)
                {
                    List<SymbolDef> own = lib.Symbols.Values.Where(d => d.ProjectFolder != "" &&
                        string.Equals(d.ProjectFolder.TrimEnd('\\', '/'), current.SymbolsFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                        .OrderBy(d => d.Category).ThenBy(d => d.Id).ToList();
                    if (own.Count > 0)
                    {
                        sb.AppendLine("## Project symbols");
                        sb.AppendLine();
                        sb.AppendLine("Symbols kept in the symbols folder of the current project. Use them like library symbols; they exist only in this project.");
                        sb.AppendLine();
                        AppendSymbols(sb, own, opt.Symbols, "symbols/");
                    }
                }
            }

            if (opt.IncludeComponents) { sb.AppendLine("## Library: component database"); sb.AppendLine(); AppendFile(sb, "library/components.json", lib.ComponentsFile); }
            if (opt.IncludeTranslations) { sb.AppendLine("## Library: translations"); sb.AppendLine(); AppendFile(sb, "library/translations.json", lib.TranslationsFile); }

            int n = 0;
            foreach (string folder in opt.SampleFolders)
            {
                if (!File.Exists(Path.Combine(folder, "project.json"))) continue;
                n++;
                sb.AppendLine("## Sample project " + n + ": " + Path.GetFileName(folder.TrimEnd('\\', '/')));
                sb.AppendLine();
                sb.AppendLine("An earlier project of this user. It shows the user's preferences (page structure, layout, tags, components, wording). Do not output these files.");
                sb.AppendLine();
                AppendProject(sb, folder);
            }

            if (!opt.NewProject && opt.IncludeCurrentProject && current != null)
            {
                sb.AppendLine("## Current project");
                sb.AppendLine();
                sb.AppendLine("This is the project you have to change.");
                sb.AppendLine();
                AppendProject(sb, current.Folder, opt.Pages);
                if (opt.Pages.Count > 0)
                {
                    sb.AppendLine("The other pages of the project (ask for one when you need it whole):");
                    sb.AppendLine();
                    foreach (Page pg in current.Pages.Where(p => !opt.Pages.Contains(p.Id) && p.Generated == ""))
                        sb.AppendLine("- " + pg.Id + " " + pg.Title.Get("en") + ": " + string.Join(" ", pg.Entities.OfType<SymbolEntity>().Where(s => !string.IsNullOrEmpty(s.Tag) && s.Tag.IndexOf(':') < 0 && !Xref.IsReference(s)).Select(s => s.Tag).Distinct().Take(60)));
                    sb.AppendLine();
                }
            }

            if (opt.Machine != null)
            {
                sb.AppendLine("## The machine's inputs and outputs (PLC program and HMI, read by the Automation Suite " + opt.Machine.Synced + ")");
                sb.AppendLine();
                sb.AppendLine("The PLC program owns the address and the label; the drawing must show every labelled input and output.");
                sb.AppendLine();
                sb.AppendLine("```csv");
                sb.AppendLine("Plc;Address;PLC label;PLC comment;Device;HMI text;Drawn at;Drawn device");
                Dictionary<string, IoLine> drawn = new Dictionary<string, IoLine>();
                if (!opt.NewProject && current != null) foreach (IoLine l in IoMap.Build(current, opt.Machine)) drawn[l.Key] = l;
                foreach (MachineSignal s in opt.Machine.Signals)
                {
                    IoLine l;
                    drawn.TryGetValue(s.Key, out l);
                    sb.AppendLine(string.Join(";", new[] { s.Plc.ToString(), s.Address, s.Label, s.Comment, s.Device, s.Text("en"), l == null ? "" : l.Page.Id + (l.Free ? " (free)" : ""), l == null || l.Device == null ? "" : l.Device.Tag }.Select(x => x.Replace(";", ",").Replace("\n", " "))));
                }
                sb.AppendLine("```");
                sb.AppendLine();
            }

            if (opt.Attachments.Count > 0)
            {
                sb.AppendLine("## Attached documents");
                sb.AppendLine();
                foreach (string file in opt.Attachments)
                {
                    string name = Path.GetFileName(file);
                    if (!File.Exists(file)) { sb.AppendLine("- " + name + " (file not found)"); sb.AppendLine(); continue; }
                    if (!IsTextFile(file))
                    {
                        sb.AppendLine("- **" + name + "**: not a text file, so it is not included here. The user attaches it to this chat as a separate file.");
                        sb.AppendLine();
                        continue;
                    }
                    string text = File.ReadAllText(file, Encoding.UTF8);
                    bool cut = text.Length > MaxAttachmentChars;
                    if (cut) text = text.Substring(0, MaxAttachmentChars);
                    sb.AppendLine("### " + name + (cut ? " (shortened)" : ""));
                    sb.AppendLine();
                    sb.AppendLine("````");
                    sb.AppendLine(text.TrimEnd());
                    sb.AppendLine("````");
                    sb.AppendLine();
                }
            }

            sb.AppendLine("## The user's request");
            sb.AppendLine();
            sb.AppendLine(opt.Request.Trim() == "" ? "(no request text entered)" : opt.Request.Trim());
            sb.AppendLine();
            return sb.ToString();
        }

        private static void AppendProject(StringBuilder sb, string folder, List<string> only = null)
        {
            AppendFile(sb, "project.json", Path.Combine(folder, "project.json"));
            if (File.Exists(Path.Combine(folder, "translations.json"))) AppendFile(sb, "translations.json", Path.Combine(folder, "translations.json"));
            string pages = Path.Combine(folder, "pages");
            if (!Directory.Exists(pages)) return;
            foreach (string file in Directory.GetFiles(pages, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Where(f => only == null || only.Count == 0 || only.Contains(Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)))
                AppendFile(sb, "pages/" + Path.GetFileName(file), file);
        }

        private static void AppendSymbols(StringBuilder sb, List<SymbolDef> symbols, SymbolDetail detail, string folder)
        {
            if (detail == SymbolDetail.Summary)
            {
                sb.AppendLine("One line per symbol: id | name | category | tag prefix | pins as name(x,y) relative to the symbol origin | bounding box.");
                sb.AppendLine();
                foreach (SymbolDef d in symbols)
                {
                    RectangleF b = d.LocalBounds;
                    string pins = string.Join(" ", d.Pins.Select(p => (p.Name == "" ? "-" : p.Name) + "(" + Json.Num(p.X) + "," + Json.Num(p.Y) + ")"));
                    sb.AppendLine("- " + d.Id + " | " + d.Name.Get("en") + " | " + d.Category + " | " + (d.TagPrefix == "" ? "-" : d.TagPrefix) +
                                  " | pins: " + (pins == "" ? "none" : pins) +
                                  " | box x " + Json.Num(b.Left) + ".." + Json.Num(b.Right) + ", y " + Json.Num(b.Top) + ".." + Json.Num(b.Bottom));
                }
                sb.AppendLine();
            }
            else
            {
                foreach (SymbolDef d in symbols)
                    AppendFile(sb, folder + Path.GetFileName(d.FilePath), d.FilePath);
            }
        }

        private static void AppendFile(StringBuilder sb, string shownPath, string file)
        {
            sb.AppendLine("`" + shownPath + "`");
            sb.AppendLine("```json");
            sb.AppendLine(File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8).Trim() : "{}");
            sb.AppendLine("```");
            sb.AppendLine();
        }
    }

    // =====================================================================
    //  Reading the AI answer back
    // =====================================================================
    /// <summary>
    /// Prompt for an AI chat that makes the AI a guide for the user of the program: it gets the manual and a short
    /// summary of the open project, and answers "how do I ..." questions step by step.
    /// </summary>
    public static class HelpPrompt
    {
        public static string Build(string manual, Project current, string question, string language, bool includeProject)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# AutomationCad user guide chat");
            sb.AppendLine();
            sb.AppendLine("You are a friendly guide for a user of the CAD program \"AutomationCad\" (electrical and pneumatic diagrams of machines).");
            sb.AppendLine("The complete manual of the program is below. Use only what the manual says about menus, buttons and keys; if the manual does not cover something, say so instead of guessing.");
            sb.AppendLine();
            sb.AppendLine("How to answer:");
            sb.AppendLine("- Answer in this language: " + language + " (use the menu names of the manual as they are written there).");
            sb.AppendLine("- Give short numbered steps and name the exact menu path or button for each step, for example **Tools > Wire Numbers...**.");
            sb.AppendLine("- Ask one short question first when it is not clear what the user wants to reach.");
            sb.AppendLine("- When the job is large (a new project, many pages, a big change), recommend letting an AI write the files with **AI > New AI Request...** and explain those steps (chapter 10 of the manual). You cannot change the project from this chat: this chat is only for guidance.");
            sb.AppendLine("- After the answer, offer the next sensible step in one line.");
            sb.AppendLine();
            if (includeProject && current != null)
            {
                sb.AppendLine("## The project that is open now");
                sb.AppendLine();
                sb.AppendLine("- Name: " + current.Name);
                sb.AppendLine("- Languages: " + string.Join(", ", current.Languages));
                sb.AppendLine("- Pages (" + current.Pages.Count + "):");
                foreach (Page pg in current.Pages.Take(80))
                {
                    int symbols = pg.Entities.OfType<SymbolEntity>().Count(), wires = pg.Entities.OfType<WireEntity>().Count();
                    sb.AppendLine("  - " + pg.Id + " \"" + pg.Title.Get(current.Languages.FirstOrDefault() ?? "en") + "\" (" + pg.Type + ", " + symbols + " symbols, " + wires + " wires" +
                                  (pg.Opt != "" ? ", only with option " + pg.Opt : "") + ")");
                }
                if (current.Pages.Count > 80) sb.AppendLine("  - ...");
                sb.AppendLine(current.Options.Count == 0
                    ? "- Options: none"
                    : "- Options: " + string.Join(", ", current.Options.Select(o => o.Id + (o.Group != "" ? " (group " + o.Group + ")" : ""))));
                sb.AppendLine();
            }
            else if (includeProject)
            {
                sb.AppendLine("## The project that is open now");
                sb.AppendLine();
                sb.AppendLine("No project is open.");
                sb.AppendLine();
            }
            sb.AppendLine("## Manual");
            sb.AppendLine();
            sb.AppendLine((manual ?? "").Trim());
            sb.AppendLine();
            sb.AppendLine("## The user's question");
            sb.AppendLine();
            sb.AppendLine(string.IsNullOrWhiteSpace(question)
                ? "(No question yet.) Greet the user in one line, say in two or three lines what the program can do, and ask what they want to do first."
                : question.Trim());
            return sb.ToString();
        }
    }

    public class ResponseFile
    {
        public string Path = "";          // as written by the AI, e.g. pages/003.json
        public string Content = "";
        public string Target = "";        // full path on disk ("" when the path is not allowed)
        public string Status = "";        // New / Replace / Error
        public string Error = "";
        public bool Ok { get { return Error == ""; } }
    }

    public static class AiResponse
    {
        private static readonly Regex StartRx = new Regex(@"^\s*=+\s*FILE\s*:\s*(.+?)\s*=+\s*$", RegexOptions.IgnoreCase);
        private static readonly Regex EndRx = new Regex(@"^\s*=+\s*END\s+FILE\s*=+\s*$", RegexOptions.IgnoreCase);

        public static List<ResponseFile> Parse(string response, string projectFolder, string libraryFolder)
        {
            List<ResponseFile> files = new List<ResponseFile>();
            ResponseFile cur = null;
            StringBuilder content = null;
            foreach (string rawLine in response.Replace("\r", "").Split('\n'))
            {
                if (cur == null)
                {
                    Match m = StartRx.Match(rawLine);
                    if (m.Success && !EndRx.IsMatch(rawLine))
                    {
                        cur = new ResponseFile { Path = m.Groups[1].Value.Trim().Trim('`', '"', '\'').Replace('\\', '/') };
                        content = new StringBuilder();
                    }
                    continue;
                }
                if (EndRx.IsMatch(rawLine) || StartRx.IsMatch(rawLine))
                {
                    cur.Content = content.ToString();
                    files.Add(cur);
                    cur = null;
                    Match m = StartRx.Match(rawLine);
                    if (m.Success && !EndRx.IsMatch(rawLine))
                    {
                        cur = new ResponseFile { Path = m.Groups[1].Value.Trim().Trim('`', '"', '\'').Replace('\\', '/') };
                        content = new StringBuilder();
                    }
                    continue;
                }
                if (rawLine.TrimStart().StartsWith("```", StringComparison.Ordinal)) continue;   // code fences around the JSON
                content.Append(rawLine).Append("\r\n");
            }
            if (cur != null) { cur.Content = content.ToString(); files.Add(cur); }

            foreach (ResponseFile f in files) Check(f, projectFolder, libraryFolder);
            return files;
        }

        private static void Check(ResponseFile f, string projectFolder, string libraryFolder)
        {
            string p = f.Path;
            while (p.StartsWith("./", StringComparison.Ordinal)) p = p.Substring(2);
            f.Path = p;
            if (p == "" || p.Contains("..") || p.Contains(":") || p.StartsWith("/", StringComparison.Ordinal) ||
                p.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                f.Status = "Error"; f.Error = "Path is not allowed"; return;
            }
            if (!p.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                f.Status = "Error"; f.Error = "Only .json files can be imported"; return;
            }

            bool isLib = p.StartsWith("library/", StringComparison.OrdinalIgnoreCase);
            string rel = isLib ? p.Substring("library/".Length) : p;
            bool known = isLib
                ? rel.StartsWith("symbols/", StringComparison.OrdinalIgnoreCase) ||
                  rel.Equals("components.json", StringComparison.OrdinalIgnoreCase) ||
                  rel.Equals("translations.json", StringComparison.OrdinalIgnoreCase)
                : rel.Equals("project.json", StringComparison.OrdinalIgnoreCase) ||
                  rel.Equals("translations.json", StringComparison.OrdinalIgnoreCase) ||
                  (rel.StartsWith("pages/", StringComparison.OrdinalIgnoreCase) && rel.IndexOf('/', 6) < 0);
            if (!known) { f.Status = "Error"; f.Error = "Unknown file location"; return; }

            string root = isLib ? libraryFolder : projectFolder;
            if (string.IsNullOrEmpty(root)) { f.Status = "Error"; f.Error = "No target folder"; return; }
            f.Target = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));

            try
            {
                object v = Json.Parse(f.Content);
                if (!(v is JsonObject)) throw new JsonException("The file must contain a JSON object { ... }");
                f.Content = Json.Write(v);          // normalise the layout (one entity per line)
            }
            catch (Exception ex)
            {
                f.Status = "Error"; f.Error = "Invalid JSON: " + ex.Message; return;
            }
            f.Status = File.Exists(f.Target) ? "Replace" : "New";
        }

        /// <summary>Writes the valid files. Existing files are first copied to a _backup\&lt;time&gt; folder. Returns the number of files written.</summary>
        public static int Apply(List<ResponseFile> files, string projectFolder, string libraryFolder)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            int count = 0;
            foreach (ResponseFile f in files.Where(x => x.Ok))
            {
                bool isLib = f.Path.StartsWith("library/", StringComparison.OrdinalIgnoreCase);
                string root = isLib ? libraryFolder : projectFolder;
                string rel = isLib ? f.Path.Substring("library/".Length) : f.Path;
                if (File.Exists(f.Target))
                {
                    string backup = System.IO.Path.Combine(root, "_backup", stamp, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(backup));
                    File.Copy(f.Target, backup, true);
                }
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f.Target));
                App.WriteText(f.Target, f.Content);
                count++;
            }
            return count;
        }
    }
}
