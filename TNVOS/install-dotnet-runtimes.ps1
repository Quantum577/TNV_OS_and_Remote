param(
    [switch]$UserConsent
)

$ErrorActionPreference = "Stop"

if (-not $UserConsent) {
    throw "Select the optional Microsoft runtime installation task in TNV OS setup before running this helper."
}

$dotnetPath = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
if (-not (Test-Path -LiteralPath $dotnetPath)) {
    $dotnetPath = $null
    $command = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($command) {
        $dotnetPath = $command.Source
    }
}

$installedRuntimes = @()
if ($dotnetPath) {
    $installedRuntimes = @(& $dotnetPath --list-runtimes)
    if ($LASTEXITCODE -ne 0) {
        throw "The installed .NET runtime list could not be read."
    }
}

$requiredRuntimes = @(
    @{
        Name = "Microsoft.WindowsDesktop.App"
        Url = "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"
        FileName = "windowsdesktop-runtime-win-x64.exe"
    },
    @{
        Name = "Microsoft.AspNetCore.App"
        Url = "https://aka.ms/dotnet/10.0/aspnetcore-runtime-win-x64.exe"
        FileName = "aspnetcore-runtime-win-x64.exe"
    }
)

$downloadDirectory = Join-Path $env:TEMP ("TNVOS-dotnet-runtime-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $downloadDirectory | Out-Null

try {
    [Net.ServicePointManager]::SecurityProtocol =
        [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    foreach ($runtime in $requiredRuntimes) {
        $pattern = "^" + [Regex]::Escape($runtime.Name) + "\s+10\."
        if ($installedRuntimes -match $pattern) {
            continue
        }

        $installerPath = Join-Path $downloadDirectory $runtime.FileName
        Invoke-WebRequest -Uri $runtime.Url -OutFile $installerPath -UseBasicParsing

        $signature = Get-AuthenticodeSignature -FilePath $installerPath
        if ($signature.Status -ne "Valid" -or
            $signature.SignerCertificate.Subject -notlike "*Microsoft Corporation*") {
            throw "The downloaded $($runtime.Name) installer is not validly signed by Microsoft."
        }

        $installer = Start-Process -FilePath $installerPath -Wait -PassThru
        if ($installer.ExitCode -ne 0 -and $installer.ExitCode -ne 3010) {
            throw "The Microsoft $($runtime.Name) installer exited with code $($installer.ExitCode)."
        }
    }
}
catch {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show(
        "The optional Microsoft runtime setup failed. TNV OS has not changed Windows sign-in settings. Details: $($_.Exception.Message)",
        "TNV OS runtime prerequisite",
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
    exit 1
}
finally {
    if (Test-Path -LiteralPath $downloadDirectory) {
        Remove-Item -LiteralPath $downloadDirectory -Recurse -Force
    }
}
