# Cluenaut tray app

Capture puzzle screenshots while playing and return to them later. This repository holds the Windows
tray app, which captures and uploads. The web app and its API are not
part of it.

![The status window of the app](docs/images/status.png)

- [Specification](docs/SPEC.md)
- [Implementation plan](docs/PLAN.md)

## What it does with your screen

- It captures only when you press the hotkey: never on a timer, and never because the server asks.
- It uses only the operating system's capture. It never injects into or reads a game process.
- It saves the compressed image of a capture, with its details, to the captures folder you chose, and
  uploads it to your Cluenaut account. The uncompressed frame never reaches the disk.
- The device token that identifies this PC is stored encrypted with DPAPI, and you can revoke it.

## Requirements

Windows 11 for development, and the .NET 10 SDK. The app itself runs on Windows 10 1903 or later.

## Run and check

```shell
dotnet build -c Release
dotnet test -c Release
make run
```

`make run` uploads to the real server. `CLAUDE.md` says how to build for a local one, and how the
package is made.

## Security

Report a vulnerability privately: see [SECURITY.md](SECURITY.md).

## License

[BSD 3-Clause](LICENSE).
