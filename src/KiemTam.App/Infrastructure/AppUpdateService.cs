using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using KiemTam.Core.Data;

namespace KiemTam.App.Infrastructure;

public sealed record AppUpdateInfo(
    string CurrentVersion,
    string LatestVersion,
    bool IsUpdateAvailable,
    string DownloadUrl,
    string? Sha256Url,
    long? InstallerSizeBytes,
    string ReleasePageUrl,
    string ReleaseNotes);

public sealed record UpdateCheckResult(
    bool IsSuccess,
    AppUpdateInfo? Info,
    string? ErrorMessage);

public sealed record UpdateDownloadResult(
    bool IsSuccess,
    string? InstallerPath,
    string? ErrorMessage);

public interface IAppUpdateService
{
    string CurrentVersion { get; }
    Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default);
    Task<UpdateDownloadResult> DownloadAndVerifyAsync(AppUpdateInfo info, IProgress<int>? progress = null, CancellationToken ct = default);
    void LaunchInstaller(string installerPath);
    void CleanupOldInstallers();
}

public sealed class AppUpdateService : IAppUpdateService
{
    public const string RepoOwner = "KaNguyen3005";
    public const string RepoName = "KiemTam";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
    public const string ReleasesPageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";
    public const string InstallerAssetName = "KiemTam-Setup-x64.exe";
    public const string Sha256AssetName = "KiemTam-Setup-x64.exe.sha256";

    private static readonly Regex Sha256Regex = new(@"\b([0-9a-fA-F]{64})\b", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly HttpMessageHandler? _customHandler;
    private readonly string _updatesDirectory;

    public AppUpdateService(
        KiemTamPaths paths,
        HttpMessageHandler? handler = null,
        string? currentVersionOverride = null,
        string? updatesDirectoryOverride = null)
    {
        CurrentVersion = NormalizeVersion(currentVersionOverride ?? ResolveAssemblyVersion());
        _updatesDirectory = updatesDirectoryOverride ?? Path.Combine(paths.DataDirectory, "updates");
        _customHandler = handler;

        _http = handler != null
            ? new HttpClient(handler, disposeHandler: false)
            : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(15);
        _http.DefaultRequestHeaders.UserAgent.Clear();
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KiemTam-Desktop", CurrentVersion));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public string CurrentVersion { get; }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    IsSuccess: true,
                    Info: new AppUpdateInfo(CurrentVersion, CurrentVersion, false, string.Empty, null, null, ReleasesPageUrl, string.Empty),
                    ErrorMessage: null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, null, $"Máy chủ cập nhật phản hồi lỗi ({(int)response.StatusCode}).");
            }

            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var parsed = ParseGitHubLatestRelease(json, CurrentVersion);
            if (parsed == null)
            {
                return new UpdateCheckResult(false, null, "Không đọc được thông tin phiên bản từ bản phát hành mới nhất.");
            }

            return new UpdateCheckResult(true, parsed, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new UpdateCheckResult(false, null, "Đã hủy kiểm tra cập nhật.");
        }
        catch (Exception)
        {
            return new UpdateCheckResult(false, null, "Không thể kết nối máy chủ cập nhật. Kiểm tra kết nối mạng và thử lại.");
        }
    }

    public async Task<UpdateDownloadResult> DownloadAndVerifyAsync(
        AppUpdateInfo info,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl) || !IsTrustedDownloadUrl(info.DownloadUrl))
            return new UpdateDownloadResult(false, null, "Đường dẫn tải bộ cài không hợp lệ.");

        Directory.CreateDirectory(_updatesDirectory);
        var safeVersion = Regex.Replace(info.LatestVersion, @"[^0-9A-Za-z._-]", "_");
        var finalPath = Path.Combine(_updatesDirectory, $"KiemTam-Setup-x64-{safeVersion}.exe");
        var partPath = finalPath + ".part";

        try
        {
            if (File.Exists(partPath))
                File.Delete(partPath);

            using var request = new HttpRequestMessage(HttpMethod.Get, info.DownloadUrl);
            using var downloadClient = CreateDownloadClient();
            using var response = await downloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new UpdateDownloadResult(false, null, $"Không thể tải bộ cài (HTTP {(int)response.StatusCode}).");

            var totalBytes = response.Content.Headers.ContentLength ?? info.InstallerSizeBytes ?? -1L;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var localStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int lastPercent = -1;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    totalRead += read;
                    if (totalBytes > 0)
                    {
                        var percent = (int)Math.Clamp(totalRead * 100L / totalBytes, 0, 100);
                        if (percent != lastPercent)
                        {
                            lastPercent = percent;
                            progress?.Report(percent);
                        }
                    }
                }
            }

            progress?.Report(100);

            if (!string.IsNullOrWhiteSpace(info.Sha256Url) && IsTrustedDownloadUrl(info.Sha256Url))
            {
                var shaText = await _http.GetStringAsync(info.Sha256Url, ct).ConfigureAwait(false);
                var expectedHash = ParseSha256Text(shaText);
                if (string.IsNullOrWhiteSpace(expectedHash))
                {
                    TryDelete(partPath);
                    return new UpdateDownloadResult(false, null, "Không đọc được mã kiểm tra SHA-256 của bản cập nhật.");
                }

                var actualHash = ComputeFileSha256(partPath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(partPath);
                    return new UpdateDownloadResult(false, null, "Tệp cập nhật không khớp mã kiểm tra SHA-256. Đã hủy để bảo vệ máy.");
                }
            }

            if (File.Exists(finalPath))
                File.Delete(finalPath);
            File.Move(partPath, finalPath);

            return new UpdateDownloadResult(true, finalPath, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDelete(partPath);
            return new UpdateDownloadResult(false, null, "Đã hủy tải bản cập nhật.");
        }
        catch (Exception ex)
        {
            TryDelete(partPath);
            return new UpdateDownloadResult(false, null, $"Lỗi khi tải bản cập nhật: {ex.Message}");
        }
    }

    public void LaunchInstaller(string installerPath)
    {
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
            throw new FileNotFoundException("Không tìm thấy tệp bộ cài vừa tải.", installerPath);

        Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELAUNCH=1",
            UseShellExecute = true
        });
    }

    public void CleanupOldInstallers()
    {
        try
        {
            if (!Directory.Exists(_updatesDirectory))
                return;

            foreach (var file in Directory.EnumerateFiles(_updatesDirectory, "KiemTam-Setup-x64-*"))
            {
                try
                {
                    var name = Path.GetFileName(file);
                    if (name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                        continue;
                    }

                    // Remove installers for current or older versions
                    var match = Regex.Match(name, @"^KiemTam-Setup-x64-(.+)\.exe$", RegexOptions.IgnoreCase);
                    if (match.Success && CompareVersions(match.Groups[1].Value, CurrentVersion) <= 0)
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                    // Ignore locked/transient files
                }
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    public static AppUpdateInfo? ParseGitHubLatestRelease(string json, string currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
            return new AppUpdateInfo(NormalizeVersion(currentVersion), NormalizeVersion(currentVersion), false, string.Empty, null, null, ReleasesPageUrl, string.Empty);

        if (root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True)
            return new AppUpdateInfo(NormalizeVersion(currentVersion), NormalizeVersion(currentVersion), false, string.Empty, null, null, ReleasesPageUrl, string.Empty);

        var rawTag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(rawTag))
            return null;

        var latestVersion = NormalizeVersion(rawTag);
        var currentNorm = NormalizeVersion(currentVersion);
        var htmlUrl = root.TryGetProperty("html_url", out var htmlProp) && !string.IsNullOrWhiteSpace(htmlProp.GetString())
            ? htmlProp.GetString()!
            : ReleasesPageUrl;
        var notes = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? string.Empty : string.Empty;

        string? downloadUrl = null;
        string? shaUrl = null;
        long? installerSize = null;

        if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsProp.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
                var url = asset.TryGetProperty("browser_download_url", out var urlProp) ? urlProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                    continue;

                if (string.Equals(name, InstallerAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = url;
                    if (asset.TryGetProperty("size", out var sizeProp) && sizeProp.TryGetInt64(out var sz))
                        installerSize = sz;
                }
                else if (string.Equals(name, Sha256AssetName, StringComparison.OrdinalIgnoreCase))
                {
                    shaUrl = url;
                }
            }
        }

        var isNewer = IsNewerVersion(currentNorm, latestVersion) && !string.IsNullOrWhiteSpace(downloadUrl) && IsTrustedDownloadUrl(downloadUrl);
        return new AppUpdateInfo(
            CurrentVersion: currentNorm,
            LatestVersion: latestVersion,
            IsUpdateAvailable: isNewer,
            DownloadUrl: downloadUrl ?? string.Empty,
            Sha256Url: shaUrl,
            InstallerSizeBytes: installerSize,
            ReleasePageUrl: htmlUrl,
            ReleaseNotes: notes.Trim());
    }

    public static string ResolveAssemblyVersion()
    {
        var asm = typeof(App).Assembly;
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
            return NormalizeVersion(infoVer);

        var ver = asm.GetName().Version;
        return ver != null ? $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}" : "1.0.0";
    }

    public static string NormalizeVersion(string raw)
    {
        var s = raw.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            s = s[1..];
        var plusIdx = s.IndexOf('+');
        if (plusIdx >= 0)
            s = s[..plusIdx];
        var dashIdx = s.IndexOf('-');
        if (dashIdx >= 0)
            s = s[..dashIdx];

        var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var major = parts.Length > 0 && int.TryParse(parts[0], out var m) ? m : 0;
        var minor = parts.Length > 1 && int.TryParse(parts[1], out var n) ? n : 0;
        var patch = parts.Length > 2 && int.TryParse(parts[2], out var p) ? p : 0;
        return $"{major}.{minor}.{patch}";
    }

    public static int CompareVersions(string left, string right)
    {
        static (int Major, int Minor, int Patch) Parse(string v)
        {
            var norm = NormalizeVersion(v);
            var parts = norm.Split('.');
            return (int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]));
        }

        var a = Parse(left);
        var b = Parse(right);
        if (a.Major != b.Major) return a.Major.CompareTo(b.Major);
        if (a.Minor != b.Minor) return a.Minor.CompareTo(b.Minor);
        return a.Patch.CompareTo(b.Patch);
    }

    public static bool IsNewerVersion(string current, string candidate) => CompareVersions(candidate, current) > 0;

    public static string? ParseSha256Text(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var m = Sha256Regex.Match(text);
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    public static string ComputeFileSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool IsTrustedDownloadUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;
        var host = uri.Host.ToLowerInvariant();
        return host == "github.com"
            || host == "api.github.com"
            || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
    }

    private HttpClient CreateDownloadClient()
    {
        var client = _customHandler != null
            ? new HttpClient(_customHandler, disposeHandler: false)
            : new HttpClient();
        client.Timeout = TimeSpan.FromMinutes(10);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KiemTam-Desktop", CurrentVersion));
        return client;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}
