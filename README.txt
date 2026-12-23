DOSYA GEZGINI
=============

Build    : double-click build.bat (the first time it downloads SharpCompress from nuget.org,
           so an internet connection is needed).
           Output: "Dosya Gezgini.exe" (single file, RAR/7z/ZIP support embedded).
           If you run it as administrator it also precompiles with ngen (the first start is faster).
Setup    : double-click build-setup.bat to also build "Dosya Gezgini-Setup.exe".
Uninstall: unregister.bat (makes Windows Explorer the default again, removes the auto-start entry).
Settings : %APPDATA%\Dosya Gezgini\ayarlar.ini

Quick start: the program starts with Windows in the background (invisible). When you open a folder,
the second process only tells the existing window and exits. Can be turned off in
Settings > "Stay in the background for quick start".

Shortcuts: Ctrl+T new tab, Ctrl+W close, Ctrl+Tab / Ctrl+Shift+Tab switch tab, Ctrl+1..9,
Ctrl+Shift+T reopen closed, Alt+Left/Right/Up, Backspace up one folder, F2 rename (batch for
multiple selections), Del recycle bin, Shift+Del delete permanently, Ctrl+C/X/V, Ctrl+L address,
Ctrl+F filter, Ctrl+Shift+N new folder, F5 refresh, Alt+Enter properties, mouse back/forward buttons.
