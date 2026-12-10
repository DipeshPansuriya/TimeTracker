<#
.SYNOPSIS
    Builds the two self-contained exes that install.ps1 copies.

.DESCRIPTION
    Publishes the widget and the MCP server for win-x64 into dist\app and dist\mcp
    (dist\ is git-ignored). Run from a Windows machine with the .NET SDK installed.

    Optional code signing (issue #5). When a certificate is supplied through environment
    variables, both exes are signed with signtool (SHA-256, RFC 3161 timestamp) and each
    signature is checked with Get-AuthenticodeSignature. With no certificate the build is
    unsigned, a note says so, and the script still succeeds. Variables (values are never printed):

      TT_SIGN_CERT_PFX_BASE64   the .pfx file, base64 encoded (CI secret)
      TT_SIGN_CERT_PASSWORD     the .pfx password (CI secret; needed with the PFX variable)
      TT_SIGN_CERT_THUMBPRINT   alternative: thumbprint of a cert already in the Windows store
      TT_SIGN_TIMESTAMP_URL     optional, default http://timestamp.digicert.com

.PARAMETER RequireSigning
    Fail instead of producing an unsigned build. For release pipelines.

.EXAMPLE
    .\deploy\publish.ps1
#>
[CmdletBinding()]
param(
    [string] $Output = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist'),
    [switch] $RequireSigning
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# ── optional code signing (issue #5) ─────────────────────────────────────────────────────
# Returns signtool.exe from PATH or the newest Windows SDK, or $null.
function Find-SignTool {
    $onPath = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (-not (Test-Path -LiteralPath $kits)) { return $null }
    $found = Get-ChildItem -Path $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } |
        Sort-Object FullName -Descending | Select-Object -First 1
    if ($found) { return $found.FullName }
    return $null
}

# Signs one exe with the cert in $Thumbprint and checks the result. Throws on failure.
function Sign-Exe([string] $Path, [string] $Thumbprint, [string] $SignTool, [string] $TimestampUrl) {
    Write-Host "Signing $Path" -ForegroundColor Cyan
    & $SignTool sign /fd SHA256 /tr $TimestampUrl /td SHA256 /sha1 $Thumbprint $Path
    if ($LASTEXITCODE -ne 0) { throw "signtool failed for $Path (exit $LASTEXITCODE)" }

    $sig = Get-AuthenticodeSignature -LiteralPath $Path
    if ($sig.Status -in @('NotSigned', 'HashMismatch', 'Incompatible')) {
        throw "Signature check failed for ${Path}: $($sig.Status)"
    }
    if ($sig.SignerCertificate.Thumbprint -ne $Thumbprint) {
        throw "Signature check failed for ${Path}: signed by an unexpected certificate."
    }
    if (-not $sig.TimeStamperCertificate) {
        throw "Signature check failed for ${Path}: no timestamp (the signature would expire with the cert)."
    }
    if ($sig.Status -eq 'Valid') {
        Write-Host "  Signature valid: $($sig.SignerCertificate.Subject)" -ForegroundColor Green
    } else {
        # e.g. a private or test certificate whose root this machine does not trust.
        Write-Warning "  $Path is signed but the chain is not trusted here (status: $($sig.Status))."
    }
}

# Decides whether to sign. Returns @{ Thumbprint; Cleanup } or $null for an unsigned build.
# The PFX password goes to Import-PfxCertificate as a SecureString, never onto a command line.
function Resolve-SigningCert {
    $thumb = $env:TT_SIGN_CERT_THUMBPRINT
    if ($thumb) {
        return @{ Thumbprint = ($thumb -replace '\s', '').ToUpperInvariant(); Cleanup = $null }
    }

    $pfx = $env:TT_SIGN_CERT_PFX_BASE64
    if (-not $pfx) { return $null }
    if (-not $env:TT_SIGN_CERT_PASSWORD) {
        throw 'TT_SIGN_CERT_PFX_BASE64 is set but TT_SIGN_CERT_PASSWORD is not.'
    }

    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("tt-sign-" + [Guid]::NewGuid().ToString('N') + '.pfx')
    [IO.File]::WriteAllBytes($tmp, [Convert]::FromBase64String($pfx))
    try {
        $secure = ConvertTo-SecureString -String $env:TT_SIGN_CERT_PASSWORD -AsPlainText -Force
        $cert = Import-PfxCertificate -FilePath $tmp -CertStoreLocation Cert:\CurrentUser\My -Password $secure
    } finally {
        Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
    }
    $imported = $cert.Thumbprint
    return @{
        Thumbprint = $imported
        Cleanup    = { Remove-Item -LiteralPath "Cert:\CurrentUser\My\$imported" -Force -ErrorAction SilentlyContinue }.GetNewClosure()
    }
}

# Fail fast, before the slow publish, when a release build was asked to be signed but cannot be.
if ($RequireSigning -and -not $env:TT_SIGN_CERT_THUMBPRINT -and -not $env:TT_SIGN_CERT_PFX_BASE64) {
    throw 'Signing was required (-RequireSigning) but no certificate was supplied. Set TT_SIGN_CERT_PFX_BASE64 + TT_SIGN_CERT_PASSWORD, or TT_SIGN_CERT_THUMBPRINT.'
}

$targets = @(
    @{ Project = 'src\TimeTracker.App\TimeTracker.App.csproj'; Dir = 'app' },
    @{ Project = 'src\TimeTracker.Mcp\TimeTracker.Mcp.csproj'; Dir = 'mcp' }
)

foreach ($t in $targets) {
    $out = Join-Path $Output $t.Dir
    Write-Host "Publishing $($t.Project) -> $out" -ForegroundColor Cyan
    # IncludeNativeLibrariesForSelfExtract folds the native libraries (WPF's PresentationNative_cor3,
    # wpfgfx_cor3, ..., and SQLCipher's e_sqlcipher.dll) into the exe. Without it a single-file
    # publish leaves them loose in the output folder, install.ps1 copies only the exe, and the
    # installed widget dies on start with a missing-DLL error.
    dotnet publish (Join-Path $root $t.Project) -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $($t.Project)" }
}

$signed = $false
$signing = Resolve-SigningCert
if ($signing) {
    try {
        $signTool = Find-SignTool
        if (-not $signTool) { throw 'signtool.exe not found. Install the Windows SDK (it ships with Visual Studio Build Tools) or put signtool on PATH.' }
        $tsUrl = if ($env:TT_SIGN_TIMESTAMP_URL) { $env:TT_SIGN_TIMESTAMP_URL } else { 'http://timestamp.digicert.com' }
        foreach ($exe in @((Join-Path $Output 'app\TimeTracker.exe'), (Join-Path $Output 'mcp\TimeTracker.Mcp.exe'))) {
            Sign-Exe -Path $exe -Thumbprint $signing.Thumbprint -SignTool $signTool -TimestampUrl $tsUrl
        }
        $signed = $true
    } finally {
        if ($signing.Cleanup) { & $signing.Cleanup }
    }
}

Write-Host ''
if ($signed) {
    Write-Host 'Signed build: both exes carry a verified, timestamped signature.' -ForegroundColor Green
} else {
    Write-Host 'Unsigned build: no signing certificate supplied, so Windows SmartScreen will warn on first run. See "Code signing" in README.md.' -ForegroundColor Yellow
}
Write-Host "Done. Next: .\deploy\install.ps1 (add -RunAtStartup to launch at logon)." -ForegroundColor Green
