# STIKIBEEK

A Windows tray app that shows chosen app windows on a phone over Tailscale. Read `docs/PROJECT_PLAN.md` before making design decisions.

## Prototype and tech stack

- `prototype/` is a standalone example. It shows what works and which Windows APIs matter. Don't extend it, and don't make the new app depend on it.
- The new app uses C# on .NET 10, with WinForms and Kestrel. The reasons and conditions are in `docs/DECISIONS.md`.

## Working rules

- Build and run the tests (`tools/test.ps1`) before saying something works. Say plainly what still needs checking by hand, such as lock-screen or phone behavior.
- Record capture and Tailscale findings in `docs/FINDINGS.md`, and keep the plan up to date.
- Prefer built-in platform features over new packages.
- Pushing a `vX.Y.Z` tag publishes a release that installed copies will offer or install. Only do it when the user asks.

## Must always hold

- The web server listens on `127.0.0.1` only and has no endpoints that change anything, except asking to pair a phone.
- App names and pictures are served only to paired phones, and only for windows the user has shared. Phones are allowed on the PC only.
- Never run `tailscale funnel` or `tailscale serve reset`. Never replace a serve entry the app didn't create.
- Never bypass an app's capture protection.
- Never take focus when handling another app's window. Save its placement to disk before moving it.
- Never show an old picture as if it were current.
- Never log pictures or window titles.
- Run the tray app and web server without administrator rights. Only the small helper described in `docs/DECISIONS.md` may be elevated. It works only from Program Files, only for the installed app, and only on administrator apps the user approved.
- Never make the user install or manage .NET. Ship self-contained.

## Watch out for

- The display name is `AppName` in `Text/Strings.resx`, plus the task names in the helper's `Tasks.cs` and the installer. The app was called Window Glance until December 2026, and the prototype still is.
- The prototype uses port 8787, which is also the default for the new app.
- Windows can have empty titles, and handles change whenever an app restarts.
- `PrintWindow` can hang on an unresponsive app.
