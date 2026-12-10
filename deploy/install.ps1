<#
.SYNOPSIS
    Installs Office Time Tracker for the current user.

.DESCRIPTION
    Per-user install into %LOCALAPPDATA%\Programs\TimeTracker. Deliberately not
    Program Files: that needs administrator rights, and a tool this size should not
    require IT involvement to trial. It also keeps the application beside the data it
    owns, which already lives under %LOCALAPPDATA%.

    Your timesheet database is NOT touched by install, upgrade or uninstall.

.PARAMETER RunAtStartup
    Add a Startup shortcut so the widget is there when you log in.

.PARAMETER Source
    Folder holding the published exes. Defaults to the dist folder beside this script.

.PARAMETER InstallDir
    Where the exes are copied. Defaults to %LOCALAPPDATA%\Programs\TimeTracker. Only for
    testing the installer (CI uses a temp folder); normal users never need it.

.PARAMETER ConfigPath
    The Claude Desktop config file to register the MCP server in. Defaults to
    %APPDATA%\Claude\claude_desktop_config.json. Only for testing the installer.

.EXAMPLE
    .\install.ps1 -RunAtStartup
#>
[CmdletBinding()]
param(
    [switch] $RunAtStartup,
    [string] $Source = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist'),
    [string] $InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\TimeTracker'),
    [string] $ConfigPath = (Join-Path $env:APPDATA 'Claude\claude_desktop_config.json')
)

$ErrorActionPreference = 'Stop'

$appName    = 'Office Time Tracker'
$dataDir    = Join-Path $env:LOCALAPPDATA 'TimeTracker'
$startMenu  = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$startup    = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Startup'

$appExe = Join-Path $Source 'app\TimeTracker.exe'
$mcpExe = Join-Path $Source 'mcp\TimeTracker.Mcp.exe'

foreach ($f in @($appExe, $mcpExe)) {
    if (-not (Test-Path -LiteralPath $f)) {
        throw "Not found: $f`nRun deploy\publish.ps1 first (it builds the exes into dist\)."
    }
}

# Read the Claude Desktop config first. A malformed file then stops the install before any
# exe is copied, instead of leaving a half-installed app behind.
$claudeConfig = $ConfigPath
$claudePresent = Test-Path -LiteralPath (Split-Path $claudeConfig -Parent)
$config = $null
if ($claudePresent) {
    try {
        $config = if (Test-Path -LiteralPath $claudeConfig) {
            Get-Content -LiteralPath $claudeConfig -Raw | ConvertFrom-Json
        } else {
            [pscustomobject]@{}
        }
    } catch {
        throw "Could not read $claudeConfig as JSON ($($_.Exception.Message)). Fix or move that file, then run the installer again. Nothing was installed."
    }
    if ($null -eq $config) { $config = [pscustomobject]@{} }   # empty file
}

Write-Host "Installing $appName" -ForegroundColor Cyan
Write-Host "  to $installDir"

# Stop a running copy, otherwise the file copy fails with a lock nobody expects.
$running = Get-Process TimeTracker -ErrorAction SilentlyContinue
if ($running) {
    Write-Host '  stopping the running widget'
    $running | Stop-Process -Force
    Start-Sleep -Seconds 2
}

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# Owner-only ACL on the install folder: no inherited entries, so only this user, SYSTEM and
# Administrators can replace the exes that Claude Desktop and the Startup shortcut launch.
# This does not stop code running as the same user (the stated trust boundary, see
# SECURITY.md); it closes off other local accounts if the parent folder is ever looser.
$acl = New-Object System.Security.AccessControl.DirectorySecurity
$acl.SetAccessRuleProtection($true, $false)
$sids = @(
    [Security.Principal.WindowsIdentity]::GetCurrent().User,
    (New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'),      # SYSTEM
    (New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544')   # Administrators
)
foreach ($sid in $sids) {
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule(
        $sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow')))
}
Set-Acl -LiteralPath $installDir -AclObject $acl

Copy-Item -LiteralPath $appExe -Destination $installDir -Force
Copy-Item -LiteralPath $mcpExe -Destination $installDir -Force

$installedApp = Join-Path $installDir 'TimeTracker.exe'
$installedMcp = Join-Path $installDir 'TimeTracker.Mcp.exe'

function New-Shortcut {
    param([string] $Path, [string] $Target, [string] $Description)
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($Path)
    $link.TargetPath       = $Target
    $link.WorkingDirectory = Split-Path $Target -Parent
    $link.Description      = $Description
    $link.Save()
    [Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null
}

New-Shortcut -Path (Join-Path $startMenu "$appName.lnk") `
             -Target $installedApp -Description 'Track working hours and activities'
Write-Host '  Start Menu shortcut created'

$startupLink = Join-Path $startup "$appName.lnk"
if ($RunAtStartup) {
    New-Shortcut -Path $startupLink -Target $installedApp -Description 'Start with Windows'
    Write-Host '  will start with Windows'
} elseif (Test-Path $startupLink) {
    Remove-Item $startupLink -Force
    Write-Host '  removed from startup (pass -RunAtStartup to keep it)'
}

# Register the MCP server with Claude Desktop if it is present. Merged into the existing
# config rather than overwritten — clobbering someone's other MCP servers would be rude.
if ($claudePresent) {
    if (-not $config.PSObject.Properties['mcpServers']) {
        $config | Add-Member -NotePropertyName mcpServers -NotePropertyValue ([pscustomobject]@{})
    }

    $entry = [pscustomobject]@{ command = $installedMcp; args = @() }
    if ($config.mcpServers.PSObject.Properties['timetracker']) {
        $config.mcpServers.timetracker = $entry
    } else {
        $config.mcpServers | Add-Member -NotePropertyName timetracker -NotePropertyValue $entry
    }

    # Keep a copy of the original: ConvertTo-Json reformats the file and can drop content it
    # does not understand. Timestamped, so a second install never overwrites the first backup.
    if (Test-Path -LiteralPath $claudeConfig) {
        $backup = "$claudeConfig.$(Get-Date -Format 'yyyyMMdd-HHmmss').bak"
        Copy-Item -LiteralPath $claudeConfig -Destination $backup
        Write-Host "  backed up the Claude config to $backup"
    }

    # UTF-8 without a BOM: Windows PowerShell 5.1 'Set-Content -Encoding utf8' adds one,
    # which can break Claude's JSON parser.
    $json = $config | ConvertTo-Json -Depth 10
    [IO.File]::WriteAllText($claudeConfig, $json, (New-Object Text.UTF8Encoding($false)))
    Write-Host '  registered the MCP server with Claude Desktop (restart Claude to pick it up)'
} else {
    Write-Host '  Claude Desktop not found - MCP server installed but not registered'
    Write-Host "     point any MCP client at: $installedMcp"
}

Write-Host ''
Write-Host "Installed. Your data stays at $dataDir and was not touched." -ForegroundColor Green
Write-Host "Start it from the Start Menu, or run: $installedApp"
