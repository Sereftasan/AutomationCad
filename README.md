# AutomationCad

CAD program for machine automation drawings (electrical and pneumatic). All project data is stored as
simple JSON text files, so an AI assistant can create and change drawings.

- Open `AutomationCad.sln` in Visual Studio 2019 (or newer) and press F5. Target: .NET Framework 4.8, WinForms, no NuGet packages.
- Everything of the program stays in its own folder (`C:\Kaban Files\_Projects\_AutomationCad` on the office PC, this
  repository): the symbol library is `Library` (in GitHub, so both PCs draw with the same symbols), this PC's settings,
  error log and the sample project are in `_data` (not in GitHub). The drawings are kept elsewhere - `C:\Kaban Files\Şemalar`,
  where the Open and New Project dialogs start (Settings > Projects Folder...).
- An older installation kept its settings and library in `Documents\AutomationCad`: the first start in the program folder
  takes the settings and any symbol or macro the `Library` does not have from there. Then the Documents folder can be deleted
  (its drawings first moved where they belong).
- Look: the Automation Suite's (its colours, top row, list of pages, cards - `Forms\SuiteLook.cs` and `Theme.cs` are taken from it: change them in both), light or dark (the moon in the top row). Kept in `settings.json` (`theme`) with the panel layout.
- Components of the real parts (PLC cards, drives, inverters, relays, sensors of the FA2020 drawing) are in `Library/symbols` under `Kaban/...`; one component holds its terminals and its texts (`fields`).
- Command line: `AutomationCad.exe "<project folder>" --page 012 --select e5` (page and part may be left out). An AutomationCad
  that is open already shows it in its window. The Automation Suite opens drawings this way.
- File format: `AutomationCad\Data\Docs\FileFormat.md` (the same text is put into every AI prompt).

## Working on two PCs

This folder is the GitHub repository `Sereftasan/AutomationCad`, kept beside the Automation Suite's
(`C:\Kaban Files\_Projects\_AutomationCad` and `_AutomationSuit`; on the second PC both under
`D:\Projects\Visual Studio 2019`). The suite finds AutomationCad and its library next to itself.

1. First time on a PC: Visual Studio > **Git > Clone Repository**, address `https://github.com/Sereftasan/AutomationCad`,
   path `...\_AutomationCad`, then open `AutomationCad.sln` and build.
2. Before you start working: **Git > Pull**, so you have the latest changes from the other PC and from Claude.
3. A symbol or macro you made goes to the other PC after **Git > Commit All** and **Git > Push** (or ask Claude to take it in).

## Source layout

| Folder | Content |
|---|---|
| `Core` | JSON reader/writer, entities, project/page/library model, options and verification with corrections (`Options.cs`), wire stretching and symbol building (`Editing.cs`), trim / cut / potentials / wire numbers (`WireTools.cs`), versions and comparison (`History.cs`), key and option usage (`Usage.cs`), settings, UI language |
| `Drawing` | `Renderer` (draws sheets, entities, symbols), `CadCanvas` (zoom/pan/scroll, selection, drawing tools, undo), `SlimScrollBar` |
| `Forms` | Main window, dialogs, AI windows, options panel, verification window, Create Symbol dialog, translation manager, wire numbers, version history and compare, duplicate page; `SmartGrid` (the standard filter table); `Theme` (light and dark colour sets, menu/toolbar renderer), `Icons` (line icons in the theme colours, a few with a colour of their own), `Chrome` (cards, page tabs, command search, rich tooltips, zoom slider, properties header), `Docking` (side panel groups as cards). Built in code, no designer files |
| `Ai` | `PromptBuilder` (creates the prompt) and `AiResponse` (reads the answer back and writes the files) |
| `Data` | Icons (`Icons`, see `LICENSE-icons.txt`); shipped defaults: starter symbol library, component database, translations, sample project, Turkish UI texts |

## AI workflow

1. **AI > New AI Request**: describe the request, add documents and sample projects, press *Create prompt*, copy it into an AI chat.
2. The AI answers with `=== FILE: ... ===` blocks.
3. **AI > Import AI Response**: paste the answer, press *Check*, then *Write files*. Existing files are backed up to `_backup`.

## Options (machine variants)

One project holds all variants. Options are listed in `project.json`; every part and every page can carry an `opt`
expression (`COOLING`, `!1PH`, `COOLING&!1PH`). See the "Options" chapter of `FileFormat.md`.

- Options panel: tick = shown and printed; double-click (or the pencil) = edit the option. While an option is edited,
  everything drawn belongs to it and Delete only switches common parts off for that option.
- Options with the same group exclude each other. Pages can belong to an option as a whole (Page Properties).
- **Options > Verify Project** (F8) checks duplicate terminal numbers, devices with two components and connections that
  get lost, in every allowed option combination.
- **Options > Export Shown Combination as Project** writes one combination as a plain project without options.

## Own symbols

Select the parts on a page (lines, wires, boxes, texts, even other symbols) and use **Create Symbol from Selection**.
The dialog proposes connection points (where outside wires end, free wire ends, unused pins); click on the preview
to add or remove points. The symbol is saved in the library and can replace the selected parts at once.
To change a symbol: select it, **Explode Symbol**, edit the lines, select them and use Create Symbol again (same id).

## Tools

- **Verify Project (F8)**: every problem comes with suggested corrections as buttons; "Apply all safe fixes" applies the
  harmless ones. Corrections on pages can be undone with Ctrl+Z.
- **Trim (T)**: click a part of a wire or line to cut it away up to the next crossing; the part is shown in red first.
  A symbol placed or dropped on a wire cuts the wire at its pins (Tools menu: "Cut Wires under Placed Symbols").
  When a numbered wire is split, the program asks the numbers of the pieces.
- **Wire Numbers**: lists the potentials without a number, proposes numbers (continuing the project or page.counter),
  and can mark short wires as "no number needed" (`"nonum": true`).
- **Translations** (a panel under the drawing; drag its tab to a side if you prefer): shared keys (library, all projects)
  and project keys (`translations.json` in the project, they win). Drag a key onto the page, or select it and use
  "Place on the page", to put its text on the drawing. Click a use to open its page with the text selected.
  Filter every column, find uses in other projects, add languages, spot keys with the same text. Changes are kept until
  Save (or Discard). Right-click a text on a page to open its key.
- **Symbols panel**: search box, drag a symbol onto the page (or double-click it), and "Find uses" to list where the
  symbol is placed in this project or in all projects; click a use to open the page.
- **Tool windows** (Verification, Wire Numbers) open as separate windows over the drawing and the drawing stays usable.
  The buttons at their top right dock them to the left, under the drawing or to the right; a docked window has a close
  button on its tab and opens as a separate window again next time.
- **Pages**: Copy Page / Paste Page make a copy with the next page number, also from one project into another (the
  options and project texts the page uses come along). "Duplicate Page for an Option" (shown when the project has
  options) makes a variant with the same number and a letter (005B).
- **Wires**: dragging a wire moves only the segment under the mouse; its ends stay on their pins and wires ending on the
  segment follow. Dragging a corner keeps the wire horizontal / vertical (Ctrl: free). Wires that are drawn end to
  end (no pin, no branch, same option, no different numbers) are stored as one wire.
- **Version History**: every save stores a version in `_history` (zip). Compare any two versions or a version with the
  drawing (changes in colour), restore a version or one page, or open a version as a separate project.
  AI imports store a version before and after, so the changes of the AI can be compared.
- **Several projects** can be open at the same time in the Projects panel; the active one is highlighted. Under each
  project there is its Options line (the options belong to that project) and then its pages.
- **Cross-references**: symbols with the same tag show each other's place (page.column) automatically; right-click
  jumps there; the numbers on the page are links, with Back / Forward. Tags find a free place beside their symbol
  (`Drawing/Labels.cs`). Parameter tables are one part (`params`, `Core/Entities.cs`). Reference arrows (`ref_out` / `ref_in`, same tag) continue a potential on another page.
- **Tools > Generate Lists** writes contents, parts, device, terminal and wire lists as normal pages
  (`"generated"` in the page file); **Update Lists (F9)** makes them again (`Core/Reports.cs`).
- **Library > Import Components** adds parts from JSON or CSV. `Import/Caddy-components.json` holds the 230 parts
  taken from the Caddy++ projects.
- **Help > Manual (F1)** shows `Data/Docs/Manual.md` (Turkish: `Manual.tr.md`): the program by hand, complete projects
  with AI, and getting help. **Help > Ask an AI how to do it** makes a prompt with the manual and a summary of the open
  project, so any AI chat can guide the user step by step.
- Files are saved through a temporary file (`App.WriteText`), so a crash while saving cannot leave a half-written file.
  An unexpected error is shown and written to `_data\error.log`; the program keeps running.
- All tables have a quiet filter box under every column caption; it turns blue when it filters
  (text = contains, `=text` exactly, `!text` not, `=` empty, Esc clears).
