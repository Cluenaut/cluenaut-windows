# Cluenaut tray app

The Windows tray app of Cluenaut: it captures puzzle-game screenshots and uploads them. It
only captures and sends; annotating and browsing belong to the web app, which is the server's.
In these documents "the app" means this tray app, and "the web app"
always says so.

## Read first

| File | What to read |
| --- | --- |
| `docs/SPEC.md` | What the tray app does, with its values |
| `docs/PLAN.md` | The technical approach, the tasks and where they stand, and the findings of the capture spike |

- The documents are the only source for behaviour, values and tasks. If this file disagrees, they
  win.
- If the code needs to differ from them, say so and agree the change before editing either one.
- Don't copy the server's values, such as limits, tiers and ports, into these documents, so that a
  change there leaves them true.
- Record the findings in `docs/PLAN.md`, and tick its tasks as they are verified.

## Stack

- C# on .NET 10 LTS, on Windows 11 for development. Work on a Windows PC. The app supports
  Windows 10 1903 or later. It is two processes: the tray process (Windows Forms for the icon and
  Win32, no WPF and no WinUI) and the window process (WinUI 3, started by the tray when the user
  opens the window, exiting when it closes). They talk over a per-user named pipe, `TrayLink` in
  `src/Cluenaut.Shared/`.
- The approved packages are SkiaSharp, for resizing and lossy WebP, `Microsoft.WindowsAppSDK`, for
  the window process, `System.Security.Cryptography.ProtectedData`, for DPAPI, and xUnit, for tests.
  Ask before adding any other.
- The sign-in is our own code, without an OAuth library. Direct3D, DXGI and capture interop use
  hand-written declarations. The plan says why.

## Rules that must hold

- Capture only when the user presses the hotkey: never on a timer or at the server's request.
- Use only operating system capture. Never inject into or read a game process.
- Never log device tokens, sign-in codes or PKCE verifiers. Store the token encrypted with DPAPI.
- Never read or commit secrets.
- Write only the compressed image of a capture, with its details, to the captures folder the user
  chose. The uncompressed frame never reaches the disk. The spike harness saves its own test
  captures.
- Never delete a capture except when the server confirms it or the user asks: not on
  disconnecting, a refused token, or connecting another account.
- Never fall back to another folder when the chosen captures folder is unavailable.

## Working notes

- Reuse `src/Cluenaut.Capture` for capture, conversion and compression.
- Test sign-in against the live server, or a local one built with
  `-p:ServerAddress=http://localhost:8050`, which must be reachable from the PC.
- The window decides nothing: it shows what the tray sends. After changing the window's packages,
  check that it still opens.

## Commands

- `dotnet build -c Release`: build the solution.
- `dotnet test -c Release`: run the tests.
- `make run`, or `dotnet run -c Release --project src/Cluenaut.Tray`: run the tray app. Quit
  it from its tray icon; while it runs, it locks the files the build replaces. It uploads to the
  real server; add `-p:ServerAddress=http://localhost:8050` to the `dotnet` command to build for a
  local one. The tray app is a `WinExe`: started this way, its console output is empty.
- `dotnet run -c Release --project src/Cluenaut.Tray -p:Version=0.0.1`: test the new version
  notice, by running as a version older than the server's latest. It needs a connected PC, and
  waiting captures upload as in any run.
- `dotnet run -c Release --project spike/Cluenaut.CaptureSpike -- --hotkey F12`: run the
  capture harness. It saves to `%LOCALAPPDATA%\Cluenaut\spike-captures`. Measure times in
  Release.
- `dotnet publish src/Cluenaut.Tray -c Release -p:Version=1.2.0 -o publish`: the package
  folder, with both programs side by side. `docs/PLAN.md` says what CI does with it, how versions
  are set and which runtimes the PC needs.
- `ISCC installer\Cluenaut.iss /DAppVersion=1.2.0 /DPublishDir=../publish /DOutputDir=../package`:
  build the Inno Setup installer from `publish` (pinned to Inno Setup 6.4.3).

## Layout

- `docs/`: the specification and the plan.
- `installer/`: the Inno Setup script (`Cluenaut.iss`).
- `assets/`: the icons, each `.ico` with its SVG source. `app` is for the two programs, with the tray
  drawing at its small sizes; `tray` and `tray-problem` are for the notification area.
- `src/Cluenaut.Capture/`: capture, conversion, compression, program details and the key
  listener.
- `src/Cluenaut.Shared/`: the hotkey types and names, and the pipe protocol both processes use.
- `src/Cluenaut.Window/`: the WinUI 3 window, written in C# with a ten-line `App.xaml`. The
  tray build copies the few of its files that it loads (`WindowFile` in the tray project) beside
  the tray program, and nothing the PC can supply.
- `src/Cluenaut.Tray/`: the tray app, with the upload queue in `Upload/`, sign-in in `SignIn/`,
  the capture store in `Store/`, and self-updating in `Update/`.
- `tests/Cluenaut.Capture.Tests/` and `tests/Cluenaut.Tray.Tests/`: their tests.
- `spike/Cluenaut.CaptureSpike/`: the milestone 3 test harness.

## Repositories

- `verykrbi/cluenaut-windows-private` (`../cluenaut-windows-private` locally) is the primary
  development repository with full commit history. Do all day-to-day work and commits there.
- `Cluenaut/cluenaut-windows` (`../cluenaut-windows` locally) is the public mirror for
  transparency and CI/release builds (`.github/workflows/ci.yml` builds and publishes `v*`
  releases there). It only receives squashed/cleaned-up tree snapshots via `scripts/sync-public.sh`
  in the private repo; do not merge histories between the two.
