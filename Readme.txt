Folio 4.9.0  |  Windows 10 and 11 x64

If an old taskbar pin still shows a generic icon, unpin it and pin the new Folio.exe.
Close any earlier version, extract the ZIP, and open Folio.exe. Keep your original files where they are. The reader uses the same local session and notes as Folio 2 and 3.

Notes and to-do lists

Click Notes or press Ctrl+N to open the shared notebook beside the reader. Drag the left divider to resize it or the horizontal divider to adjust the task area. On narrow windows the library and notes take turns using the available space.
Hover over Notes or To-do and use the wheel to scroll that section. When content overflows, drag the slim scrollbar or click above or below its handle to move one page. This works in both docked and floating notes.
Type regular notes in the upper area. Your previous checklist and draft are in My tasks. Click + New list to create a named list. Click the list name to switch lists or use the three dots to rename or delete the current list. Folio remembers the last list you opened.
Long questions wrap automatically as you type or resize the panel. Drag the horizontal divider up for more room. In Notes, the blue progress bar shows the fraction of tasks completed.
Click Open as tab next to the list name to work on the full list. This is the same list as in Notes. Use its name menu to open another list in a separate tab. Ctrl+W closes the tab and keeps the list in Notes. Ctrl+Shift+T reopens a closed tab. Open tabs return at the next launch.
In a list tab, click the title to switch lists. Use the three dots beside the title to create, rename, clear or delete a list. Add tasks at the bottom. The footer counts completed tasks.
Choose + Heading to add a heading or subheading. In narrow panes, use H+ or the title menu. Click any heading to edit it. Hover over a row and click its three dots to insert a heading above it or remove the row. Removing a heading keeps the tasks below it.
Type or paste "# Today" for a heading or "## Top priorities" for a subheading, without the quotes. Put each heading on its own line. Headings also appear in Notes and do not count as tasks.
To work through questions beside a PDF, open the list as a tab and click Split to choose the PDF. You can display one list and one document together.
Type a task in Add or paste tasks and press Enter or click + Add. Paste text with Ctrl+V or right-click and choose Paste. Each nonblank line other than a heading becomes a task. Folio also separates inline bullets and consecutive numbered points such as 1) Read 2) Revise. Checked boxes such as [x] stay checked. A plain paragraph without list markers becomes one task.
Use Undo paste in the footer to remove the last batch before you edit tasks, import again or switch lists. Pasting a list keeps your draft. Pasting a single unmarked line into existing text edits that text.
Click a task to edit it, tick to cross it off or untick to reopen it. Use the small cross in Notes or the row menu in a tab to remove one task. Clear all asks before removing tasks and headings in the selected list only. It keeps your notes, other lists and current draft.
Click Pop out for a separate window that stays available when the reader is minimized. Click Dock to bring it back. Closing the notes window hides it. Exiting Folio closes both windows.
Folio saves this notebook automatically across all tabs in %LOCALAPPDATA%\FolioReader\notebook.xml. This plain text XML file is unencrypted. Nothing is added to the PDF.
The main window now supports native taskbar minimization.

Formatting tasks

Click a task to edit the original text. Press Enter or click away to see the formatted task in Notes or in its tab. In the new task field, press Enter to add the task.
Select words and use the toolbar in a list tab, or right-click selected text. Ctrl+B makes **bold** text, Ctrl+I makes *italic* text, Ctrl+Shift+H adds ==highlighting==, and Ctrl+Shift+E adds an equation. Use the same command to unwrap a selection. The right-click menu also offers code and strikethrough.
Paste a list with Markdown and math, for example
# Revision
- [ ] Derive **maximum SNR** for a ==matched filter== using $\rho_{\max}=\frac{2E}{N_0}$.
- [ ] Review $x^2$ and $\sqrt{x}$.
Use $...$, $$...$$, \(...\) or \[...\] for equations. The offline renderer supports common symbols, Greek letters, fractions, square roots, integrals, superscripts and subscripts. It handles a subset of LaTeX. Unsupported commands and very wide formulas can appear as source. No external TeX software is needed.
While editing a task, use Alt+Up or Alt+Down to move the row and Ctrl+Enter to toggle completion. The row menu in a tab also has move commands. Next open jumps between unfinished tasks.

Selecting PDF text

Choose Select or press S, drag across text, then press Ctrl+C. Double-click a word to select it. Scanned pages use Windows text recognition when available. Recognition can make mistakes. Keep FolioPdfium7999.dll beside Folio.exe and retain the PDFium-Licenses folder when sharing Folio.

Images and paste

Press Ctrl+V in the reader to open copied files or a screenshot in a tab. Use Win+Shift+S to capture a region first. Pasting does not stamp an image onto a file. Copied files stay in their original location. Screenshots and other clipboard images are saved as local PNGs in %LOCALAPPDATA%\FolioReader\Pasted and remain there after closing a tab. Delete unwanted captures from that folder when you no longer need them.

Ctrl+O, drag and drop, folders and split view accept PDF, PNG, JPEG, BMP, GIF, TIFF and WebP (requires a Windows WebP codec). Only the first frame is shown. Images fit the pane at 100%. Ctrl+0 resets zoom.

Two files side by side

Open the first file. Click Split at the top or press Ctrl+Shift+S and select an open tab or browse for another file. You can also right-click another tab or sidebar file and choose Open side by side.
Click a pane title or press F6 to change focus. The blue title marks the pane controlled by the toolbar. Each document has independent scrolling, zoom, rotation and annotation history. Drag the central divider to resize the panes.
Selecting another tab replaces the focused document. Unsplit keeps the focused document visible and leaves the other tab available. Closing either tab keeps the remaining document visible. Split view lasts for the current session.

Library

Click Open folder for the Windows Explorer picker, press Ctrl+Shift+O or drop a folder into the reader. Folio lists PDFs and images directly inside that folder. It does not scan nested folders. The list stays available after you close the tabs. Use the three dots and Refresh folder to pick up additions and removals.
Drag a file up or down inside a sidebar group, or right-click it to move up, down, to the top or to the bottom. The open tabs follow that order, and closed files stay closed. Folder refresh preserves the order and appends new PDFs. Files on disk are unchanged.
Click a group in the sidebar to browse filenames. Click one filename to open just that document. Use the three dots and Open all as tabs when you want all the tabs. Only documents on screen render visible pages.
Use + Group to collect individual files without opening them. Group all saves your current open tabs together. Ctrl+O opens individual files immediately.
Close subject tabs keeps the saved group in the library. Only the last active tab is loaded on restart if you left tabs open.

Tabs

Press Ctrl+Shift+T to reopen the last closed tab, even after drawing or moving a tab. Repeat to restore earlier closures in this session. You can also click Reopen closed tab at the bottom of the reader, right-click a tab, or open the tabs menu. When you close a group of tabs together, they reopen together.

Undo (Ctrl+Z) and Redo (Ctrl+Y or Ctrl+Shift+Z) cover tab moves, grouping, sidebar reordering, closing tabs and annotations in the active document. Hover over either arrow to see the next action. A dimmed arrow means there is nothing to undo or redo. Undoing a close restores the original tab positions, including a split view. Folio remembers up to 100 tab actions until you exit. Annotation history follows each document when you switch tabs.
Tab titles wrap to show the entire filename. Use the wheel or arrows to browse the remaining tabs.
Hold Shift and drag to reorder tabs without creating a group. Use Ctrl+Shift+Page Up or Page Down, or right-click a tab and choose Move left or Move right.
Drag onto the middle of a tab to create or join a group. Drop near an edge to reorder. Drag a group label to move the group. Click a label to fold or expand it. Right-click it to rename.
Pull a grouped tab 18 to 40 pixels right and release when the outline disappears to detach it. Dragging down onto the drawing toolbar also detaches it. A linked folder keeps its source list when you move a tab. A manually created group updates its membership. Press Esc to cancel a drag.
Use the arrows or mouse wheel to scroll tabs. Middle-click or use the close icon to close a tab. Double-click blank space in the black top bar to maximize or restore the window.
The page button shows the current layout. Click it to alternate between one and two columns. Use the circular arrows beside it to rotate the view right (Ctrl+R) or left (Ctrl+Shift+R). Rotation is saved per file in Folio and leaves the original file unchanged.
Page navigation, zoom and page layout are on the upper toolbar. Click the palette icon to switch between charcoal and near-black backgrounds. Folio remembers the setting. The page image resolution is capped at high zoom to limit memory use.

The app restores open tabs on launch. Select Open at Windows sign-in in the sidebar if you want automatic launch. Uncheck before moving or removing the executable.

Keep the files in their original locations. To back up your library, copy the original files and the folder %LOCALAPPDATA%\FolioReader with the app closed. Session and annotation XML files are local and unencrypted. Annotations appear only in Folio. Moving, renaming or replacing a file can disconnect or misalign its notes.

Select Pen, Highlight or Text. Click the colour dot, the size value or the active tool again to open the palette. Choose a dot or Custom, then drag the slider from 1 to 48 px. The preview updates as you drag. Click outside to dismiss the palette.

The flat-ended highlighter tints the page while keeping black text black. Pen and Highlight have separate colours and sizes. Hold Shift while drawing for horizontal lines. Text adds a single line. Erase removes a whole annotation. Hand or middle-drag pans. Ctrl+wheel zooms, click the percentage to reset. Ctrl+G then Enter jumps to a page. Ctrl+Tab cycles tabs and Ctrl+W closes one.

Source included. Run build.cmd from this directory in a command prompt to rebuild on Windows x64 with .NET Framework 4.8. The development test harness is disabled in the default build.
