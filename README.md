# Dosya Gezgini

A lightweight, fast tabbed file manager for Windows 10/11 and a drop-in replacement for Windows Explorer, written in C# on .NET Framework 4.x (WinForms).

![Main window](docs/screenshots/main-window.png)

## Features

- Tabs (`Ctrl+T`, `Ctrl+W`, `Ctrl+Tab`, `Ctrl+1..9`, `Ctrl+Shift+T`), session restore
- Registers itself for folders, drives, *This PC* and `Win+E`; `--unregister` puts Explorer back
- Browse and extract ZIP, RAR and 7z archives without external tools (SharpCompress embedded); *Compress to ZIP*
- Icon, list, details, tiles and content views; sorting, grouping, live filter, preview pane, thumbnails
- Copy / cut / paste, Recycle Bin or permanent delete, batch rename, new folder, shortcuts, *Open with…*, terminals, *Run as administrator*, Undo
- Follows Windows light/dark mode, accent colour and the Windows 10 / Windows 11 window style
- English and Turkish interface

## Download

From the [Releases](https://github.com/mudoss/Dosya-Gezgini/releases) page:

- **`Dosya.Gezgini-Setup.exe`** — installer (administrator): shortcuts, uninstall entry, default file manager option.
- **`Dosya.Gezgini.zip`** — portable source package: run `build.bat` once (downloads SharpCompress), then `Dosya Gezgini.exe`.

## Build

```bat
build.bat
```

compiles `src\*.cs` with the .NET Framework 4.x `csc.exe` into `Dosya Gezgini.exe`; `build-setup.bat` also builds the installer.

## License

[MIT](LICENSE)
