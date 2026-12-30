# File Explorer

File Explorer is a lightweight tabbed file manager for Windows.

## What It Is Used For
File Explorer is a fast, tabbed alternative to the default Windows File Explorer, designed for seamless file browsing, directory navigation, and local file management.

---

## Program Features

- **📑 Tabbed Browsing**: Open multiple folders in separate tabs simultaneously.
- **🚀 Lightning Fast**: Optimized directory traversal and file loading.
- **🌙 Modern Dark UI**: Sleek, distraction-free dark interface.
- **📦 Single Executable**: Lightweight, portable design.
- **🗜️ Archives as folders**: open ZIP, RAR and 7z files (including self-extracting `.exe` archives) without extracting them first.
- **🖼️ Rich thumbnails**: images, videos and album art embedded in mp3 / flac / m4a files; a failed thumbnail is retried automatically.
- **⚡ Quick start**: starts with Windows in the background so a folder opens instantly; can be turned off in Settings.
- **💬 Subtitle icons**: `.srt`, `.ass`, `.ssa`, `.sub` and `.vtt` files get their own SRT icon, sized and aligned with the thumbnail of the matching video.
- **🔒 Why a file could not be deleted**: when something is in use or access is denied, File Explorer names the program that is holding it (or the missing permission) instead of a generic error.
- **🎨 Windows 10 / 11 look**: follows your Windows version and accent colour.

---

## Screenshots / Previews

![Preview](docs/screenshots/main-window.png)

---

## How to Use

1. Launch File Explorer.
2. Use tabs to open multiple directories at once.
3. Navigate, copy, move, or manage files effortlessly.

---

## Download & Install

1. Download `Dosya.Gezgini-Setup.exe` (installer) or `Dosya.Gezgini.zip` (portable copy) from the [Releases](https://github.com/mudoss/Dosya-Gezgini/releases) page.
2. The first start registers File Explorer as a selectable default file manager for folders.
3. To go back to Windows Explorer, run `unregister.bat` (or `Dosya Gezgini.exe --unregister`); it also removes the auto-start entry.
4. Runs on Windows 10 and Windows 11 — the .NET Framework 4.x it needs is already part of Windows.

Settings are stored in `%APPDATA%\Dosya Gezgini\ayarlar.ini`.

## Keyboard Shortcuts

| Keys | Action |
|---|---|
| `Ctrl+T` | New tab |
| `Ctrl+W` | Close tab |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous tab |
| `Ctrl+1..9` | Go to tab |
| `Ctrl+Shift+T` | Reopen closed tab |
| `Alt+Left` / `Alt+Right` / `Alt+Up` | Back / forward / up |
| `Backspace` | Up one folder |
| `F2` | Rename (batch for multiple selection) |
| `Del` / `Shift+Del` | Recycle Bin / delete permanently |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / cut / paste |
| `Ctrl+L` | Address bar |
| `Ctrl+F` | Filter |
| `Ctrl+Shift+N` | New folder |
| `F5` | Refresh |
| `Alt+Enter` | Properties |
| Mouse back / forward buttons | Back / forward |

---

## License

File Explorer is licensed under the **PolyForm Noncommercial License 1.0.0** — see [LICENSE](LICENSE) or <https://polyformproject.org/licenses/noncommercial/1.0.0>.

- **Allowed:** personal and other non-commercial use (study, hobby projects, private entertainment, research, non-commercial organizations).
- **Not allowed:** commercial use, commercial distribution, or selling the software.

Copyright (c) 2026 mudoss. For commercial licensing, contact the author.
