# An installer and updating from the app

Status: agreed on 2026-12-09, with Inno Setup pinned to 6.4.3 (the last release before 6.5's
commercial-license policy) as the build tool. `SPEC.md` (Updates, Setup, On the PC) and `PLAN.md`
(Packaging, Installer, Updating, milestone 11) now carry it; the installer script, CI packaging and
`Update now` are implemented, and CI verification plus clean-PC testing remain. Publishing on the
Microsoft Store is shelved for now (see [MICROSOFT-STORE.md](MICROSOFT-STORE.md)), so the app stays
unpackaged.

## Why

- A zip leaves the user to unpack it, find the two runtimes and make a shortcut, and an update means
  doing that again.
- The app already knows when a newer version exists and tells the user. The missing step is
  getting it, which today is a trip to the Download page.

## Proposal

### The installer

- An Inno Setup script, `installer/Cluenaut.iss`, that packs the `dotnet publish` folder into
  `Cluenaut-<version>-win-x64-setup.exe`.
- **Per user, with no elevation.** `PrivilegesRequired=lowest`, so the default folder is
  `%LOCALAPPDATA%\Programs\Cluenaut`, and the installer adds the Start menu shortcut and an entry in
  Windows' list of installed apps for that user. The app never elevates (the Store notes rely on
  that too), and the update must not need a prompt.
- **The user can still choose the folder** (the folder page stays on). A folder the user cannot
  write to, such as `Program Files`, fails with Windows' own message, and the page says that
  the install is for the current user. An all-users install is not offered: it would make every
  update ask for administrator rights, which a silent update cannot do.
- Desktop shortcut: an unchecked task. Starting with Windows stays the app's own setting (the `Run`
  key); the installer does not touch it, and the uninstaller removes the value.
- `SolidCompression=no`, because unsigned solid installers are more often flagged by antivirus
  programs.
- Runtimes: as today, none are shipped in the installer (~12 MB). During an interactive install,
  setup checks for the .NET 10 Desktop Runtime (under `%ProgramFiles%\dotnet` and `DOTNET_ROOT`)
  and the Windows App Runtime 2.7+ (under `HKCU\...\AppModel\Repository\Packages`). Any missing
  runtime is listed on the Ready page, downloaded from Microsoft's official evergreen `aka.ms`
  installer links over HTTPS via `CreateDownloadPage`, installed silently via `ShellExec` (so
  Microsoft's signed installer asks for elevation once if needed), and verified before copying
  Cluenaut. Silent updates skip runtime downloads and never elevate.
- Uninstall removes the program files and the `Run` value, never a capture. It leaves
  `%LOCALAPPDATA%\Cluenaut` (the encrypted token, the settings and a default captures folder) alone.
- **Closing the running app.** Both programs hold their files. Restart Manager alone classifies a
  hidden tray app as `RmOtherWindow` and times out after 30 seconds, so in `PrepareToInstall` and
  `CurUninstallStepChanged` setup sends `WM_CLOSE` to `UiHost`'s hidden top-level `Form`
  (`Cluenaut.Tray.Host`) and waits for the `Local\Cluenaut.Tray` and `Local\Cluenaut.Window`
  mutexes to clear (closing the tray closes the window process via its pipe), keeping
  `CloseApplications=yes` as a fallback. Quitting loses no capture: they are files, and the queue
  is rebuilt from them at startup, and the quit warning does not hold an update back.

### Updating from the app

- The notice stays as it is. It gains an **Update now** action beside the Download entry, in the tray
  menu and in the window's Status (which only shows what the tray sends).
- It is always the user's choice: no update downloads or installs on its own.
- On the choice, the tray program:
  1. Checks that it was installed by the installer (`unins000.exe` beside it) and that its folder is
     writable. If not, such as for a zip copy, it opens the Download page as today.
  2. Downloads `Cluenaut-<version>-win-x64-setup.exe` and its `.sha256` from the release
     `v<version>` of this repository, over HTTPS, to a temporary folder. The version is the
     `latest_app_version` the server reported, so the server needs no change.
  3. Refuses a version that is not newer than the running one, and checks the SHA-256.
  4. Starts it with `/SILENT /SUPPRESSMSGBOXES /NORESTART /DIR="<its own folder>"`, which updates
     the copy that is running, and quits. The installer's silent-only `[Run]` entry starts the new
     tray program as the user who ran it.
  5. Deletes the download at the next start.
- Any failure on the way, such as no network, a bad hash or a refused start, leaves the running
  version in place, says so in Activity, and keeps the Download entry.
- A file the app downloads has no Mark of the Web, so Windows does not show SmartScreen again for
  it; the first install, downloaded from the release page by the user, still can.

### What the checksum does and does not give

The `.sha256` comes from the same release as the installer, so it catches a damaged download and
nothing else: whoever could replace the installer could replace the checksum. The protection is
HTTPS and the security of the release itself. A code-signing certificate would be the real fix and
costs money; the same limit applies to the zip today. **Open:** the server could report the hash with
`latest_app_version`, which would make the check independent of the release. That is a server
change, so it is not assumed.

### Releases and CI

- The `package` job runs Inno Setup 6.4.3's compiler on the publish folder, with the version and
  folders passed in, so no path is written into the script.
- A release carries the setup, the zip, and a `.sha256` for each.
- CI downloads Inno Setup `6.4.3` (the last release before Inno Setup 6.5 introduced its
  commercial-license policy) directly from Inno Setup's GitHub release, verifies its SHA-256, and
  installs it into the runner temp folder. Inno Setup is a build tool, not a package.

## What changes in the documents, once agreed

- `docs/SPEC.md`, Updates: "It does not update itself" becomes the flow above. Setup: the install.
  On the PC: the download and its check.
- `docs/PLAN.md`: the Packaging and CI rows, and the tasks below in milestone 11.
- `CLAUDE.md`: the layout (`installer/`) and the package command.
- The plan's "Check the name in the Microsoft Store" task goes, with the Store proposal.

## Tasks

- [x] Agree the proposal and update the spec and the plan
- [x] `installer/Cluenaut.iss`: per-user install, runtime checks, uninstall that keeps captures
- [x] CI builds the installer and attaches it to the release (verified in CI; tag release step
  triggers on `v*` tags)
- [x] Update now: the decision (installed, writable, newer) with unit tests, the download with its
  hash check, and the start of the installer
- [ ] Try on a clean PC: install, update from an older version, update that fails, a zip copy,
  uninstall, and a missing runtime

## Risks

| Risk | Answer |
| --- | --- |
| Unsigned installer: SmartScreen and antivirus warnings | Same as the zip today; `SolidCompression=no`; sign later if it is a problem |
| An update replaces files while the window process still runs | The installer closes both programs before copying |
| The update needs rights the user does not have | The install is per user, and a folder that is not writable falls back to the Download page |
