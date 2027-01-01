# AutomationCad Manual

AutomationCad draws the electrical and pneumatic diagrams of machines. Everything is stored as simple text files (JSON), so an AI assistant can read them, create a whole project, or change one for you. You can draw by hand, let the AI draw, or mix both.

## 1. The screen

The window is laid out like the Automation Suite: one row at the top, the list of pages at the left, the page beside it.

- **Top row**: the menus, then the project's commands as icons (new, open, save, undo, redo, find, devices, wire numbers, translations, lists, check, AI, export, print, versions, manual), then the **command search** (`Ctrl+Q`: type a few letters of any menu command and press Enter), the **light / dark colours** (moon) and the **settings** (gear). Resting the mouse on an icon shows its name, its key and one line of help.
- **List of pages** (left): **Home**, **Drawing**, **Devices**, **Inputs / Outputs**, **Wire Numbers**, **Translations**, **Problems** (`Ctrl+1` to `Ctrl+7`) and **AI Request**. The number beside Problems and Translations is what is still open. `Ctrl+B` narrows the list to its icons.
- **Projects** (under the list): the open projects, each with its **Options** line and its sheets. Click a sheet to draw on it. The highlighted project is the active one: menus, options, translations and checks work on it.
- **Home**: the project at a glance - its figures (sheets, devices, problems, texts to translate, devices without a part number), what to do next as cards with buttons, the last versions and your other projects.
- **Drawing**: the tabs of the sheets you visited last (× removes a tab, **+** lists all sheets; paging through with `PageUp` / `PageDown` needs only one tab, a sheet you change or whose tab you click keeps its own), the **drawing tools** under them, and at their right end the shown **option combination** and the **drawing language**.
- **Components** (right): the library with a search box, in groups. A group you fold stays folded at the next start; right-click a group to fold or open all of them. What is needed in several directions stands there once for each, ready to drag: *Terminal, vertical*, *Terminal, horizontal*, *Terminal, bridge top right* ... The picked component is shown large under the list, with its part numbers and, as a link, how often the project has it: a click lists the places, this project first, then the earlier ones. A click on a place here opens its page; one in an earlier project is shown in a window beside your drawing, with the component and its wires marked: **Copy the marked parts** or **Copy the whole page**, then `Ctrl+V` in your drawing. Double-click it or drag it onto the sheet. **Edit...** changes it (1.4). **Favorites** stand at the top of the list, **Recent** at the bottom. The star over the list adds the selected component to the favorites, or straight into a **group** of yours (*Motor starters*, *PLC cards* ...); right-click **Favorites** for a new group. Drag a component into a group, drag a group to another place, `Alt+Up` / `Alt+Down` move one, `F2` renames a group, `Del` takes a component out. Deleting a group keeps its components, and the search finds a group by its name.
- **Properties** (right, below): the selected part with a small picture, its tag and its place, and its fields. With nothing selected it shows the page and the key to its properties. **Options** (tab beside Components): the machine variants of the active project.
- **Status bar** (bottom): the mouse position, the **Snap** and **Grid** switches, the number of selected parts, a hint for the current tool, the drawing language and the zoom.

The tables (Devices, Inputs / Outputs, Wire Numbers, Translations, Problems) open as whole pages with their keys beside the title; **Beside the drawing** at their top right puts the same table under the drawing, where it follows what you draw. While you draw, `F8`, `Ctrl+D` and the icons open them there directly. A double-click on a line shows the part on its sheet.

Every panel tab can be dragged to another side or under the drawing; the arrow at its edge folds it away. 

**More room, less zooming.** The arrow over the list at the left (`Ctrl+B`) narrows it to its icons. **Full screen** (`F11`, or the button at the right end of the drawing tools) gives the sheet the whole screen with only the drawing tools over it; **Component** there brings the components beside the sheet and puts them away again; `Esc` or `F11` goes back. `W` makes the sheet as wide as the window, `F` shows it whole, and `Z` goes from the whole sheet to the zoom you worked with - at the mouse - and back. `PageUp` / `PageDown`, or the two sheets with an arrow in the drawing tools, show the page before / after at the same place and zoom; a click on the number between them lists all pages. (The plain arrows beside them go back and forward through the places you visited.) *View > Wheel Scrolls the Page* makes the wheel scroll and `Ctrl`+wheel zoom, as in a PDF reader.

The dark colours show the sheet as dark paper with light lines; printing, PDF and DXF always use the normal white paper. Actions that change nothing visible (copy, save, paste a page) are confirmed by a short message at the bottom of the drawing.

### 1.1 A component's window

**Double-click** any component (or select it and press `Enter`): its tag, part number with what it is, description and option in one window. A new tag goes to the device's other parts too (the contacts of a relay, on whatever page; the tick beside the tag says where). When you type the tag of another device, only this part goes to it. Undo works page by page. A double-click on a **wire** asks for its number. The number runs along the wire, upright beside a vertical one; right-click > **Number along the Wire** or the tick in its window writes it level.

A double-click on a **text** opens the text: what it says in every language, its size, how it is turned, its option (`Ctrl+Enter` is OK). A text that stands in several places changes only here, unless you tick *also at the other places*. The Text tool opens the same window for a new text. A double-click on the **title block** opens the project's properties, on a line or a frame its properties.

**Dashed lines:** right-click a wire, a line or a frame > **Line Style**: solid, dashed, dash-dot (earth wires) or dotted. It is also in Properties (*Style*).

**Connection points** (button in the drawing tools): a blue dot where a wire holds a component, a ring where nothing is connected. Stay on one with the mouse and it says where its wire leads: *25L1 → E21:L*. On paper and in the PDF they are quiet: a dot hardly thicker than the wire, a small grey ring (off with **Connection points** in the print window); devices that show their terminals as circles get no second mark.

**A terminal without a wire is red:** its circle is filled red while **Open ends** is on (drawing tools), and the Problems page has a line for the component. What is often left free is not red: spare inputs and contacts, network sockets. Right-click the component > **Open on Purpose** for the others; the red goes away for good. Never on paper.

The dot means the wire list has it, and so has the machine's wiring file: a wire is connected where it ends on a point or runs over it. What only **looks** connected - a wire that stops half a millimetre beside its point or beside another wire, or a wire that is interrupted - has an **orange circle** on the sheet and a line on the Problems page (`F8`) with a correction; so does a PLC input or output whose wire ends open before it reaches a component. A component's window (double-click) lists the same for all its points under **Connected to**.

A PLC card, a drive or an inverter is **one component**: its frame, its terminals with their names, and the places for its texts (the function of each input, the drive's model, the axis). Its window has them under the part number: one line per terminal, one column per language. `Ctrl+C` and `Ctrl+V` take the texts to Excel and back: a text with several lines stays in one cell, and whole rows find their own terminals again, in any order. The same in every table of the program (Devices, Inputs / Outputs, Translations, Cables ...): cells that cannot be edited stay as they are, and a pasted block is one step to undo on a sheet. Moving the card moves everything with it, and its connection points hold the wires.

**Cable colours and texts of a component.** An encoder's or sensor's cable colours, a breaker's rating, what a valve does: they belong to the component and move with it. Its window has a line for each connection point; a click under **Cable colour** offers the colours. The drawing writes them beside the wires in its own language, and the terminal, wire and cable lists name them too. To put a text elsewhere, drag the text alone. A loose text becomes the component's own with right-click > **Make it part of ...**.

**Value under the tag.** A breaker's 10A, a motor's 1.5kW, a power supply's 24VDC 10A, a resistor's 40 ohm / 100W: double-click the component and enter it in the line under its tag. It is shown only when something is entered, can be another one at each place, moves with the tag and looks for a free place beside the drawing. The values this kind of component already has in the project are offered. **Value** in the Properties sets it for several components at once. In **Edit...** the line **Value** says what it is called for this kind of component (Rated current, Power); empty: it has none.

**Number and description of a wire.** Double-click a wire: its number, a description (e.g. 2.5 mm²), cable and core. Both texts belong to the wire: they stay beside it when it takes another way. Drag the number to slide it along the wire or to its other side. The window says where the number is used already and which one is free next.

**Supply lines.** Drag **Supply line across the page** (Components > Connection) to its height: choose the name from those of the project (20, 21, L+; several make several lines) and it reaches from the left to the right end. Its arrows come and go by themselves: at the left when a page before has the same line, at the right when a page after has it. Drag the line up or down with everything on it, drag its end to make it shorter. A wire that is there already: right-click > **Make it a supply line...**.

**The PLC on its rail.** Components > PLC line has the cards as pictures. Drop one at the side of another: it snaps to it. Drop it between two (a blue bar shows where): the ones to the right make room. A card that is pulled away or deleted leaves no gap. The wires follow. A new card takes the tag of the card of the same model on the input / output pages, and the number beside its tag leads there.

**Stock list.** Library > Stock List... (or the button beside the part number in a component's window) finds parts by words: `40A 230VAC`, `FX5-16EX`, `55774`. To fill or renew it, copy code and name in the ERP or in Excel and press **Paste the list**; the maker's number is read out of the name and can be corrected in the table. The parts list shows the stock code. The file is `_data\Stock.csv` on this PC; it is not on GitHub.

Lines of older drawings (an ordinary wire with arrows put at its ends by hand) become supply lines with **Tools > Tidy up the Drawing**, for all pages at once.

**Keys.** *Help > Keyboard Shortcuts* (`Ctrl+F1`) shows them all on one card. The most useful:

| Key | What it does |
|---|---|
| `Esc` | closes a window, cancels what is being drawn or pulled, goes from a table page back to the drawing |
| `Ctrl+Q` | go to a page (12), a device (F15) or a command |
| `1` ... `7` | select, wire, line, rectangle, circle, text, components |
| `Space` | the last tool or component again; `Backspace` takes back the last point of a line |
| `Enter`, `F2` | the window of the selected part |
| `Ctrl` + pull | copies the parts; `Shift` while pulling keeps them straight |
| Arrows | one grid step; with `Shift` four, with `Ctrl` 0.5 mm |
| `Ctrl+Tab`, `Ctrl+W` | next tab, close the tab; `Ctrl+Home` / `Ctrl+End` first / last page |
| `F3` | the next place found; `Ctrl+F` on a table page goes to its filter |

**Connection numbers.** *Tools > Connection Numbers* (`Ctrl+T`) shows every number of the terminals and wires as a map: blue is used, empty is free, orange stands at several places. Click one to see what it connects at each place, and a free one to give it to the selected terminal. A new terminal numbers itself: on a line with a name it takes the name, otherwise the next free number. **Number the terminals without one...** does it for the whole drawing, right-click > **Number these terminals...** for some. The terminal's window says at once when a number stands somewhere else too, and a wire number that is used on other pages shows them beside it.

### 1.2 Tags beside the components

The program puts each tag beside its component where no line or text is in the way. To put one somewhere else, drag the tag itself; right-click the component > **Put the tag back beside the component** undoes that.

### 1.3 Parameter tables

The **Parameters** button (or **Tools > Parameter Table...**) makes a table for an inverter's or drive's parameters: name, value and, if you like, a note. Choose how many columns stand side by side. `Ctrl+V` pastes a list from Excel or lines like `P7 = 0.1`. Click on the page to place it; double-click it to change it. Select the device first and its tag comes before the title.

### 1.4 Changing a component of the library

**Where is it used?** (the magnifier over the list) lists only the places where the component stands in the picked direction: "Terminal, bridge bottom right". Click a placed component, and its row is marked.

**Edit...** (Components panel, or right-click a placed one > **Change its drawing in the library...**) opens the component on its own sheet with the drawing tools. The red rings are its connection points: move them like any other part, add one with **Connection point**, type their names, their cable colours and exact places in the table at the right (a component placed new starts with these colours). **Text to fill in** adds a place for a text that each placed one fills in for itself: function, rating, model. **Save...** then asks what is right for the drawings that have it:

- The points are where they were: the change shows wherever the component is used; nothing comes loose.
- Points moved or are gone: **Save and bring this project along** puts the new one in its places and leads the wires to the new points; **Save, but leave the drawings as they are** keeps the earlier one wherever it is placed already. Other projects always keep the earlier one until you update them.
- **Save as another component** leaves the present one alone.

**One component instead of many.** The library holds each part once. Those needed in several directions have a line for each in the list; any other is turned with `R` and mirrored with `M`. A contact with other numbers (23-24, 11-14) is the same component with its own **Terminal numbers** in Properties; a motor's star or delta is in its *Component values*. A drawing made with components that were replaced since says so in an orange line in the Components panel: click it (or **Library > Update Components of this Drawing...**) to see old and new side by side and put the new ones in. The wires follow, and each place is changed only if everything is connected as before; `Ctrl+Z` takes it back.

A drawing converted from Caddy++ brought its own components along. Those the library has too are not listed; the orange line changes them for the library's own. The rest, as far as the drawing uses them, stand under **Only in this drawing** at the bottom.

**Take off the list** (right-click) hides a component nobody needs; drawings that have it keep it. Right-click a group > **Show those taken off the list too** to put it back.

## 2. A complete project by hand

1. **File > New Project...**: give the name, the folder and the languages.
2. **Page > Add Page...**: give the title and the type (electrical, pneumatic, other). Repeat for every page, or add pages as you go.
3. **Place components**: find the component under Components (type in the search box), then drag it onto the page, or double-click it and click on the page for each copy. `R` rotates, `M` mirrors, `Esc` ends placing. The device tag (`-K1`, `-Q2` ...) is counted up by itself; change it in Properties.
4. **Draw wires**: choose the Wire tool and click from pin to pin. Each click makes a corner; a click on a pin ends the wire, a double-click or `Enter` ends it anywhere (for example on another wire). Red rings show wire ends that are connected to nothing.
5. **Part numbers**: select a component and choose its part number in Properties. Parts are kept in **Library > Component Database...**. Set it on one component per device.
6. **Texts**: Text tool, click, type. For texts that must be translated, drag a key from the Translations onto the page instead (see chapter 5).
7. **Wire numbers**: the **Wire Numbers** page (`Ctrl+5`) lists all potentials without a number and proposes numbers. Tick the ones you want and press **Number them**.
8. **Check**: **Tools > Check the Project** (`F8`) lists problems (open wire ends, wires lying on one another or running on through a component: these are red on the sheet at once, double tags, missing translations ...) with buttons that correct them.
9. **Print and PDF**: **File > Print...** (`Ctrl+P`) shows the pages as they will be printed. At the right choose the pages (all, the one shown, or `1-5, 12`), then **Save as PDF...** or **Print**. The PDF is written by the program itself, no printer is needed: real sheet size, sharp lines, texts that can be searched, the pages as bookmarks, and page references that can be clicked. For printing choose the printer, A3 or A4, the copies, black and white, and fitted to the paper or 1:1. **File > Save as PDF...** writes all pages at once. The shown option combination is what is printed. **File > Export Bill of Materials (CSV)...** writes the parts list.
10. **Save** with `Ctrl+S`. Every save also keeps a version (chapter 9).

**Save As** (`F12`, or the button beside Save) saves the project as it is on the screen under a new name, in a folder of its own. You go on in the new project; the old one stays as it was saved last. Tick *Only make a copy* to stay in the old one. Versions and backups stay with the old project. When a machine in the Automation Suite uses the drawing, a tick in the window lets it use the new project from now on; without the tick it keeps the old one.

**Opening from the Explorer.** Each project folder has a file with the project's name and AutomationCad's icon, for example `FA 2020.acproj`: a double-click opens the project, in the AutomationCad that is open already. It opens the folder it lies in, so it still works after the folder was moved, copied or renamed. Older projects get it when they are opened or saved. A PC knows these files once AutomationCad was started there. When two open projects have the same name, their folder stands beside it.

## 3. Drawing and editing

| Action | How |
|---|---|
| Select | click a part; drag a box around several; `Ctrl+A` all |
| Move | drag the selection or use the arrow keys; connected wires follow: they stay clear of each other, and a wire that ends on a rail slides along it |
| Move one part of a wire | drag that segment; its ends stay on their pins |
| Change a wire corner | select the wire and drag the blue point (`Ctrl` = free movement) |
| Rotate / mirror | `R`, `Shift+R`, `M`, `Shift+M` |
| Copy / paste | `Ctrl+C`, `Ctrl+X`, `Ctrl+V` |
| Delete | `Del` |
| Undo / redo | `Ctrl+Z`, `Ctrl+Y` |
| Cut away a piece of a wire or line | Trim tool (`T`): the piece is shown in red, click removes it |
| Zoom | mouse wheel; `F` fits the page; right or middle button drags the view |

- A component dropped on a wire cuts the wire at its pins. If the wire had a number, the program asks the numbers of the pieces.
- Wires drawn end to end become one wire. Wires that only cross are not connected; a dot marks a connection.
- **Own components**: draw the component with lines, select everything and use **Edit > Create Component from Selection...**. Click on the preview to set the connection points. To change one that is in the list already: **Edit...** (1.4).

## 4. Pages

- **Copy Page / Paste Page** (or `Ctrl+C` / `Ctrl+V` in the project list) make a copy with the next page number. You can paste into another open project; the options and texts the page uses come along.
- **Move Up / Down** and **Renumber Pages** change the order and the numbers.
- **Duplicate Page for an Option** (only when the project has options) makes a variant of a page with the same number and a letter (005B).
- Several projects can be open at once; click a project line to make it the active one.

The title block shows the machine code, the page title, who drew and checked it, project, revision and drawing number, the page and the date: **File > Project Properties...**. Its picture is `logo.png` in the project's folder, else the one in the library's folder.

## 5. Texts and translations

A text on a drawing can have a **key**. Then the drawing shows the text of the current drawing language (the globe in the menu row), and you translate each text only once.

- **Shared** keys are stored in the library and used by all projects. **This project** keys belong to one project only.
- Put a text on the page: drag the key from the Translations onto the page, or select it and press **Place on the page**.
- Turn an existing text into a key: right-click the text on the page.
- Select a key to see where it is used; click a use to open that page.
- The list beside the keys shows only a part of them: Missing translations, Not used in this project, Same text as another key.
- Right-click a key (or **More**): shared for every project or only this one, delete, a new language as a column, its uses in the other projects.
- **Save** appears as soon as something is changed; until then nothing is written.

## 6. Options (machine variants)

One project holds all variants of a machine. An option is something a machine can have or not have (a cooling unit, single-phase supply).

1. Click the **Options** line under the project (or the Options tab) and add an option with the plus button.
2. Select the option and press the pencil (**Edit**). Now everything you draw belongs to the option, and Delete only switches a common part off for this option. Press the pencil again when done.
3. Or: select parts on the page, right-click, and assign them to an option.
4. The tick in the list decides what is shown and printed (kept for each project; a project opened for the first time shows all options). Options with the same group exclude each other.
5. The check (`F8`) goes through every allowed combination. **File > Export Shown Combination as Project...** writes one variant as a plain project.

## 7. Tools

- **Problems** (`Ctrl+7`; `F8` or **Tools > Check the Project** beside the drawing): the list stays open while you work. Double-click a line to go to the part. Each problem has correction buttons; **Apply all safe fixes** applies the harmless ones. `Ctrl+Z` undoes a correction on a page.
- **One by one** (`Shift+F8`, or the button on the Problems page): each problem alone, sharp on its sheet while the rest is soft, with a card that says what is wrong. `Enter` corrects it and shows the next one, `Right` / `Left` go on and back without changing anything, `Ctrl+Z` takes the correction back, `F8` shows the list, `Esc` returns to where you were. **By hand**, or a click on the drawing, leaves the part selected there; `Shift+F8` then goes on from the same problem.
- **Wire Numbers**: numbers continue the project or use page.counter (3.1, 3.2). Short wires can be marked "no number needed".
- **Find and Replace** (`Ctrl+F`, Edit menu): finds a text, tag, description, part number or wire number on all pages (or only on this page). Selecting a line shows the part. **Replace** changes the selected lines or all of them; `Ctrl+Z` undoes it page by page. A translated text is changed in the project's translations.
- **Devices** (`Ctrl+3`; `Ctrl+D` beside the drawing): every device with its description, part number, manufacturer and places (page.column). Change a tag, description or part number right in the table: a new tag goes to all parts of the device (coil and contacts). Right-click a line to go to one of its parts.
- **Inputs / Outputs** (page at the left): every PLC input and output of the drawing in one table with its address, page.column, device, part number, wire number and function text in every language. Type there instead of on the sheets: a new device name goes to all its parts, a text or a wire number is written on the sheet, and **a device typed at a free terminal is drawn there** like the one beside it (same component, terminal and supply lines). Emptying the device takes it off the sheet. Double-click a line to see it on the sheet; `Ctrl+Z` on the page undoes it.
- **Changes from the PLC and the HMI**: when the Automation Suite has read the machine, the same table shows the PLC labels and what changed there since the drawing was last compared: a new input, a label that moved to another address, one that is gone, a new device name or text. **Draw all the changes** draws them (select lines to draw only those); **The drawing is right** keeps the drawing and does not ask again. The number beside the page's name in the list at the left counts them. Right-click a line: **Show in the Automation Suite**.
- **Problems that wait for the next revision**: when the drawing must stay as the machine in production is, select a problem on the Problems page and press **Wait for the next revision**. It is kept in the project and shown again when the project gets another revision number.
- **Renumber Devices** (Tools menu or the Devices page): new tags in drawing order, either one counter per letter (-K1, -K2 ...) or page + counter (-K3.1, -K3.2 ...). Choose the letters; terminals and reference arrows are left alone. The window shows every change before it is made.
- **Select the Whole Potential** (`Ctrl+Shift+P`, or right-click a wire): selects all wires connected to it and tells its number, the device pins it connects and the other pages where the same potential continues (same wire number or reference arrow). The right-click menu jumps to those pages.
- **Tidy up the Drawing...** (Tools menu): loose cable colours, functions and ratings become part of their component; lines hidden under a wire and things drawn twice are removed; steps of a millimetre in wires become straight. It also makes wires whole in drawings converted from Caddy++ or a PDF. There every corner is a small line of its own and a wire number only a text; afterwards a wire is one line with corners from pin to pin, and its number belongs to it. You see what was done and decide whether to keep it. The Problems page names the pages that need it. Notes like "SG = Brown-White" under each other become a table, values go under the tag, and small strokes that a replaced component left behind are removed. In a table a colour (BN-WH) and the words of the translation list are shown in the drawing's language.
- **Circuit macros**: select a finished circuit (for example a motor starter or a valve output) and use **Edit > Save Selection as Macro...**. **Edit > Insert Macro...** (`Ctrl+M`) shows all macros with a picture and puts the chosen one at the mouse position; every device gets a new tag, and parts of one device (coil and contact) keep one tag. Macros are files in the `macros` folder of the library, so they are available in every project. Two examples come with the program.
- **PLC inputs / outputs from a list** (Tools menu): paste the I/O list from Excel (address, description, tag) or load a CSV file. The program draws one page per 8 (or 16) addresses: supply rails with reference arrows, the sensor or button (inputs) or the valve coil, lamp or contactor (outputs), a terminal of the field strip, the PLC point with its address and the function text under each column. Mitsubishi addresses count in octal (X7, X10). The tag letter chooses the component (-B sensor, -S button, -Y valve coil, -H lamp); a component column overrides it. **Whole PLC cards** (on by default when the library has them) draws the FX5-16EX / FX5-16EYT cards as on Kaban's sheets instead: 16 points a page, the card as one component with the function of each terminal in it.
- **Cables**: select wires, right-click, **Put Wires in a Cable...**: give the cable tag (-W1) and the cores (1 = 1, 2, 3 ... from left to right, or a list such as BN,BU,BK). Each wire shows a cable mark (-W1:BN). **Tools > Cables...** keeps type, part number, number of cores and length of each cable. **Generate Lists** adds a cable list with every core and the devices it connects; the Problems page names undefined cables, missing cores, a core used twice and more cores than the cable has.
- **DXF for AutoCAD**: **File > Export Page as DXF** or **Export All Pages as DXF** writes the drawing with frame and title block. Components become blocks with their tag and description as attributes; Turkish letters are kept.

## 8. Cross-references and lists

- **Cross-references**: components with the same tag are parts of one device (a contactor coil and its contacts). Beside each of them a blue list shows where the others are, one per line as page.column (`10.3` = page 010, column 3), as on Kaban's sheets. Up to four are listed; `+12` means twelve more. **View > Show Cross-references** switches them all off. Where the list crowds one place: right-click > **Write the Other Places beside It** (also for several at once, or for all terminals of the project), or the tick in the component's window. *Go to the other parts* in the same menu still leads there.
- **Relays and contactors**: the coil is the device: its part number, description and the list of its contacts stand there. The contacts (one pole, or **Contactor contacts, 3 pole**) carry only its tag and show one place, the coil's. Double-click a contact to choose its coil from a list. A coil drawn a second time beside its main contacts (older drawings) is taken out by **Tools > Tidy up the Drawing**.
- **The blue numbers are links**: click one to go to that page; the part is ringed for a moment. `+12` opens a list of all places. **Back** (the button at the lower left, the arrow in the toolbar, `Alt+Left` or the mouse's back button) returns to exactly the view you came from, `Alt+Right` goes forward again.
- **Follow the wire** (`G`, or the right-click menu): a window beside the drawing shows every place the picked wire goes to, over all pages: a picture with the wire marked, the page and the connections it reaches. It goes on through terminals, equal wire numbers and reference arrows. With a component picked it shows each of its wires - for a sensor its supply and its PLC input. Click another wire in the drawing and it follows; click a place and its page opens. `G` or `Esc` closes it.
- **Reference arrows**: when a potential continues on another page, end the wire on the *Page reference* (Components, group Reference) and start it on the next page with the same one, turned or mirrored as the wire runs; the tag stands on the wire by itself. Give both the same tag in Properties, for example `24V`. Each arrow then shows the page of its partner. An arrow without a tag stands for the number of its wire, and an arrow named after a device and its socket (`E5 CN1A`) leads to that device. A page.column typed at an arrow by hand is only used when the program finds no other end. The Problems page lists arrows that lead nowhere, and tags that are on two different devices.
- **Lists**: **Tools > Generate Lists...** writes list pages from the drawings: contents (page 000), parts list, device list, terminal list, wire list and cable list. They are normal pages: they are shown, printed and saved like drawings. After changing the drawings press **Tools > Update Lists** (`F9`). Do not edit list pages by hand; the next update replaces them.
- **Values of a component**: a drive's model, axis and rotary switch (SW1), an inverter's function or the texts of a PLC card's terminals are in **Properties** under *Component values*. (*Turned on the page* under *Geometry* is how the component is turned on the sheet, not the switch.) Translated texts are changed by double-clicking the component.
- **The title block's description**: **Title Block Text** in the project properties is the same on every page (Elektrik Devre Baglanti Semasi); the pages' own names then only stand in the page list.
- **Import components**: **Library > Import Components (JSON / CSV)...** adds parts from a file. A table needs a header line with `partNo` and any of `manufacturer`, `group`, `tr`, `en`, `specs`, `stockNo`. Existing parts are kept; only their empty fields are filled.
- **Projects from Caddy++**: converted projects keep the components of the old drawings in their own `symbols` folder; they appear under Components in the group *Caddy*. Open them with **File > Open Project...** (choose `project.json`). Their part numbers are in the components list after **Library > Import Components** with `Import/Caddy-components.json`. Wires that end on a drawn box without a connection point are reported as open ends on the Problems page; they were drawn like that in Caddy++.

## 9. Versions

Every save stores a version. **File > Version History...** shows them: compare two versions or a version with the current drawing (changes in colour), restore a version or a single page, or open a version as a separate project.

## 10. Working with AI

The program does not talk to an AI by itself. It writes a **prompt** (a text with everything the AI needs) that you paste into any AI chat (Claude, ChatGPT ...), and it reads the AI's answer back. Nothing is sent anywhere without you.

### 10.1 A complete project without drawing

1. **AI > New AI Request...** and choose **Create a new project**.
2. Describe the machine in your own words, in any language: the supply, the motors, valves, sensors, the PLC, what each thing does, how many pages you expect. The more exact, the better.
3. Add **Related documents** (I/O list, specification, parts list as text or CSV files). Text files are put into the prompt; for other files (PDF, pictures) the window tells you to attach them to the chat yourself.
4. Add one or two of your own finished projects under **Sample projects**. The AI copies your style from them: page layout, tag names, wire numbers, texts.
5. Press **Create prompt**, then **Copy to clipboard**. Paste it into the AI chat and send it.
6. Copy the complete answer of the AI. **AI > Import AI Response...**, choose a new empty folder, **Paste**, **Check**, then **Write files**.
7. The project opens. Press `F8` (the check) and look through the pages. Small things are quicker to correct by hand; for bigger things make a new request (10.2).

### 10.2 Changing a project with AI

1. Open the project. **AI > New AI Request...** and choose **Change / extend the open project**.
2. Describe the change ("add a second conveyor motor with contactor and overload on page 002", "translate all texts to German", "add the option HEATING ...").
3. Create the prompt, paste it into the chat, import the answer into the same project folder.
4. The program stores a version before and after the import and offers to compare them, so you see exactly what the AI changed. Existing files are also copied to a `_backup` folder.

### 10.3 Good results

- Say what must not change ("do not touch page 001").
- Ask the AI to list its assumptions; the prompt already does. Read them.
- If the answer is cut off, write "continue" in the chat and paste all parts together into the import window.
- If the import reports errors, copy the error lines back into the chat and ask the AI to correct those files.
- Large projects: type the pages the change is about (`1-5, 12`) beside "Open project, its pages"; the AI gets those whole and the others as a list of their devices.
- **Inputs and outputs of the machine**: ticked when the Automation Suite knows the drawing's machine; the AI then has the PLC labels and the HMI's texts and sees which are not drawn.
- When another program (the suite, an AI) writes the drawing's files while it is open, the program reads it again when you come back to its window.

### 10.4 Asking an AI how to use the program

**Help > Ask an AI how to do it...** makes a prompt that contains this manual and a short summary of your open project. Type what you want to do (or leave it empty), copy the prompt and paste it into an AI chat. The AI then answers as a guide for AutomationCad: it names the menus and buttons step by step, in your language, and you can keep asking in the same chat.

## 11. Keys

| Key | Action |
|---|---|
| `Ctrl+N`, `Ctrl+O`, `Ctrl+S`, `Ctrl+Shift+S`, `F12` | new, open, save, save all, save as |
| `Ctrl+P` | print |
| `Ctrl+R`, `Ctrl+I` | AI request, import AI response |
| `Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Del` | copy, cut, paste, delete the selected parts; in the project list they copy, paste and delete pages |
| `Ctrl+Z`, `Ctrl+Y` (or `Ctrl+Shift+Z`), `Ctrl+A` | undo, redo, select all |
| `F2` | properties of the page or project selected in the project list |
| `F1` | this manual |
| `Ctrl+1` ... `Ctrl+7` | the pages in the list at the left, from Home to Problems; `Alt+Home` is Home too |
| `Ctrl+B` | the list at the left: names or icons only |
| `F11` | full screen, and back |
| `PageUp`, `PageDown` | the page before / after |
| `F5` | reload the project from the disk |
| `F8` | check the project: the problems beside the drawing |
| `Shift+F8` | the problems one by one on their sheets |
| `F9` | update the generated lists |
| `Ctrl+F` | find and replace |
| `Ctrl+D` | the devices beside the drawing |
| `Ctrl+M` | insert a circuit macro |
| `Alt+Left`, `Alt+Right` | back to the place you came from, forward again |
| `Ctrl+Shift+P` | select the whole potential of the selected wire |
| `R`, `Shift+R`, `M`, `Shift+M` | rotate, mirror, flip |
| `G` | follow the wire: every place it goes |
| `T` | trim |
| `F` | the whole sheet |
| `W` | the sheet as wide as the window |
| `Z` | the whole sheet / the zoom worked with, at the mouse |
| `Enter` | the window of the selected component |
| `Esc` | end the current tool; `Enter` ends a wire or line |
| arrow keys | move the selection one grid step |

## 12. Files

A project is a folder: `project.json`, `translations.json`, `pages/001.json` ... The library (components, their database, shared translations) is a separate folder shared by all projects: `Library` in the program's folder (**Library > Open Library Folder**). The program's settings are in its `_data` folder; your drawings are kept where you choose - the Open and New Project dialogs start in the projects folder (`C:\Kaban Files\Şemalar`, the gear > **Projects Folder...**). **Help > File Format Description** explains every field; it is the same text the AI gets. You may edit the files in a text editor; `F5` reloads them.
