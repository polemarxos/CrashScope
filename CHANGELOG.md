# Changelog

## 1.4.0

- New: a search box at the top that searches the crashes and the event logs at once: program names, paths, drivers, stop and error codes, the explanations, the debugger output and the full text of every event. Every word must appear, in any order. The tabs show how many match; Esc clears it.
- Removed the Live activity page (live disk reads and writes). CrashScope is now only about crashes, so it is smaller and starts no kernel trace.

## 1.3.2

- New installer, `CrashScope-Setup-1.3.2.exe`: puts CrashScope in its own folder (only for you, no administrator needed for the install), with a Start menu entry and an uninstaller. The zip is still there; both update themselves.

## 1.3.1

- Fixed: when the debugger has no matching Windows symbols (common on Windows Insider builds), its placeholder results ("ntdll.wrong.symbols.dll", a fake stop code) are ignored. CrashScope uses what the dump itself says: the real error code and the module the crash happened in, and notes that a later re-analysis may give more detail.
- Fixed: app crashes no longer show a "Stop code".

## 1.3.0

- Live activity: the full path and the publisher (who signed it) of every program, also shown when you hover over a row.
- Live activity: right-click a row to open the program's file location, its Properties, copy its path, open the folder of the file being written, copy the file path, or search the web for the program.
- Live activity: "Hide Windows and Microsoft programs" so other programs stand out.
- "System" is shown as "System (Windows)" with an explanation of what it writes, and rows without a file name say why.

## 1.2.0

- Event logs page: "Ask AI..." for any event (a ZIP with every occurrence, the events before the last one and your PC's details, plus a prompt), like on the Crashes page.
- Event logs page: "Analyze the crash dump" / "Open the crash dump" when a dump belongs to the event (an app's own crash dumps, blue screens around an unexpected restart, driver hangs around a graphics driver reset).
- The window and taskbar use the full multi-size icon, so the taskbar shows the chosen design sharply.

## 1.1.0

- Shows the full path of the program that crashed, and of the file it crashed in.
- The app icon is the chosen design at every size (small sizes used a simplified version before).
- Fixed: when the debugger had no matching symbols, crashes were listed as "ntdll.wrong.symbols.dll crashed"; the real program is now taken from the dump itself.
- Fixed: an unpainted white block at the right end of list headers in the dark theme.

## 1.0.0

- Finds crash dumps everywhere Windows keeps them (blue screens, driver/GPU hangs, app crashes) and reads their
  stop code or error right away.
- Analyzes dumps with Microsoft's debugger (downloaded once into the tools folder) and explains the result in plain
  language: what happened, which driver or module is to blame and who made it, and what to do.
- Hardware or software verdict for each crash and for the whole PC.
- Event logs page: unexpected restarts, hardware (WHEA) and disk errors, graphics driver resets, app crashes and more,
  grouped and explained, with fix buttons (SFC, DISM, disk check, memory test, Windows Update, Device Manager...).
- Timeline of crashes, errors, installs and updates; the events from the minutes before each crash.
- Live activity: which program reads and writes which file right now, with filter, pause, grouping and CSV recording.
- Ask an AI: a ZIP and prompt for online AI or offline AI with LocalMind, with your user and PC name hidden.
- HTML report, deleting old dumps, self-update from GitHub.
