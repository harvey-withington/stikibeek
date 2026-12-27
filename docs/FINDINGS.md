# Findings

Measured on Windows 11 Pro 10.0.26300 with `spikes/phase0`, a throwaway test tool. Its sample windows change four times a second, so a frozen picture is obvious.

**Main result:** copying the window's own surface captures Power Manager II completely after Remote Desktop is closed, without admin rights (section 8). This replaced the elevated `PrintWindow` helper chosen in section 6. Sections 1 to 5 are from the first runs on 26 December 2026; section 6 is the test that settled the approach.

## 1. Power Manager II runs as administrator

Confirmed. Its manifest says `requireAdministrator`, and its process has high integrity (0x3000). STIKIBEEK runs at medium integrity (0x2000).

| Action from a normal process | Result |
|---|---|
| `PrintWindow`, flags 2 and 0 | Error 5, access denied |
| `SetWindowPos` (parking) | Error 5, access denied; the window didn't move |
| `SetWindowPlacement` | Failed |
| `QueryFullProcessImageName` with limited access | Works, so it can still be remembered by path |

Consequences:

- WGC is the only capture method available for it. This probably explains why the prototype needed WGC.
- STIKIBEEK can't restore or park it. If it is minimized, the user has to restore it. Restoring wasn't tried directly, but the same Windows protection applies.
- The app should detect this and say so when the window is chosen.

## 2. Locked, display off, session disconnected

"Disconnected" means the user's session is attached to no screen, for example after closing Remote Desktop or switching user. `query session` showed the user's session as `Disc` and another session on the console. The session log shows the cause: Remote Desktop was closed at 19:40:59.

| Window | PrintWindow 2 | PrintWindow 0 | WGC |
|---|---|---|---|
| GDI, untitled borderless, layered | Live | Live | No frame |
| WPF | Picture, but frozen | Picture, but frozen | No frame |
| Chromium | Picture, but frozen | Black | No frame |
| Capture-blocked | Black | Black | No frame |
| Power Manager II | Access denied | Access denied | No frame |

Consequences:

- In this state Power Manager II gives no picture at all. This is the normal state for a PC used only through Remote Desktop.
- The earlier success with the PC locked was probably seen with Remote Desktop still connected. It was connected from 19:08 to 19:40:59 apart from 11 seconds, and the working capture code dates from 19:12.
- `PrintWindow` can report success and return a frozen picture. "Captured just now" must never be shown as "live".
- The app should read lock, session and display state, and give them as the reason when capture fails.

## 3. Parking and focus

Run in the same disconnected session, so only the window handling is established, not whether parked windows keep drawing on a normal desktop.

- All 7 sample windows, including WPF and Chromium, went from minimized to off-screen and were still there about 25 seconds later.
- GDI windows stayed live while parked.
- Recovery from the saved file restored the exact position and minimized state of all 7.
- No sample took focus. This is weak evidence, because the PC was locked.

## 4. Hung apps

A window that had just stopped responding blocked `PrintWindow` for **14 seconds**, until its process exited. `IsHungAppWindow` still said it was fine just before the call, so checking first isn't enough. `PrintWindow` must run in a helper process that can be killed.

WGC returned after 1.3 seconds, which is its own no-frame timeout, so its behavior on hung windows is untested.

## 5. Tailscale 1.104.7

Read-only checks. Nothing was changed.

- `tailscale status --json`: `BackendState` is `Running`, and `CertDomains` lists the HTTPS name.
- `tailscale serve status --json` has this shape:

  ```json
  {
    "TCP": { "443": { "HTTPS": true } },
    "Web": { "<pc>.<tailnet>.ts.net:443": { "Handlers": { "/": { "Proxy": "http://127.0.0.1:8787" } } } }
  }
  ```

- `tailscale funnel status --json` printed the same JSON as serve status, so output there doesn't mean Funnel is on. The marker for an active Funnel is still to be confirmed.
- `--bg`, `--https` and `--yes` exist. `--yes` skips prompts, so the app shouldn't use it.
- An entry for port 443 to `127.0.0.1:8787` already exists, from the prototype setup. The app can use it as it is, but didn't create it, so must not replace or remove it without asking.

Not reproduced, because it would disturb the live setup: signed out, stopped, not installed, HTTPS or serve not approved.

## 6. Remote Desktop test, 26 December 2026, 21:24 to 21:39

The user ran it over Remote Desktop, approved the administrator prompt, then disconnected. "Live" means the picture kept changing.

| State | Power Manager II: elevated PrintWindow | Power Manager II: WGC | WPF sample, parked |
|---|---|---|---|
| Remote Desktop connected | Live | Live, also without admin rights | Live |
| Disconnected and locked, about 3 minutes | **7 of 7 captured, all changed** | 0 of 7 | Frozen |
| On the PC's own screen, locked, display off, about 6 minutes | 16 of 16, 15 changed | 16 of 16, 15 changed | Frozen |

- **Option A, the elevated helper, works and is chosen.** It needs no change to the session.
- **Option B, `tscon` to the PC's own screen, also works for Power Manager II** but doesn't help GPU-drawn apps once the display is off. While the display was still on they updated, but that is only two samples. It is not used.
- **GPU-drawn apps freeze** when Remote Desktop is closed or the display is off, with every method. The phone page must warn about this. A virtual display is the thing to try later.
- **Parking works** while connected: all 7 samples stayed parked, GDI and WPF stayed live and none took focus. With admin rights Power Manager II could be parked and put back exactly.
- **Recovery isn't exact if the screen size changes while parked.** The WPF window's saved position no longer matched after the move from Remote Desktop to the PC's own screen. Phase 3 must handle this.
- The Chromium sample was frozen even while connected, and changed only when the display was reported on. It may pause when Windows reports the display off, which it does during Remote Desktop.
- Window sizes follow the Remote Desktop resolution: Power Manager II was 2300x1450 here and 3450x2175 earlier.

Not yet tested: Power Manager II minimized and then restored by the helper, a disconnect lasting hours, and whether its `PrintWindow` picture looks right to a person. The test checked only that it wasn't black and kept changing.

## 7. Found while building Phase 1

- **`PrintWindow` and display scaling.** Windows enlarges older apps on high-resolution screens, but `PrintWindow` draws them at their original size. A picture made at the enlarged size is mostly black for Power Manager II, whose 1150x725 window was reported as up to 3450x2175. The Phase 0 test missed this, because it only checked that pictures weren't black and kept changing. The helper now measures the window in its own scale, and a test covers it.
- **Real hang test:** the helper gives up after 5 seconds, and the next window is captured normally.
- **Scheduled task format:** Windows accepted and ran the task definition with normal rights. The elevated version still needs the user's approval to test.

## 8. Missing gauges, and a better capture method

The user saw Power Manager II's gauge rings, status dots and tabs come and go on the phone.

**Cause:** `PrintWindow` asks the app to repaint itself. Power Manager II then seems to paint only its base layer, and add the rest separately. Only 3 of 21 pictures were complete.

**Fix:** copy the window's own surface with `GetWindowDC` and `BitBlt`, without involving the app. With Remote Desktop closed, 25 of 25 pictures from the app were complete, and they kept changing.

- It needs **no admin rights**, even for apps that run as administrator. Section 6 chose the elevated helper without having tried this.
- It sends the app no messages, so a hung app can't block it. A copy takes about 8 ms.
- A window on top doesn't show in the copy. A test covers this, because showing another app's pixels would be a leak.
- Browsers and VS Code have no surface to copy. WPF content is blank. These use the other methods.
- The surface lacks the frame Windows draws, so only the inside of the window is copied. If over 10% of that is pure black, another method is tried.

Not yet checked: these results are all from a disconnected session, so repeat them while connected. WinUI apps weren't open to test, and might give blank areas that aren't black.

## 9. Found while building Phase 2

- **The existing serve entry works as it is.** The app detects it, checks the published address, and leaves the entry alone. The serve configuration was the same before and after.
- **Real setup and repair work** (27 December 2026, with the user's permission). On port 8443 the app created an entry, repaired it after its local port changed, and reached its page through the address both times. Removing it left the configuration exactly as before. To repeat: run `LiveTailscaleTests` with `STIKIBEEK_LIVE_TAILSCALE=1`.
- The approval link and the active Funnel marker are still unconfirmed, because this tailnet already allows serve.
- **WinForms scales nothing unless `AutoScaleDimensions` is set.** Without it, Settings opened at a third of its intended size on a display at 300%. Rows added later must be scaled by hand.
- Not yet tried: starting at a real sign-in, and whether keep awake really prevents sleep.

## 10. Found while building Phase 3

All with Remote Desktop closed.

- **A window being restored reports a misleading state for up to a millisecond:** already open, but still where Windows keeps minimized windows, which can be outside all displays. The first version took this for "parked", and 8 of 14 test runs failed. Requiring the same answer twice, 25 ms apart, gave 0 failures in 14.
- **Requests to other apps' windows are queued, not waited on.** A hung app costs about half a second, then is left alone for 30 seconds.
- **Parking a separate program works**, and a new copy of the app puts it back exactly after a simulated crash (tested with Character Map).
- A maximized window keeps its maximized state after being parked and put back.

Not yet checked: parking while Remote Desktop connects, disconnects or changes the screen size; switching to a parked window from the real taskbar (tested only with a stand-in for the active window); recovery after sleep or a graphics driver reset.

## 11. Found while building Phase 4

- Edge finds no problem with the page's manifest or with adding it to a home screen. Not yet tried on the phone.
- The full-screen view was tested in Edge with simulated touches: tap, pinch, drag, double tap, back button and close button.
- `--exit` stops a running copy in under a second and lets it put windows back first.
- The helper's rules were tested with normal rights: unapproved apps and other programs are refused. **Not tested yet:** the installer, the elevated helper on Power Manager II, and uninstalling. They need an administrator prompt.

## 12. A .NET helper can be hijacked, a native one can't

The .NET runtime loads DLLs named in environment settings, such as `CORECLR_PROFILER_PATH` and `DOTNET_GCPath`. Any program can set those for the user, and scheduled tasks inherit them. Tested on 27 December 2026: a DLL named that way ran inside our helper, so an elevated copy would have given it administrator rights without a prompt. File permissions don't help.

The helper is now compiled to native code, and the same two attacks fail. **Never run a normal .NET program elevated with the user's environment.**
## 13. Real update and undo

Tested on 27 December 2026 from GitHub releases, with nobody approving anything:

- 0.9.0 updated to 0.9.1. The approved administrator app stayed approved.
- A version made to hang on purpose was installed over 0.9.1. After the two-minute wait, 0.9.1 was put back, with all 366 files the same as before. The page was away for about three minutes.
- Windows' Installed apps list kept showing the undone version. Fixed afterwards; the fix is tested only with a stand-in registry key.

## 14. Restart

Tested by the user on 27 December 2026 with 0.9.5, over Remote Desktop only. After a restart and sign-in, the app started by itself about a minute after the desktop, and the phone connected without pairing again. Power Manager II was opened by hand, and its administrator approval still counted. Before sign-in the phone shows nothing, as expected.

Tailscale was set to run unattended. Without that, a PC reached only through Tailscale may not be reachable until someone signs in at it.
