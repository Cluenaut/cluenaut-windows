# Publishing the tray app on the Microsoft Store

Status: shelved on 2026-12-09; see [INSTALLER.md](INSTALLER.md) for what is proposed instead.
Proposal, not agreed. The server's plan is the source for behaviour; it
currently says "A zip of the tray and window programs ... Unsigned builds may trigger SmartScreen
warnings" (Tray app, Packaging) and "Starting with Windows uses the current user's `Run` key". Both
would change. Researched 2026-12-02 from the sources at the end; items marked **Open** are not settled.

## Why

A trusted code-signing certificate costs money. A Store submission is signed by Microsoft on
publication, so users get no SmartScreen warning from it and nothing is paid for a certificate.

## Cost

- Registration is now free for individual developers (announced September 2025) and, per a May 2026
  post, for companies. Older pages still show $19 (individual) and $99 (company). Microsoft says the
  fee applies only if you enter through a legacy flow or a market outside the new one.
  **Open:** confirm on the registration page before paying anything.

## What changes in this repository

| Area | Today | With the Store |
| --- | --- | --- |
| Package | Zip of 19 files, no runtime | MSIX: both programs, `AppxManifest.xml`, logo assets, made with `makeappx` or the .NET MSIX tooling |
| Identity | None (unpackaged) | Package identity; an unpackaged build is not eligible for the Store |
| Start with Windows | `Run` registry key | A `windows.startupTask` manifest extension, switched with `StartupTask.RequestEnableAsync()` and `Disable()` |
| Runtimes | PC must have the .NET 10 Desktop Runtime and the Windows App Runtime 2.7 | **Open**, see below |
| Signing | None | Microsoft signs for the Store; a test certificate signs the local sideload build |
| CI | `package` job zips and checksums | Adds an MSIX step; the zip could stay for non-Store users |

### Start with Windows

- The manifest declares the task, with `Enabled="false"` so the user chooses.
- If the user turned it off in Windows Settings (state "disabled by user"), the app cannot enable it
  again; the window must say that the user does it in Settings. Today's setting needs this state
  added to the pipe protocol.
- **Open:** a Microsoft Tech Community thread found no documented Group Policy control for it.

### Runtimes

- The Windows App SDK runtime is delivered as a framework package that the Store installs for a
  framework-dependent packaged app. The package must depend on it in the manifest, and the Store
  needs the Deployment API.
- **Open:** whether the Store installs the .NET 10 Desktop Runtime for a packaged WinForms app. Nothing
  found says it does. The fallback is a self-contained publish, which makes the package much larger
  than the 14 MB zip, and it cannot use `PublishSingleFile`.
- **Open:** the plan fixes the Windows App Runtime at 2.7; check that the Store framework package for
  that version exists.

### Restricted capability

- A packaged Win32 or WinForms app declares `runFullTrust`. At submission the Dev Center asks why.
  Community answers say that saying it is a Win32 app is usually enough. **Open:** no official text
  found; expect questions about capture.
- Review text should say what the plan says: capture only when the user presses the hotkey, with
  operating system capture only, in memory, uploaded to the user's own account.
- **Open:** a Microsoft Q&A thread asks whether `RegisterHotKey` passes certification in a packaged app.
  Nothing authoritative found. Test early with a real submission to the Store's flighting or a
  private audience.
- Apps that need elevation anywhere are not accepted. The tray app does not elevate.

### Behaviour to verify, from the Store's packaging model

These are expectations, not findings. Check each in the spike:

- The tray starts the window process (`Process.Start` of the sibling executable) and the `TrayLink`
  named pipe connects.
- DPAPI (`ProtectedData`, current user) still decrypts the token across restarts.
- Writes to `%LOCALAPPDATA%\Cluenaut\settings.json` are redirected into the package's own
  storage. Uninstall removes them, which also drops the stored token.
- Minimum Windows 10 1903 still holds; MSIX needs 1709 or later.

## Things you do (not code)

1. Register in Partner Center and reserve the app name.
2. Write the listing: description, screenshots, age rating answers.
3. Publish a privacy policy URL. The app uploads screenshots of games to our server, so the policy
   must say so. This overlaps with the GDPR checklist in the plan.
4. Submit; certification of a new app typically takes a few business days.

## Proposed order

1. Agree the change, then the user edits `PLAN.md` (Tray app, Packaging and Settings rows; a new
   milestone).
2. Spike: build an MSIX locally with a self-signed certificate; check the list above and decide the
   runtime question.
3. Add the MSIX step to CI.
4. Submit to the Store, privately first.

## Sources

- [Free developer registration for individual developers](https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/)
- [Publish to Microsoft Store as a company, free registration](https://blogs.windows.com/windowsdeveloper/2026/05/07/publish-to-microsoft-store-as-a-company-now-with-free-registration-and-faster-onboarding/)
- [Account types, locations, and fees](https://learn.microsoft.com/windows/uwp/publish/account-types-locations-and-fees)
- [Windows App SDK deployment for framework-dependent packaged apps](https://learn.microsoft.com/windows/apps/windows-app-sdk/deploy-packaged-apps)
- [Deployment architecture for framework-dependent apps](https://learn.microsoft.com/windows/apps/windows-app-sdk/deployment-architecture)
- [App capability declarations](https://learn.microsoft.com/windows/uwp/packaging/app-capability-declarations)
- [RegisterHotKey in a WinUI 3 packaged app (Q&A)](https://learn.microsoft.com/en-us/answers/questions/5649468/will-using-registerhotkey-in-a-winui-3-packaged-ap)
- [StartupTask class](https://learn.microsoft.com/en-us/uwp/api/Windows.ApplicationModel.StartupTask)
