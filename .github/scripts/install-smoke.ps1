<#
.SYNOPSIS
    End-to-end check of deploy\install.ps1 and deploy\uninstall.ps1 on a clean Windows profile.

.DESCRIPTION
    Run by .github/workflows/windows-smoke.yml after deploy\publish.ps1. Installs into a temp
    folder with a temp Claude config (via -InstallDir / -ConfigPath), asserts what the installer
    promises, then uninstalls and asserts clean removal. The Startup and Start Menu shortcuts
    are written to the runner profile, which is thrown away after the job.

    Prints PASS/FAIL per check and exits 1 if any check failed. Works in Windows PowerShell 5.1
    and PowerShell 7, because users run the installer from either.

.PARAMETER DeleteData
    Uninstall with -DeleteMyData and assert the database folder is gone. Without it, assert the
    folder is kept (the installer's main promise).
#>
[CmdletBinding()]
param(
    [switch] $DeleteData,
    [string] $Root = (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent)
)

$ErrorActionPreference = 'Stop'
$script:failures = New-Object System.Collections.Generic.List[string]

function Assert-That {
    param([bool] $Condition, [string] $Message)
    if ($Condition) { Write-Host "PASS  $Message" }
    else { Write-Host "FAIL  $Message"; $script:failures.Add($Message) }
}

function Get-ShortcutTarget {
    param([string] $Path)
    $shell = New-Object -ComObject WScript.Shell
    try { return $shell.CreateShortcut($Path).TargetPath }
    finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell) }
}

function Read-Config {
    param([string] $Path)
    return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json)
}

function Test-NoBom {
    param([string] $Path)
    $b = [IO.File]::ReadAllBytes($Path)
    return -not ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF)
}

$appName   = 'Office Time Tracker'
$tempRoot  = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { $env:TEMP }
$work      = Join-Path $tempRoot ('tt-install-smoke-' + [guid]::NewGuid().ToString('N'))
$installDir = Join-Path $work 'install'
$claudeDir = Join-Path $work 'Claude'
$config    = Join-Path $claudeDir 'claude_desktop_config.json'
$dist      = Join-Path $Root 'dist'
$scripts   = Join-Path $Root 'deploy'
$dataDir   = Join-Path $env:LOCALAPPDATA 'TimeTracker'
$programs  = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$startupLnk   = Join-Path $programs "Startup\$appName.lnk"
$startMenuLnk = Join-Path $programs "$appName.lnk"
$installedApp = Join-Path $installDir 'TimeTracker.exe'
$installedMcp = Join-Path $installDir 'TimeTracker.Mcp.exe'

Write-Host "PowerShell $($PSVersionTable.PSVersion) ($($PSVersionTable.PSEdition)); work folder $work"

# A Claude config that already holds another MCP server and an unrelated setting, so we can
# prove the installer merges instead of overwriting.
$seed = '{"mcpServers":{"other":{"command":"other.exe","args":[]}},"theme":"dark"}'
New-Item -ItemType Directory -Force -Path $claudeDir | Out-Null
[IO.File]::WriteAllText($config, $seed, (New-Object Text.UTF8Encoding($false)))

Assert-That (-not (Test-Path -LiteralPath $startupLnk)) 'clean profile: no Startup shortcut before install'
Assert-That (Test-Path -LiteralPath (Join-Path $dist 'app\TimeTracker.exe')) 'publish.ps1 produced dist\app\TimeTracker.exe'
Assert-That (Test-Path -LiteralPath (Join-Path $dist 'mcp\TimeTracker.Mcp.exe')) 'publish.ps1 produced dist\mcp\TimeTracker.Mcp.exe'

$mcpProcess = $null
try {
    # ── install ──────────────────────────────────────────────────────────────────────────
    & (Join-Path $scripts 'install.ps1') -RunAtStartup -Source $dist -InstallDir $installDir -ConfigPath $config

    Assert-That (Test-Path -LiteralPath $installedApp) 'install: TimeTracker.exe copied to the install dir'
    Assert-That (Test-Path -LiteralPath $installedMcp) 'install: TimeTracker.Mcp.exe copied to the install dir'
    Assert-That ((Get-Item -LiteralPath $installedApp).Length -gt 1MB) 'install: TimeTracker.exe is a real self-contained exe (> 1 MB)'

    Assert-That (Test-Path -LiteralPath $startMenuLnk) 'install: Start Menu shortcut exists'
    Assert-That (Test-Path -LiteralPath $startupLnk) 'install -RunAtStartup: Startup shortcut exists'
    if (Test-Path -LiteralPath $startupLnk) {
        Assert-That ((Get-ShortcutTarget $startupLnk) -eq $installedApp) 'install -RunAtStartup: Startup shortcut points at the installed exe'
    }

    $cfg = Read-Config $config
    Assert-That ($cfg.mcpServers.timetracker.command -eq $installedMcp) 'install: Claude config has the timetracker MCP entry pointing at the installed exe'
    Assert-That ($cfg.mcpServers.other.command -eq 'other.exe') 'install: the other MCP server in the config was kept'
    Assert-That ($cfg.theme -eq 'dark') 'install: unrelated Claude settings were kept'
    Assert-That (Test-NoBom $config) 'install: Claude config was written without a UTF-8 BOM'

    $bak = @(Get-ChildItem -LiteralPath $claudeDir -Filter 'claude_desktop_config.json.*.bak')
    Assert-That ($bak.Count -ge 1) 'install: a timestamped .bak of the Claude config was made'
    if ($bak.Count -ge 1) {
        Assert-That ((Get-Content -LiteralPath $bak[0].FullName -Raw) -eq $seed) 'install: the .bak holds the original config unchanged'
    }

    # ── the installed exes actually start ────────────────────────────────────────────────
    # An MCP server waits on stdin, so a healthy one is still running a few seconds later.
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $installedMcp
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $mcpProcess = [System.Diagnostics.Process]::Start($psi)
    Start-Sleep -Seconds 4
    Assert-That (-not $mcpProcess.HasExited) 'run: the installed MCP server starts and stays up for 4 s'

    # The widget is left running on purpose: uninstall must stop it before removing the folder.
    $widget = Start-Process -FilePath $installedApp -PassThru
    Start-Sleep -Seconds 6
    Assert-That (-not $widget.HasExited) 'run: the installed widget starts and stays up for 6 s'

    if ($mcpProcess -and -not $mcpProcess.HasExited) { $mcpProcess.Kill() }

    # ── uninstall ────────────────────────────────────────────────────────────────────────
    if ($DeleteData) { & (Join-Path $scripts 'uninstall.ps1') -InstallDir $installDir -ConfigPath $config -DeleteMyData }
    else             { & (Join-Path $scripts 'uninstall.ps1') -InstallDir $installDir -ConfigPath $config }

    Assert-That (-not (Test-Path -LiteralPath $installDir)) 'uninstall: the install dir is gone'
    Assert-That (-not (Test-Path -LiteralPath $startupLnk)) 'uninstall: the Startup shortcut is gone'
    Assert-That (-not (Test-Path -LiteralPath $startMenuLnk)) 'uninstall: the Start Menu shortcut is gone'
    Assert-That (-not (Get-Process TimeTracker -ErrorAction SilentlyContinue)) 'uninstall: the running widget was stopped'

    $cfg = Read-Config $config
    Assert-That (-not $cfg.mcpServers.PSObject.Properties['timetracker']) 'uninstall: the timetracker MCP entry was removed from the Claude config'
    Assert-That ($cfg.mcpServers.other.command -eq 'other.exe') 'uninstall: the other MCP server was kept'
    Assert-That ($cfg.theme -eq 'dark') 'uninstall: unrelated Claude settings were kept'
    Assert-That (Test-NoBom $config) 'uninstall: Claude config was written without a UTF-8 BOM'
    $bakAfter = @(Get-ChildItem -LiteralPath $claudeDir -Filter 'claude_desktop_config.json.*.bak')
    Assert-That ($bakAfter.Count -ge 1) 'uninstall: .bak copies are present'

    if ($DeleteData) {
        Assert-That (-not (Test-Path -LiteralPath $dataDir)) 'uninstall -DeleteMyData: the data folder is gone'
    } else {
        Assert-That (Test-Path -LiteralPath $dataDir) 'uninstall: the data folder was kept (default promise)'
    }
}
catch {
    Write-Host "FAIL  script error: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
    $script:failures.Add("script error: $($_.Exception.Message)")
}
finally {
    if ($mcpProcess -and -not $mcpProcess.HasExited) { $mcpProcess.Kill() }
    Get-Process TimeTracker, TimeTracker.Mcp -ErrorAction SilentlyContinue | Stop-Process -Force
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($script:failures.Count -gt 0) {
    Write-Host ''
    Write-Host "$($script:failures.Count) check(s) failed:"
    $script:failures | ForEach-Object { Write-Host "  - $_" }
    exit 1
}
Write-Host ''
Write-Host 'All install/uninstall checks passed.'
