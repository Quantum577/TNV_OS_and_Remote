param(
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$osOutput = Join-Path $PSScriptRoot "dist"
$remoteOutput = Join-Path $osOutput "remote"
$frameworkOutput = Join-Path $PSScriptRoot "dist-framework-dependent"
$frameworkRemoteOutput = Join-Path $frameworkOutput "remote"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK or later is required to build both release variants. Install it from https://dotnet.microsoft.com/download/dotnet/10.0"
}

dotnet publish (Join-Path $PSScriptRoot "TNVOS.csproj") -c Release -r win-x64 --self-contained true -o $osOutput
if ($LASTEXITCODE -ne 0) {
    throw "TNV OS Release publish failed."
}

dotnet publish (Join-Path $root "TNVRemote\TNVRemote.csproj") -c Release -r win-x64 --self-contained true -o $remoteOutput
if ($LASTEXITCODE -ne 0) {
    throw "TNV Remote Release publish failed."
}

dotnet publish (Join-Path $PSScriptRoot "TNVOS.csproj") -c Release -r win-x64 --self-contained false -p:TNVFrameworkDependent=true -o $frameworkOutput
if ($LASTEXITCODE -ne 0) {
    throw "TNV OS framework-dependent Release publish failed."
}

dotnet publish (Join-Path $root "TNVRemote\TNVRemote.csproj") -c Release -r win-x64 --self-contained false -p:TNVFrameworkDependent=true -o $frameworkRemoteOutput
if ($LASTEXITCODE -ne 0) {
    throw "TNV Remote framework-dependent Release publish failed."
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot "setup-certificates.ps1") -Destination $osOutput -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "remove-certificates.ps1") -Destination $osOutput -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "setup-autologon.ps1") -Destination $osOutput -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "setup-certificates.ps1") -Destination $frameworkOutput -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "remove-certificates.ps1") -Destination $frameworkOutput -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "setup-autologon.ps1") -Destination $frameworkOutput -Force

if ($SkipInstaller) {
    Write-Host "Self-contained Release applications: $osOutput"
    Write-Host "Framework-dependent .NET 10 Release applications: $frameworkOutput"
    return
}

$isccPath = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $isccPath) {
    $programFilesX86 = [Environment]::GetFolderPath("ProgramFilesX86")
    $candidates = @(
        (Join-Path $programFilesX86 "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    $isccPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $isccPath) {
    throw "Inno Setup 6 is required to create the installer. Install it from https://jrsoftware.org/isinfo.php or pass -SkipInstaller to build the Release applications only."
}

$dependencies = Join-Path $PSScriptRoot "deps"
New-Item -ItemType Directory -Force -Path $dependencies | Out-Null
$webViewInstaller = Join-Path $dependencies "MicrosoftEdgeWebView2Setup.exe"
if (-not (Test-Path -LiteralPath $webViewInstaller)) {
    Invoke-WebRequest `
        -Uri "https://go.microsoft.com/fwlink/p/?LinkId=2124703" `
        -OutFile $webViewInstaller `
        -UseBasicParsing
}
$signature = Get-AuthenticodeSignature -FilePath $webViewInstaller
if ($signature.Status -ne "Valid" -or $signature.SignerCertificate.Subject -notlike "*Microsoft Corporation*") {
    throw "The WebView2 bootstrapper signature could not be verified as Microsoft-signed."
}

Push-Location $PSScriptRoot
try {
    & $isccPath "setup.iss"
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup failed to create the TNV OS installer."
    }
    & $isccPath "setup-framework-dependent.iss"
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup failed to create the framework-dependent TNV OS installer."
    }
}
finally {
    Pop-Location
}

Write-Host "Installer: $(Join-Path $PSScriptRoot 'Output\TNVOS-Setup.exe')"
$smallInstaller = Join-Path $PSScriptRoot "Output\TNVOS-Setup-Framework-Dependent.exe"
$size = (Get-Item -LiteralPath $smallInstaller).Length
$maximumSize = 64MB
if ($size -ge $maximumSize) {
    throw "Framework-dependent installer is $size bytes; it must be below 64 MiB."
}
Write-Host "Framework-dependent installer: $smallInstaller ($size bytes, below 64 MiB)"
Write-Host "Self-contained Release applications: $osOutput"
Write-Host "Framework-dependent .NET 10 Release applications: $frameworkOutput"
