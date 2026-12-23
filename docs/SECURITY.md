# Security model

TNV OS is a user-session shell, not a Windows replacement. It uses standard Windows app-launch, user-registry startup, keyboard/mouse input, local certificate-store, and firewall APIs. It does not collect credentials, configure Windows autologon, replace Explorer, alter the bootloader, or install drivers.

## Automatic sign-in

Automatic Windows sign-in is deliberately separate from TNV startup. The user must confirm a warning before TNV downloads and opens Microsoft Sysinternals Autologon. TNV checks the downloaded executable's Authenticode signature and launches it without credentials or command-line arguments. The user enters credentials only in Microsoft's tool; TNV never reads, prompts for, stores, transmits, or logs the Windows password. Windows stores its own automatic-logon secret when configured, and Microsoft warns that administrators can decrypt it. Automatic sign-in weakens physical-access protection: someone with physical access may enter the account. Select **Disable** in Autologon when no longer needed, and keep recovery keys available.

TNV's sign-in startup is a separate per-user Run entry. A pending marker is cleared after the dashboard reports ready or the app closes normally. If an automatic launch does not complete, the next sign-in removes the TNV startup entry and reports recovery steps instead of launching repeatedly. A manual launch remains available, and startup can be re-enabled in Settings after recovery.

## Phone remote

- HTTPS is required; the server binds port 8443, but accepts remote control only from private, link-local, or loopback addresses. The WebSocket endpoint also requires a same-origin HTTPS request.
- The server key is non-exportable and stays in the current Windows user's certificate store. TNV provisions it automatically and renews the server certificate when the LAN IP changes.
- The one-time six-digit PIN is passed to the child process in its environment and placed only in the QR URL fragment. URL fragments are not sent in HTTP requests. After pairing, the phone keeps a high-entropy reconnect token in browser local storage; the PC persists only its SHA-256 hash. Up to 20 devices are retained, and the oldest pairing is evicted when the limit is reached.
- **Browser trust limitation:** a mobile browser will reject an untrusted local HTTPS certificate before page JavaScript can run. TNV does not bypass this behavior or install trust on the phone. Phone trust must be configured once manually; avoiding it requires a native client with certificate pinning.
- Pairing failures are throttled per source address, and at most eight remote WebSocket sessions are admitted concurrently. Input packets have a bounded size and validated command/argument ranges.
- The installer firewall rule permits the service only on private networks and the local subnet. Do not forward port 8443 or use this rule on public networks.
- A phone can revoke its own token with **Forget this pairing**; the desktop can revoke all stored pairings with **Forget paired phones**.

## Optional gamepad

Gamepad emulation uses the optional `Nefarius.ViGEm.Client` component and an external virtual-controller driver. TNV does not install or update drivers. Mouse, touchpad, keyboard, and text input are independent of gamepad support.

## Local data

Dashboard preferences and WebView2 data live under `%LOCALAPPDATA%\TNVOS`. Pairing certificates are in the current user's `Personal` certificate store; `remove-certificates.ps1` removes only thumbprints recorded by TNV and the corresponding public cert/config files.
