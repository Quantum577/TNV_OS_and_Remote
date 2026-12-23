$ErrorActionPreference = "Stop"
$certFolder = Join-Path $env:LOCALAPPDATA "TNVOS\certs"
$configPath = Join-Path $certFolder "remote-cert.json"

if (-not (Test-Path -LiteralPath $configPath)) {
    Write-Host "No TNV certificate configuration was found."
    exit 0
}

$config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
$storePath = "Cert:\CurrentUser\My"
foreach ($thumbprint in @($config.Thumbprint, $config.RootThumbprint)) {
    if ($thumbprint -and (Test-Path -LiteralPath (Join-Path $storePath $thumbprint))) {
        Remove-Item -LiteralPath (Join-Path $storePath $thumbprint)
    }
}
Remove-Item -LiteralPath $certFolder -Recurse -Force
Write-Host "TNV pairing certificates and local PIN-related configuration have been removed."
