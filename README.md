# Folio

A Windows PDF reader for studying. Keep a question paper on the left and your notes on the right. Scroll each PDF independently, mark up a passage, and come back to the same page tomorrow.

**[Download Folio 4.1 for Windows x64](https://github.com/Lakshhjain/Folio/raw/refs/heads/main/downloads/Folio-4.1-Windows.zip)** · [Release notes](https://github.com/Lakshhjain/Folio/releases/tag/v4.1) · [User guide](Readme.txt)

![Folio comparing practice questions and highlighted digital communication notes in split view](docs/folio.png)

## Get started

1. On Windows 10 or 11 x64, extract the ZIP and run `Folio.exe`. No installer or account is required.
2. Drag a PDF into the window. Choose **Split** to open a second PDF beside it. Click either pane to direct the toolbar to that document.
3. Choose **Open folder** to list PDFs without opening them all. Drag a file up or down in the sidebar to reorder its open tab too.

## Reading and navigation

| Action | Shortcut |
| --- | --- |
| Open PDFs or a folder | Ctrl+O or Ctrl+Shift+O |
| Toggle split view | Ctrl+Shift+S |
| Focus the other pane | F6 |
| Jump to a page | Ctrl+G |
| Rotate right or left | Ctrl+R or Ctrl+Shift+R |
| Group two tabs | Drag one tab onto the other |
| Reorder without grouping | Shift+drag |
| Draw a straight highlight | Hold Shift while highlighting |

## Where notes live

Folio keeps annotations, file paths, and reading positions locally in `%LOCALAPPDATA%\FolioReader`. These files are unencrypted. **Annotations are visible only in Folio.** Sending the original PDF does not include them. Moving or renaming a PDF can break its link to saved notes.

To back up your library, close Folio and copy both the original PDFs and the FolioReader folder. Split view lasts for the current session.

## Build from source

On Windows x64 with .NET Framework 4.8, open Command Prompt in this repository and run `build.cmd`. It compiles `Folio.cs` with the Windows PDF APIs and embeds `Folio.ico`. The resulting executable is `Folio.exe`.

[Report a bug](https://github.com/Lakshhjain/Folio/issues/new) with your Windows version, the steps to reproduce it, and what you expected. Please keep private documents and personal file paths out of public issues.
