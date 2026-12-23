# TNV OS and TNV Remote

TNV OS is a Windows smart-TV-style environment with a FROST dashboard, app launcher, browser, and optional phone remote. It runs as a normal Windows application: it does not replace Explorer, alter the bootloader, or silently change Windows security settings.

## Build and install

Requirements: Windows 10/11 x64, .NET 10 SDK, Inno Setup 6, and internet access while the build script retrieves Microsoft's signed WebView2 bootstrapper.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\TNVOS\build.ps1
```

The self-contained Release output is written to `TNVOS\dist`; its installer is `TNVOS\Output\TNVOS-Setup.exe`. The additional, smaller framework-dependent build is written to `TNVOS\dist-framework-dependent`; its installer is `TNVOS\Output\TNVOS-Setup-Framework-Dependent.exe` and the build fails if it is 64 MiB or larger. The original self-contained release remains available unchanged.

The preserved self-contained build targets .NET 8, which reached end of support in November 2026. It is retained for compatibility as requested, but its bundled runtime will not receive future servicing automatically; the new .NET 10 compact variant is the maintained-runtime choice.

The compact installer does not bundle .NET. Its optional, unchecked Microsoft runtime task downloads missing .NET 10 Desktop and ASP.NET Core runtimes from official Microsoft HTTPS links, verifies each Authenticode signature, and launches the signed installers visibly. It also offers the signed WebView2 bootstrapper. Selecting the task requires internet access and user consent; if you leave it unchecked, the required runtimes and WebView2 must already be installed. The remote service needs ASP.NET Core Runtime in addition to the desktop shell's .NET Desktop Runtime.

Install spacedesk separately on the PC and secondary display device if you want to use that screen; TNV does not install its display driver. On first launch, TNV OS opens a short setup wizard for display selection, spacedesk-follow behavior, and startup after Windows sign-in. The installer adds a firewall rule restricted to private networks and the local subnet; uncheck it if you do not want phone access. The PC certificate is provisioned automatically. Scan the pairing QR once; the phone stores a reconnect token, and TNV stores only its hash.

**Important mobile-browser limitation:** mobile browsers reject an untrusted local HTTPS certificate before TNV's page can run. TNV never bypasses that check or silently installs phone trust. To use the browser remote, the phone must trust the TNV local CA once; a no-certificate-install flow requires a native mobile client, which is not included. TNV OS and its dashboard remain usable if remote pairing or spacedesk is unavailable. See [the setup and security guide](TNVOS/README.md), [security model](docs/SECURITY.md), and [recovery guide](docs/TROUBLESHOOTING.md).

## Important security notes

- Automatic Windows sign-in is optional and handled only by Microsoft's Authenticode-verified Sysinternals Autologon after explicit consent. TNV OS never receives or stores a Windows password. Anyone with physical access can enter the account, and an administrator can recover the encrypted logon secret. TNV startup has a one-failure pause to avoid a repeated crash loop.
- The phone remote uses HTTPS, one-time QR pairing, private-network-only address checks, and rate-limited pairing attempts. Do not forward port 8443.
- Phone browsers require the local TNV CA to be trusted; TNV does not bypass this browser security requirement. The CA's private key remains in the Windows user's certificate store.
- Gamepad emulation is optional and requires a separately installed compatible virtual-controller driver; TNV does not install drivers.

## Project layout

- `TNVOS/` — WPF shell, FROST dashboard, build/package scripts, and recovery helpers.
- `TNVRemote/` — local HTTPS/WebSocket service and mobile-friendly remote UI.
- `docs/` — security and recovery guidance plus the validation report.

## Known environment limits

Windows input injection, app embedding, phone certificate provisioning, Wi-Fi firewall behavior, gamepad drivers, and the installer flow need validation on the target Windows PC and phone. The repository test report distinguishes builds from device-level checks.
