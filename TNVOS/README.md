# TNV OS setup

## Requirements

- Windows 10/11 x64.
- .NET 10 SDK for building both installer variants.
- Inno Setup 6 for the installer; the build script downloads Microsoft's WebView2 Evergreen bootstrapper and verifies its Authenticode signature.
- WebView2 Runtime on the target PC (the installer runs Microsoft's bootstrapper).

## Build

From the repository root, run the following command. The process-scoped policy argument is needed on systems that block unsigned local PowerShell scripts; it does not change the system execution policy:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\TNVOS\build.ps1
```

The original self-contained Release applications are published to `TNVOS\dist`; the installer remains `TNVOS\Output\TNVOS-Setup.exe`. An additional framework-dependent .NET 10 build is published to `TNVOS\dist-framework-dependent`; its smaller installer is `TNVOS\Output\TNVOS-Setup-Framework-Dependent.exe` and the build enforces a size below 64 MiB. To skip Inno Setup, add `-SkipInstaller` to the build command. The build does not create certificates, change sign-in settings, install drivers, or add firewall rules.

The preserved self-contained build targets .NET 8, which reached end of support in November 2026; its bundled runtime will not receive future updates automatically. The new .NET 10 compact build is the maintained-runtime option.

The compact installer needs the .NET 10 Desktop Runtime for TNV OS and the .NET 10 ASP.NET Core Runtime for TNV Remote, plus Microsoft Edge WebView2 Runtime. An optional, unchecked installer task downloads only missing runtimes from Microsoft's official HTTPS links, verifies their Microsoft Authenticode signatures, then opens the vendor installers for user-visible installation. Choosing that task requires an internet connection and consent; if it is not selected, install the prerequisites separately before launching the compact build. The full self-contained installer bundles .NET, while its WebView2 Evergreen bootstrapper may need internet access to install the browser runtime.

## First launch and phone pairing

1. Install TNV OS. The setup screen offers a private-network-only firewall rule for the phone remote; leave it selected to pair on trusted Wi-Fi, or clear it to disable remote access. No port forwarding is required.
2. To use a secondary screen, install spacedesk separately on the PC and display device and connect them; TNV does not install its display driver. Launch TNV OS. The first-run wizard remembers the selected display, follows a spacedesk display when Windows detects it, restores the last dashboard section and preferences, and can add TNV OS to your Windows sign-in startup. The FROST dashboard remains usable on the primary display if spacedesk is offline.
3. Keep the PC and phone on the same trusted Wi-Fi, then select **Pair phone** in the wizard or **Settings → Pair phone**. Scan the QR once. The browser stores a high-entropy reconnect token and reuses it automatically; use **Forget this pairing** on the phone or **Forget paired phones** in TNV OS to revoke it.

TNV automatically creates and renews the PC-side certificate when its LAN IP changes. However, **mobile browsers require the phone to trust the local TNV certificate authority before they will load the pairing page**. This trust action cannot be safely automated by a browser-only app. TNV never asks you to bypass the warning or silently installs phone certificates. This remaining manual phone-trust step means the strict `INSTALL → PAIR ONCE → SWITCH ON PC` workflow is not fully achieved for browser remotes. Removing that step requires a native mobile client with certificate pinning; it is not included in this project.

The listener is HTTPS-only, rejects non-private source addresses and cross-origin WebSocket requests, limits active remote connections, bounds message size, and rate-limits incorrect pairing attempts. The firewall rule is restricted to private networks and the local subnet. Do not expose port 8443 to the internet or use the remote on an untrusted public network.

## Windows sign-in and startup

**Start TNV OS after sign-in** is independent of Windows automatic sign-in. Enable or disable it from the first-run wizard or Settings; Windows still requires the normal account sign-in unless you separately opt into automatic sign-in.

Automatic Windows sign-in is a separate, high-risk option in the first-run wizard or Settings. Choosing it opens Microsoft's Sysinternals Autologon; the user completes configuration there. TNV never captures or persists the Windows password. Anyone with physical access to the PC may enter the account when this is enabled. Settings provides **Disable automatic sign-in** to reopen Autologon and restore the normal sign-in challenge. Keep the Windows recovery key available.

Before opening Autologon, TNV downloads its executable from the official Sysinternals HTTPS endpoint, checks the Microsoft Authenticode signature, and launches the tool visibly without passing credentials. Microsoft's tool stores the Windows automatic-logon secret; Microsoft notes that administrators can decrypt it. TNV keeps the verified executable under `%LOCALAPPDATA%\TNVOS\tools` for later disable/recovery use.

## Optional gamepad

TNV Remote includes gamepad controls, but virtual controller emulation requires a compatible ViGEmBus driver. The driver is not bundled or installed by TNV. It is an optional third-party dependency and may be unsupported; only install a driver you trust. Mouse, touchpad, keyboard, and text-entry controls do not require it.

## Recovery and uninstall

- Press **Ctrl+Alt+Home** to return to the TNV home screen. Use **Power → Windows desktop** to reveal the normal desktop, or exit TNV OS from the dashboard.
- If an automatic TNV launch fails before the dashboard is ready, the next sign-in pauses the Run entry and shows recovery steps, preventing a repeated launch failure. Start TNV OS manually, then re-enable startup from Settings after recovery.
- Use Settings → **Disable automatic sign-in**, then select **Disable** in Microsoft Autologon to restore normal Windows sign-in. Do not rely on TNV OS for Windows account or BitLocker recovery.
- The uninstaller removes the app and TNV Remote firewall rule. It intentionally preserves per-user settings and certificates. Run the installed `remove-certificates.ps1` to remove TNV certificates; delete `%LOCALAPPDATA%\TNVOS` only if you also want to remove the WebView2 profile and dashboard settings.

## Existing Windows behavior

TNV OS is a regular, maximized WPF app. It does not replace Explorer, change the bootloader, or silently install drivers. Windows settings and power actions remain ordinary Windows operations with confirmation where applicable. Press **Ctrl+Alt+E** to embed or release a compatible foreground desktop window; Store frames and Windows shell windows are deliberately excluded.
