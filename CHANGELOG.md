# Changelog

## v1.1.0 — Move-to-Folder Sidebar & Update Checker
- **Optional "Move to Folder" Sidebar:** Collapsible right-hand **Sort into Folders** sidebar on the Sorting screen with large single-selection checkboxes, **+ Add Folder** (existing or new folder picker), per-row remove from list (never deletes folders on disk), and persistent saved folder list across sessions.
- **Smart Per-Photo Move Workflow:** Ticking a folder applies only to the current photo, auto-keeps on `Keep It` / `K` / `Right Arrow`, clears on `Bin It` / `D`, and restores cleanly on **Go Back / Undo** (`Z` / `Backspace` / `Left Arrow`) as well as saved session resume.
- **Non-Destructive Review & Safe Moves:** No files are moved until final confirmation on the Review screen, which now displays move counts, per-folder thumbnail previews (with click-to-toggle **Move** / **Staying** and a **Hide / Show previews** toggle), and dynamic confirmation buttons (**Move [X] Photos to Recycle Bin**, **Move [M] Photos to Chosen Folders**, or **Confirm & Organise Photos**).
- **Safe Move Execution:** Cross-drive safe file moving with automatic conflict numbering (`IMG_1234 (1).jpg`) so existing files are never replaced, plus polite Completion notices if a destination folder can no longer be found.
- **Built-in Update Checker:** Added version label (`v1.1.0`) and **Check for Updates** button on the Home screen, silent non-blocking launch check against GitHub Releases (using built-in .NET networking with no extra dependencies), and plain-English dark dialogs.

## v1.0.0 — Initial Release
- Portable single-file Windows desktop executable (`BinItOrKeepIt.exe`, ~135 KB, zero external dependencies, Per-Monitor V2 DPI aware).
- Unified dark theme across Home, Sort, Finish & Review, Completion, modals, scrollbars, tooltips, and Windows titlebar.
- Folder picker remembering last parent folder, optional subfolder toggle, natural filename sorting, and video count summary.
- EXIF orientation auto-rotation, plain-English Date Taken caption, and background preloading of upcoming photos.
- Cursor-centered scroll-wheel zoom (`1.0×`–`6.0×`), click-drag panning, and double-click / `0` / `R` reset.
- Non-destructive `Left` / `Right` navigation, `D` (Bin It), `K` (Keep It), `Z` / `Backspace` (Undo stack), and `O` / bottom-right **Open Folder** (`explorer.exe /select`).
- Multi-tier fallback decoder for `.mpo` (Frame 1), truncated/corrupt-APPn/CMYK JPEGs, misnamed formats, and embedded EXIF thumbnails.
- Actionable dark error card with file size, magic-byte MIME detection, full path, **Open in System Viewer**, and **Reveal in Folder**.
- Dark Finish & Review thumbnail grid with click-to-toggle Keep, amber `Unreadable` warning badges, safe Windows Recycle Bin deletion, and session resume persistence.

---
*Note: Built with AI assistance.*
