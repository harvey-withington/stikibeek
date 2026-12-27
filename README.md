# STIKIBEEK

Have a nosy at your PC's app windows from your phone: live and view-only, over your own Tailscale network. It works while the PC is locked.

To install and use it, see the [user guide](docs/USER_GUIDE.md).

## Status

**This is a beta.** It works, but expect rough edges and changes. Versions stay below 1.0 until it is ready for general use.

- **`prototype/`**: working proof of concept with a browser-based app picker and manual Tailscale setup.
- **`spikes/`**: throwaway Phase 0 tests. Results are in [findings](docs/FINDINGS.md), and the reasons for the tech stack are in [decisions](docs/DECISIONS.md).
- **`src/Stikibeek/`**: the tray app. All six phases of the [project plan](docs/PROJECT_PLAN.md) are built. The plan lists what still needs trying on a real PC.
- **`src/Stikibeek.Helper/`**: a small program that takes pictures and moves windows. An elevated copy handles administrator apps the user has approved. It also installs updates.
- **`installer/`**: the [Inno Setup](https://jrsoftware.org/isinfo.php) script.

## Build and test the app

Building needs the .NET 10 SDK. Publishing also needs PowerShell 7, Inno Setup 6 and Visual Studio's C++ build tools. The installed app needs neither.

```powershell
pwsh tools/test.ps1       # Opens some small test windows
pwsh tools/publish.ps1    # Creates publish\Stikibeek-Setup.exe
```

## Release a version

Push a tag such as `v0.9.4`. Versions below 1.0 are called beta in the app and on GitHub. GitHub then runs the tests, builds the installer and publishes it with its checksum. Installed copies offer it within about six hours.

## Run the prototype

Requires Windows 11, the .NET 10 SDK, and Tailscale on both the PC and phone.

1. Double-click `prototype/Start.cmd`.
2. On the PC, open `http://localhost:8787` and tick the apps to share.
3. Publish it to your tailnet. This is needed only once:
   ```powershell
   tailscale serve --bg 8787
   ```
4. Open the printed `https://….ts.net` address on your phone.

## Prototype code

| File | Purpose |
|---|---|
| `Program.cs` | Web server, app selection, window discovery, Win32 declarations |
| `Capture.cs` | Tries each capture method and reports what failed |
| `GraphicsCapture.cs` | Captures through `Windows.Graphics.Capture` |
| `index.html` | App picker on the PC, viewer on the phone |
| `Start.cmd` | Stops a running copy, then builds and starts the prototype |

The prototype saves its choices in `%LOCALAPPDATA%\WindowGlance\apps.json`.

## Prototype limits

- You must be signed in to Windows, and the PC must be awake.
- Minimized and tray-only windows can't be captured.
- Apps that block screen capture stay blocked.
- Anyone your tailnet rules allow to reach the PC can see the shared windows.

## License

[MIT](LICENSE)
