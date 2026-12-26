# Decisions

## 1. Tech stack

**Status: approved by the user on 26 December 2026, on one condition:** the user must never have to install, update or choose a version of .NET.

**Decision: C# on .NET 10, with WinForms for the tray and settings, and ASP.NET Core (Kestrel) for the web server.** `PrintWindow` runs in a second copy of the same program, started as a helper that can be killed.

| | C#/.NET 10 | Rust (`windows` crate) | Go |
|---|---|---|---|
| Capture and window APIs | Proven here by the prototype and test tool | Good, through Microsoft's bindings | No official WinRT bindings; WGC would be hand-written |
| Tray and settings window | Built in | Needs extra libraries or a web view | Needs extra libraries |
| Idle memory, private working set | 10.4 MB measured | Not measured; expected lower | 1.5 MB measured, web server only |
| Idle CPU over 30 s | 188 ms measured (0.6% of one core) | Not measured | 0 ms measured, web server only |
| Hung capture | Helper process | Helper process | Helper process |
| Size with nothing else to install | 200 MB on disk, 77 MB zipped, untrimmed | Not measured; expected a few MB | 5.4 MB, web server only |
| Building and maintaining | SDK installed; one language and few packages | Toolchain not installed; most new code | Installed; most Windows glue code |

The .NET figures are for a skeleton with a tray icon and web server. The Go skeleton has neither tray, settings nor capture, so its figures are a lower limit. Entries without "measured" are judgment, not test results.

**Why:** the hard parts are Windows capture, window handling and a native settings window. .NET has all of them built in and working on this PC. Its idle cost is small enough to run all day.

**Cost:** a much larger installer than Rust or Go.

**Not the reason:** the Windows calls aren't only possible in .NET. Go can make them too, but WGC and the settings window would need much more hand-written code.

### Meeting the condition

- Ship self-contained: the .NET runtime sits in the app's own folder. Tested with the skeleton, which loaded 97 modules from its folder and none from the installed .NET.
- One installer, with no prerequisites and no .NET prompts.
- .NET security fixes arrive only through new versions of STIKIBEEK, so we must release them.
- Set workstation garbage collection. The skeleton defaulted to the server kind, which suits servers rather than a tray app.

### Packages

- **QRCoder** (MIT) draws the QR code, because .NET has nothing built in. It is the only third-party package in the app. The tests also use ZXing.Net, to read the code back.

## 2. Administrator rights

**Status: approved by the user on 26 December 2026 for setup.** **Update, same day:** Power Manager II doesn't need the helper for pictures after all. See `FINDINGS.md`, section 8. The helper is now only a fallback, and Settings offers it only when an app can't be captured without it. The user decided to keep it as the long-term model, for restoring, interacting with and launching administrator apps.

- Setup may ask for administrator approval once. Daily use must never show a prompt, because nobody may be at the PC.
- Only a small helper may run elevated. The tray app and web server stay at normal rights.
- The helper can only take a picture of a window, reopen or park it, and put it back. It has no network access, and respects capture blocking.
- It answers only the `Stikibeek.exe` in its own folder, and works only on apps in its own list.
- It runs only while pictures are being requested, and stops itself if a capture hangs.
- Its files must be in a folder that only administrators can change, such as Program Files. Otherwise any program could replace it and gain administrator rights.
- It must be compiled to native code. A normal .NET program can be made to load outside DLLs through environment settings. See `FINDINGS.md`, section 12.

### Conditions for doing more than taking pictures

**Status: the first four are built (27 December 2026).** The installer puts everything in Program Files, and the helper refuses to register anywhere else. Approved apps are listed in `HKLM\SOFTWARE\Stikibeek\AllowedApps`, which only administrators can change. Input and launching aren't built.

**What remains possible:** another program running as the user could tamper with the running app, and so have an approved app's window captured, reopened or parked. It can't reach other administrator apps, click, type or start anything. Judge this again before adding input.

- Install the app itself in Program Files too.
- Keep the helper's own list of allowed apps where only administrators can change it. Adding an administrator app needs one approval. The helper never accepts a program path or command from the app.
- Offer only fixed actions, such as restore, click, start and stop.
- Use the helper only for apps that need it. Normal apps are handled with normal rights.
- Test input with Remote Desktop closed before designing it. Ordinary simulated input is not expected to work without an active desktop.

## 3. Name

**Decided by the user on 27 December 2026: STIKIBEEK**, from stickybeak, Australian for someone who can't resist a nosy look.

Known risk, accepted for private use or a free release: STICKYBEAK is a registered Australian trademark (2399954 and 2399955, MineSensor Holdings, classes 9 and 42, for sensors and engineering services), and other companies use similar names. Get trademark advice before selling it or a large public launch.

## 4. Installer

**Inno Setup 6.** It is free, needed only for building, and handles upgrades and uninstalling. MSIX was not chosen because it must be signed. The installer is unsigned for now, so Windows SmartScreen warns about it.

## 5. Updates

**Decided by the user on 27 December 2026:** updates come from GitHub releases, and the user chooses how. The default only tells them about a new version. The design follows BRUV 2's decision 0007, with UNCLI's undo.

- **The app only checks and asks.** It can start the update task, but can't tell it what to install.
- **The task does the work.** It runs as Windows' SYSTEM account, and only administrators can change it. It finds the newest release itself, accepts downloads only from this repository's releases, checks the SHA-256, and installs only a newer version.
- **It undoes a bad update.** It keeps a copy of the old version, and puts it back if the new one doesn't start and serve its page within two minutes. An undone version isn't tried again automatically.
- **Automatic updates wait** until nobody has requested a picture for 10 minutes and Settings is closed.
- **The phone has no update button**, because the web server must not change anything.

**Main risk:** whoever controls the GitHub account can install software with administrator rights on every PC that updates. The checksum catches only damaged downloads, because it comes from the same place. Protect the account with two-factor sign-in. Signing releases with a key kept elsewhere would help more.

## 6. Pairing phones

**Agreed with the user and built on 27 December 2026.** Before version 0.9.3, any device the Tailscale network allowed to reach the PC could view the shared apps.

- Settings shows a QR code and a code to type. It works once and expires after five minutes. The user then allows the phone by name on the PC, which can be done over Remote Desktop.
- A phone stays paired until it is removed in Settings, which shuts it out at once.
- Asking to pair is the web server's only exception to changing nothing.
- The phone keeps a random key, and the PC keeps only its hash. The phone sends the key in a header rather than a cookie, so other websites can't make it send the key, and other programs published at the same address never receive it.
- It doesn't protect against software running as the same Windows user, which could take screenshots anyway.

**Design it for interaction too**, because the phone may later control windows:

- Permissions belong to each phone. Every phone starts as view-only, and being paired never implies control. There is no permission setting yet, because there is only one permission. When one is added, phones already paired must stay view-only.
- Control is granted per phone, on the PC only. It is off by default.
- The server checks the phone and its permission on every request.
- Before control is built, it needs its own design: which apps may be controlled, protection against other websites sending requests, asking for the phone's fingerprint or PIN, and showing on the PC who did what.
