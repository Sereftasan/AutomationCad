AutomationCad stores everything as UTF-8 JSON text files. This text describes format version 1.

### Folders

```
<project folder>/
  project.json            project header and the page order
  translations.json       texts used only by this project (optional, same format as the library file)
  pages/001.json          one file per page; the file name is the page number
  pages/002.json
  symbols/<id>.json       symbols used only by this project (optional, same format as library symbols)
  io_state.json           what the PLC and the HMI had when the drawing was last compared with them (written by the program; leave it out)
  <name>.acproj           opens the project by a double-click (written by the program; leave it out)
  _history/, _backup/     old versions kept by the program - never read or write these
<library folder>/         shared by all projects
  symbols/<id>.json       one file per symbol
  symbols_old/<id>.json   symbols that were replaced: old drawings still show them, never place them
  components.json         component (part) database
  translations.json       translated texts used by drawings
  macros/<id>.json        circuit macros: groups of parts inserted again and again (see "Circuit macros")
```

### Coordinates

- Unit: millimetres. X grows to the right, **Y grows downwards**. The origin (0,0) is the top-left corner of the sheet.
- Default sheet: A3 landscape, 420 x 297. A frame is drawn 10 mm inside the sheet edge.
- The title block is drawn automatically by the program (along the whole bottom: x 10..410, y 267..287). Never draw it yourself.
- **Drawing area for your content: x 20..400, y 25..255.**
- Use multiples of 2.5 mm; prefer multiples of 5 mm for symbols and wires.
- Column numbers 0..9 are printed along the top of the frame (each column is 40 mm wide, column 0 starts at x = 10), row letters A..F at both sides. A place is written page.column without leading zeros: `10.3` = page 010, column 3.

### project.json

```json
{
  "formatVersion": 1,
  "name": "Sample Machine",
  "customer": "Customer name",
  "projectNo": "P-0001",
  "machine": "Machine code in the title block (empty: the name)",
  "drawingNo": "",
  "drawnBy": "",
  "checkedBy": "",
  "date": "2026-11-14",
  "revision": "0",
  "description": "Free text",
  "sheetTitle": {"tr": "Elektrik Devre Baglanti Semasi"},
  "languages": ["en", "tr"],
  "sheet": {"width": 420, "height": 297},
  "options": [
    {"id": "COOLING", "name": {"en": "Cooling unit", "tr": "Soğutma ünitesi"}, "color": "#0A84FF", "frame": "dashed"},
    {"id": "3PH", "name": {"en": "Three-phase supply"}, "group": "SUPPLY", "color": "#E0245E", "frame": "dashdot", "default": true},
    {"id": "1PH", "name": {"en": "Single-phase supply"}, "group": "SUPPLY", "color": "#2E9E4F", "frame": "dotted"}
  ],
  "cables": [
    {"tag": "-W1", "type": "ÖLFLEX CLASSIC 110 4G0,75", "partNo": "1119304", "cores": 4, "length": "5 m"}
  ],
  "pages": ["001", "002", "003"]
}
```

`sheetTitle` (optional) is the description in the title block of every page; without it each page shows its own title there.

`nextRevision` (optional) holds problems the user put aside for the next revision: leave it as it is.

`pages` is the page order. Every entry needs the file `pages/<entry>.json`. The first language is the main language. `cables` (optional) lists the multi-core cables: `tag`, `type` (text), `partNo` (component database), `cores` (number of cores), `length` (text); wires name their cable and core (see wire).

### Page file: pages/<pageNo>.json

```json
{
  "id": "003",
  "title": {"en": "Control circuit", "tr": "Kumanda devresi"},
  "type": "electrical",
  "entities": [
    {"type": "symbol", "id": "e1", "symbol": "relay_coil_24vdc", "x": 60, "y": 200, "tag": "-K1", "component": "3RT2015-1BB41", "description": "002"},
    {"type": "wire", "id": "e2", "points": [[60, 40], [60, 200]], "label": "24V"},
    {"type": "text", "id": "e3", "x": 30, "y": 30, "text": "Control voltage", "key": "CONTROL_VOLTAGE", "size": 4, "bold": true}
  ]
}
```

- `id` must equal the file name. `type` is `electrical`, `pneumatic` or `other`.
- `title` has one entry per project language.
- **Use one component for a whole device.** PLC cards, servo drives, inverters, safety relays and sensors are in the library's `Kaban/...` categories (`plc_fx5_16ex_es`, `plc_fx5_16eyt_ess`, `plc_fx5u_64mt_in_x00`, `servo_mr_je_b`, `inverter_fr_d720` ...). Never draw a card from lines and texts: place its symbol, end the wires on its pins, and write its texts into `fields`:

```json
{"type": "symbol", "id": "e1", "symbol": "plc_fx5_16ex_es", "x": 45, "y": 190, "tag": "U7", "component": "FX5-16EX/ES",
 "fields": {
   "X00": {"text": "Clamp back\nsensor", "key": "CLAMP_BACK_SENSOR"},
   "X01": "Spare",
   "X02": {"text": "Door closed", "dx": 2, "dy": -5, "size": 3.5}
 }}
```

  A field is a plain text, or an object with `text`, `key` (translation), `dx`/`dy` (moved from its place, in the symbol's own direction) and `size`. The names of the fields are the `field` names in the symbol file. With `"own": true` it is a text the symbol has no place for: `dx`/`dy` are then its place from the symbol's origin, and `align`, `valign`, `rot` are as for a text.
- **What speaks of a component belongs to it**, never into a loose text beside it: the function of a valve or sensor (`function`), a breaker's rating (`rating`), a model (`model`), a cable's type (`cable`) go into `fields`; the colours of a device's own cable go into `"colors": ["GN", "YE", "BN", "WH"]`, one for each pin in the order of the symbol's `pins` (`""`: none). Codes of IEC 60757: BN WH BU BK GN YE GY PK RD OG VT GNYE; the drawing writes them as words beside the wires. The value (`rating`: 10A, 1.5kW, 24VDC 10A, `\n` between two lines) is shown under the tag by itself for every symbol whose `fieldNames` has `rating` and whose drawing has no text with that field: give only its `text`, no `dx`/`dy`.
- Every entity has a `type` and an `id` that is unique inside the page (`e1`, `e2`, ...). Write one entity per line.
- Optional on every entity: `"color"` (a name such as `"red"` or `"#RRGGBB"`; default black).
- Optional on every entity and on the page itself: `"opt"`, the option expression (see "Options").
- A page with `"generated": "parts"` (or `contents`, `devices`, `terminals`, `wires`) is a list the program wrote from the drawings (Tools > Generate Lists). Never write or change such pages: leave them out of your answer; the user updates them in the program.

### Entity types

**symbol** - a symbol from the library placed on the page.

| Field | Meaning |
|---|---|
| `symbol` | id of the symbol in the library (required) |
| `x`, `y` | page position of the symbol origin (required) |
| `rot` | rotation in degrees clockwise: 0 (default), 90, 180, 270 |
| `mirror` | `true` = mirrored left/right (applied before the rotation) |
| `tag` | device tag, e.g. `-K1`, `-Q2`, `-X1:3`. Several symbols may share one tag when they are parts of the same device (a contactor coil and its contacts) |
| `component` | `partNo` from the component database; used for the bill of materials. Set it on ONE symbol per device (normally the main symbol) |
| `tagAt` | only when the user moved the tag by hand: `[dx, dy]` of its lower left corner from `x`,`y`. Leave it out: the program finds a free place beside the symbol |
| `terminals` | the device's own terminal numbers in the order of the component's pins, separated by blanks (`"23 24"`), when they are not those of the component |
| `hidePlaces` | `true` = the list of the other places with the same tag is not written beside this one (set by the user where it crowds the sheet) |
| `leftOpen` | the connection points that have no wire on purpose, counted from 1 in the order of the component's pins (`"3 5"`); set by the user, never add one to silence a problem |
| `description` | short text shown under the tag (rating, function, cross reference to another page) |

Pin position on the page = symbol `x`,`y` + pin offset. With `mirror` the pin offset x is negated first; then with `rot` 90 the offset (px,py) becomes (-py,px), with 180 (-px,-py), with 270 (py,-px).

**params** - a table of parameters (an inverter's, a drive's). Never draw such a table from lines and texts. A list of cable colours is one too: write the colour as its code (`["SG", "BN-WH"]`), the sheet shows the word in its language. Other words are translated when `translations.json` has an entry with exactly that text.

| Field | Meaning |
|---|---|
| `x`, `y` | upper left corner |
| `title`, `key` | the title and its translation key (optional) |
| `device` | tag of the device, shown before the title (optional) |
| `columns` | how many columns of parameters stand side by side (default 1); the parameters run down the first column, then the second |
| `size` | text height in mm (default 3); a row is twice as high, the widths follow the texts |
| `items` | the parameters: `["P7", "0.1"]` or with a note `["P79", "3", "external start"]` |

```json
{"type": "params", "id": "e40", "x": 315, "y": 190, "title": "Inverter parameters", "device": "E12", "columns": 2,
 "items": [["P1", "50"], ["P2", "0"], ["P7", "0.1"], ["P8", "0.1"]]}
```

**wire** - an electrical wire or a pneumatic hose.

| Field | Meaning |
|---|---|
| `points` | list of [x,y] corner points (required, at least 2). Use only horizontal and vertical segments |
| `label` | wire number / potential name shown at the wire, e.g. `"24V"`, `"L1"`. Always write the number here, never as a separate text |
| `labelAt` | optional: near which part of the wire and on which side the number stands: `{"x": 56, "y": 137, "size": 4, "rot": 90, "align": "center"}` (page position). The program draws it close beside the wire and takes it along when the wire changes |
| `note`, `noteKey` | optional: a description along the wire, on the other side of its number (`"2.5 mm²"`), and its translation key |
| `rail` | name of the potential (`"20"`, `"L+"`) for a supply line across the sheet: one straight wire, usually from x 25 to 395, with `"nonum": true`. The program puts and removes its reference arrows itself; do not write them |
| `nonum` | `true` = this (short) wire does not need a number; the wire numbering tool leaves it out |
| `level` | `true` = the number is written level; without it the number runs along the wire, upright beside a vertical one |
| `cable` | tag of the cable the wire runs in (defined in the `cables` list of project.json), e.g. `"-W1"` |
| `core` | core of that cable: number or colour, e.g. `"1"`, `"BN"`, `"GNYE"`. A core is used for one connection only |

Connection rules: a wire is connected to a pin when one of its END points is exactly on the pin position. Two wires are connected when an END point of one lies exactly on the other wire (the program then draws a connection dot). Wires that merely cross are NOT connected. Never run a wire through a symbol. A wire that only changes direction is ONE wire with several points: do not split it into two wires that meet end to end (the program joins such wires when they are edited, unless a pin or a third wire is at that point, or they have different options or numbers).

**line** - graphic polyline without electrical meaning: `points` (required), `closed` (true = polygon), `fill` (true = filled polygon).

**rect** - `x`, `y` (top-left corner), `w`, `h`; optional `fill`.

**circle** - `x`, `y` (center), `r`; optional `fill`.

**arc** - `x`, `y` (center), `r`, `start`, `sweep` in degrees; 0 degrees points to the right and positive angles run clockwise on the screen.

line, wire, rect, circle and arc also accept `"style"`: `"solid"` (default), `"dashed"`, `"dotted"`, `"dashdot"`, and `"width"` (line width in mm).

**text**

| Field | Meaning |
|---|---|
| `x`, `y` | anchor point (required) |
| `text` | the text (required). `\n` starts a new line |
| `key` | optional key of translations.json. When the key exists, the translated text of the current language is shown and `text` is only the fallback. Use keys for all descriptive texts |
| `size` | text height in mm, default 3.5 (titles 4-5, notes 2.5) |
| `align` | `left` (default), `center`, `right` - where the anchor is horizontally |
| `valign` | `bottom` (default), `middle`, `top` - where the anchor is vertically |
| `rot` | rotation in degrees counter-clockwise (90 = reads from bottom to top) |
| `bold` | `true` for bold |

### Options (machine variants)

One project holds all variants of a machine. `project.json` lists the options; every entity and every page can carry an `opt` expression that says in which variants it exists. Nothing is stored twice: a variant is the common parts plus the parts whose `opt` is true.

Option definition (in `project.json`, list `options`):

| Field | Meaning |
|---|---|
| `id` | short name used in `opt` (letters, digits, `_`, `-`), e.g. `COOLING` |
| `name` | description per language |
| `group` | options with the same group exclude each other (e.g. `SUPPLY` for `1PH` / `3PH`). Without a group the option can be combined freely |
| `default` | `true` = active when the project is opened. If one option of a group is the default, the group is mandatory: exactly one of its options is always active |
| `color` | the parts of the option are drawn and printed in this colour |
| `frame` | frame drawn around the parts of the option: `none`, `solid`, `dashed`, `dotted`, `dashdot` |

The `opt` expression:

- missing or `""` : common part, exists in every variant
- `"COOLING"` : exists only when option COOLING is active (an **addition**)
- `"!1PH"` : exists only when option 1PH is NOT active (a common part that the option **removes or replaces**)
- `"COOLING&!1PH"` : several conditions joined with `&`; all must be true

How to model the typical cases:

- **Option only adds parts** (cooling valve, extra sensor): give every added symbol, wire and text `"opt": "COOLING"`. Added wires may end on existing common wires or pins.
- **Option changes connections** (single-phase instead of three-phase): keep the parts that are identical without `opt`. Parts that exist only in one variant get that option (`"opt": "3PH"` / `"opt": "1PH"`). Draw the alternatives so that each variant on its own is a complete, correctly connected circuit; alternatives may lie on top of each other because only one is shown at a time.
- **Option changes a whole page too much** (a different vendor's drive): make two pages with the same number and a letter (`005A`, `005B`) and give each page file `"opt"` on the page level (`"opt": "VENDOR_A"` / `"opt": "VENDOR_B"`). Entities on such a page need no `opt` of their own.
- A device tag or terminal number may be used twice only when the two parts can never exist together (different options of one group, or `X` and `!X`). Terminal numbers must be unique in every possible combination.
- When an option removes a symbol, also remove (or replace) the wires that end on it, so that no wire end is left open in that variant.

### Symbol file: library/symbols/<id>.json

```json
{
  "id": "coil",
  "name": {"en": "Coil (contactor / relay)", "tr": "Bobin (kontaktör / röle)"},
  "category": "Electrical/Coils",
  "tagPrefix": "-K",
  "tagPos": [7, -1],
  "pins": [
    {"name": "A1", "x": 0, "y": -10},
    {"name": "A2", "x": 0, "y": 10}
  ],
  "graphics": [
    {"type": "rect", "x": -5, "y": -4, "w": 10, "h": 8},
    {"type": "line", "points": [[0, -10], [0, -4]]},
    {"type": "line", "points": [[0, 4], [0, 10]]}
  ]
}
```

- `id` must equal the file name; use lower case letters, digits and `_`.
- `category` is the path in the symbol list (`Electrical/...` or `Pneumatic/...`).
- `tagPrefix` is used to number new devices automatically (`-K` gives `-K1`, `-K2`, ...). Empty = no tag.
- `tagPos` is where the tag stands when there is room, relative to the symbol origin; optional `"tagAlign"`: `left` (default: the text starts there), `right` (it ends there) or `center`. When a line or text is in the way, the program puts the tag at another side of the symbol.
- `pins`: connection points relative to the symbol origin; new ones lie on the 5 mm grid (2.5 mm if unavoidable). `name` is printed next to the pin (may be empty). Optional `lx`,`ly` set the position of the pin name.
- `graphics` uses the entity types line, rect, circle, arc and text (no wire, no symbol), in coordinates relative to the symbol origin. Draw the short connection line from each pin to the body of the symbol.
- A pin with `"spare": true` may stay without a wire (a free input, a second contact, a network socket); every other pin without one is red on the sheet and a problem.
- **A device shows its terminals as circles** (power supply, drive, relay with a housing, sensor, motor): from each pin a short line leads into the body and ends at a circle (`r` 0.8; 1 to 1.1 on large devices), 2.5 to 3 mm behind the pin, with the terminal's name beside it. On a round motor the circles stand on its outline, each over a white one (`"fill": true, "color": "#ffffff"`). Standard symbols keep their form without circles: contacts, coils, breakers, fuses, lamps, resistors, transformers. Network sockets are drawn as sockets.
- Electrical symbols are drawn for vertical current flow: inputs at the top (negative y), outputs at the bottom. A normal two-pin symbol of the `Kaban/...` groups has its pins at (0,0) and (0,10); always read the pins in the symbol's file.
- A pin can have `"color": "BN"`: a component placed new starts with this cable colour there.
- Optional `"showPinNames": false` hides the pin names.
- Project symbols: a symbol file in the `symbols` folder of a project is used like a library symbol, but only in that project (projects converted from Caddy++ keep their symbols there, with ids `cd_...`). A library symbol with the same id comes first. When a page that uses another project's symbol is saved, the program copies that symbol into the project's own folder.
- Reference arrows (`ref_continue`, or any symbol whose category contains `Reference`) show only the page where the potential continues: an arrow in the right half of the sheet shows the next place with the same tag, an incoming one the previous place.
- One arrow serves all directions: its pin is the tip, the wire may go to any side of it, `rot` turns it (0: points right, 90: down, 180: left, 270: up). The tag stands on the wire by itself.
- **One symbol for one kind of part.** Do not save a second symbol that differs only in its size, its direction or its terminal numbers: use `rot`, `mirror` and `terminals`.
- `"rev"` counts how often the pins of a symbol were moved. The earlier drawing is then `symbols_old/<id>@<n>.json`; a drawing whose wires end on the earlier pins shows that one. `"replacedBy"` in `symbols_old` names the present symbol, how it is turned against the old one and which of its pins each old pin becomes; the program writes both.
- Optional `"placings": [{"name": {"en": "Terminal, horizontal", "tr": "Klemens, yatay"}, "rot": 90, "mirror": false}]`: the directions in which the symbol stands in the component list, one line each with its own name (the unturned one included). Only the list uses it; a placed symbol has its `rot` and `mirror` as always.
- `library/converted.json` names, for components of drawings converted from Caddy++ (`cd_...`), the library's symbol that replaces them, written like `replacedBy`; `addPins` are connection points the old drawing did not have as such, `leads` lines of it that become wires. The program writes it.
- An arrow without a tag stands for the `label` of the wire it is on, so do not type the page.column of the other end: the program works it out. An arrow tagged `"E5 CN1A"` leads to device E5.
- Optional `"tagSize"` (text height of the tag in mm, default 3) and `"tagBold"` (default true).
- **Fields**: a text in `graphics` with `"field": "X20"` is a place each placed component fills in itself (the function of a PLC input, a drive's model). Its own `text` is the default shown when the component gives none. Optional `"fieldNames": {"SW1": {"en": "Rotary switch SW1", "tr": "SW1 döner anahtar"}}` gives the fields plain names for the property list.
- Optional `"unique": true` for terminals and connector pins: the tag (terminal number) of such a symbol may exist only once per option combination. Symbols in a category that contains `Connection` are unique by default; `"unique": false` switches that off.

### Circuit macros: library/macros/<id>.json

```json
{
  "id": "contactor_start_stop",
  "name": {"en": "Contactor with start / stop and self-hold", "tr": "Start / stop ve mühürlemeli kontaktör"},
  "category": "Control",
  "description": {"en": "Connect the top wire to 24V and the bottom wire to 0V."},
  "entities": [
    {"type": "wire", "id": "e1", "points": [[10, 0], [10, 10]]},
    {"type": "symbol", "id": "e2", "symbol": "pushbutton_nc", "x": 10, "y": 20, "tag": "-S1", "description": "Stop"}
  ]
}
```

A macro is a group of entities in the page format, with its top-left corner near 0,0. When it is inserted, symbols get the next free tags (parts with the same tag keep one new tag) and terminals the next free number of their strip.

### library/components.json

```json
{
  "components": [
    {"partNo": "3RT2015-1BB41", "manufacturer": "Siemens", "category": "Contactors",
     "description": {"en": "Contactor 3kW, 24VDC coil, 1NO", "tr": "Kontaktör 3kW, 24VDC bobin, 1NA"},
     "specs": "AC-3 7A, S00", "symbol": "contactor_3p"}
  ]
}
```

`partNo` is the key used by the `component` field of symbols. `symbol` is the id of the symbol that normally represents the part.

### Translations: library/translations.json and the project's translations.json

```json
{
  "EMERGENCY_STOP": {"en": "Emergency stop", "tr": "Acil stop"},
  "START": {"en": "Start", "tr": "Başlat"}
}
```

Keys are upper case with `_`. Give every key a text in every project language.

There are two files with the same format:

- `library/translations.json` - **shared** texts that many projects use (e.g. `EMERGENCY_STOP`). Changing one changes it in every project.
- `translations.json` in the project folder - texts that **only this project** uses. A key here comes before a shared key with the same name.

Before adding a key, look for an existing key with the same meaning and use it, so texts are not translated twice. Put a new key in the project file unless other projects will clearly need it too.

A wire number usually names a potential: wires that are connected to each other directly (end on end, or one end on the other wire) get the same number; a wire on the other side of a contact or device gets a new number.

### Layout conventions

- **Kaban's sheets** (follow the sample pages when there are some): the supply lines run across the whole page with an arrow at each end (`ref_continue` at x = 25 and at x = 395.5): on input pages at y = 20 (+24 V) and y = 25 (0 V), on output pages at y = 230 and y = 225. A page shows one PLC card of 16 as one component: an input card at y = 190 (x = 45, the FX5U's own inputs x = 25) with the sensors above it at y = 76.25, an output card at y = 95.5 with the relay coils under it at y = 160; terminals 20 mm apart; the strip's terminal (`terminal_v`) at y = 135.1 on each wire.
- Page numbers of a finished machine never change (its HMI shows page.column in the error help): a new page between two others gets a letter (`012A`).
- Other electrical pages: supply rails are horizontal wires at the top (for example 24V at y = 40) and the return rail at the bottom (0V at y = 240). Each current path is a vertical column; keep columns at least 25 mm apart (60 mm for three-pole devices) so tags and texts do not overlap.
- Three-phase power: rails L1, L2, L3 at y = 40, 45, 50 (N at 55, PE at 60); three-pole devices have their poles 10 mm apart.
- Leave 10 mm of wire between two symbols in the same column.
- Pneumatic pages are drawn from bottom to top: air supply and service unit at the bottom, valves in the middle, cylinders at the top.
- Put a page heading at about (30, 30) with size 4 and bold, and a short function text under each current path (y = 250, size 2.5).
- The PLC on its rail (a page with all cards side by side): `plc_card_...` components (`plc_card_fx5u_64mt`, `plc_card_fx5_16ex`, ...), all with the same `y`, touching each other; `x` is the middle of the card, its width is that of its first rectangle. They carry the tag and `component` of the card on the input / output pages. Analog adapters (`-ADP`) stand left of the CPU.
- A relay or contactor is its coil: `component` and `description` stand at the coil only. Its contacts (`contact_no_s`, `contacts_main_3p`) have the same tag and nothing else; never draw a coil beside main contacts to show whose they are.
- Parts of one device on different pages (a contactor coil and its main contacts) carry the same tag. The program then lists the other parts (page.column, one under the other) beside each of them by itself: do not write page numbers into `description`. Use a different symbol for each part (coil, contacts): copies of the same symbol with the same tag are not listed under each other. Give every device its own tag.
- A potential that continues on another page ends in a reference arrow: symbol `ref_continue` where it leaves the page and where it arrives, both with the same `tag` (the name of the potential or signal, e.g. `24V` or `L1`). The wire ends on the pin of the arrow. The program shows the other page next to each arrow.
