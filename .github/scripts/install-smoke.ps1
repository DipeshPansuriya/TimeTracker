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

function Write-Tail {
    param([string] $Title, [string] $Path, [int] $Lines = 40)
    if (-not (Test-Path -LiteralPath $Path)) { Write-Host "  ${Title}: (no file)"; return }
    $text = @(Get-Content -LiteralPath $Path -Tail $Lines -ErrorAction SilentlyContinue)
    if ($text.Count -eq 0) { Write-Host "  ${Title}: (empty)"; return }
    Write-Host "  $Title (last $($text.Count) lines):"
    $text | ForEach-Object { Write-Host "    $_" }
}

# Printed when the widget is not running after the wait. Answers: did it exit (and with what
# code), what did it write, what did Windows log, did .NET leave a dump or a data folder.
function Write-WidgetDiagnostics {
    param($Process, [string] $OutFile, [string] $ErrFile, [datetime] $Since, [string] $DumpFile, [string] $DataDir)
    Write-Host '::group::widget diagnostics'
    $Process.Refresh()
    Write-Host "  process id $($Process.Id); exited: $($Process.HasExited)"
    if ($Process.HasExited) { Write-Host "  exit code: $($Process.ExitCode) (0x$('{0:X8}' -f $Process.ExitCode))" }
    $still = @(Get-Process -Name TimeTracker -ErrorAction SilentlyContinue)
    Write-Host "  TimeTracker processes now running: $($still.Count)"
    Write-Tail 'stdout (with COREHOST_TRACE)' $OutFile
    Write-Tail 'stderr' $ErrFile
    Write-Host "  .NET crash dump: $(if (Test-Path -LiteralPath $DumpFile) { $DumpFile + ' (' + (Get-Item -LiteralPath $DumpFile).Length + ' bytes)' } else { 'none written' })"
    Write-Host "  data folder $DataDir exists: $(Test-Path -LiteralPath $DataDir)"
    Write-Tail 'app.log' (Join-Path $DataDir 'app.log') 20
    Write-Host "  Application event log, errors and warnings since $($Since.ToString('HH:mm:ss')):"
    try {
        $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2, 3; StartTime = $Since } -ErrorAction Stop)
        if ($events.Count -eq 0) { Write-Host '    (none)' }
        $events | Select-Object -First 8 | ForEach-Object {
            $msg = ($_.Message -replace '\s+', ' ')
            if ($msg.Length -gt 1500) { $msg = $msg.Substring(0, 1500) + '...' }
            Write-Host "    [$($_.TimeCreated.ToString('HH:mm:ss'))] $($_.ProviderName) id $($_.Id): $msg"
        }
    }
    catch { Write-Host "    (no events found or log not readable: $($_.Exception.Message))" }
    Write-Host '::endgroup::'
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
# install.ps1 copies only the exe, so the publish must be one file: native libraries (WPF's
# *_cor3.dll, SQLCipher's e_sqlcipher.dll) have to be folded in, not left loose beside it.
foreach ($d in 'app', 'mcp') {
    $loose = @(Get-ChildItem -LiteralPath (Join-Path $dist $d) -Filter '*.dll' -ErrorAction SilentlyContinue)
    Assert-That ($loose.Count -eq 0) "publish.ps1: dist\$d is a single exe, no loose DLLs ($(($loose | ForEach-Object Name) -join ', '))"
}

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
    # Output goes to files and COREHOST_TRACE / a mini dump are on, so a failed start explains itself.
    $outFile  = Join-Path $work 'widget.out.txt'
    $errFile  = Join-Path $work 'widget.err.txt'
    $dumpFile = Join-Path $work 'widget.dmp'
    $since    = (Get-Date).AddSeconds(-5)
    $env:COREHOST_TRACE = '1'
    $env:DOTNET_DbgEnableMiniDump = '1'
    $env:DOTNET_DbgMiniDumpType = '1'
    $env:DOTNET_DbgMiniDumpName = $dumpFile
    try {
        $widget = Start-Process -FilePath $installedApp -PassThru -RedirectStandardOutput $outFile -RedirectStandardError $errFile
    }
    finally {
        Remove-Item Env:\COREHOST_TRACE, Env:\DOTNET_DbgEnableMiniDump, Env:\DOTNET_DbgMiniDumpType, Env:\DOTNET_DbgMiniDumpName -ErrorAction SilentlyContinue
    }
    Start-Sleep -Seconds 6
    $widget.Refresh()
    $widgetUp = -not $widget.HasExited
    Assert-That $widgetUp 'run: the installed widget starts and stays up for 6 s'
    if (-not $widgetUp) { Write-WidgetDiagnostics $widget $outFile $errFile $since $dumpFile $dataDir }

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
