DepotDownloader source (embedded)
=================================

These files are the official SteamRE DepotDownloader v3.4.0 source, embedded
into this application so the download engine can be reused in-process (no
separate console executable).

- Source: https://github.com/SteamRE/DepotDownloader (tag DepotDownloader_3.4.0)
- License: GPL-2.0 (see LICENSE in this folder)

Local modifications:
- Program.cs / PlatformUtilities.cs / AnsiDetector.cs / NativeMethods are not
  included (console-only entry points).
- Ansi.cs is replaced with a small progress reporter that emits
  "[PROGRESS] <downloaded> <total>" lines for the GUI to parse.
- PlatformUtilities.cs is a minimal stub (SetExecutable is a no-op on Windows).
- No download logic was changed.

If you redistribute this application, keep LICENSE and make the corresponding
source (including these modifications) available, as required by GPL-2.0.
