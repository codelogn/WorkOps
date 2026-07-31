# Spreadsheet

WorkOps spreadsheets are Excel-like free-form grids with multiple sheet tabs. Data is stored on the link; only non-empty cells are persisted. The window uses WorkOps's dark chrome with an Excel-like **File** menu and **Home / Insert / Data** ribbon tabs.

## Open a spreadsheet

- From the main window, create or open a Spreadsheet link
- From the Control Bar, click **Spreadsheet**
- Or use this shortcut: [Open a new spreadsheet](winwork:action/open-spreadsheet)

## File menu

**File** (menu bar): Save, Import CSV…, Export CSV / Excel / PDF, Close.

## Ribbon tabs

| Tab | Groups |
|-----|--------|
| **Home** | Undo/Redo, Clipboard (Paste/Cut/Copy), Editing (Fill↓ / Fill→, Clear), Find + Replace, Save |
| **Insert** | Cells (+/− Row/Col, Move), Sheet (+ Sheet, Rename, Delete) |
| **Data** | Sort A→Z / Z→A, Clear Filters, Import CSV, Export |

## Editing tips

- **Undo / Redo** — **Ctrl+Z** / **Ctrl+Y** (about 20 steps on the active sheet).
- **Find** — **Ctrl+F** focuses Find on the Home ribbon (Enter = next, Shift+Enter = previous).
- **Replace** — **Ctrl+H** opens Find and Replace (Replace All on the active sheet).
- **Fill Down / Right** — **Ctrl+D** / **Ctrl+R**.
- **Import** — File → Import CSV… or Data ribbon; paste TSV from Excel into the current cell.
- **Selection** — **Shift+Space** selects the row; **Ctrl+Space** selects the column; **Ctrl+Home** goes to A1.
- **Arrow keys** — move between cells with **Left/Right/Up/Down** once the caret is at the edge of the cell's text (e.g. press Left again at the start of the text, or Right at the end); this lets you still move the caret within a cell's text before it navigates away.
- **Status bar** — Count / Sum / Avg for numeric cells in a multi-cell selection, or the active column.
- **Multi-line cells** — **Shift+Enter** inserts a new line; **Enter** commits and moves down.
- **Column filters** — click ▽ on a column header; pick values / (Blanks).
- **Sheet tabs** — **＋** immediately after the last tab adds a sheet; right-click a tab for Rename / Insert / Duplicate / Delete / Move. Double-click a tab to rename.

## Related

- [Search](winwork:topic/search)
- [Troubleshooting](winwork:topic/troubleshooting)
