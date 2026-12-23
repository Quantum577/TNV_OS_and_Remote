$ErrorActionPreference = "Stop"

$certFolder = Join-Path $env:LOCALAPPDATA "TNVOS\certs"
New-Item -ItemType Directory -Force -Path $certFolder | Out-Null

$network = Get-NetIPConfiguration |
    Where-Object { $_.NetAdapter.Status -eq "Up" -and $_.IPv4DefaultGateway } |
    Select-Object -First 1
$ip = $network.IPv4Address.IPAddress
if (-not $ip) {
    throw "No active IPv4 network with a default gateway was found. Connect to the trusted Wi-Fi network used by your phone and retry."
}

$storePath = "Cert:\CurrentUser\My"
$rootSubject = "CN=TNV OS Local Pairing CA"
$serverSubject = "CN=TNV OS Remote"
$root = Get-ChildItem $storePath |
    Where-Object { $_.Subject -eq $rootSubject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddDays(30) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1
if (-not $root) {
    $root = New-SelfSignedCertificate `
        -Type Custom `
        -Subject $rootSubject `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -KeyUsage CertSign, CRLSign, DigitalSignature `
        -KeyExportPolicy NonExportable `
        -TextExtension @("2.5.29.19={critical}{text}ca=1&pathlength=0") `
        -CertStoreLocation $storePath `
        -NotAfter (Get-Date).AddYears(5)
}

$oldServers = Get-ChildItem $storePath |
    Where-Object { $_.Subject -eq $serverSubject -and $_.HasPrivateKey }
$server = New-SelfSignedCertificate `
    -Type SSLServerAuthentication `
    -Subject $serverSubject `
    -DnsName @($ip, "localhost", "127.0.0.1") `
    -Signer $root `
    -KeyAlgorithm RSA `
    -KeyLength 2048 `
    -HashAlgorithm SHA256 `
    -KeyExportPolicy NonExportable `
    -CertStoreLocation $storePath `
    -NotAfter (Get-Date).AddYears(2)

$rootPath = Join-Path $certFolder "TNV-RootCA.cer"
Export-Certificate -Cert $root -FilePath $rootPath -Force | Out-Null
[ordered]@{
    Thumbprint = $server.Thumbprint
    IpAddress = $ip
    RootThumbprint = $root.Thumbprint
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $certFolder "remote-cert.json.tmp") -Encoding ASCII
Move-Item -LiteralPath (Join-Path $certFolder "remote-cert.json.tmp") -Destination (Join-Path $certFolder "remote-cert.json") -Force
foreach ($oldServer in $oldServers) {
    Remove-Item -LiteralPath (Join-Path $storePath $oldServer.Thumbprint)
}

Write-Host "TNV Remote certificate is ready for $ip."
Write-Host "Server private key remains in the current Windows user's certificate store."
Write-Host "Phone trust certificate (public only): $rootPath"
Write-Host "Do not share the pairing PIN or install this CA on an untrusted device."
