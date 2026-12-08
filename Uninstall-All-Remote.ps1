# ============================================================
#  RevAI Platform - Remote Uninstaller
#  Removes RevAI and RevCopilot from Revit 2025 in one step.
#  Nothing is downloaded besides this script. No admin needed.
#  Author: Irfan Irwanuddin
# ============================================================
#
#  One-liner usage (Command Prompt / any terminal):
#    powershell -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Uninstall-All-Remote.ps1').Content))"
#
#  One-liner usage (PowerShell):
#    & ([scriptblock]::Create((irm 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Uninstall-All-Remote.ps1')))
#
#  Uninstall only one plugin: append  -Plugin RevAI  (or  -Plugin RevCopilot).
#
#  Revit can stay open. The .addin manifests are removed straight away, so new
#  Revit windows no longer load the plugins. Plugin files still loaded by an
#  open Revit session are deleted the next time you sign in to Windows.
#
# ============================================================

param(
    [ValidateSet('RevAI', 'RevCopilot')]
    [string[]]$Plugin = @('RevAI', 'RevCopilot')
)

$ErrorActionPreference = 'Stop'

$RevitVersion = '2025'
$AddinsRoot   = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$CleanupKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce'

# True if any file under $Path is held open by another process (e.g. Revit).
function Test-InUse([string]$Path) {
    $files = Get-ChildItem -LiteralPath $Path -Recurse -File -Force -ErrorAction SilentlyContinue
    foreach ($f in $files) {
        try {
            $stream = [System.IO.File]::Open($f.FullName, 'Open', 'ReadWrite', 'None')
            $stream.Close()
        } catch {
            $e = $_.Exception
            while ($e.InnerException) { $e = $e.InnerException }
            if ($e -is [System.IO.IOException]) { return $true }
        }
    }
    return $false
}

Write-Host ''
Write-Host '  ============================================' -ForegroundColor Cyan
Write-Host '    RevAI Platform - Remote Uninstaller'        -ForegroundColor Cyan
Write-Host '    github.com/irfanirw/copilot_revit'          -ForegroundColor Cyan
Write-Host '  ============================================' -ForegroundColor Cyan
Write-Host ''

$revitRunning = [bool](Get-Process -Name 'Revit' -ErrorAction SilentlyContinue)

foreach ($AppName in $Plugin) {
    $Manifest     = Join-Path $AddinsRoot "$AppName.addin"
    $PluginFolder = Join-Path $AddinsRoot $AppName
    $CleanupValue = "$AppName-Cleanup"
    $removed      = $false

    Write-Host "  ---- $AppName ----" -ForegroundColor Cyan

    # Removing the manifest first stops new Revit windows from loading the plugin.
    if (Test-Path -LiteralPath $Manifest) {
        Remove-Item -LiteralPath $Manifest -Force
        Write-Host '  [OK] Removed addin manifest' -ForegroundColor Green
        $removed = $true
    }

    if (Test-Path -LiteralPath $PluginFolder) {
        if (Test-InUse $PluginFolder) {
            if (-not (Test-Path $CleanupKey)) { New-Item -Path $CleanupKey -Force | Out-Null }
            $cmd = "cmd.exe /c rmdir /s /q `"$PluginFolder`""
            New-ItemProperty -Path $CleanupKey -Name $CleanupValue -Value $cmd -PropertyType String -Force | Out-Null
            Write-Host '  [--] Plugin files are in use by an open Revit session.' -ForegroundColor Yellow
            Write-Host '       They will be deleted the next time you sign in to Windows.' -ForegroundColor Yellow
        } else {
            Remove-Item -LiteralPath $PluginFolder -Recurse -Force
            Remove-ItemProperty -Path $CleanupKey -Name $CleanupValue -ErrorAction SilentlyContinue
            Write-Host '  [OK] Removed plugin files' -ForegroundColor Green
        }
        $removed = $true
    }

    if ($removed) {
        Write-Host "  $AppName has been uninstalled." -ForegroundColor Green
    } else {
        Write-Host "  $AppName was not installed." -ForegroundColor DarkGray
    }
    Write-Host ''
}

if ($revitRunning) {
    Write-Host '  Revit windows that are already open keep the plugins until they are closed.' -ForegroundColor Gray
    Write-Host ''
}
Write-Host '  Your RevAI settings (%APPDATA%\RevAI) were kept. Delete that folder to remove them too.' -ForegroundColor DarkGray
Write-Host ''
