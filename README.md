# Dosya Gezgini

**Dosya Gezgini** (*"File Explorer"*) is a lightweight, fast tabbed file manager for Windows 10/11 and a drop-in replacement for Windows Explorer.
It is written in C# on .NET Framework 4.x (WinForms) and compiles to a single native executable with the compiler that ships with Windows — no .NET runtime download, no NuGet restore during a normal build, no background services.

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)
![.NET](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4)
![License](https://img.shields.io/badge/license-MIT-green)

## Screenshot

![Main window](docs/screenshots/main-window.png)

## Features

- **Tabs** — `Ctrl+T` new tab, `Ctrl+W` close, `Ctrl+Tab` / `Ctrl+Shift+Tab` cycle, `Ctrl+1..9` jump, `Ctrl+Shift+T` reopen a closed tab; session and open tabs are restored on the next start.
- **A real Explorer replacement** — registers itself as the handler for folders, Drives, *This PC* and `Win+E`, with *Open*, *Open in new window* and *Open in Explorer* verbs. `--unregister` puts Windows Explorer back as the default.
- **Archives without external tools** — browse inside ZIP, RAR and 7z archives like a folder, extract here / to a folder / to separate folders, extract a selection next to the archive, and *Compress to ZIP*. Archives are handled by [SharpCompress](https://github.com/adamhathcock/sharpcompress), embedded in the EXE; encrypted archives ask for the password.
- **Views and sorting** — extra-large / large / medium / small icons, list, details, tiles and content views; sort by name, size, type or date; group by; column layout is remembered.
- **Preview pane and thumbnails** — optional preview pane next to the file list, image and document thumbnails, and Windows 10 / Windows 11 icon sets.
- **Fast folder handling** — folder sizes, hidden files and extensions toggles, live filter (`Ctrl+F`), refresh (`F5`), address bar (`Ctrl+L`), mouse back/forward buttons, Backspace up one level.
- **File operations** — copy, cut, paste, delete to the Recycle Bin (`Del`) or permanently (`Shift+Del`), rename (`F2`; batch rename for multiple items), new folder (`Ctrl+Shift+N`), new text document, *Create shortcut*, Properties, *Open with…*, *Open in terminal* / PowerShell / Command Prompt, *Run as administrator*.
- **Undo** — deleted and renamed items can be restored from the *Undo* command.
- **Quick access and sidebar** — pin favourite folders, one-click *This PC*.
- **Native look** — follows Windows light/dark mode, accent colour and the Windows 10 / Windows 11 window style.
- **English & Turkish UI** — chosen automatically from the Windows display language.
- **Quick start** — optionally stays resident in the background so a folder opens instantly; launching the app again just hands the path to the running window.
- **Shell menu integration** — optional clean context menu entries (`ShellMenu.cs`).
- **Built-in updater for SharpCompress** — checks GitHub releases / NuGet for a newer 0.50.x version and updates the DLLs beside the EXE (old DLLs kept as `.bak-<version>`).
- **Settings** — stored in `%APPDATA%\Dosya Gezgini\ayarlar.ini`.

## Download

Grab the latest **`Dosya.Gezgini-Setup.exe`** or the portable **`Dosya.Gezgini.zip`** from the [Releases](https://github.com/mudoss/Dosya-Gezgini/releases) page.

*(GitHub replaces spaces in release asset names with dots; inside the ZIP and in the build output the files keep their original names: `Dosya Gezgini.exe`, `Dosya Gezgini-Setup.exe`.)*

### Installer (`Dosya.Gezgini-Setup.exe`)

A single EXE that carries both the application and the setup. Run it (it asks for administrator rights):

- choose the installation folder (default `C:\Program Files\Dosya Gezgini`),
- optional: create a Desktop shortcut, add a Start menu shortcut, make Dosya Gezgini the default file manager,
- it extracts `Dosya Gezgini.exe` and the dependency DLLs and registers an uninstall entry in *Apps & features*.

Uninstall from *Apps & features*, or run `Kaldir.exe --uninstall` in the install folder. Uninstalling restores Windows Explorer as the default and removes the auto-start entry.

### Portable (`Dosya.Gezgini.zip`)

Extract the archive and run `build.bat` once (it downloads SharpCompress from NuGet — internet needed), then run `Dosya Gezgini.exe`. The portable edition needs no installation; `unregister.bat` undoes the Explorer registration and auto-start.

To build the installer from the same folder, run `build-setup.bat` — it builds `Dosya Gezgini.exe` and then `Dosya Gezgini-Setup.exe`.

## Requirements

- Windows 10 or Windows 11 (x64)
- .NET Framework 4.x (preinstalled on Windows 10/11) with its `csc.exe` compiler — the batch files find it automatically
- Internet access on the first build, to fetch SharpCompress from NuGet

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| `Ctrl+T` | New tab |
| `Ctrl+W` | Close tab |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous tab |
| `Ctrl+1…9` | Jump to tab |
| `Ctrl+Shift+T` | Reopen the last closed tab |
| `Alt+←` / `Alt+→` / `Alt+↑` | Back / Forward / Up |
| `Backspace` | Up one folder |
| `Ctrl+L` | Focus the address bar |
| `Ctrl+F` | Filter this folder |
| `Ctrl+Shift+N` | New folder |
| `F2` | Rename (batch rename with multiple items selected) |
| `Del` / `Shift+Del` | Delete to Recycle Bin / delete permanently |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / Cut / Paste |
| `Alt+Enter` | Properties |
| `F5` | Refresh |

Mouse back / forward buttons work too.

## Command-line switches

| Switch | Effect |
| --- | --- |
| `--register` | Register as the default file manager and notify the shell |
| `--unregister` | Undo the registration, remove the auto-start entry |
| `--background` | Start in the background (resident for quick start) |

## Build from source

```bat
build.bat
```

Compiles `src\*.cs` with the .NET Framework 4.x `csc.exe`, embeds SharpCompress and its dependencies plus the Win10/Win11 icon sets, and produces `Dosya Gezgini.exe`.

```bat
build-setup.bat
```

Builds the application and then the installer (`Dosya Gezgini-Setup.exe`).

The GitHub Actions workflow (`.github/workflows/build.yml`) runs the same steps on every push to `main` and uploads the binaries as artifacts.

## Project layout

| File | Purpose |
| --- | --- |
| `src/Program.cs` | Entry point, single instance / IPC hand-off, Explorer registration, auto-start |
| `src/MainForm.cs` | Main window: tabs, navigation, command bar, menus |
| `src/FilePane.cs` | The file list of a tab: virtual list, views, sorting, grouping, drag & drop |
| `src/FileSystem.cs` | File system access for local folders and archive contents |
| `src/FileOps.cs` | Copy / move / delete / rename jobs, extraction, compression, undo |
| `src/ArchiveHandle.cs` | ZIP / RAR / 7z reading and extraction via SharpCompress |
| `src/Controls.cs`, `src/Theme.cs`, `src/Dialogs.cs` | Custom controls, theming, dialogs |
| `src/Settings.cs` | Settings persistence (`ayarlar.ini`) |
| `src/ShellMenu.cs` | Shell context menu integration |
| `src/Thumbs.cs`, `src/Icons.cs`, `src/PicIcons.cs` | Thumbnails, icon lookup, Win10/Win11 icon sets |
| `src/Updater.cs` | SharpCompress version check and update |
| `src/Native.cs` | Win32 interop |
| `setup/Setup.cs` | Installer and uninstaller window |
| `getsharp.ps1` | Downloads SharpCompress + dependencies from NuGet into `lib\` |
| `build-setup.bat`, `unregister.bat` | Build the installer, undo the registration |
| `README.txt` | Short plain-text readme shipped inside the ZIP |

## Credits

- [SharpCompress](https://github.com/adamhathcock/sharpcompress) (MIT) — archive support, downloaded at build time.

## License

[MIT](LICENSE) — free to use, modify and redistribute.
