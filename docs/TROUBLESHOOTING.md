# Troubleshooting and recovery

## TNV OS does not start

1. Start TNV OS from the Start menu.
2. Press **Ctrl+Alt+Home** to restore the TNV home screen if another app was embedded or obscured it.
3. Use **Power → Windows desktop** or exit TNV OS. If the shell is unresponsive, open Task Manager with **Ctrl+Shift+Esc**, end `TNVOS.exe`, then launch it again.
4. If TNV OS failed before the dashboard became ready, its next automatic launch pauses itself and removes the `TNVOS` sign-in entry to avoid a relaunch loop. Start it manually from the Start menu; after recovery, re-enable startup in Settings.
5. To stop automatic TNV startup, use Settings → **Start with Windows** and confirm removal, or remove only the `TNVOS` value from `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
6. To remove the app, use Windows **Settings → Apps → Installed apps → TNV OS → Uninstall**. The app uninstaller removes its private-network firewall rule but keeps per-user data and certificates.

## Phone cannot connect

- Confirm both devices are on the same trusted Wi-Fi and the PC has an active IPv4 address with a gateway. Guest Wi-Fi and client-isolated access points prevent device-to-device traffic.
- Confirm the private-network firewall option was left enabled during installation. It is limited to the local subnet; do not forward port 8443.
- A mobile browser warning means the phone does not trust TNV's local CA. This cannot be fixed by retrying or bypassing the warning. Browser-based pairing requires one-time trust configuration on the phone; TNV does not automate or bypass this security check.
- If the PC's IP changes, TNV automatically renews the PC certificate when it starts on the new network. If the remote was unavailable while offline, connect to trusted Wi-Fi and restart TNV OS to retry.
- The QR contains a temporary pairing code. After pairing, reconnect is automatic. **Forget this pairing** on the phone revokes its token; **Forget paired phones** in desktop Settings revokes all pairings.
- Five invalid pairing attempts temporarily block more attempts from that source address. Wait a minute, then display a new QR from **Settings → Pair phone**.

## Automatic Windows sign-in recovery

In Settings, choose **Disable automatic sign-in** and confirm to open the Authenticode-verified Microsoft Sysinternals Autologon tool; select **Disable** there. If the tool has not been downloaded yet, TNV needs an internet connection to retrieve it from Microsoft. TNV does not change Windows sign-in settings if download or signature verification fails. Anyone with physical access may enter the account while automatic sign-in is enabled. Keep the Windows/BitLocker recovery key available; Windows account recovery is outside TNV OS.

## Gamepad does not respond

The gamepad page is optional. It requires a working compatible ViGEmBus driver and may fail if that driver is absent or unsupported. Install or remove such drivers using their trusted vendor's instructions. Touchpad, mouse, keyboard, and text-entry controls do not depend on gamepad emulation.

## Remove local pairing certificates

Run the installed `remove-certificates.ps1` in the same Windows account that created the certificates. It removes only the certificate thumbprints listed in TNV's local config and deletes the local certificate files. Remove the TNV CA from the phone's trusted certificate settings as well. To erase all TNV user data after uninstall, delete `%LOCALAPPDATA%\TNVOS`; this also removes the WebView2 profile and dashboard preferences.
