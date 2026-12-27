# STIKIBEEK user guide

Have a nosy at your PC's app windows from your phone. View only: nothing on the PC can be clicked or changed from the phone.

This is a beta: expect rough edges and changes.

## What you need

- A Windows 11 PC that stays on, with you signed in. Locking it is fine, and so is closing Remote Desktop.
- [Tailscale](https://tailscale.com/download) on the PC and on the phone, signed in to the same network.

## Set up

1. Run `Stikibeek-Setup.exe` and approve the administrator prompt. Windows may first warn about an unknown publisher, because the installer isn't signed. Choose **More info**, then **Run anyway**.
2. In Settings, under **Apps**, tick the apps you want to see.
3. Under **Phone**, choose **Set up** if it isn't greyed out.
4. Choose **Pair a phone** and scan the code with your phone. Tap **Pair** on the phone, then choose **Allow** on the PC.
5. On the phone, open the browser menu and choose **Add to home screen**. It then opens like an app. If it asks to be paired again, as an iPhone may, choose **Pair a phone** once more and type the code.

It starts by itself whenever you sign in to Windows. After a restart, nothing is shared until you sign in. Signing in over Remote Desktop is enough.

## On the phone

- Tap a picture to see it full screen. Pinch or double tap to zoom, and drag to move around. The back button closes it.
- Each picture says when it was captured and when it last changed.
- **A red border and a grey picture mean it is out of date.** The text says why.
- "This picture may be stuck" means the app may have stopped drawing. Many modern apps do that while Remote Desktop is closed.

## Choices for each app

| Choice | What it does |
|---|---|
| **When minimized** | Windows stops drawing minimized windows. Leave it and say so, or let the window reopen behind the others or off-screen. It goes back to its place when you switch to it |
| **Name on the phone** | A name you like better than the app's own |
| **New picture** | How often the phone asks for one. Nothing is captured while nobody is looking |

**Apps that run as administrator** need your approval before they can be reopened. Tick the app, then choose **Approve…**. Windows asks once per app. Uninstalling removes all approvals.

## New versions

STIKIBEEK looks for new versions on GitHub. Choose what happens in Settings, under **General**:

| Choice | What it does |
|---|---|
| **Just tell me** | Shows a message on the PC and a line on the phone page. Choose **Update now** in Settings when it suits you |
| **Install automatically** | Installs it once nobody has looked for 10 minutes |
| **Don't check** | Never contacts GitHub, unless you choose **Check now** |

Settings shows how the update is going, and closes when the new version is installed. The app is back in about a minute and says so. No administrator prompt is needed. If the new version doesn't work, the old one is put back.

## If something is wrong

| What you see | What to do |
|---|---|
| Can't reach the PC | Check that the PC is on and you are signed in, and that Tailscale is connected on both |
| The phone says it isn't paired | Under **Phone**, choose **Pair a phone**. Codes work once and last five minutes |
| **Phone** has an orange dot | Open it. It says what is wrong and offers a fix |
| Minimized on the PC | Open the window, or change **When minimized** for that app |
| This app blocks screen capture | Look for a screen security setting in that app. STIKIBEEK doesn't get around it |
| A window seems lost | Right-click the tray icon and choose **Bring windows back** |

The **Diagnostics** page shows how each app is captured. **Copy report** leaves out titles, pictures and your address.

## Privacy

- Pictures stay in the PC's memory. They are never saved or sent anywhere except to your phone.
- Only phones you have paired can see the apps you share. Nothing is published to the internet.
- Lost a phone? Choose **Remove** next to it under **Phone**. It is shut out at once.
- **Pause sharing** in the tray menu stops everything at once.

## Uninstall

Use Windows' **Installed apps** list. It puts moved windows back, and removes the startup entry, the helper and the Tailscale address it created. It leaves other Tailscale entries alone, and asks whether to delete your settings.