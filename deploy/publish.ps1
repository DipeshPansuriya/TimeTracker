<#
.SYNOPSIS
    Builds the two self-contained exes that install.ps1 copies.

.DESCRIPTION
    Publishes the widget and the MCP server for win-x64 into dist\app and dist\mcp
    (dist\ is git-ignored). Run from a Windows machine with the .NET SDK installed.

.EXAMPLE
    .\deploy\publish.ps1
#>
[CmdletBinding()]
param(
    [string] $Output = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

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

Write-Host ''
Write-Host "Done. Next: .\deploy\install.ps1 (add -RunAtStartup to launch at logon)." -ForegroundColor Green
