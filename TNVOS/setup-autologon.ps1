param(
    [switch]$UserConsent
)

$ErrorActionPreference = "Stop"

if (-not $UserConsent) {
    throw "Run this helper only after the user explicitly consents to open Microsoft Sysinternals Autologon."
}

$toolDirectory = Join-Path $env:LOCALAPPDATA "TNVOS\tools"
$toolPath = Join-Path $toolDirectory "Autologon64.exe"
$signatureIsMicrosoft = {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) {
        return $false
    }

    $signature = Get-AuthenticodeSignature -FilePath $Path
    return $signature.Status -eq "Valid" -and
        $signature.SignerCertificate -and
        $signature.SignerCertificate.Subject -like "*Microsoft Corporation*"
}

if (-not (& $signatureIsMicrosoft $toolPath)) {
    if (Test-Path -LiteralPath $toolPath) {
        Remove-Item -LiteralPath $toolPath -Force
    }

    $downloadDirectory = Join-Path $env:TEMP ("TNVOS-autologon-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $downloadDirectory | Out-Null
    try {
        [Net.ServicePointManager]::SecurityProtocol =
            [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $archivePath = Join-Path $downloadDirectory "Autologon.zip"
        $candidatePath = Join-Path $downloadDirectory "Autologon64.exe"
        Invoke-WebRequest `
            -Uri "https://download.sysinternals.com/files/AutoLogon.zip" `
            -OutFile $archivePath `
            -UseBasicParsing
        if ((Get-Item -LiteralPath $archivePath).Length -gt 30MB) {
            throw "The Microsoft Sysinternals Autologon archive exceeds the expected download size."
        }

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
        try {
            $entry = $archive.GetEntry("Autologon64.exe")
            if ($null -eq $entry -or $entry.Length -le 0 -or $entry.Length -gt 20MB) {
                throw "The Microsoft Sysinternals download did not contain a valid 64-bit Autologon executable."
            }

            $source = $entry.Open()
            $destination = [System.IO.File]::Create($candidatePath)
            try {
                $source.CopyTo($destination)
            }
            finally {
                $destination.Dispose()
                $source.Dispose()
            }
        }
        finally {
            $archive.Dispose()
        }

        if (-not (& $signatureIsMicrosoft $candidatePath)) {
            throw "The Autologon executable does not have a valid Microsoft Authenticode signature."
        }

        New-Item -ItemType Directory -Force -Path $toolDirectory | Out-Null
        Move-Item -LiteralPath $candidatePath -Destination $toolPath -Force
    }
    finally {
        if (Test-Path -LiteralPath $downloadDirectory) {
            Remove-Item -LiteralPath $downloadDirectory -Recurse -Force
        }
    }
}

if (-not (& $signatureIsMicrosoft $toolPath)) {
    throw "The cached Microsoft Autologon executable failed signature validation."
}

Start-Process -FilePath $toolPath
