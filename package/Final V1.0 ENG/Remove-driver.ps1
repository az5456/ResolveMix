param([switch]$ListOnly)
$ErrorActionPreference = 'Stop'

try {
    $packages = @(Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'INF') -Filter 'oem*.inf' -File |
        Where-Object {
            $content = [IO.File]::ReadAllText($_.FullName)
            $content -match '(?im)^\s*ExtensionId\s*=\s*\{27d6a906-e53e-4b04-90c9-abff7f082fac\}\s*$' -and
            $content -match '(?im)^\s*Provider\s*=\s*"Resolve Speed Editor project"\s*$' -and
            $content -match '(?im)^\s*AddFilter\s*=\s*ResolveMix\s*,'
        } | Sort-Object LastWriteTime, Name)

    if ($packages.Count -eq 0) {
        Write-Host 'No ResolveMix driver packages found.'
        exit 0
    }
    Write-Host 'ResolveMix packages found:'
    $packages | ForEach-Object { Write-Host $_.Name }
    if ($ListOnly) { exit 0 }

    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Right-click Remove-driver.cmd and select Run as administrator.'
    }
    if (Get-Process -Name ResolveMix,ResolveMixClient,Resolve -ErrorAction SilentlyContinue) {
        throw 'Close Resolve, ResolveMix and the console client first.'
    }
    $answer = Read-Host 'Remove all ResolveMix packages listed above? Enter Y'
    if ($answer -ne 'Y') { Write-Host 'Cancelled.'; exit 0 }

    foreach ($package in $packages) {
        & pnputil.exe /delete-driver $package.Name /uninstall
        if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 3010) {
            throw "Failed to remove $($package.Name). Keep Test Mode enabled for now."
        }
    }
    Write-Host ''
    Write-Host 'ResolveMix packages removed. Restart Windows and test the Speed Editor in Resolve.'
    Write-Host 'Then follow the uninstallation guide to turn off Test Mode if appropriate.'
} catch {
    Write-Error $_
    exit 1
}
