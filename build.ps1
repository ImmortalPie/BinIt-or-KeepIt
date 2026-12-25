# Build script for BinIt or KeepIt (portable Windows .exe, zero external dependencies)
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$NetDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$WpfDir = Join-Path $NetDir "WPF"

if (-not (Test-Path $Csc)) {
    throw "C# compiler not found at $Csc"
}

$AssetsDir = Join-Path $Root "assets"
$DistDir = Join-Path $Root "dist"
$ObjDir = Join-Path $Root "obj"

foreach ($d in @($AssetsDir, $DistDir, $ObjDir)) {
    if (-not (Test-Path $d)) {
        New-Item -ItemType Directory -Path $d | Out-Null
    }
}

$IconToolExe = Join-Path $ObjDir "GenerateIcon.exe"
$IconIco = Join-Path $AssetsDir "app.ico"
$IconPreview = Join-Path $AssetsDir "app_icon_256.png"
$OutExe = Join-Path $DistDir "BinItOrKeepIt.exe"

Write-Host "[1/2] Generating multi-resolution app icon..."
& $Csc `
    /nologo `
    /target:exe `
    /optimize+ `
    /out:$IconToolExe `
    /r:System.Drawing.dll `
    (Join-Path $Root "tools\GenerateIcon.cs")

if ($LASTEXITCODE -ne 0) {
    throw "Failed to compile icon generator."
}

& $IconToolExe $IconIco $IconPreview
if ($LASTEXITCODE -ne 0) {
    throw "Failed to generate app icon."
}

Write-Host "[2/2] Compiling portable BinItOrKeepIt.exe..."
$ManifestPath = Join-Path $Root "src\app.manifest"
$Sources = @(
    "src\AssemblyInfo.cs",
    "src\Models.cs",
    "src\NativeShell.cs",
    "src\PhotoLoader.cs",
    "src\SessionStore.cs",
    "src\UpdateChecker.cs",
    "src\UiTheme.cs",
    "src\ExitPromptDialog.cs",
    "src\UpdateDialog.cs",
    "src\MainWindow.cs",
    "src\Program.cs"
) | ForEach-Object { Join-Path $Root $_ }

$CscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/win32manifest:$ManifestPath",
    "/win32icon:$IconIco",
    "/resource:$IconIco,BinItOrKeepIt.app.ico",
    "/out:$OutExe",
    "/r:$WpfDir\PresentationCore.dll",
    "/r:$WpfDir\PresentationFramework.dll",
    "/r:$WpfDir\WindowsBase.dll",
    "/r:$NetDir\System.Xaml.dll",
    "/r:$NetDir\System.Drawing.dll",
    "/r:$NetDir\System.Runtime.Serialization.dll",
    "/r:$NetDir\Microsoft.VisualBasic.dll",
    "/r:$NetDir\System.Windows.Forms.dll"
) + $Sources

& $Csc @CscArgs

if ($LASTEXITCODE -ne 0) {
    throw "Failed to compile BinItOrKeepIt.exe."
}

$SizeKb = [Math]::Round((Get-Item $OutExe).Length / 1KB, 1)
Write-Host ""
Write-Host "Build succeeded!"
Write-Host "Portable executable: $OutExe ($SizeKb KB)"
