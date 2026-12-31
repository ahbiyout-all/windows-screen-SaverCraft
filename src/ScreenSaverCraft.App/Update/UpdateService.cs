using ScreenSaverCraft.Core;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenSaverCraft.App.Update;

/// <summary>GitHub 릴리스에서 찾은 새 버전과 설치 파일 정보.</summary>
internal sealed record UpdateInfo(
    string Version,
    string TagName,
    string ReleaseUrl,
    string Notes,
    string AssetName,
    string AssetUrl,
    long AssetSize,
    string? AssetSha256);

/// <summary>
/// GitHub Releases를 통해 새 버전을 확인하고 설치 파일을 내려받는다.
/// 공개 API만 사용하며 토큰이 필요 없다. 다운로드한 파일은 SHA-256으로 검증한다.
/// </summary>
internal static class UpdateService
{
    public const string Owner = "ahbiyout-all";
    public const string Repository = "windows-screen-SaverCraft";
    public const long MaxDownloadBytes = 350L * 1024 * 1024;
    public const string SetupAssetPrefix = "ScreenSaverCraft-Setup-";

    public static string LatestReleaseApi =>
        $"https://api.github.com/repos/{Owner}/{Repository}/releases/latest";

    public static string LastCheckPath => Path.Combine(ProjectStore.AppDataRoot, "update-check.txt");

    public static string UpdateLogPath => Path.Combine(ProjectStore.AppDataRoot, "update.log");

    public const string UpdateLauncherFileName = "run-update.ps1";
    public const string UpdateInstallLogFileName = "install.log";

    /// <summary>업데이트 설치 실패·성공 결과를 error.log와 같은 폴더의 update.log에 남긴다.</summary>
    public static void AppendUpdateLog(string path, string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.AppendAllText(path,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}",
                new UTF8Encoding(false));
        }
        catch
        {
            // 기록 실패가 업데이트 흐름을 막지 않는다.
        }
    }

    /// <summary>
    /// 설치 프로그램을 기다렸다가 결과를 로그에 남기고 앱을 다시 띄우는 PowerShell 실행 스크립트를 만든다.
    /// 편집기는 설치를 맡기고 종료되므로, 설치가 실패해도 이 스크립트가 앱을 복구한다.
    /// </summary>
    public static string BuildUpdateLauncherScript(string setupPath, string appPath,
        string installLogPath, string updateLogPath)
    {
        static string Quote(string value) => "'" + (value ?? string.Empty).Replace("'", "''") + "'";
        var builder = new StringBuilder();
        builder.AppendLine("$ErrorActionPreference = 'Stop'");
        builder.AppendLine("$setup = " + Quote(setupPath));
        builder.AppendLine("$app = " + Quote(appPath));
        builder.AppendLine("$installLog = " + Quote(installLogPath));
        builder.AppendLine("$updateLog = " + Quote(updateLogPath));
        builder.AppendLine("$exitCode = -1");
        builder.AppendLine("try {");
        builder.AppendLine("    $dir = Split-Path -Parent $updateLog");
        builder.AppendLine("    if ($dir -and -not (Test-Path -LiteralPath $dir)) {");
        builder.AppendLine("        New-Item -ItemType Directory -Force -Path $dir | Out-Null");
        builder.AppendLine("    }");
        builder.AppendLine("} catch { }");
        builder.AppendLine("try {");
        builder.AppendLine("    $arguments = @('/VERYSILENT', '/CLOSEAPPLICATIONS', '/NORESTART', '/SUPPRESSMSGBOXES', \"/LOG=`\"$installLog`\"\")");
        builder.AppendLine("    $setupProcess = Start-Process -FilePath $setup -ArgumentList $arguments -Wait -PassThru");
        builder.AppendLine("    $exitCode = $setupProcess.ExitCode");
        builder.AppendLine("} catch {");
        builder.AppendLine("    $exitCode = -1");
        builder.AppendLine("    try { Add-Content -LiteralPath $updateLog -Value (\"[{0}] setup launch error: {1}\" -f (Get-Date -Format o), $_.Exception.Message) -Encoding UTF8 } catch { }");
        builder.AppendLine("}");
        builder.AppendLine("try { Add-Content -LiteralPath $updateLog -Value (\"[{0}] setup exit code={1}\" -f (Get-Date -Format o), $exitCode) -Encoding UTF8 } catch { }");
        builder.AppendLine("if ($exitCode -eq 0) {");
        builder.AppendLine("    $installed = Join-Path $env:LOCALAPPDATA 'Programs\\AhBiYout Screen SaverCraft\\AhBiYout Screen SaverCraft.exe'");
        builder.AppendLine("    if (Test-Path -LiteralPath $installed) { $app = $installed }");
        builder.AppendLine("}");
        builder.AppendLine("try { Start-Process -FilePath $app } catch {");
        builder.AppendLine("    try { Add-Content -LiteralPath $updateLog -Value (\"[{0}] app relaunch error: {1}\" -f (Get-Date -Format o), $_.Exception.Message) -Encoding UTF8 } catch { }");
        builder.AppendLine("}");
        builder.AppendLine("exit 0");
        return builder.ToString();
    }

    public static ProcessStartInfo CreateUpdateLauncherStartInfo(string scriptPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-WindowStyle");
        startInfo.ArgumentList.Add("Hidden");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        return startInfo;
    }

    public static string ResolveRelaunchExecutable()
    {
        try
        {
            return Process.GetCurrentProcess().MainModule?.FileName
                   ?? Environment.ProcessPath
                   ?? string.Empty;
        }
        catch
        {
            return Environment.ProcessPath ?? string.Empty;
        }
    }

    /// <summary>실행 중인 앱의 표시 버전(예: 1.38.0).</summary>
    public static Version CurrentVersion() =>
        Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);

    public static string FormatVersion(Version version) =>
        $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";

    /// <summary>"v1.39.0", "1.39", "1.39.0+abc" 같은 태그를 비교 가능한 버전으로 바꾼다.</summary>
    public static Version? ParseVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        var cut = text.IndexOfAny(['-', '+']);
        if (cut >= 0) text = text[..cut];
        var parts = text.Split('.');
        if (parts.Length is < 2 or > 4) return null;
        var numbers = new int[3];
        for (var i = 0; i < parts.Length && i < 3; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) ||
                numbers[i] < 0)
                return null;
        }
        return new Version(numbers[0], numbers[1], numbers[2]);
    }

    public static bool IsNewer(Version current, Version latest) => latest > current;

    /// <summary>최신 릴리스를 조회한다. 새 버전이 없거나 초안·사전 릴리스면 null.</summary>
    public static async Task<UpdateInfo?> CheckAsync(HttpClient client, Version current,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
        request.Headers.UserAgent.ParseAdd("WindowsScreenSaverCraft/" + FormatVersion(current));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"업데이트 서버 응답 {(int)response.StatusCode}");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return ParseRelease(document.RootElement, current);
    }

    /// <summary>릴리스 JSON에서 설치 파일과 버전을 고른다. 네트워크 없이 테스트할 수 있게 분리했다.</summary>
    internal static UpdateInfo? ParseRelease(JsonElement root, Version current)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var prerelease) && prerelease.ValueKind == JsonValueKind.True)
            return null;
        var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() ?? "" : "";
        var latest = ParseVersion(tag);
        if (latest is null || !IsNewer(current, latest)) return null;
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        JsonElement? chosen = null;
        var versionText = FormatVersion(latest);
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? "" : "";
            if (!name.StartsWith(SetupAssetPrefix, StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                continue;
            if (chosen is null) chosen = asset;
            if (name.Contains(versionText, StringComparison.OrdinalIgnoreCase))
            {
                chosen = asset;
                break;
            }
        }
        if (chosen is not { } picked) return null;

        var assetName = picked.GetProperty("name").GetString() ?? "";
        var assetUrl = picked.TryGetProperty("browser_download_url", out var urlElement)
            ? urlElement.GetString() ?? "" : "";
        if (!Uri.TryCreate(assetUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;
        var size = picked.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var bytes)
            ? bytes : 0;
        var digest = picked.TryGetProperty("digest", out var digestElement)
            ? digestElement.GetString() : null;
        var sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? digest[7..].ToUpperInvariant()
            : null;
        var releaseUrl = root.TryGetProperty("html_url", out var html) ? html.GetString() ?? "" : "";
        var notes = root.TryGetProperty("body", out var bodyElement) ? bodyElement.GetString() ?? "" : "";
        return new UpdateInfo(versionText, tag, releaseUrl, notes, assetName, assetUrl, size, sha);
    }

    /// <summary>설치 파일을 내려받아 SHA-256과 크기를 검증하고 저장 경로를 돌려준다.</summary>
    public static async Task<string> DownloadAsync(HttpClient client, UpdateInfo info, string directory,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (!Uri.TryCreate(info.AssetUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("업데이트 주소가 HTTPS가 아닙니다.");
        if (info.AssetSize > MaxDownloadBytes)
            throw new InvalidDataException("업데이트 파일이 너무 큽니다.");
        var safeName = Path.GetFileName(info.AssetName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            safeName = "ScreenSaverCraft-Update.exe";
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, safeName);
        // 검증이 끝나기 전에는 임시 파일에 쓰고, 성공했을 때만 최종 이름으로 바꾼다.
        var part = target + ".part";

        using var request = new HttpRequestMessage(HttpMethod.Get, info.AssetUrl);
        request.Headers.UserAgent.ParseAdd("WindowsScreenSaverCraft");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"업데이트 다운로드 실패 ({(int)response.StatusCode})");
        var total = response.Content.Headers.ContentLength ?? info.AssetSize;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        await using var destination = File.Create(part);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long received = 0;
        try
        {
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                received += read;
                if (received > MaxDownloadBytes)
                    throw new InvalidDataException("업데이트 파일이 허용 크기를 넘었습니다.");
                hash.AppendData(buffer, 0, read);
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                if (total > 0) progress?.Report(Math.Clamp(received / (double)total, 0, 1));
            }
            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            destination.Close();

            if (info.AssetSize > 0 && received != info.AssetSize)
                throw new InvalidDataException("업데이트 파일 크기가 릴리스 정보와 다릅니다.");
            if (info.AssetSha256 is { Length: > 0 } expected)
            {
                var actual = Convert.ToHexString(hash.GetHashAndReset());
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("업데이트 파일의 SHA-256이 릴리스 정보와 다릅니다.");
            }
            File.Move(part, target, overwrite: true);
            return target;
        }
        catch
        {
            try { File.Delete(part); } catch { /* 임시 파일은 다음에 덮어쓴다. */ }
            throw;
        }
    }

    /// <summary>마지막 확인 시각으로 자동 확인 주기를 판단한다. 파일이 없거나 손상되면 확인한다.</summary>
    public static bool ShouldAutoCheck(string path, DateTimeOffset now, TimeSpan interval)
    {
        try
        {
            if (!File.Exists(path)) return true;
            var text = File.ReadAllText(path).Trim().Split(' ')[0];
            return !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                       DateTimeStyles.RoundtripKind, out var last) || now - last >= interval;
        }
        catch
        {
            return true;
        }
    }

    public static void RecordCheck(string path, DateTimeOffset now, string? latestVersion = null)
    {
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, now.ToString("O", CultureInfo.InvariantCulture) +
                                    (string.IsNullOrWhiteSpace(latestVersion) ? "" : " " + latestVersion));
        }
        catch
        {
            // 기록 실패는 다음 실행에서 다시 확인하면 된다.
        }
    }
}
