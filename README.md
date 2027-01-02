# Folio

A Windows PDF reader for studying. Keep a question paper on the left and your notes on the right. Scroll each PDF independently, mark up a passage, and come back to the same page tomorrow.

**[Download Folio 4.10.1 for Windows x64](https://github.com/Lakshhjain/Folio/raw/refs/heads/main/downloads/Folio-4.10.1-Windows.zip)** | [Changes](#changes-in-4101) | [User guide](Readme.txt)

![Folio comparing practice questions and highlighted digital communication notes in split view](docs/folio.png)

## Changes in 4.10.1

- Fixed black strips and stray marks under checkboxes when scrolling or resizing lists in Notes and list tabs. Wrapped tasks keep the checkbox aligned with the first line.

## Changes in 4.10.0

- The list tab and Notes share outlined checkboxes, more room for text and a flat background. Use **List menu** in a tab or **Menu** in Notes for list settings.
- Right-click a task or heading to move it, insert a heading above it or remove it. Press **Shift+F10** in the editor for the same menu.
- Scrolling keeps overlapping rows in place. Folio reuses measurements and formatted previews to reduce work when editing long lists.

## Changes in 4.9.0

- Select text in a list tab to use **Bold**, *Italic*, **Highlight** or **Equation**. In Notes, right-click a selection for the same tools. Click a task to edit its source and press Enter to read the result.
- Paste tasks with Markdown or LaTeX. For example, `- [ ] Derive **maximum SNR** using $\rho_{\max}=\frac{2E}{N_0}$` displays a checkbox, bold text and a stacked fraction. Use `==important==` to highlight a phrase.
- The offline math renderer supports common Greek letters, scripts, fractions, square roots and operators. It accepts `$...$`, `$$...$$`, `\(...\)` and `\[...\]`. Unsupported commands or very wide expressions can fall back to source text.
- Use **Next open** to jump between unfinished tasks. While editing a row, press **Alt+Up/Down** to reorder it or **Ctrl+Enter** to toggle completion.

## Changes in 4.8.0

- Choose **Notes → Open as tab** for a dark page with a large title, outlined checkboxes and wrapping text. Add tasks at the bottom. Click the title to switch lists or use **List menu** for list actions.
- Choose **+ Heading** to add a heading or subheading. You can also paste lines starting with `# Today` or `## Top priorities`. Only tasks count toward progress.
- Right-click a row�s text to insert a heading above it or remove that row. Removing a heading keeps the tasks underneath.

## Changes in 4.7.0

- Long questions wrap as you type and resize the pane. Larger text, row dividers and a progress bar make it easier to work through a list.
- In **Notes** (Ctrl+N), select a list and click **Open as tab**. You can keep multiple lists open, move tabs and reopen them after restarting Folio. Each tab edits the same list you see in Notes.
- Choose **Split** to put a question list beside a PDF. **Ctrl+W** closes the tab and keeps the list.

## Changes in 4.6.0

- Press **Ctrl+N** and choose **+ New list**. Click the list name to switch, or use **Menu** to rename or delete it. Your existing tasks and draft appear in **My tasks**.
- Paste into **Add or paste tasks** with **Ctrl+V**. Each nonblank line becomes a task. Folio also splits inline bullets and consecutive numbered points. Markdown checkboxes such as `- [x] Read chapter 1` keep their completion state.
- **Undo paste** removes the last batch before you change tasks or switch lists. **Clear all** applies only to the selected list. Each list remembers its own draft.

## Changes in 4.5.0

- Press **Ctrl+Shift+T** or click **Reopen closed tab** to bring a PDF back without undoing newer annotations. Repeat for earlier closures during the same session.
- Pick **Pen**, **Highlight** or **Text**, then click the color dot, the size value or the tool again. Choose from 30 swatches or a custom color and drag the 1–48 px slider to preview your changes.
- The highlighter smooths freehand strokes and redraws only the affected area as you move. Hold **Shift** for a straight horizontal highlight.

## Changes in 4.4.0

- Tick a task to cross it off. Untick it to reopen it. **Clear all** asks before removing every task in the list. Your notes and task draft stay intact.
- Press **S** to select PDF text and **Ctrl+C** to copy it. Scanned pages use local Windows text recognition when available.
- Undo and redo tab moves, grouping, tab closures and annotations with **Ctrl+Z** and **Ctrl+Y**.

## Notes and tasks

Press **Ctrl+N** to write notes and manage tasks beside a PDF or image. Hover over the note or checklist to scroll it independently. Slim scrollbars appear when content overflows. Choose **Pop out** to keep your notebook visible while Folio is minimized, then **Dock** to bring it back.

The notebook is shared across tabs and saves automatically. You can also paste a screenshot with **Ctrl+V** to open it in its own tab.

## Get started

1. On Windows 10 or 11 x64, extract the entire ZIP and run `Folio.exe`. Keep `FolioPdfium7999.dll` beside the executable. No installer or account is required.
2. Drag a PDF into the window. Choose **Split** to open a second PDF beside it. Click either pane to direct the toolbar to that document.
3. Choose **Open folder** to list PDFs without opening them all. Drag a file up or down in the sidebar to reorder its open tab too.

### Windows will warn you

Folio isn't code-signed, so Windows will likely show "Windows protected your PC" the first time you run it. Click **More info**, then **Run anyway**. Your browser may also warn when you download it, in which case click **Keep**. Code signing costs money and this is free, so the warnings stay for now.

## Reading and navigation

| Action | Shortcut |
| --- | --- |
| Reopen closed tab | Ctrl+Shift+T |
| Toggle notes and tasks | Ctrl+N |
| Open files or a folder | Ctrl+O or Ctrl+Shift+O |
| Toggle split view | Ctrl+Shift+S |
| Focus the other pane | F6 |
| Jump to a page | Ctrl+G |
| Rotate right or left | Ctrl+R or Ctrl+Shift+R |
| Group two tabs | Drag one tab onto the other |
| Reorder without grouping | Shift+drag |
| Draw a straight highlight | Hold Shift while highlighting |

## Where notes live

Folio keeps your notebook, pasted screenshots, annotations, file paths, and reading positions locally in `%LOCALAPPDATA%\FolioReader`. These files are unencrypted. **Annotations are visible only in Folio.** Sending the original PDF does not include them. Moving or renaming a PDF can break its link to saved notes.

To back up your library, close Folio and copy both the original PDFs and the FolioReader folder. Split view lasts for the current session.

## Build from source

On Windows x64 with .NET Framework 4.8, open Command Prompt in this repository and run `build.cmd`. It compiles `Folio.cs`, `PdfText.cs`, `Selection.cs`, `InkOptions.cs`, `TaskLists.cs` and `TaskFormatting.cs` with the Windows PDF APIs and embeds `Folio.ico`. The resulting executable is `Folio.exe`. The PDFium binary used for text selection comes from [pdfium-binaries](https://github.com/bblanchon/pdfium-binaries). Include [its licenses](PDFium-Licenses/) when redistributing the app.

[Report a bug](https://github.com/Lakshhjain/Folio/issues/new) with your Windows version, the steps to reproduce it, and what you expected. Please keep private documents and personal file paths out of public issues.
