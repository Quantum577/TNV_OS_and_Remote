# TNV OS and Remote validation report

## Completed checks

- Rebuilt the original self-contained .NET 8 Release and installer; it remains a separate variant.
- Published the compact framework-dependent applications against .NET 10 and compiled its separate Inno Setup installer.
- Verified the compact installer is 4,717,373 bytes (about 4.50 MiB), below the 64 MiB limit. The self-contained installer remains approximately 96.9 MB.
- The WebView2 bootstrapper's Authenticode signature was verified before packaging. Downloaded the official .NET 10 Desktop and ASP.NET Core runtime installers from Microsoft HTTPS links and verified both Authenticode signatures as Microsoft Corporation; the temporary downloads were removed and neither runtime installer was executed.
- Parsed the runtime prerequisite PowerShell helper and verified it refuses to run without the installer opt-in switch.
- Parsed the Autologon setup helper and verified it refuses a production-style invocation without the explicit-consent switch; fetched the official Sysinternals AutoLogon archive and verified the extracted 64-bit executable's Authenticode signature as Microsoft Corporation. The Autologon UI was not launched.
- Ran the focused startup-recovery policy tests for manual launch, first automatic launch, and pausing after an incomplete automatic launch.
- Built `TNVOS.sln` in Release with 0 warnings and 0 errors.
- Parsed the inline JavaScript in the FROST dashboard and phone remote with Node.js.
- Provisioned a temporary local test certificate, ran the self-contained remote, and removed the certificate and pairing state afterward.
- Smoke-tested HTTPS page delivery and CSP headers, one-time PIN pairing, high-entropy token hash-only storage, token persistence across remote-process restart, successful automatic reconnect, and device-token revocation.

## Not verified here

- Neither installer was executed. Interactive setup, the optional prerequisite task, WebView2 installation, firewall-rule removal, and Windows uninstall behavior still need an on-device check.
- The framework-dependent TNV applications were published but not launched here with the .NET 10 Desktop and ASP.NET Core runtimes installed. The runtime installer UI and installation outcomes therefore remain unverified.
- Windows registry startup enable/disable, startup recovery dialogs, Autologon configuration/disable screens, and actual password handling were not exercised. TNV passes no credentials to Autologon, and the Microsoft tool was signature-checked but deliberately not run.
- No phone was paired. Mobile browsers require the phone to trust the local TNV CA before loading the page; this remains a manual trust step and is an explicit limitation of the browser-only remote. Android/iOS trust UX, touch gestures, motion permissions, and mobile browser reconnect behavior need device testing.
- Native Windows `SendInput`, app embedding, FROST visual polish on a TV display, display enumeration/repositioning, spacedesk appearance/disappearance, Windows sign-in startup, Windows Autologon recovery, sleep/wake, and shutdown/restart flows need hands-on validation on the target PC.
- Gamepad emulation requires an optional third-party driver and was not tested. No driver is bundled or installed.

The self-contained Release artifacts are under `TNVOS\dist`; compact applications are under `TNVOS\dist-framework-dependent`; installers are under `TNVOS\Output`. Generated output and downloaded bootstrapper files are excluded from source control. The requested no-manual-phone-trust acceptance flow cannot be claimed for the current browser architecture; avoiding that step requires a native mobile client with certificate pinning.

The preserved full self-contained build targets .NET 8, which reached end of support in November 2026. The compact installer targets .NET 10; its runtime prerequisite download flow is user-opt-in and was signature-checked but not executed.
