param(
    [string]$Version = "1.0.0",
    [string]$OutputBaseFilename = "KiemTam-Setup-x64"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnetCmd) { $dotnet = $dotnetCmd.Source } else { throw "Không tìm thấy dotnet SDK." }
}

$isccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    $isccCmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($isccCmd) { $iscc = $isccCmd.Source } else { throw "Không tìm thấy Inno Setup 6 (ISCC.exe)." }
}

$publishDir = Join-Path $repoRoot "publish\win-x64"
if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

Write-Host "==> Publish Release x64 self-contained (Version $Version)..."
& $dotnet publish (Join-Path $repoRoot "src\KiemTam.App\KiemTam.App.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true `
    -p:Version=$Version `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish thất bại với mã $LASTEXITCODE." }

Write-Host "==> Build bộ cài EXE bằng Inno Setup..."
& $iscc "/DMyAppVersion=$Version" "/O$(Join-Path $repoRoot 'dist')" "/F$OutputBaseFilename" (Join-Path $PSScriptRoot "KiemTam.iss")
if ($LASTEXITCODE -ne 0) { throw "ISCC thất bại với mã $LASTEXITCODE." }

$setupPath = Join-Path $repoRoot "dist\$OutputBaseFilename.exe"
if (-not (Test-Path $setupPath)) { throw "Không tìm thấy bộ cài đầu ra: $setupPath" }
$sizeMb = [math]::Round((Get-Item $setupPath).Length / 1MB, 2)
Write-Host "==> Hoàn tất: $setupPath ($sizeMb MB)"
