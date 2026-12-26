# STIKIBEEK: project plan

## 1. Goal

A small Windows tray app that shows live, view-only pictures of chosen app windows on a phone, over the user's own Tailscale network.

Typical use: a UPS monitor with no web page or phone app runs on a home PC. The user checks it from their phone while the PC is locked, without a remote desktop.

**Hard requirement:** after the initial setup, nothing may require being at the PC. It may be reached only by Remote Desktop. Sharing must keep working after Remote Desktop is closed.

### Vision

1. The user installs it on their PC, with nothing else to install or manage.
2. The user registers apps with it.
3. The user monitors those apps from their phone.
4. Later, possibly: interact with registered apps, and start and stop them.

Version 1 covers steps 1 to 3. Register apps by program path rather than by open window, so step 4 can be added without redoing setup.

### Principles

1. **Any window, no per-app work.** Capture pixels; don't integrate with individual apps.
2. **Simple.** Everything is set up from the tray app. No terminal, config files or manual Tailscale commands.
3. **Honest.** Never present an old picture as current. When something fails, say why and what to do.
4. **Private.** Listen on loopback only, and publish only to the tailnet. The web side is read-only.
5. **Light.** Do no capture work when nobody is watching.

### Not in version 1

- Remote mouse or keyboard input
- Access before the user has signed in to Windows
- Video-rate streaming or audio
- Public internet access (Tailscale Funnel)
- Getting around apps that block capture

## 2. What the prototype established

The prototype is in `prototype/`.

### Confirmed by the user on Windows 11 Pro

- Choosing apps on the PC and viewing them on a phone through `tailscale serve` works.
- It works while the PC is locked. The session log suggests Remote Desktop was still connected during this test, so it doesn't cover a closed Remote Desktop. See `FINDINGS.md`.
- "Power Manager II" (process `PowerManager`), a UPS monitor with custom window chrome and heavy graphics, displays correctly.

### Lessons

| Finding | Consequence |
|---|---|
| Power Manager II's window has no title | Never require a title when listing windows |
| It gave no usable picture with `PrintWindow` alone, and worked in the version that added `Windows.Graphics.Capture` (WGC) | Keep both methods. We did not record which method produced the final picture, but it must have been WGC, because `PrintWindow` is denied (see below) |
| Power Manager II runs as administrator, so Windows denies `PrintWindow` and moving its window to normal programs | Copying its surface works without admin rights, also after Remote Desktop is closed. Moving it still needs an elevated helper. See `FINDINGS.md` |
| Signal Desktop gave no picture. Its Screen security setting blocks capture and is on by default on Windows 11 | Detect this with `GetWindowDisplayAffinity` and explain it. Don't bypass it |
| Generic errors slowed diagnosis | Record the result of every capture method |
| Windows enlarges older apps such as Power Manager II, but `PrintWindow` draws them at their original size | Measure each window in its own scale, or most of the picture is black |

### Not yet verified

- Long locks, and locks with the monitor off
- Locked capture for each method separately
- Behavior after sleep and resume, display changes, or a graphics driver reset
- WGC with the display off, and with the session disconnected but otherwise normal
- Capture of windows parked off-screen
- Whether the WGC border appears during capture

## 3. Architecture

One process runs in the signed-in user's session. It can't be a Windows service, because services can't see the user's windows.

```text
Phone browser
   | HTTPS, tailnet only
tailscale serve (on the PC)
   | http://127.0.0.1:<port>
Stikibeek.exe
   |- Web server      read-only page and pictures
   |- Capture engine  PrintWindow, then WGC
   |- Window manager  finds windows, handles minimized ones
   |- Tailscale       status, serve setup, address
   |- Settings        JSON in %LOCALAPPDATA%\Stikibeek
   '- Tray UI         menu and settings window
```

### Technology

Approved, provided the user never has to manage .NET. See `DECISIONS.md`.

- C# on .NET 10, targeting `net10.0-windows10.0.22621.0`
- WinForms for the tray icon and settings window
- ASP.NET Core (Kestrel) hosted in the same process
- Plain HTML, CSS and JavaScript for the phone page, embedded in the program
- As few third-party packages as practical

### Suggested layout

```text
README.md
CLAUDE.md
docs/PROJECT_PLAN.md
prototype/                  working reference; don't extend it
src/Stikibeek/
  Program.cs                startup, single instance, lifetime
  Tray/                     icon, menu, settings window
  Discovery/                finding and matching windows
  Minimized/                reopening, parking and returning minimized windows
  Diagnostics/              the report shown in Settings
  Capture/                  capture methods, scheduling, cache
  Tailscale/                CLI wrapper and output parsing
  Web/                      endpoints and phone page
  Settings/                 model, storage, migration
  Interop/                  Win32 declarations, session and display state
  Text/                     all user-facing words
src/Stikibeek.Helper/    captures and moves windows in its own process; elevated copy for approved administrator apps
tests/Stikibeek.Tests/
tests/SampleWindows/        small app with windows that are hard to capture
installer/
```

## 4. Features

### 4.1 Tray app

- Single instance. Starting it again opens Settings.
- The icon shows three states: working, needs attention, paused.
- Menu: status line, Open settings, Copy phone address, Pause sharing, Exit.
- Closing Settings leaves the app running in the tray.
- First run opens Settings and walks through: choose windows, connect Tailscale, open on phone.

### 4.2 Settings window

- **Windows:** a list with app icon, name, title and a small preview. Tick to share. Refreshes itself. Per-window options: display name, handling when minimized, update interval.
- **Phone access:** Tailscale status, one **Set up** button, the address, Copy, and a QR code.
- **General:** start with Windows, keep the PC awake while sharing, default update interval.
- **Diagnostics:** per-window capture method, result of each attempt, last change time, and Copy report.

### 4.3 Remembering windows

Window handles change every time an app starts, so match on:

1. Executable path, using `QueryFullProcessImageName`
2. Window class
3. Title, as an optional pattern, because titles change and may be empty

If several windows match, show them all unless the user picked a specific one. A shared app that isn't running stays on the phone page as "Not running".

### 4.4 Capture engine

- First copy the window's own surface. If it has none, or much of it is blank, try `PrintWindow` with flag 2, then flag 0, then WGC. Remember what worked for each window and retry the others when it fails.
- Capture only while a viewer is connected, plus any preview open in Settings.
- Cache each picture so several viewers cause only one capture.
- Use hash-based ETags so unchanged pictures aren't sent again.
- Run captures with a timeout, so one unresponsive app can't block the rest. `PrintWindow` can hang and can't be safely cancelled: it blocked for 14 seconds in testing, and `IsHungAppWindow` gave no warning. Run it in a helper process that can be killed and restarted.
- Recreate the graphics device after driver resets, display changes and resume.
- When capture fails, check whether the PC is locked, the display is off or the session is disconnected, and give that as the reason.
- Treat an all-black picture as a likely failure, but allow a per-window override for apps that really are black.

**Staleness:** track separately when a picture was last *captured* and when it last *changed*. Show both. A capture can succeed and still return a frozen picture, so an unchanged picture must not be described as confirmed live.

### 4.5 Minimized windows

Windows normally stops drawing a minimized window, so there may be nothing to capture. The app has to restore it somewhere out of the way. Make this a per-app choice:

| Mode | Behavior |
|---|---|
| **Tell me** (default) | Show "Minimized" and the last picture, clearly marked as old |
| **Restore behind** | Restore without focus, at the bottom of the window order |
| **Park off-screen** | Restore without focus and move it outside all displays |

Requirements for parking:

- Never take focus. Start with `SW_SHOWNOACTIVATE` and `SetWindowPos` with `SWP_NOACTIVATE`.
- Save the original placement to disk *before* moving a window. Put it back on unshare, pause and exit, and recover it at the next start after a crash.
- Provide **Bring window back** in the tray menu.
- If the user restores or activates a parked window, return it to its original place and leave it alone.
- Recalculate parking positions when displays change.
- Windows running as administrator can't be moved by a normal process. The elevated helper does it instead. The user approves each such app once. Power Manager II is one of these.

**Prove this first.** Some apps stop drawing when off-screen, or move themselves back. If parking proves unreliable, keep Restore behind and evaluate a virtual display later.

**Apps closed to the tray** have a hidden window, or none at all. Show "Open the app's window on the PC". Forcing a hidden window to show is experimental and must be opt-in.

### 4.6 Tailscale setup

Use the installed `tailscale.exe`. Look on `PATH`, then in `C:\Program Files\Tailscale`. Verify all commands and JSON fields against the installed version before relying on them.

| State | What the app does |
|---|---|
| Not installed | Explain, and link to the official download |
| Stopped or signed out | Explain, and offer to open Tailscale |
| Serve or HTTPS not enabled for the tailnet | Detect the approval link in the output and offer to open it. The command may wait for approval, so don't block the UI |
| Ready, no serve entry | Set it up after the user clicks **Set up** |
| Our entry exists | Check that it points to our current port, and repair it if not |
| An entry we didn't create already points to our port | Use it as it is. Don't replace it, or remove it on uninstall |
| Port 443 is used by something else | **Don't overwrite it.** Offer another HTTPS port, such as 8443 |

Likely commands:

```text
tailscale status --json
tailscale serve status --json
tailscale serve --bg --https=443 http://127.0.0.1:8787
tailscale serve --https=443 off
```

- Never run `tailscale funnel`. If Funnel is already on for our port, warn prominently.
- Never run `tailscale serve reset`, because it removes the user's other entries.
- Record which entry the app created, and remove only that one.
- Check end to end by requesting the published address, and show the result.

### 4.7 Phone page

- One card per window: name, picture, last captured, last changed, status.
- Tap for a full-screen view with pinch zoom and pan.
- Installable to the home screen, with an icon and web app manifest.
- Stops polling when hidden, refreshes immediately on return.
- Clear messages for: PC unreachable, sharing paused, app not running, minimized, blocked by the app.

### 4.8 Startup and power

- Start with Windows using the per-user `Run` registry key. Reflect the case where the user has disabled it in Windows' own Startup settings.
- Optional: keep the PC awake while sharing, but still let the display turn off. Off by default.
- After a restart, sharing resumes once the user signs in. State this in Settings.

## 5. Security

- Bind to `127.0.0.1` only. Add no firewall rule.
- Remove the prototype's web-based app picker. All configuration happens in the native window, so the web server has no endpoints that change anything.
- Serve pictures only for shared windows. Check on every request.
- Keep the Host header check to prevent DNS rebinding.
- Anyone allowed by the tailnet's rules to reach the PC can view shared windows. Say so in Settings.
- Optional: allow only certain users, based on the identity headers added by `tailscale serve`. Local programs can forge these headers, so they protect against other tailnet users, not against software on the PC.
- Respect capture blocking set by apps.
- Keep pictures in memory only. Never write them, or window titles, to logs.
- Run without administrator rights, except a small capture helper if Phase 0 shows it is needed. See `DECISIONS.md`.

## 6. Phases

### Phase 0: Prove the risky parts

- Parking: test off-screen capture with Power Manager II and several other apps, unlocked and locked.
- Record which capture method works for Power Manager II, unlocked and locked.
- Prove a way to capture Power Manager II after Remote Desktop is closed. This decides whether the project goes ahead.
- Leave it that way for an hour.
- Check Tailscale output for each state that can be reproduced safely.

**Done when:** results are recorded in `docs/FINDINGS.md` and this plan is updated to match.

### Phase 1: Tray app equal to the prototype (done)

- Tray icon, single instance, Settings with window selection, saved settings
- Capture engine and phone page moved over from the prototype
- Read-only web server
- Import of the prototype's `apps.json`

**Done when:** Power Manager II can be selected in Settings and viewed on the phone after Remote Desktop is closed, with no console window.

### Phase 2: Tailscale and startup (done; restart and sign-in not yet tried)

- Status detection, one-click setup, repair, address and QR code
- Start with Windows, pause, keep awake

**Done when:** a PC with Tailscale signed in goes from first run to a picture on the phone without a terminal, existing serve entries are untouched, and sharing resumes after restart and sign-in.

### Phase 3: Reliability and minimized windows (done)

- Minimized modes and crash-safe window recovery
- Capture isolation and timeouts, staleness display, recovery after sleep and display changes
- Diagnostics page

**Done when:** a minimized window keeps updating in at least one mode without stealing focus, killing the app never leaves a window lost off-screen after the next start, and one hung app doesn't stop the others.

### Phase 4: Finish and package (built; installing not yet tried)

- Home-screen install, full-screen view, per-window display names and intervals
- Let the helper restore and park windows of administrator apps, such as Power Manager II. This needs the app in Program Files first; see `DECISIONS.md`
- Self-contained installer that may ask for administrator approval once, with clean uninstall: removes startup, restores windows, and removes only our serve entry
- User guide

**Done when:** it installs and runs on a clean Windows 11 PC without the .NET SDK.

Unsigned installers trigger a Windows SmartScreen warning. Code signing is a separate decision, needed only if the app will be shared with others.

### Phase 5: Automatic updates (planned, not started)

Modelled on BRUV 2's decision 0007, with UNCLI's undo (its decision 0053).

- Check GitHub releases shortly after starting, then every 6 hours. Settings: automatic, just tell me, or off. The default is still to be confirmed; automatic is proposed.
- Install only when nobody is viewing.
- The installer registers a second task that only administrators can change. It takes nothing from the app: it finds the newest release itself, downloads it into Program Files, checks its SHA-256, and installs only a newer version.
- If the new version doesn't start and serve its page, put the previous one back and say so.
- The phone shows the version and any available update, but has no update button, because the web server must not change anything.
- Pushing a version tag builds and publishes the release.

**Needs first:** a public repository, because reading a private one would mean storing a key on every PC. **Main risk:** whoever controls the GitHub account can install with administrator rights. The checksum catches only damaged downloads; signing would help more.

### Later ideas

- Crop to part of a window, such as only the gauges
- Alert when a region changes or stops changing
- Interact with registered apps, and start and stop them. This ends the read-only guarantee, so it needs its own security design: who may do it, confirmation, and a separate switch that is off by default
- Loopback RDP session, if some apps can't be captured while locked

## 7. Testing

**Automated:** window matching, settings and migration, Tailscale output parsing from saved samples, access checks, and placement recovery.

**Sample app:** GDI, untitled, borderless, layered, GPU-drawn, all-black, capture-blocked, minimized, and deliberately hung windows. Each should show a ticking counter so frozen pictures are obvious.

**Manual matrix:** for Power Manager II, a GDI app, a WPF app and an Electron app, test each of:

| | Visible | Covered | Minimized |
|---|---|---|---|
| Unlocked | | | |
| Locked | | | |
| Locked, monitor off | | | |

Also test: mixed display scaling, unplugging a monitor, sleep and resume, and an app running as administrator.

## 8. Main risks

| Risk | Response |
|---|---|
| Parked windows stop drawing | Test in Phase 0; fall back to Restore behind |
| The main test app runs as administrator, so normal programs can't capture it reliably or move it | Elevated helper, approved once during setup |
| No picture when the session is disconnected, such as after Remote Desktop | Solved for GDI apps by copying their surface. GPU-drawn apps still freeze: warn on the phone page, and evaluate a virtual display later |
| A window is left off-screen after a crash | Save placement first; recover on start; Bring window back command |
| Locked capture fails for some apps or after display power-down | Test per method; show staleness; consider loopback RDP |
| Tailscale changes its command output | Keep parsing in one place; fail with a clear message and the manual command |
| A hung app blocks capture | Isolate capture and enforce timeouts |

## 9. Running the prototype alongside the new app

Both use port 8787 by default. Run only one at a time.
