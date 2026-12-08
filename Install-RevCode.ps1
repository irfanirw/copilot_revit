# ============================================================
#  RevCode - Revit 2025 C# Code Editor  |  No-Admin Installer
#  Author: Irfan Irwanuddin
# ============================================================
#
#  Usage:   Right-click -> "Run with PowerShell"
#           or:  powershell -ExecutionPolicy Bypass -File Install-RevCode.ps1
#
#  To uninstall:  powershell -ExecutionPolicy Bypass -File Install-RevCode.ps1 -Uninstall
#
#  Revit can stay open. Each install goes into its own versioned folder
#  (Addins\<year>\RevCode\v<version>_<timestamp>) and the .addin manifest is
#  switched to it in one step. Revit sessions that are already open keep the
#  version they loaded; any Revit window started afterwards loads the new one.
#  Older versions are removed once no Revit session is using them.
#
# ============================================================

param(
    [switch]$Uninstall,
    [switch]$Silent
)

$ErrorActionPreference = "Stop"

# ---- Configuration ----
$AppName        = "RevCode"
$AppVersion     = "1.0.0"
$RevitVersion   = "2025"
$AddinsRoot     = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$PluginFolder   = Join-Path $AddinsRoot $AppName
$AddinManifest  = Join-Path $AddinsRoot "$AppName.addin"
$ScriptDir      = Split-Path -Parent $MyInvocation.MyCommand.Definition
$SourceDir      = Join-Path $ScriptDir "src\RevCode\bin\Release"
$SourceAddin    = Join-Path $ScriptDir "src\RevCode\RevCode.addin"
$CleanupKey     = "HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce"
$CleanupValue   = "$AppName-Cleanup"
$VersionPattern = '^v\d+(\.\d+)*_\d{8}-\d{6}$'

# ---- Helpers ----
function Write-Banner {
    Write-Host ""
    Write-Host "  ======================================" -ForegroundColor Cyan
    Write-Host "    $AppName v$AppVersion"                 -ForegroundColor Cyan
    Write-Host "    C# Code Editor for Revit"                           -ForegroundColor Cyan
    Write-Host "    Installer for Revit $RevitVersion"    -ForegroundColor Cyan
    Write-Host "  ======================================" -ForegroundColor Cyan
    Write-Host ""
}

function Test-RevitRunning {
    return [bool](Get-Process -Name "Revit" -ErrorAction SilentlyContinue)
}

# True if another process holds the file open (e.g. a DLL loaded by Revit).
function Test-FileLocked([string]$Path) {
    try {
        $stream = [System.IO.File]::Open($Path, 'Open', 'ReadWrite', 'None')
        $stream.Close()
        return $false
    } catch {
        # Sharing violations surface as IOException (possibly wrapped by PowerShell)
        $e = $_.Exception
        while ($e.InnerException) { $e = $e.InnerException }
        return ($e -is [System.IO.IOException])
    }
}

# True if any file under the given paths is locked.
function Test-InUse([string[]]$Paths) {
    foreach ($p in $Paths) {
        if (-not (Test-Path -LiteralPath $p)) { continue }
        $item = Get-Item -LiteralPath $p -Force
        if ($item.PSIsContainer) {
            $files = Get-ChildItem -LiteralPath $p -Recurse -File -Force -ErrorAction SilentlyContinue
        } else {
            $files = @($item)
        }
        foreach ($f in $files) {
            if (Test-FileLocked $f.FullName) { return $true }
        }
    }
    return $false
}

# Removes every install under $PluginFolder except $Keep. A version that a
# running Revit session still has loaded is left untouched (never partially
# deleted). Returns the number of versions left in place because they are in use.
function Remove-OldVersions([string]$Keep) {
    if (-not (Test-Path -LiteralPath $PluginFolder)) { return 0 }

    $items = @(Get-ChildItem -LiteralPath $PluginFolder -Force | Where-Object { $_.Name -ne $Keep })
    $versioned = @($items | Where-Object { $_.PSIsContainer -and $_.Name -match $VersionPattern })
    # Files and folders from the old flat layout (DLLs directly in the plugin folder)
    $legacy = @($items | Where-Object { -not ($_.PSIsContainer -and $_.Name -match $VersionPattern) })

    $inUse = 0
    foreach ($dir in $versioned) {
        if (Test-InUse @($dir.FullName)) { $inUse++; continue }
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($legacy.Count -gt 0) {
        if (Test-InUse @($legacy | ForEach-Object { $_.FullName })) {
            $inUse++
        } else {
            foreach ($item in $legacy) {
                Remove-Item -LiteralPath $item.FullName -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }
    return $inUse
}

# Writes the .addin manifest pointing at $AssemblyPath. The file is written
# next to the target and swapped in, so a Revit window starting at the same
# moment never reads a half-written manifest.
function Write-AddinManifest([string]$Template, [string]$AssemblyPath) {
    $xml = New-Object System.Xml.XmlDocument
    $xml.Load($Template)
    $node = $xml.SelectSingleNode('/RevitAddIns/AddIn/Assembly')
    if (-not $node) { throw "No <Assembly> element in $Template" }
    $node.InnerText = $AssemblyPath

    $tmp = "$AddinManifest.tmp"
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Indent = $true
    $settings.Encoding = New-Object System.Text.UTF8Encoding($false)
    $writer = [System.Xml.XmlWriter]::Create($tmp, $settings)
    try { $xml.Save($writer) } finally { $writer.Close() }

    # Retry briefly in case a starting Revit window is reading the manifest
    for ($attempt = 1; ; $attempt++) {
        try {
            if (Test-Path -LiteralPath $AddinManifest) {
                [System.IO.File]::Replace($tmp, $AddinManifest, [NullString]::Value)
            } else {
                [System.IO.File]::Move($tmp, $AddinManifest)
            }
            break
        } catch {
            if ($attempt -ge 5) {
                Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
                throw
            }
            Start-Sleep -Seconds 1
        }
    }
}

function Write-RevitNotice {
    if (Test-RevitRunning) {
        Write-Host "  [i] Revit is running. That's fine: open sessions keep their current" -ForegroundColor Yellow
        Write-Host "      version, and Revit windows opened from now on use the new one." -ForegroundColor Yellow
        Write-Host ""
    }
}

# ---- Uninstall ----
if ($Uninstall) {
    Write-Banner
    Write-Host "  Uninstalling $AppName..." -ForegroundColor Yellow
    Write-Host ""

    $removed = $false

    # Removing the manifest first stops new Revit windows from loading the plugin.
    if (Test-Path -LiteralPath $AddinManifest) {
        Remove-Item -LiteralPath $AddinManifest -Force
        Write-Host "  [OK] Removed addin manifest (new Revit windows will not load $AppName)" -ForegroundColor Green
        $removed = $true
    }

    if (Test-Path -LiteralPath $PluginFolder) {
        $inUse = Remove-OldVersions ""
        if ($inUse -eq 0) {
            Remove-Item -LiteralPath $PluginFolder -Recurse -Force -ErrorAction SilentlyContinue
            Remove-ItemProperty -Path $CleanupKey -Name $CleanupValue -ErrorAction SilentlyContinue
            Write-Host "  [OK] Removed plugin files" -ForegroundColor Green
        } else {
            # Files loaded by an open Revit session: delete them at next sign-in.
            if (-not (Test-Path $CleanupKey)) { New-Item -Path $CleanupKey -Force | Out-Null }
            $cmd = "cmd.exe /c rmdir /s /q `"$PluginFolder`""
            New-ItemProperty -Path $CleanupKey -Name $CleanupValue -Value $cmd -PropertyType String -Force | Out-Null
            Write-Host "  [--] Some plugin files are in use by an open Revit session." -ForegroundColor Yellow
            Write-Host "       They will be deleted the next time you sign in to Windows," -ForegroundColor Yellow
            Write-Host "       or run this uninstaller again after closing Revit." -ForegroundColor Yellow
        }
        $removed = $true
    }

    Write-Host ""
    if ($removed) {
        Write-Host "  $AppName has been uninstalled." -ForegroundColor Green
        if (Test-RevitRunning) {
            Write-Host "  Revit windows that are already open keep it until they are closed." -ForegroundColor Gray
        }
    } else {
        Write-Host "  $AppName was not installed." -ForegroundColor Yellow
    }

    Write-Host ""
    if (-not $Silent) { Read-Host "  Press Enter to exit" }
    exit 0
}

# ---- Install ----
Write-Banner

# Validate source exists
if (-not (Test-Path (Join-Path $SourceDir "$AppName.dll"))) {
    Write-Host "  [ERROR] Build output not found at:" -ForegroundColor Red
    Write-Host "          $SourceDir" -ForegroundColor Red
    Write-Host ""
    Write-Host "  Please build the solution first:" -ForegroundColor Yellow
    Write-Host "    dotnet build RevAI.sln -c Release" -ForegroundColor White
    Write-Host "  or:  msbuild RevAI.sln /p:Configuration=Release" -ForegroundColor White
    Write-Host ""
    if (-not $Silent) { Read-Host "  Press Enter to exit" }
    exit 1
}

$Stamp      = "v{0}_{1}" -f $AppVersion, (Get-Date -Format "yyyyMMdd-HHmmss")
$InstallDir = Join-Path $PluginFolder $Stamp
$InstallDll = Join-Path $InstallDir "$AppName.dll"

Write-RevitNotice

# Show install info
Write-Host "  Install location:"
Write-Host "    Plugin:   $InstallDir" -ForegroundColor Gray
Write-Host "    Manifest: $AddinManifest" -ForegroundColor Gray
Write-Host ""

if (-not $Silent) {
    $confirm = Read-Host "  Proceed with installation? (Y/n)"
    if ($confirm -and $confirm -notin @("Y", "y", "yes", "")) {
        Write-Host "  Installation cancelled." -ForegroundColor Yellow
        exit 0
    }
    Write-Host ""
}

# A cleanup left by an earlier uninstall must not delete this new install.
Remove-ItemProperty -Path $CleanupKey -Name $CleanupValue -ErrorAction SilentlyContinue

# Step 1: Copy plugin files into a new versioned folder
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
try {
    Copy-Item "$SourceDir\*" -Destination $InstallDir -Recurse -Force
} catch {
    Remove-Item -LiteralPath $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    throw
}
Write-Host "  [OK] Copied plugin files" -ForegroundColor Green

# Step 2: Sign the DLL if code signing cert is available (before Revit can load it)
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
    Where-Object { $_.Subject -like "*Irfan Irwanuddin*" } |
    Select-Object -First 1

if ($cert) {
    $sig = Set-AuthenticodeSignature -FilePath $InstallDll -Certificate $cert -HashAlgorithm SHA256 -TimestampServer "http://timestamp.digicert.com" -ErrorAction SilentlyContinue
    if ($sig.Status -eq "Valid") {
        Write-Host "  [OK] Code-signed $AppName.dll" -ForegroundColor Green
    } else {
        Write-Host "  [--] Code signing skipped (cert not fully trusted)" -ForegroundColor DarkGray
    }
} else {
    Write-Host "  [--] Code signing skipped (no certificate found)" -ForegroundColor DarkGray
}

# Step 3: Point the .addin manifest at the new version
$template = $SourceAddin
if (-not (Test-Path -LiteralPath $template)) { $template = Join-Path $SourceDir "$AppName.addin" }
if (-not (Test-Path -LiteralPath $template)) {
    Write-Host "  [ERROR] $AppName.addin manifest not found in the package." -ForegroundColor Red
    Remove-Item -LiteralPath $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    if (-not $Silent) { Read-Host "  Press Enter to exit" }
    exit 1
}
Write-AddinManifest $template $InstallDll
Write-Host "  [OK] Installed addin manifest" -ForegroundColor Green

# Step 4: Seed default script gallery files into the user script folder
$defaultScriptDir = Join-Path $ScriptDir 'src\RevCode\DefaultScripts'
$scriptUserFolder = Join-Path $env:APPDATA 'RevCode\Scripts'
if (-not (Test-Path $scriptUserFolder)) {
    New-Item -ItemType Directory -Path $scriptUserFolder -Force | Out-Null
}

if (Test-Path $defaultScriptDir) {
    # Copy any default scripts the user does not have yet; never overwrite existing files
    $added = 0
    foreach ($file in Get-ChildItem -Path $defaultScriptDir -Filter '*.cs' -File) {
        $target = Join-Path $scriptUserFolder $file.Name
        if (-not (Test-Path -LiteralPath $target)) {
            Copy-Item -LiteralPath $file.FullName -Destination $target
            $added++
        }
    }
    if ($added -gt 0) {
        Write-Host "  [OK] Added $added default script(s) to $scriptUserFolder" -ForegroundColor Green
    } else {
        Write-Host "  [--] Default scripts already present; existing user scripts preserved" -ForegroundColor DarkGray
    }
} else {
    Write-Host "  [--] Default scripts folder not found; gallery will start empty" -ForegroundColor DarkGray
}

# Step 5: Remove older versions that no Revit session is using
$inUse = Remove-OldVersions $Stamp
if ($inUse -gt 0) {
    Write-Host "  [--] Previous version kept: an open Revit session is using it." -ForegroundColor DarkGray
    Write-Host "       It will be removed by the next install or update." -ForegroundColor DarkGray
} else {
    Write-Host "  [OK] Removed previous versions" -ForegroundColor Green
}

# Done
Write-Host ""
Write-Host "  ======================================" -ForegroundColor Green
Write-Host "    Installation complete!" -ForegroundColor Green
Write-Host "  ======================================" -ForegroundColor Green
Write-Host ""
if (Test-RevitRunning) {
    Write-Host "  Open a new Revit $RevitVersion window to use $AppName v$AppVersion." -ForegroundColor White
    Write-Host "  Revit windows that were already open keep the version they loaded." -ForegroundColor White
} else {
    Write-Host "  Launch Revit $RevitVersion to use $AppName v$AppVersion." -ForegroundColor White
}
Write-Host "  The plugin will appear under the 'Code & Automations' tab." -ForegroundColor White
Write-Host ""

if (-not $Silent) { Read-Host "  Press Enter to exit" }
