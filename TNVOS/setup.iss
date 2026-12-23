#define AppName "TNV OS"
#define AppVersion "1.0.0"

[Setup]
AppId={{49F9B8C6-E487-4D23-AF5E-7800380F41A2}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=TNV
DefaultDirName={autopf}\TNV OS
DefaultGroupName=TNV OS
OutputDir=Output
OutputBaseFilename=TNVOS-Setup
UninstallDisplayName=TNV OS
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "remote"; Description: "Allow TNV Remote on private Wi-Fi only (local subnet, TCP 8443; no internet port forwarding)"
Name: "launch"; Description: "Launch TNV OS when setup finishes"; Flags: unchecked

[Files]
Source: "dist\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "deps\MicrosoftEdgeWebView2Setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\TNV OS"; Filename: "{app}\TNVOS.exe"
Name: "{autodesktop}\TNV OS"; Filename: "{app}\TNVOS.exe"

[Run]
Filename: "{tmp}\MicrosoftEdgeWebView2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Installing the Microsoft Edge WebView2 Runtime..."; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""TNV Remote"" dir=in action=allow program=""{app}\remote\TNVRemote.exe"" protocol=TCP localport=8443 profile=private remoteip=localsubnet"; StatusMsg: "Allowing TNV Remote only on private local networks..."; Flags: runhidden waituntilterminated; Tasks: remote
Filename: "{app}\TNVOS.exe"; Description: "Launch TNV OS"; Flags: postinstall nowait skipifsilent; Tasks: launch

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""TNV Remote"""; Flags: runhidden waituntilterminated; RunOnceId: "RemoveTnvRemoteFirewall"
