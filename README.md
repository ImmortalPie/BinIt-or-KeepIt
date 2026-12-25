<p align="center">
  <img src="assets/app_icon_256.png" alt="BinIt or KeepIt icon" width="96" height="96" />
</p>

<h1 align="center">BinIt or KeepIt</h1>

<p align="center">
  A lightweight, offline Windows desktop app for quickly sorting through large folders of photos one by one — with consistent dark mode, smooth scroll-wheel zoom, automatic fallback decoding for <code>.mpo</code> and non-standard JPEGs, and a safe Recycle Bin review screen.
</p>

---

## Download & Run (Windows 10 / 11)
1. Download **`BinItOrKeepIt.exe`** from the latest [GitHub Release](../../releases/latest).
2. Place it anywhere (for example, straight on your Desktop) and double-click to run.
3. **No installer, Python, or extra runtime required** — it runs completely offline using built-in Windows .NET Framework 4.8 (~135 KB single executable).

---

## Features
- **Foolproof Safety:** Nothing is moved or deleted during sorting. Confirmed items are always sent to the **Windows Recycle Bin** — never permanently deleted.
- **Unified Dark Mode:** Consistent dark theme across the Home picker, Sort screen, Finish & Review grid, Completion screen, modals, tooltips, and scrollbars.
- **EXIF Auto-Rotation & Plain-English Dates:** Sideways phone photos display upright automatically, with a clean *Date Taken* caption beneath each photo.
- **Smooth Scroll-Wheel Zoom & Pan:** Scroll to zoom in/out centered on your cursor (`1.0×`–`6.0×`), drag to pan, and double-click (or press `0` / `R`) to reset.
- **Smart Fallback Decoding:** Fast native loading for normal photos (`.jpg`, `.jpeg`, `.png`, `.webp`, `.heic`, `.bmp`) plus automatic fallback decoding for `.mpo` (Multi-Picture Object, Frame 1), CMYK/truncated/corrupt-header JPEGs, and embedded EXIF thumbnails.
- **Actionable Unreadable File View:** Truly corrupt or `0 KB` files display file size, magic-byte detected type, full path, **Open in System Viewer**, and **Reveal in Folder** buttons — and are flagged with an `Unreadable` warning badge on the Review screen.
- **Session Persistence:** Closing mid-session prompts to review or save progress so you can resume right where you left off.

---

## Keyboard Shortcuts (Sort Screen)

| Key / Input | Action |
|---|---|
| `Left Arrow` / `Right Arrow` | Previous / Next photo (non-destructive) |
| `D` | **Bin It** (mark for deletion & advance) |
| `K` | **Keep It** (mark to keep & advance) |
| `Z` or `Backspace` | **Undo** last triage decision |
| `Scroll Wheel` | Zoom in / out centered on cursor |
| `Drag` (when zoomed) | Pan around photo |
| `Double-click` / `0` / `R` | Reset zoom to `1.0×` |
| `O` | **Open Folder** (highlight file in Windows Explorer) |

---

## Building from Source
Requires Windows 10 or Windows 11 PowerShell (uses the built-in .NET Framework 4.x `csc.exe` compiler — no Visual Studio or SDK downloads needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs a single self-contained `dist\BinItOrKeepIt.exe`.

---
*Note: Built with AI assistance.*
