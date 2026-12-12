# Cluenaut tray app: specification

2026-12-03, draft

This document describes what the tray app does. [PLAN.md](PLAN.md) covers how and when it is
built. The server's side, including the API contract, belongs to the web app. For the API, its
contract wins.

## Purpose and scope

While playing a game, you capture a screenshot of a puzzle and return to it later. The tray app
captures and uploads. It never annotates or browses: that belongs to the web app.

**In the first version**

- A hotkey that takes a screenshot of the game's window without opening a window
- Lossy WebP images in standard dynamic range (SDR), converted from HDR when you play in HDR
- Captures saved on the PC until they upload, so that you keep capturing while offline, not
  connected, throttled or over your quota
- Connecting this PC to your account through your browser, with one device token per PC
- A window, opened from the tray menu, with Status, Activity and Settings
- Status: the account, the queue and the quota
- Notice of newer versions

**Later**

- A controller shortcut
- Correct conversion for SDR games played with HDR on

## Glossary

| Term | Meaning |
| --- | --- |
| Tray app, the app | The Windows program that captures and uploads, this one. "The app" in this document always means it |
| Web app | The server's web pages and API, in the other repository |
| Capture | A screenshot while it is still on the PC, as a compressed image and its details in the captures folder |
| Queue | The captures on the PC that the server has not confirmed |
| Captures folder | The folder where the tray app keeps captures until the server confirms them; you can choose it |
| Quota | What your tier allows: images kept and space used, which the server reports to the tray app |
| Device | This PC, allowed to upload to your account |
| Device token | The secret that identifies the device; you can revoke it |
| Executable title | The product name in the executable's version information, or else its file name without the extension |

## Capture

The app lives in the system tray. Only one copy runs at a time: starting it again says that it is
already running. It supports Windows 10 1903 or later.

1. You press the capture hotkey. Capturing needs no connection to your account or to the server:
   it fails only when the window cannot be captured, or the capture cannot be saved.
2. The app takes a screenshot of the foreground window only, so that other windows and
   notifications stay out. If a game cannot be captured as a window, the app captures its monitor
   instead, for that game only, and tells you. The mouse pointer that Windows draws is left out,
   except on versions of Windows 10 before 2004.
3. If the window's monitor is in HDR, it converts the image to SDR.
4. It scales the image down to your chosen [maximum height](#setup-and-settings), if you set one,
   keeping the aspect ratio. It never scales up. By default it does not resize.
5. If the image still has more than the maximum pixels, it scales it down to fit them.
6. It compresses the image to lossy WebP at quality 75. If the file exceeds the maximum file
   size, it scales the image down by 10% and compresses it again, until it fits.
7. It saves the image and its details in the [captures folder](#captures-folder).
8. It uploads the capture in the background. No window opens, and you keep playing.

Capturing needs room in the captures folder. Only the compressed image is ever written: the
uncompressed capture stays in memory.

### Capture feedback

A capture is confirmed by a camera shutter sound. Windows also flashes its capture border around
the window, which does not appear in the screenshot. The app draws nothing on the screen.

### HDR conversion

- Paper white is fixed at 203 nits, the HDR reference white recommended in ITU-R BT.2408. There
  is no setting for it.
- The peak brightness is the value Windows reports for the monitor, or 1,000 nits if it reports
  none. Calibrating the display with Windows HDR Calibration is expected to make it more accurate.
- Brightness well below paper white keeps its proportions. Brighter areas are compressed up to the
  peak, and anything above the peak is clipped.
- The first version converts every capture from an HDR monitor this way, including SDR games.
  Their captures may look wrong when the Windows SDR brightness differs from paper white.

### Executable detection

Each capture records:

- The executable title, always
- The executable's file name, always
- The title from your Steam library, when found

If the program's details cannot be read, the window title serves as the executable title. The app
shortens executable and Steam titles to 100 characters.

## Captures folder

- Each capture is a WebP file and a JSON file beside it, which holds the capture id, the account it
  was taken under (its email), or none if no account was known, the executable details and the
  capture time. A file is written under a temporary name and renamed once complete, so a crash
  leaves no half-written capture.
- The default folder is `captures` in the app's folder under `%LOCALAPPDATA%`. Setting it elsewhere,
  for instance on another drive, is a choice in Settings. It must be an absolute path the app can
  write to; the app checks it when you set it and at startup.
- The app lists the folder at startup, so a capture survives quitting the app, restarting the PC or
  a crash, and a folder you copied or moved elsewhere is picked up again. An image without valid
  details is left alone, and reported.
- When you change the folder, the app offers to move the waiting captures. If you decline, they
  stay where they were and are no longer in the queue.
- If the folder is unavailable, for example a drive that is unplugged, the app refuses captures with
  the error sound and a notification, and does not save anywhere else. Waiting captures upload again
  once the folder is back.
- The folder holds at most 200 captures and 1 GB, whichever comes first, counting the captures of
  every account. You can lower these limits in Settings. Beyond them the app refuses captures, with
  the error sound and a notification.
- Captures belong to the account they were taken under, and stay when you disconnect, when the
  server refuses your token and when you quit. Only the connected account's captures upload. After
  connecting with another account, the others' captures stay in the folder, and Status lists them
  by account. Only you delete captures: "Delete captures of <account>" in the tray menu names the
  count and asks for confirmation.
- A capture taken while no account is known, for example before the first connection or after
  disconnecting, belongs to the next account that connects, and uploads under it. Status and the
  tray menu list these captures as taken without an account.

## Upload options

The WebP quality is fixed at 75 in the app. The server sets two limits, the maximum pixels and the
maximum file size, which protect it rather than shape the images. Their values and initial values
are in the web app's specification.

The app receives the options when you connect and keeps them in memory only, never on disk. It asks
the server for them again when it starts, every 15 minutes, and when its window opens. Until the
server answers, for example when the PC starts offline, it uses the initial values, which it has
built in. When the options become stricter, captures already in the folder are not changed: one
that no longer fits is refused by the server, and marked failed.

## Upload queue

A capture stays in the captures folder until the server confirms it, so you can keep capturing
while uploads wait. Captures upload one at a time, oldest first, as long as the app runs, and
resume after a restart. Quitting needs no warning, since nothing is lost.

| Upload result | Queue behaviour |
| --- | --- |
| 201, 200 | Delete the capture, and note the quota the response reports |
| 401 | Pause the queue until you connect again |
| 500 | Retry once; if it fails again, mark the capture as failed |
| 429 | Wait until the time the server gives, then go on; captures keep being taken meanwhile |
| 507 | Stop the queue and note the quota; go on when a refresh shows room |
| 413, 422 and other 4xx | Mark the capture as failed; no automatic retry |
| Anything else, including network errors and other 5xx | Retry with growing delays, from 5 seconds up to 5 minutes |

A failed capture is kept until you delete it: "Retry failed captures" and "Delete failed captures"
are in the tray menu. Deleting never happens by itself, and only the connected account's captures
upload, as the [captures folder](#captures-folder) says.

## Status

"Open Cluenaut" in the tray menu opens the window, a process of its own that closes when you
close it. It decides nothing: it shows what the tray app tells it, in three pages, Status,
Activity and Settings. Quitting the app is a button of the window and an entry of the tray menu.

Status shows, from what the server last reported:

- The account you are connected as, with a Connect or Disconnect button, and when the server was
  last reached, or since when it cannot be
- The app's version, and whether a newer one exists
- The upload options the server set
- The uploads of this session: uploaded, waiting and failed for good, the last upload with its
  title and size, and the last problem
- The account's captures that wait, and the others' captures that wait
- What the queue is doing: uploading, nothing waiting, waiting until a time because of the rate
  limit, or stopped because the quota is full
- The quota: images kept and space used, each against the tier's limit, with the time it was
  reported
- How full the captures folder is, against its limits

The tray menu shows the number of waiting captures. Activity lists what the app told you lately,
newest first, each with its time.

The quota is refreshed with each upload response, and when the app asks for it as it does the
options. While it is full, the app refreshes it every 15 minutes and when its window opens, since
deleting notes in the web app is what makes room.

## Problems

The app reports problems through Windows notifications, its tray icon and its tray menu.

| Problem | How you find out | What you can do |
| --- | --- | --- |
| A screenshot cannot be taken or compressed | An error sound, at once | Capture again |
| An upload fails for good | A changed tray icon and a Windows notification | Retry or delete all failed captures from the tray menu |
| Your quota is full | A changed tray icon, a Windows notification, and Status | Keep capturing; delete notes or discard drafts in the web app, and waiting captures then upload |
| The upload rate limit is reached | Status shows when uploads go on; no notification | Keep capturing; the app uploads when the time comes |
| The captures folder is unavailable or full | An error sound and a Windows notification, at each capture | Reconnect the drive, change the folder, or delete captures |
| The server refuses your token | A changed tray icon and a Windows notification | Connect again, from the tray menu or the window |
| You are offline, not connected or the server is busy | The number of waiting captures in the tray menu and Status | Nothing; the app retries |

Windows may hold notifications back while you play, so the tray icon stays changed until the
problem is resolved.

## Connecting this PC

1. You choose "Connect", in the tray menu or the window, and your browser opens the web app and
   comes to the front.
2. You sign in there with Google, if needed, and approve this PC.
3. The browser returns to the app, which receives its device token and stores it encrypted, and
   shows a confirmation page.

- The app never sees your Google credentials. The server's address, `https://cluenaut.com`,
  is built into the app.
- The app waits 2 minutes for the browser. Meanwhile the entry reads "Cancel connecting".
- A token the server refuses, at startup or on an upload, disconnects the app. Captures stay.
- "Disconnect" revokes the token and removes it from the PC. If the server cannot be reached, the
  token is removed from the PC anyway, and the app says to revoke the device in the web app's
  Settings.

## Setup and settings

The installer installs the app for the current user, without administrator rights, in a folder
under the user's profile by default; the user can choose another folder, but not one that needs
administrator rights, and there is no installation for all users. It adds a Start menu shortcut
and an entry in the list of installed apps, and a desktop shortcut if asked. It does not start the
app with Windows: that stays a setting of the app. If the .NET 10 Desktop Runtime or the Windows
App Runtime is missing, the installer downloads and installs them automatically during setup
(Microsoft's runtime installer asks for administrator rights once if needed). Uninstalling removes
the program files and the start with Windows, and never a capture. The zip stays for those who
prefer it.

On first start, the app asks you to connect and to choose the capture hotkey. There is no default
hotkey: you can pick any key or combination, including a single key such as F12, and a change takes
effect at once, without restarting the app. As with Steam's screenshot shortcut, the app only
watches key presses and never takes the key from the game, so the key still reaches the game, and
the app cannot know that another program also uses it. It warns you about keys that programs
commonly use, such as F12, which Steam uses for its own screenshots. The Settings page of the
window changes the hotkey later, as well as starting with Windows, the maximum height and the
captures folder with its limits.

To change the hotkey, you click its box, press the key or combination you want, then choose
Change. While the box records, no press takes a capture.

The maximum height is Original (the default, no resizing), 2160, 1440, 1080 or 720 pixels. A
capture taller than it is scaled down to it, and a smaller one is left alone. It applies to the
captures taken afterwards, and a height rather than a ratio keeps sizes predictable across windows
and monitors of any shape.

An option, off by default, makes the hotkey work only while a game launcher runs: Steam, Epic Games
or GOG Galaxy. When none runs, a press is ignored, without a sound or a message, so the key keeps
its everyday use in other programs. The app checks at each press, and the option does not look at
which program is in front.

## Updates

The server also tells the app the latest version, when you connect and at startup. Status always
says whether a newer version exists. When one does, the app also shows a Windows notification and a
tray menu entry that opens the Download page.

When the app was installed with the installer and its folder is one the user can write to, the
notice also offers Update now, in the tray menu and in Status. The app never updates itself without
that choice. Choosing it downloads the installer of that version and its SHA-256 file from the
release, over HTTPS, and refuses a version that is not newer than the running one or a download
whose hash does not match. It then runs the installer silently over the folder it runs from, and
quits; the installer closes both programs, replaces the files and starts the app again as the same
user. A waiting capture is a file, so quitting loses nothing, and the quit warning does not hold an
update back. When anything fails, the running version stays, Activity says what failed, and the
Download page stays available. A copy that came from the zip, or whose folder cannot be written,
only opens the Download page.

## The API calls

The app calls the server over HTTPS, sending its device token in an `Authorization: Bearer`
header. The bodies, fields and error codes are in the server's contract, not repeated here.

| Call | When the app makes it |
| --- | --- |
| `GET /devices/authorize`, in the browser | At "Connect", with a PKCE challenge, a random `state` and the PC's name |
| `POST /api/token` | When the browser returns to the app with a code |
| `GET /api/me` | At startup, every 15 minutes, when the window opens, and every 15 minutes while the quota is full |
| `POST /api/notes` | For each waiting capture of the connected account, as the [queue](#upload-queue) says |
| `DELETE /api/token` | At "Disconnect" |

A capture's `capture_id` is a UUID that the app creates once, when it saves the capture, and keeps
through every retry, so that the server never stores one capture twice.

## On the PC

- The app uses only operating system capture. It never injects into or reads a game process.
- It captures only when you press the hotkey: never on a timer, and the server cannot trigger a
  capture.
- To find the hotkey, it receives every key press while it runs. It acts only on the hotkey, and
  keeps or logs no other key.
- The sign-in uses the OAuth 2.0 authorization code flow with PKCE, and a listener on `127.0.0.1`
  that takes the code once.
- The device token is stored encrypted for the current Windows user. It is never logged, and
  neither are sign-in codes or PKCE verifiers.
- Captures wait in the captures folder, unencrypted, until the server confirms them or you delete
  them. Anyone who can read that folder can see them, so the web app's privacy notice says where it
  is, and the tray menu deletes them.
- It downloads an update only when the user chooses Update now, and checks its hash before running
  it. The hash comes from the same release as the installer, so it catches a damaged download and
  not a replaced release; the installers are not signed.
- The app keeps these under `%LOCALAPPDATA%\Cluenaut`: the encrypted device token, the settings
  and, by default, the captures folder.

## Quality requirements

| Area | Requirement |
| --- | --- |
| Speed | Capture feedback comes within 1 second of the hotkey, with no visible stall in the game |
| Image | Small puzzle text stays readable |
| HDR | A capture taken in HDR looks right in SDR: not washed out, with detail kept in bright areas |
| Compatibility | Screenshots are correct in the display modes you play in |
