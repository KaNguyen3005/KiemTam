param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$Notes = "",
    [string]$Owner = "KaNguyen3005",
    [string]$Repo = "KiemTam",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Phiên bản phải có dạng Major.Minor.Patch (ví dụ: 1.0.1)."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$csprojPath = Join-Path $repoRoot "src\KiemTam.App\KiemTam.App.csproj"
$buildScript = Join-Path $PSScriptRoot "build-installer.ps1"
$installerPath = Join-Path $repoRoot "dist\KiemTam-Setup-x64.exe"
$shaPath = Join-Path $repoRoot "dist\KiemTam-Setup-x64.exe.sha256"

# 1. Cập nhật <Version> trong KiemTam.App.csproj
$csprojContent = [System.IO.File]::ReadAllText($csprojPath, [System.Text.Encoding]::UTF8)
$updatedCsproj = [regex]::Replace($csprojContent, '<Version>[^<]+</Version>', "<Version>$Version</Version>")
if ($updatedCsproj -ne $csprojContent) {
    [System.IO.File]::WriteAllText($csprojPath, $updatedCsproj, [System.Text.UTF8Encoding]::new($false))
    Write-Host "==> Đã cập nhật Version trong KiemTam.App.csproj thành $Version"
}

# 2. Build bộ cài Release x64
if (-not $SkipBuild) {
    Get-Process -Name KiemTam -ErrorAction SilentlyContinue | Stop-Process -Force
    & $buildScript -Version $Version -OutputBaseFilename "KiemTam-Setup-x64"
}

if (-not (Test-Path $installerPath)) {
    throw "Không tìm thấy tệp bộ cài: $installerPath"
}

# 3. Tạo tệp SHA-256 kiểm tra toàn vẹn
$hash = (Get-FileHash -Path $installerPath -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText($shaPath, "$hash  KiemTam-Setup-x64.exe`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "==> SHA-256: $hash"

# 4. Lấy token GitHub (từ biến môi trường GITHUB_TOKEN hoặc Git Credential Manager)
$token = $env:GITHUB_TOKEN
if ([string]::IsNullOrWhiteSpace($token)) {
    $credOut = "protocol=https`nhost=github.com`n`n" | git credential fill
    $tokenLine = $credOut | Where-Object { $_ -like "password=*" } | Select-Object -First 1
    if (-not $tokenLine) {
        throw "Không tìm thấy GitHub token. Hãy đăng nhập git hoặc đặt biến môi trường GITHUB_TOKEN."
    }
    $token = $tokenLine.Substring("password=".Length).Trim()
}

$headers = @{
    Authorization = "Bearer $token"
    Accept = "application/vnd.github+json"
    "User-Agent" = "KiemTam-Release-Publisher"
    "X-GitHub-Api-Version" = "2022-11-28"
}

$tagName = "v$Version"
if ([string]::IsNullOrWhiteSpace($Notes)) {
    $Notes = "Bản phát hành Kiếm Tâm Desktop $Version cho Windows 10/11 x64.`n`n- Cài đặt ngoại tuyến, tự động giữ nguyên dữ liệu cá nhân (`%LOCALAPPDATA%\KiemTam\kiem-tam.db`)."
}

# 5. Tạo hoặc cập nhật GitHub Release
$release = $null
try {
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Owner/$Repo/releases/tags/$tagName" -Headers $headers -Method Get
    Write-Host "==> Release $tagName đã tồn tại (id=$($release.id)), sẽ cập nhật lại tài nguyên..."
} catch {
    $statusCode = $null
    if ($_.Exception.Response) { $statusCode = $_.Exception.Response.StatusCode.value__ }
    if ($statusCode -ne 404) { throw }
}

if (-not $release) {
    $bodyObj = @{
        tag_name = $tagName
        name = "Kiếm Tâm $Version"
        body = $Notes
        draft = $false
        prerelease = $false
    }
    $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes(($bodyObj | ConvertTo-Json -Compress))
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Owner/$Repo/releases" `
        -Headers $headers -Method Post -Body $bodyBytes -ContentType "application/json; charset=utf-8"
    Write-Host "==> Đã tạo Release $tagName (id=$($release.id))"
} else {
    $patchBytes = [System.Text.Encoding]::UTF8.GetBytes((@{ name = "Kiếm Tâm $Version"; body = $Notes; draft = $false; prerelease = $false } | ConvertTo-Json -Compress))
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Owner/$Repo/releases/$($release.id)" `
        -Headers $headers -Method Patch -Body $patchBytes -ContentType "application/json; charset=utf-8"
}

# 6. Upload tệp bộ cài & SHA-256 (xóa asset trùng tên nếu có)
function Upload-ReleaseAsset {
    param([object]$ReleaseObj, [string]$FilePath, [string]$ContentType)
    $fileName = [System.IO.Path]::GetFileName($FilePath)
    foreach ($existingAsset in $ReleaseObj.assets) {
        if ($existingAsset.name -eq $fileName) {
            Write-Host "    Xóa tệp cũ trên Release: $fileName"
            Invoke-RestMethod -Uri "https://api.github.com/repos/$Owner/$Repo/releases/assets/$($existingAsset.id)" -Headers $headers -Method Delete | Out-Null
        }
    }
    $uploadBase = ($ReleaseObj.upload_url -replace '\{\?name,label\}$', '')
    $uploadUri = "${uploadBase}?name=$([uri]::EscapeDataString($fileName))"
    Write-Host "==> Đang tải lên $fileName..."
    $uploadHeaders = @{
        Authorization = "Bearer $token"
        Accept = "application/vnd.github+json"
        "User-Agent" = "KiemTam-Release-Publisher"
        "X-GitHub-Api-Version" = "2022-11-28"
    }
    $uploaded = Invoke-RestMethod -Uri $uploadUri -Headers $uploadHeaders -Method Post -InFile $FilePath -ContentType $ContentType
    Write-Host "    Xong: $($uploaded.browser_download_url)"
}

Upload-ReleaseAsset -ReleaseObj $release -FilePath $installerPath -ContentType "application/octet-stream"
Upload-ReleaseAsset -ReleaseObj $release -FilePath $shaPath -ContentType "text/plain"

Write-Host ""
Write-Host "==> Phát hành hoàn tất!"
Write-Host "Trang Release : $($release.html_url)"
Write-Host "Link tải cố định: https://github.com/$Owner/$Repo/releases/latest/download/KiemTam-Setup-x64.exe"
