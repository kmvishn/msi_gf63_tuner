param(
    [switch]$Full,
    [switch]$Restore,
    [switch]$Deploy
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = Join-Path $env:USERPROFILE "dotnet-sdk\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) {
        throw "dotnet SDK not found at $dotnet or on PATH."
    }
    $dotnet = $cmd.Source
}

Push-Location $root
try {
    if ($Restore -or -not (Test-Path "YAMDCC.ConfigEditor\obj\project.assets.json")) {
        Write-Host "[1/3] Restoring solution packages..." -ForegroundColor Cyan
        & $dotnet restore YAMDCC.sln --force-evaluate
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    if ($Full) {
        Write-Host "[2/3] Building full solution (Release, Any CPU)..." -ForegroundColor Cyan
        & $dotnet build YAMDCC.sln -c Release -p:Platform="Any CPU" --no-restore -m
    } else {
        Write-Host "[2/3] Building single-binary suite (Release)..." -ForegroundColor Cyan
        & $dotnet build "YAMDCC.ConfigEditor\YAMDCC.ConfigEditor.csproj" -c Release --no-restore -m
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $outDir = Join-Path $root "YAMDCC.ConfigEditor\bin\Release\net48"
    $exe = Join-Path $outDir "msi_gf63_tuner.exe"
    $cfg = Join-Path $outDir "msi_gf63_tuner.exe.config"
    if (-not (Test-Path $exe)) {
        throw "Expected output binary not found at $exe"
    }

    Write-Host "[3/3] Refreshing release_pkg and standalone archive..." -ForegroundColor Cyan
    $pkgDir = Join-Path $root "release_pkg"
    Copy-Item $exe (Join-Path $pkgDir "msi_gf63_tuner.exe") -Force
    $loaderSrc = Join-Path $outDir "runtimes\win-x64\native\WebView2Loader.dll"
    if (Test-Path $loaderSrc) {
        Copy-Item $loaderSrc (Join-Path $pkgDir "WebView2Loader.dll") -Force
    }
    if (Test-Path $cfg) {
        Copy-Item $cfg (Join-Path $pkgDir "msi_gf63_tuner.exe.config") -Force
    }
    $propsXml = [xml](Get-Content (Join-Path $root "Directory.build.props"))
    $ver = ($propsXml.Project.PropertyGroup.VersionPrefix | Where-Object { $_ } | Select-Object -First 1)
    if (-not $ver) { $ver = "2.1.0" }
    Get-ChildItem $root -Filter "MSI-GF63-Tuner-v*-Standalone.zip" -ErrorAction SilentlyContinue | Remove-Item -Force
    $zipPath = Join-Path $root "MSI-GF63-Tuner-v$ver-Standalone.zip"
    Compress-Archive -Path (Join-Path $pkgDir "*") -DestinationPath $zipPath

    $info = Get-Item $exe
    Write-Host "Built: $($info.FullName) ($($info.Length) bytes)" -ForegroundColor Green

    if ($Deploy) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "deploy.ps1")
    }
}
finally {
    Pop-Location
}
