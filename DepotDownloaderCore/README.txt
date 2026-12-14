DepotDownloader source (embedded)
=================================

These files are based on the official SteamRE DepotDownloader v3.4.0 source,
embedded into this application so the download engine can be reused in-process
(no separate console executable).

- Source: https://github.com/SteamRE/DepotDownloader (tag DepotDownloader_3.4.0)
- License: GPL-2.0 (see LICENSE in this folder)

Local modifications:
- Program.cs / AnsiDetector.cs / NativeMethods are not included (console-only
  entry points).
- Ansi.cs is replaced with a small progress reporter that emits
  "[PROGRESS] <downloaded> <total> <compressedBytes>" lines for the GUI to
  parse.
- PlatformUtilities.cs is a minimal stub (SetExecutable is a no-op on Windows).
- ConsoleAuthenticator.cs: added an Override hook so the GUI can supply Steam
  Guard codes / confirmations instead of console input.
- DownloadConfig.cs: added SkipAppConfirmation (only used in console mode).
- Steam3Session.cs: login reworked for the GUI - QR challenge links are raised
  as a QrCodeReady event and rendered as PNG; added SubmitSteamGuardCodeAsync so
  the UI can submit the code while waiting for mobile-app confirmation.
- ContentDownloader.cs: added IsLoggedOn / CurrentSteam3 accessors for session
  reuse, and CancellationToken support in DownloadAppAsync / DownloadSteam3Async
  so the GUI's Cancel button aborts an in-progress download. Also dispose the
  chunk-download FileStreams when a download is cancelled or aborted (they were
  left open, so deleting the voice pack afterwards failed with error 124).
- Aside from the hooks above, the actual download algorithms are unchanged.

If you redistribute this application, keep LICENSE and make the corresponding
source (including these modifications) available, as required by GPL-2.0.
