# Changelog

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
