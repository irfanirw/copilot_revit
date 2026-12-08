# ============================================================
#  RevAI Platform - Unified Remote Installer
#  Installs or uninstalls RevAI and/or RevCopilot from GitHub.
#  RevCode now lives in its own repository: https://github.com/irfanirw/RevCode
#  Author: Irfan Irwanuddin
# ============================================================
#
#  One-liner usage (PowerShell):
#    iex (irm 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Install-All-Remote.ps1')
#
#  One-liner usage (Command Prompt / any terminal):
#    powershell -ExecutionPolicy Bypass -Command "iex (irm 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Install-All-Remote.ps1')"
#
#  To uninstall remotely: use the same script and pass -Uninstall.
#
#  Revit can stay open while this runs. Open Revit windows keep the version
#  they loaded; any Revit window opened afterwards loads the new version.
#
# ============================================================

param(
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'

# ---- Configuration ----
$RepoOwner = 'irfanirw'
$RepoName  = 'copilot_revit'
$Branch    = 'main'

# Map plugin name -> installer script path (relative to extracted repo root)
$Plugins = [ordered]@{
    'RevAI'      = 'Install-RevAI.ps1'
    'RevCopilot' = 'Install-RevCopilot.ps1'
}

# ---- Banner ----
Write-Host ''
Write-Host '  ============================================' -ForegroundColor Cyan
if ($Uninstall) {
    Write-Host '    RevAI Platform - Remote Uninstaller' -ForegroundColor Cyan
} else {
    Write-Host '    RevAI Platform - Remote Installer' -ForegroundColor Cyan
}
Write-Host "    github.com/$RepoOwner/$RepoName" -ForegroundColor Cyan
Write-Host '  ============================================' -ForegroundColor Cyan
Write-Host ''

# Revit can stay open: each installer stages the new version, and Revit
# windows opened afterwards load it.
if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    Write-Host '  [i] Revit is running. You can keep working: open sessions keep their' -ForegroundColor Yellow
    Write-Host '      current version, and new Revit windows will load the update.' -ForegroundColor Yellow
    Write-Host ''
}

# ---- Plugin selection menu ----
Write-Host '  Select plugins to install:' -ForegroundColor White
Write-Host ''
Write-Host '    [1]  RevAI      - AI Assistant (multi-provider)' -ForegroundColor White
Write-Host '    [2]  RevCopilot - Microsoft 365 Copilot integration' -ForegroundColor White
Write-Host '    [3]  Both       - Install both plugins' -ForegroundColor White
Write-Host ''
Write-Host '  (RevCode is installed separately: github.com/irfanirw/RevCode)' -ForegroundColor DarkGray
Write-Host ''

$choice = Read-Host '  Enter your choice (1/2/3)'
Write-Host ''

$ToInstall = switch ($choice.Trim()) {
    '1' { @('RevAI') }
    '2' { @('RevCopilot') }
    '3' { @('RevAI', 'RevCopilot') }
    default {
        Write-Host '  [!] Invalid choice. Please run the script again and enter 1, 2, or 3.' -ForegroundColor Yellow
        Write-Host ''
        Read-Host '  Press Enter to exit'
        exit 1
    }
}

Write-Host "  Installing: $($ToInstall -join ', ')" -ForegroundColor Cyan
Write-Host ''

# ---- Prepare temp directory ----
$TempDir = Join-Path $env:TEMP "RevAIPlatform_Install_$(Get-Random)"
New-Item -ItemType Directory -Path $TempDir -Force | Out-Null

try {
    # ---- Step 1: Download repo archive ----
    $ZipUrl  = "https://github.com/$RepoOwner/$RepoName/archive/refs/heads/$Branch.zip"
    $ZipPath = Join-Path $TempDir 'repo.zip'

    Write-Host '  [1/3] Downloading package from GitHub...' -ForegroundColor Cyan
    Write-Host "        $ZipUrl" -ForegroundColor DarkGray

    try {
        Invoke-WebRequest -Uri $ZipUrl -OutFile $ZipPath -UseBasicParsing
    }
    catch {
        Write-Host "  [ERROR] Download failed: $_" -ForegroundColor Red
        Write-Host ''
        Write-Host '  Please check your internet connection or visit:' -ForegroundColor Yellow
        Write-Host "  https://github.com/$RepoOwner/$RepoName" -ForegroundColor White
        Write-Host ''
        Read-Host '  Press Enter to exit'
        exit 1
    }

    Write-Host '  [OK]  Download complete.' -ForegroundColor Green

    # ---- Step 2: Extract the archive ----
    Write-Host '  [2/3] Extracting package...' -ForegroundColor Cyan
    Expand-Archive -Path $ZipPath -DestinationPath $TempDir -Force

    $ExtractedRoot = Join-Path $TempDir "$RepoName-$Branch"
    Write-Host '  [OK]  Extraction complete.' -ForegroundColor Green
    Write-Host ''

    # ---- Step 3: Run selected installers ----
    Write-Host '  [3/3] Running installer(s)...' -ForegroundColor Cyan
    Write-Host ''

    foreach ($PluginName in $ToInstall) {
        $RelativePath = $Plugins[$PluginName]
        $InstallerScript = Join-Path $ExtractedRoot $RelativePath

        if (-not (Test-Path $InstallerScript)) {
            Write-Host "  [WARN] Installer for $PluginName not found, skipping." -ForegroundColor Yellow
            Write-Host "         Expected: $InstallerScript" -ForegroundColor DarkGray
            continue
        }

        if ($Uninstall) {
            Write-Host "  ---- Uninstalling $PluginName ----" -ForegroundColor Cyan
            & powershell.exe -ExecutionPolicy Bypass -File $InstallerScript -Silent -Uninstall
        } else {
            Write-Host "  ---- Installing $PluginName ----" -ForegroundColor Cyan
            & powershell.exe -ExecutionPolicy Bypass -File $InstallerScript -Silent
        }
        Write-Host ''
    }

    # ---- Summary ----
    Write-Host '  ============================================' -ForegroundColor Green
    if ($Uninstall) {
        Write-Host '    All selected plugins uninstalled!' -ForegroundColor Green
    } else {
        Write-Host '    All selected plugins installed!' -ForegroundColor Green
    }
    Write-Host '  ============================================' -ForegroundColor Green
    Write-Host ''
    if (-not $Uninstall) {
        if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
            Write-Host '  Open a new Revit 2025 window to load the plugins.' -ForegroundColor White
            Write-Host '  Revit windows that were already open keep their previous version.' -ForegroundColor White
        } else {
            Write-Host '  Launch Revit 2025 to load the plugins.' -ForegroundColor White
        }
        Write-Host "  They appear under the 'Code & Automations' ribbon tab." -ForegroundColor White
        Write-Host ''
    }
}
finally {
    # ---- Cleanup temp files ----
    if (Test-Path $TempDir) {
        Remove-Item $TempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Read-Host '  Press Enter to exit'
