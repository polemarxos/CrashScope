<p align="center"><img src="docs/icon.png" alt="CrashScope icon" width="128"></p>

# CrashScope

[![Build](https://github.com/polemarxos/CrashScope/actions/workflows/build.yml/badge.svg)](https://github.com/polemarxos/CrashScope/actions/workflows/build.yml)
[![Latest release](https://img.shields.io/github/v/release/polemarxos/CrashScope)](https://github.com/polemarxos/CrashScope/releases/latest)

CrashScope finds out why Windows or an app crashed, and tells you what to do about it in plain language. It finds
every crash dump on the PC (blue screens, driver hangs and app crashes), analyzes them with Microsoft's own debugger,
reads the Windows event logs for hardware, disk and power problems, and says whether the cause looks like hardware or
software. It can also show live which program reads and writes which file, like Resource Monitor.

Written in VB.NET (.NET 10, WinForms) for Windows 10 and 11 (x64).

## Screenshots

![Crashes page](docs/screenshots/1-crashes.png)

| Event logs | Live activity |
|---|---|
| ![Event logs page](docs/screenshots/2-event-logs.png) | ![Live activity page](docs/screenshots/4-live-activity.png) |

| Timeline | Ask an AI |
|---|---|
| ![Timeline page](docs/screenshots/3-timeline.png) | ![Ask an AI window](docs/screenshots/5-ask-ai.png) |

*(Screenshots from the self-test on a GitHub Windows runner, a virtual machine, so there are no blue screens in them.)*

## Download

Get `CrashScope-Setup-x.y.z.exe` (installer: own folder, Start menu entry, uninstall from Windows Settings) or `CrashScope-win-x64.zip` (portable: unzip it into a folder of its own). The zip: from the [latest release](https://github.com/polemarxos/CrashScope/releases/latest),
unzip it anywhere and run `CrashScope.exe`. It is a single standalone file (no .NET install needed). It asks for
administrator rights, because the crash dumps, the event logs and the live disk trace need them.

CrashScope updates itself: when a new version is out, a bar at the top offers to install it.

## What it does

### Crashes

- Finds crash dumps in all the places Windows keeps them: `C:\Windows\Minidump`, `C:\Windows\MEMORY.DMP`,
  `C:\Windows\LiveKernelReports` (the GPU or a driver hung but Windows recovered), the Windows Error Reporting folders
  and every user's `CrashDumps` folder. You can also open any `.dmp` file by hand.
- Reads each dump's header right away, so the list already shows the stop code (or the app and its error) before
  anything is analyzed.
- **Analyze with the debugger** runs `cdb !analyze -v` (Microsoft's command-line debugger) on the dump and finds the
  driver or module that caused the crash. *Analyze all* does every dump in one go.
- Explains the result: what the stop code means (about 50 of them are described), who made the blamed driver
  (about 300 driver files are known: graphics, network, storage, antivirus, anti-cheat, RGB/fan tools, virtualization...),
  and step-by-step what to do, with buttons that run or open the fix.
- Gives a **hardware or software** verdict for each crash and for the PC as a whole. Many different stop codes that
  blame Windows itself point at RAM; WHEA and disk errors point at hardware; the same third-party driver every time
  points at that driver.
- Shows the full path of the program that crashed and of the file it crashed in.
- Shows the warnings and errors from the minutes before each crash.
- Deletes old dumps you no longer need (they go to the Recycle Bin).

### Event logs

Reads the System and Application logs for the events that matter for crashes and groups them: unexpected restarts and
power loss (Kernel-Power 41), recorded blue screens, hardware errors (WHEA), disk errors and resets, file system
damage, graphics driver resets (TDR), CPU throttling, low memory, crashed services, failed updates, and app crashes
and hangs (grouped per app). Each group has an explanation, steps and fix buttons, an *Ask AI* button, and, when a
crash dump belongs to it, a button that opens and analyzes that dump.

### Timeline

Puts crashes, restarts, hardware/disk errors and software installs/updates (from Windows' reliability history) on one
list. Crashes that start right after an install or update often come from it.

### Live activity

Shows which program reads and writes which file right now, using the Windows kernel trace (like Resource Monitor's
Disk tab): read and write speed, totals and disk response time. Filter, pause, group by program, and record to a CSV
file. Programs writing more than 10 MB/s are shown in red, more than 1 MB/s in amber. Every program's full path and publisher
(who signed it) are shown; right-click a row to open its file location or Properties, copy paths or search the web for it, and
tick *Hide Windows and Microsoft programs* to see only the rest. A second mode shows every file
read and write, also those served from the cache.

### Fix buttons

Repair system files (SFC), repair the Windows image (DISM), check the disk, test the RAM (Windows Memory Diagnostic),
open Windows Update, optional driver updates, Device Manager, power options, Reliability Monitor, Event Viewer,
startup and recovery settings, or the driver maker's download page. Anything that runs a repair or test asks first.

### Ask an AI

For a crash it can't fully explain, CrashScope makes a ZIP with its findings, the debugger output, the events from
before the crash and a short description of your PC, plus a ready-made prompt (copied to the clipboard). Your user name
and PC name are hidden in the text files if you want; the dump file itself is optional.

- **Online AI** (ChatGPT, Claude, Gemini, Copilot): the best answers, but your crash data is sent to that company.
- **Offline AI**: private, nothing leaves the PC. We recommend [LocalMind](https://github.com/polemarxos/LocalMind),
  which runs AI models on your own PC.

### Report

*Export report* saves one HTML page with the overall verdict, this PC's hardware, every crash with its explanation,
and the event log findings. It opens in any browser and prints well.

## Tools folder

Everything CrashScope downloads goes into a `tools` folder next to `CrashScope.exe`; nothing is installed in Windows.

- `tools\windbg`: Microsoft's debugger. The first analysis downloads it from Microsoft's official WinDbg package
  (only the x64 part; about 150 MB on disk). CrashScope checks that `cdb.exe` carries a valid Microsoft signature before
  using it. If WinDbg/Debugging Tools for Windows from the Windows SDK is already installed, that copy is used.
- `tools\symbols`: debug symbols from Microsoft's symbol server, needed for good kernel analyses. The first analysis
  of a blue screen can take a few minutes while they download.
  On Windows Insider builds Microsoft sometimes hasn't published matching symbols yet; CrashScope then uses what
  the dump itself contains (the error code and the module it happened in) and says so.

Settings, the log and cached analyses are kept in `%AppData%\CrashScope`.

## Privacy

CrashScope only talks to Microsoft (debugger and symbols) and GitHub (update check). Nothing is sent anywhere else.
The AI package is only made when you ask for it, and you decide where it goes.

## No crash dumps?

Windows only writes dumps when *Write debugging information* is on (System > About > Advanced system settings >
Startup and Recovery; *Automatic memory dump* or *Small memory dump*), the page file is on drive C:, and there is
enough free space. If the PC restarts without a blue screen, the Event logs page usually shows why (power loss,
hardware error).

## Building

```
dotnet build CrashScope/CrashScope.vbproj -r win-x64
dotnet test tests/CrashScope.Tests/CrashScope.Tests.vbproj
```

The tests cover the parts that don't need Windows (dump headers, debugger output parsing, the explanations, event
grouping, the timeline, anonymizing, the live activity sums and the update helpers), so they also run on Linux.
Pushing a new `<Version>` in `CrashScope/CrashScope.vbproj` to `main` builds, tests and releases it.
The *Self-test and screenshots* workflow runs the real app on a Windows runner: it makes a crash dump, analyzes it,
watches disk activity and screenshots every page.

## License

MIT. The debugger and symbols are Microsoft's and are downloaded from Microsoft under their own terms.
