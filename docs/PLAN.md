# Cluenaut tray app: implementation plan

2026-12-03

[SPEC.md](SPEC.md) describes what the tray app does. This plan covers how and when to build it.

The web app's plan holds the order of the milestones, the
server's tasks and what the tray app waits for.
The milestones below keep its numbers, and list only the tray app's tasks. Where a task needs a
server task first, it says so.

## First release

- [ ] Release a version, once `cluenaut.com` serves the web app
- [ ] Make the repository public, which the web app's `/download` needs, after checking it for
  secrets

## Approach

| Concern | Approach |
| --- | --- |
| Platform | C# on .NET 10 LTS, in two processes. The tray process holds the icon, the hotkey, capture, the queue and sign-in, with Windows Forms for the icon and Win32 for the rest, and neither WPF nor WinUI. The window process is WinUI 3, started by the tray when the user opens the window and exiting when it closes. Windows 10 1903 or later |
| Tray and window | A per-user named pipe, `TrayLink` in `Cluenaut.Shared`: the tray sends the window its status as sentences ready to show, and the window sends commands (connect, disconnect, set the hotkey, start with Windows, only with a launcher, update now, quit). The window holds no logic about accounts, uploads or the server, so every rule is tested in the tray process without a window. The tray build copies the few files the window loads beside the tray program (`WindowFile`), and nothing the PC can supply |
| Screenshot | Windows.Graphics.Capture on the foreground window; needs [Windows 10 1903 or later][wgc]. Turning the mouse pointer off needs Windows 10 2004 |
| Windows interop | Our own declarations for Direct3D, DXGI and the window capture interop, without a package. The WinRT capture API comes with the .NET Windows target framework |
| Monitor fallback | For a game that cannot be captured as a window, using DXGI Desktop Duplication if needed. Build the fallback only if a game needs it. Anything drawn over the game then appears in the capture. The spike found none |
| HDR conversion | On an HDR monitor, capture 16-bit float pixels (linear, 1.0 is 80 nits), including through the fallback. Divide by paper white (2.5375), compress along a logarithmic curve from 50% of it up to the peak from [`DXGI_OUTPUT_DESC1`][output], map out-of-range colours, then encode as 8-bit sRGB. Our own code does this: Direct2D's tone mapping is left out, because its fixed curve may not meet the specification and it needs much more interop |
| Capture border | Keep the system border, which flashes at each capture. The app draws no flash of its own |
| Hotkey | Chosen by the user in Settings, with no default and no fixed key, and changed without a restart. Any key or combination is read with [Raw Input][rawinput], in the background: Windows then sends the app every key press, of which it ignores all but the chosen one and stores or logs none. The key still reaches the game and other programs, such as Steam, as with Steam's own shortcut. The app follows the modifier keys itself and acts once per press. [RegisterHotKey][hotkey] is not used: it keeps its key from the game, and it refuses F12, which Windows reserves for debuggers. Since nothing is claimed, the app cannot know that another program uses the key, so it warns about well-known ones, such as Steam's F12. Check that it still receives the key while a game runs as administrator |
| Capture feedback | Play a sound after the screenshot is taken, and another for an error |
| Executable detection | Read the foreground program's file name and version information, and the Steam library manifests |
| Image | SkiaSharp for resizing and WebP encoding, because .NET has no built-in WebP encoder. The quality is a constant, 75. Scale to the user's maximum height if set, then to the server's maximum pixels, encode, and shrink by 10% and encode again only if the file exceeds the maximum file size. The raw frame stays in memory and only the encoded image is written. SkiaSharp sets only the WebP quality and compression type, and the effort stays at Skia's default of 3 |
| Capture store | A folder of WebP files with a JSON file beside each, written under a temporary name and renamed when complete. Listed at startup to rebuild the queue; a file without valid details is reported and never deleted. The details hold the capture id, the account's email, the executable details and the capture time. A capture is deleted only when the server confirms it or the user deletes it, so disconnecting, a refused token and quitting leave it. Refuse a capture, with the error sound and a notification, when the folder is unavailable or holds 200 captures or 1 GB; never fall back to another folder. Changing the folder offers to move the waiting captures |
| Queue | Built from the capture store. One upload at a time, oldest first, only for the connected account. A 429 waits for the time the server gives, a 507 stops the queue until a quota refresh shows room, and other failures retry with delays that start at 5 s and double up to 5 minutes |
| Status | Shows the account, the waiting captures by account, the queue state, the quota from the latest response with its time, and the folder's usage. The quota refreshes with each upload response, with the options every 15 minutes, when the window opens, and every 15 minutes while it is full |
| Tray icon and notifications | Windows Forms `NotifyIcon` in the tray process, built into .NET, with its [balloon tips][balloon]. If they prove unreliable, use [Windows App SDK notifications][toast]; the package is already approved for the window. Windows [holds notifications back][focus] during games, so the window's Activity page lists what the app said |
| Sign-in | System browser, returning to a temporary listener on `127.0.0.1`. Our own code for the authorization code flow with PKCE, without an OAuth library. The listener takes a random port from 49152, the dynamic range, which the server accepts in a redirect address (sign-in plan), and ignores any request without the sign-in's `state` |
| Token storage | Encrypt with Windows DPAPI, in `%LOCALAPPDATA%\Cluenaut\device-token`, through `System.Security.Cryptography.ProtectedData`, a Microsoft package added in place of hand-written declarations |
| Settings | The hotkey, whether it needs a game launcher, the maximum height (Original, 2160, 1440, 1080 or 720), the captures folder and its limits in `%LOCALAPPDATA%\Cluenaut\settings.json`, which stays there because the app needs it to find the folder; the upload options are never stored, the app asks the server for them. Starting with Windows uses the current user's `Run` key in the registry |
| Server address | Set at build time, so development builds can point elsewhere: `-p:ServerAddress=…` |
| Packaging | `dotnet publish` of the tray project puts both programs side by side, 19 files, shipping no runtime: the PC needs the .NET 10 Desktop Runtime and the Windows App Runtime 2.7. The CI `package` job zips the folder and builds the installer, each with a SHA-256 file; a `v1.2.0` tag sets the version and attaches them to a GitHub release, and any other build is `0.0.0.<run number>`. Unsigned builds may trigger SmartScreen warnings. The Microsoft Store is shelved ([MICROSOFT-STORE.md](MICROSOFT-STORE.md)), so the app stays unpackaged |
| Installer | An [Inno Setup][inno] script, `installer/Cluenaut.iss`, which packs the publish folder into `Cluenaut-<version>-win-x64-setup.exe`; Inno Setup is a build tool, approved, not a package, pinned to `6.4.3` (the last release before 6.5 introduced its commercial-license policy). Per user, `PrivilegesRequired=lowest`, with the folder page on, and no all-users install, so that an update never needs elevation. `SolidCompression=no`, because unsigned solid installers are flagged more often by antivirus programs. During interactive installs, setup checks for the two runtimes (`.NET 10` under `dotnet\shared\Microsoft.WindowsDesktop.App\10.*` and `DOTNET_ROOT`, and the Windows App Runtime 2.7+ (x64) in `HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages`), lists any missing ones on the Ready page, downloads Microsoft's official evergreen installers over HTTPS with `CreateDownloadPage`, runs them silently via `ShellExec` (which triggers Microsoft's UAC prompt only if a runtime is missing), and verifies they installed before copying Cluenaut. Before Restart Manager runs (`PrepareToInstall` and `CurUninstallStepChanged`), setup finds `UiHost`'s hidden top-level `Form` (`Cluenaut.Tray.Host`), sends `WM_CLOSE`, and waits for the `Local\Cluenaut.Tray` and `Local\Cluenaut.Window` mutexes to clear (Restart Manager alone classifies a hidden tray app as `RmOtherWindow` and times out with `ERROR_FAIL_SHUTDOWN` after 30 s). `CloseApplications=yes` stays as a fallback. A silent-only `[Run]` entry, `runasoriginaluser`, starts the tray again. The uninstaller removes the program files and the `Run` value, never a capture, and leaves `%LOCALAPPDATA%\Cluenaut` alone. No path is written into the script: CI passes the version and the folder in |
| Updating | Update now acts only on the user's choice, in the tray process (the window only sends the command). It requires `unins000.exe` beside the tray program and a writable folder, else it opens the Download page. It downloads the installer and its `.sha256` from the release `v<version>`, with the `latest_app_version` the server reports, so the server needs no change, to a temporary folder; refuses a version that is not newer; checks the hash; then starts the installer with `/SILENT /SUPPRESSMSGBOXES /NORESTART /DIR="<own folder>"` and quits. The next start deletes the download. A file the app downloads has no Mark of the Web, so Windows does not show SmartScreen for it. The hash comes from the same release, so it only catches damage; the server reporting the hash would make it independent, which is a server change, not assumed |
| CI | A GitHub Actions workflow on a Windows runner: restore with the lock files in locked mode, build, test, and fail on a package with a known vulnerability, also on Mondays so that a new advisory shows up |
| Tests | xUnit v3, an approved dependency, run by `dotnet test` through Microsoft.Testing.Platform |

Capture, conversion, compression, program details and the key listener live in
`src/Cluenaut.Capture`, which the tray app and the spike harness share. The capture APIs need
Windows: develop on the gaming PC, which runs Windows 11, and build in CI on a Windows runner.

## Milestones

| Milestone | Tray app's outcome | State |
| --- | --- | --- |
| 3. Capture spike | The games you play give correct, readable images | Done |
| 4. Minimal tray app | **MVP:** a capture from a real game shows up on your phone | Done |
| 8. Finished tray app | Captures kept on disk upload exactly once, whether offline or throttled, and Status shows the quota | Next |
| 9. Sign-in and invitations | A connected PC uploads with its own device token | Done, with open checks |
| 11. Ready for testers | The new version notice works | Built, not tried |

Milestones 5, 6, 7 and 10 are the web app's and have no tray task. Each milestone includes its own
tests and security checks.

### 3. Capture spike

- [x] Set up the gaming PC with Git, the .NET 10 SDK and Claude Code
- [x] Clone both repositories side by side on that PC, and add a `CLAUDE.md` to the tray app
  repository
- [x] Register a hotkey and save a lossy WebP of the game's window
- [x] If you play in HDR, convert HDR captures to SDR and compare them with the game on screen
- [x] Test the games you play now, in the display modes you play them in
- [x] Compress 4K captures to 600 KB, check that small coloured text stays readable, and measure
  encoding time

Done when every tested game gives a correct image. If one does not, add the fallback or fix the
conversion before going further.

The spike harness, `spike/Cluenaut.CaptureSpike`, saves its captures to
`%LOCALAPPDATA%\Cluenaut\spike-captures`.

Findings, on a 3840 × 2160 display with an RTX 3080 Ti. They were measured with a search for the
highest quality that fits a size limit, which the tray app no longer does: it now compresses at a
fixed quality 75. The sizes below therefore say how heavy these captures are, not what the tray
app will produce. The first table was measured with a limit of 200 KB:

| Game and scene | Display mode | Range | Result | Saved size | Quality | File size (bytes) | Encoding |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Queen's Domain, main menu | Borderless | SDR | Correct | 2958 × 1663 | 50 | 204,304 | 1.4 s |
| Queen's Domain, in game | Borderless | SDR | Correct | 3175 × 1785 | 50 | 201,860 | 1.7 s |
| Queen's Domain, in game | Borderless | SDR | Correct | 3798 × 2136 | 50 | 193,480 | 2.5 s |
| Esoteric Ebb, temple | Borderless | SDR | Correct | 2122 × 1193 | 50 | 200,472 | 2.5 s |
| Esoteric Ebb, inventory | Borderless | SDR | Correct | 2453 × 1379 | 50 | 202,664 | 1.7 s |
| Dawnwalker, main menu | Borderless | SDR | Correct | 3840 × 2160 | 77 | 182,962 | 2.8 s |
| Dawnwalker, fight | Borderless | SDR | Correct | 2542 × 1429 | 50 | 200,656 | 1.9 s |

- For Queen's Domain, the saved size, quality, file size and encoding time come from compressing
  the saved captures again, outside the harness, after the size search was corrected.
- At full size, these five captures take 300 to 426 KB at quality 50. They fit in 200 KB without
  resizing at quality 34, 24, 22 (Queen's Domain), 14 and 10 (Esoteric Ebb).
- Queen's Domain dithers heavily, which resizing smooths, so even a slightly smaller image is much
  lighter.
- The limit was raised to 600 KB, because 200 KB lost too much detail. Eight captures, from these
  games and Dawnwalker, then all keep 3840 × 2160, at quality 70 to 90 and 350 to 595 KB. For
  comparison, Steam's own JPEG screenshots of Dawnwalker at that size take 1 to 1.7 MB.
- Compressing the saved captures again at 600 KB takes 4.2 to 5.4 s in 7 or 8 attempts, except an
  easy one at quality 90, which takes 0.9 s.
- Taking the screenshot took 305 to 384 ms the first time in a game, then 39 to 60 ms.
- A border flashed around the screen at a capture, seen as green. It is probably the Windows
  capture border, which is not in the saved images.
- In HDR, with The Witcher 3 and a reported peak of 1,980 nits, compressing from 80% of paper
  white left bright areas flat. The logarithmic curve from 50% looked best of three.
- At 600 KB, two daytime HDR captures don't fit at 3840 × 2160 above quality 27 and 12, so they were
  resized. A night capture kept that size at quality 73.
- Esoteric Ebb, an SDR game, captured with Windows HDR on: its white is 404 nits, so the Windows SDR
  brightness is twice paper white. The capture comes out lighter and flatter than in SDR: a mid grey
  of 128 becomes 175, and levels 188 to 255 are squeezed into 217 to 231. It looks fine enough for
  now.

Captures with the 600 KB limit and the logarithmic curve, all correct:

| Game and scene | Display mode | Range | Saved size | Quality | File size (bytes) | Encoding |
| --- | --- | --- | --- | --- | --- | --- |
| The Witcher 3, day | Borderless | HDR | 3551 × 1997 | 50 | 607,300 | 1.7 s |
| The Witcher 3, night | Borderless | HDR | 3840 × 2160 | 80 | 578,774 | 4.5 s |
| Esoteric Ebb, menu | Borderless | SDR game, HDR on | 3840 × 2160 | 90 | 606,138 | 2.0 s |
| Esoteric Ebb, temple | Borderless | SDR game, HDR on | 3840 × 2160 | 68 | 612,848 | 5.4 s |

- In these four, taking the screenshot took 75 to 350 ms and the conversion 14 to 133 ms.
- Small coloured text in the Esoteric Ebb menu looks the same before and after compression.
- Every tested game gave a correct image through window capture, so no monitor fallback is needed.
- SkiaSharp 4.158.0 sets only the WebP quality and compression type. Skia's source sets the lossy
  encoder effort (`method`) to 3 by default, so another effort needs another way to call libwebp.
  Effort 3 is kept.

Suggestion from the spike, not agreed yet:

| Suggestion | Why |
| --- | --- |
| For SDR games with HDR on, listed as later in the specification: when nothing in a capture is brighter than the Windows SDR brightness, divide by that brightness and skip compression | It would give back the SDR image. A dim HDR scene could be mistaken for SDR |

### 4. Minimal tray app

- [x] Tray icon with a menu to quit
- [x] Read the shared token from its file and send it with each upload
- [x] A fixed hotkey, F12 for now, a capture sound and an error sound, resizing, WebP encoding,
  HDR conversion, and the executable's title and file name
- [x] A basic upload queue in memory: upload, retry, and delete once the server confirms. A
  rejected capture is kept until the app stops. Quitting warns when captures are still in the queue
  or rejected
- [x] Unit tests for resizing and executable detection

Done when a capture from a real game shows up on your phone.

Three captures from Esoteric Ebb, of 464 to 490 KB at 3840 × 2160, were uploaded to the hosting
with a 201 and showed up on the website. The tray app then used 29 MB of memory. Two captures
taken with the network cable out waited, and uploaded in order at the first retry after
reconnecting. Rejected captures are covered by unit tests only.

The in-memory queue and the quality search of this milestone are replaced in milestone 8.

### 8. Finished tray app

The screenshot rework replaces the quality search, the memory-only queue and the fixed limits
with a constant quality, a captures folder and quota hints. The server's tasks for it are in the
web app's plan, under the same milestone, and come first: the tray app needs the quota in the
responses and the new upload options.

- [ ] Measure the encoding time at a fixed quality 75, which the spike measured only with a search
  of 7 to 8 attempts
- [x] Capture with a constant quality, the maximum height setting, the maximum pixels, and the
  shrink loop for the maximum file size
- [x] The capture store: write, list at startup, ignore and report files without details, and the
  limits of 200 captures and 1 GB
- [x] The captures folder setting: validation, an unavailable folder, and moving captures
- [x] Captures tied to their account: disconnecting, a refused token and another account's
  connection delete nothing, and "Delete captures of <account>" asks first
- [x] The queue handling each upload result as the specification says, including the wait of a
  429 and the stop of a 507, and "Retry failed captures"
- [x] Capturing needs no connection: the app saves every capture it can take, signed out, offline
  or over the quota, and the next account that connects uploads those taken with no account known.
  A capture is refused only when it cannot be taken or saved. Covered by tests of the store and the
  queue; not tried with a game yet
- [ ] Status with the quota, the queue state and the folder's usage, in the window and the tray
  menu. The window already shows the connection, the version, the options, the uploads of the
  session and an Activity page; the quota and the folder's usage are missing
- [x] The window process, in WinUI 3, with the capture key chosen by the user, start with Windows,
  and the connection
- [x] The option to capture only while Steam, Epic Games or GOG Galaxy runs
- [ ] First-start setup: ask to connect and to choose the capture hotkey
- [ ] Steam titles
- [ ] Problem reporting; check how notifications behave while a game is running
- [ ] If you play in HDR, read the monitor's peak brightness before and after running Windows HDR
  Calibration
- [x] Remove the shared token code and its tests
- [x] Unit tests for the capture store and the queue, including each upload result, a restart with
  waiting captures, two accounts and an unavailable folder
- [x] Windows build in CI, with the NuGet dependency check, and a package job

Done when captures made offline or while throttled upload exactly once, including after the app
restarts, none is lost when you disconnect or connect another account, and Status shows the quota.

Open points:

- Captures are tied to the account's email, which is all `GET /api/me` returns about it. If the
  email changes at Google, waiting captures would look like another account's. A stable identifier
  from the server would avoid it.

### 9. Sign-in and invitations

- [x] Connect through the browser, disconnect, and take the upload options from the server. The
  window offers them, and the browser comes to the front when connecting starts from it
- [x] Refusing on the approval page: the tray app should say the PC was not connected
- [ ] The 2-minute timeout and cancelling from the menu or the window
- [x] The rate limit of the token endpoint
- [ ] A token revoked in Settings while the app runs
- [ ] Sign-in against a local server (`-p:ServerAddress=…`)
- [x] Tests of the account session (disconnecting, the startup refresh, a refused token)
- [ ] Tests of the tray menu, which needs the message boxes and the icon behind interfaces first
- [ ] Whether Ctrl-C reaches the app from a console, which is a `WinExe` with no console output
  when started with `dotnet run`

The server's part, and the design of the flow, are in the web app's
sign-in plan.

Findings, checked on Windows 11 against the live server:

- Connecting, an upload with the device token, a restart that stays connected and a disconnect that
  removes the device from Settings all work. The browser reached the listener on `127.0.0.1`.
- The tests cover the PKCE values (including the example of RFC 7636), the callback's `state` check,
  each error of the exchange, the DPAPI file and the loopback listener.
- The wait for the browser is 2 minutes. While it lasts, the entry reads "Cancel connecting".
- The options come from the server each time and are no longer saved: `settings.json` holds the
  hotkey and the launcher option, and removes the `upload_options` entry that earlier versions
  wrote. A refused token (401) disconnects the app.
- Disconnecting when the server can't be reached removes the token from the PC anyway, and the app
  says to revoke it in Settings.
- Checked by unit tests, with the browser played by the test and the server by a stub: a refusal on
  the approval page (`error=access_denied`) ends as "This PC was not connected."; 429 on the token
  endpoint says to wait; nobody approving ends as a timeout, which is 2 minutes; cancelling ends the
  wait; a callback with another `state` is ignored. The account session is tested for the startup
  refresh, a refused token (which forgets the email and the quota) and a disconnect that revokes,
  or can't, and removes the token either way.
- Not checked yet: cancelling from the menu or the window, a token revoked in Settings while the
  app runs and uploads, and sign-in against a local server. The tests cover the parts, not
  `TrayApp` wiring them together. Ctrl-C needs the tray app stopped to try it.

### 11. Ready for testers

- [ ] The new version notice: a Windows notification and a tray menu entry that opens the Download
  page, from the `latest_app_version` the server reports. The window's Status already says that a
  newer version exists. Built, with each newer version announced once while the app runs, and
  covered by unit tests; the notification and the menu entry are not tried yet
- [x] The installer, `installer/Cluenaut.iss`: per-user install, the runtime checks, an uninstall that
  keeps captures. Pinned to Inno Setup 6.4.3 (last release before 6.5's commercial-license policy);
  Windows App Runtime 2.7+ is checked in the current user's AppModel package registry, and uninstall
  leaves `%LOCALAPPDATA%\Cluenaut` alone
- [x] CI builds the installer with pinned Inno Setup `6.4.3` (verifying the compiler engine version)
  and attaches it, the zip and a `.sha256` for each to the release (verified in CI; tag release
  step triggers on `v*` tags)
- [x] Update now: the decision (installed, writable, newer) and the hash check with unit tests, the
  download, and the start of the installer; `UiHost` answers Restart Manager shutdown messages and
  the quit warning does not hold an update back
- [ ] Try on a clean PC: install, update from an older version, an update that fails, a zip copy,
  uninstall, and a missing runtime

## Risks

| Risk | Response |
| --- | --- |
| Black image or failed window capture, for example in the now rare exclusive fullscreen | Add the monitor fallback if a game needs it, or play borderless |
| Washed-out or clipped image from HDR | Tune where compression starts on your games |
| A game's paper white differs from 203 nits | Compare on your games; add a setting if captures look wrong |
| Text in a 4K capture is unreadable at quality 75 | Measure in milestone 8; the user can choose a lower maximum height |
| A 4K capture at quality 75 exceeds the maximum file size | The app shrinks it before saving, as the specification says |
| Captures fill a drive that is already nearly full, or the chosen drive goes away | The captures folder is configurable, limited to 200 captures and 1 GB by default, and an unavailable folder refuses captures instead of using another |
| A game ignores or already uses the hotkey | The hotkey is the user's choice, so pick another; add a controller shortcut if needed |
| Anti-cheat objects to the app | Check the rules of competitive games |
| Windows holds notifications back while a game runs | The tray icon stays changed until the problem is resolved; check in milestone 8 |

Version support checked on 2026-11-28: [.NET 10][dotnet] is supported until November 14, 2028.

[wgc]: https://learn.microsoft.com/en-us/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow
[hotkey]: https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey
[rawinput]: https://learn.microsoft.com/en-us/windows/win32/inputdev/raw-input
[dotnet]: https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
[output]: https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/ns-dxgi1_6-dxgi_output_desc1
[balloon]: https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.notifyicon.showballoontip?view=windowsdesktop-10.0
[toast]: https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-dotnet?pivots=wpf
[inno]: https://jrsoftware.org/isinfo.php
[focus]: https://support.microsoft.com/en-us/windows/focus-stay-on-task-without-distractions-in-windows-cbcc9ddb-8164-43fa-8919-b9a2af072382
