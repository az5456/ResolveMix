param(
    [string]$EwdkDrive = 'F:',
    [string]$InputFolder = 'Testpaket',
    [string]$OutputFolder = 'Testpaket-signiert',
    [ValidateRange(1, 50)]
    [int]$ValidYears = 50
)

$ErrorActionPreference = 'Stop'
$kit = Join-Path "$EwdkDrive\" 'Program Files\Windows Kits\10\bin\10.0.26100.0'
$signTool = Join-Path $kit 'x64\signtool.exe'
$inf2Cat = Join-Path $kit 'x86\Inf2Cat.exe'
$original = Join-Path $PSScriptRoot $InputFolder
$signed = Join-Path $PSScriptRoot $OutputFolder
if (!(Test-Path $signTool) -or !(Test-Path $inf2Cat)) {
    throw 'EWDK 26100 tools not found. Specify the mounted drive with -EwdkDrive.'
}
if (Test-Path $signed) { throw "Output directory already exists: $signed" }
$null = New-Item -ItemType Directory -Path $signed
Copy-Item (Join-Path $original 'ResolveMix.inf'),(Join-Path $original 'ResolveMix.sys') -Destination $signed

$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=ResolveMix Local Driver Test' `
    -CertStoreLocation 'Cert:\CurrentUser\My' -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears($ValidYears)
try {
    $sys = Join-Path $signed 'ResolveMix.sys'
    $cat = Join-Path $signed 'ResolveMix.cat'
    & $signTool sign /fd SHA256 /sha1 $cert.Thumbprint $sys
    if ($LASTEXITCODE -ne 0) { throw 'SYS signing failed.' }
    & $inf2Cat "/driver:$signed" /os:10_VB_X64 /uselocaltime
    if ($LASTEXITCODE -ne 0) { throw 'Catalog generation failed.' }
    & $signTool sign /fd SHA256 /sha1 $cert.Thumbprint $cat
    if ($LASTEXITCODE -ne 0) { throw 'Catalog signing failed.' }
    Export-Certificate -Cert $cert -FilePath (Join-Path $signed 'ResolveMix-Test.cer') | Out-Null
    Write-Host "Test-signed package: $signed"
} finally {
    Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey
}
