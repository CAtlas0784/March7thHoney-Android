using System.Net.Http;
using System.Text.Json;
using Android.Content;
using Android.Content.Res;
using March7thHoney.Configuration;
using March7thHoney.Util;

namespace March7thHoney.AndroidApp.Services;

public static class AssetBootstrapper
{
    public static string GetWorkDirectory(Context context)
    {
        var baseDir = context.GetExternalFilesDir(null)?.AbsolutePath
                      ?? context.FilesDir?.AbsolutePath
                      ?? context.DataDir!.AbsolutePath;
        return Path.Combine(baseDir, "March7thHoney");
    }

    public static Task<string> EnsureConfigExtractedAsync(Context context)
    {
        return Task.Run(() =>
        {
            var workDir = GetWorkDirectory(context);
            Directory.CreateDirectory(workDir);
            CopyAssetTreeIfMissing(context.Assets!, "Config", workDir);
            EnsureDefaultConfigExists(workDir);
            return workDir;
        });
    }

    private static void CopyAssetTreeIfMissing(AssetManager assets, string assetPath, string workDir)
    {
        var children = assets.List(assetPath);
        if (children == null || children.Length == 0)
        {
            var destPath = Path.Combine(workDir, assetPath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(destPath)) return;

            var parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            using var input = assets.Open(assetPath);
            using var output = File.Create(destPath);
            input.CopyTo(output);
            return;
        }

        var dirPath = Path.Combine(workDir, assetPath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(dirPath);
        foreach (var child in children)
        {
            var childPath = string.IsNullOrEmpty(assetPath) ? child : $"{assetPath}/{child}";
            CopyAssetTreeIfMissing(assets, childPath, workDir);
        }
    }

    public static string GetConfigFilePath(string workDir) => Path.Combine(workDir, "Config.json");

    public static string GetResourceBinPath(string workDir) => Path.Combine(workDir, "Config", "Resource.bin");

    public static (bool Exists, long SizeBytes) GetResourceBinInfo(string workDir)
    {
        var path = GetResourceBinPath(workDir);
        var info = new FileInfo(path);
        return info.Exists ? (true, info.Length) : (false, 0);
    }

    public static ConfigContainer LoadOrCreateConfig(string workDir)
    {
        return EnsureDefaultConfigExists(workDir);
    }

    public static void SaveConfig(string workDir, ConfigContainer config)
    {
        Directory.CreateDirectory(workDir);
        var json = JsonSerializer.Serialize(config, ConfigJsonContext.Default.ConfigContainer);
        var path = GetConfigFilePath(workDir);
        var tmp = $"{path}.tmp.{Guid.NewGuid():N}";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    private static ConfigContainer EnsureDefaultConfigExists(string workDir)
    {
        var path = GetConfigFilePath(workDir);
        if (File.Exists(path))
        {
            try
            {
                var existingJson = File.ReadAllText(path);
                var parsed = JsonSerializer.Deserialize(existingJson, ConfigJsonContext.Default.ConfigContainer);
                if (parsed != null) return parsed;
            }
            catch
            {
                // Fall through and regenerate a valid Config.json if corrupted.
            }
        }

        var config = new ConfigContainer
        {
            MuipServer =
            {
                AdminKey = Guid.NewGuid().ToString()
            },
            ServerOption =
            {
                Language = UtilTools.GetCurrentLanguage()
            }
        };
        SaveConfig(workDir, config);
        return config;
    }

    private static readonly HttpClient ResourceHttpClient = new()
    {
        Timeout = TimeSpan.FromMinutes(30)
    };

    public static bool GetBindLanEnabled(string workDir)
    {
        var cfg = LoadOrCreateConfig(workDir);
        return string.Equals(cfg.HttpServer.BindAddress, "0.0.0.0", StringComparison.Ordinal);
    }

    public static void SetBindLanEnabled(string workDir, bool lanEnabled)
    {
        var cfg = LoadOrCreateConfig(workDir);
        var bind = lanEnabled ? "0.0.0.0" : "127.0.0.1";
        cfg.HttpServer.BindAddress = bind;
        cfg.GameServer.BindAddress = bind;
        SaveConfig(workDir, cfg);
    }

    public static string GetResourceDownloadUrl(string workDir)
    {
        return (LoadOrCreateConfig(workDir).Path.ResourceDownloadUrl ?? string.Empty).Trim();
    }

    public static void SetResourceDownloadUrl(string workDir, string url)
    {
        var cfg = LoadOrCreateConfig(workDir);
        var trimmed = (url ?? string.Empty).Trim();
        if (string.Equals(cfg.Path.ResourceDownloadUrl ?? string.Empty, trimmed, StringComparison.Ordinal))
            return;
        cfg.Path.ResourceDownloadUrl = trimmed;
        SaveConfig(workDir, cfg);
    }

    public static bool HasValidGzipHeader(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 1024)
                return false;
            Span<byte> header = stackalloc byte[2];
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return fs.Read(header) == 2 && header[0] == 0x1F && header[1] == 0x8B;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<string?> TryAutoDetectLocalResourceBinAsync(
        Context context,
        string workDir,
        Action<string>? onStatus = null,
        CancellationToken cancellationToken = default)
    {
        var targetPath = GetResourceBinPath(workDir);
        if (HasValidGzipHeader(targetPath))
            return targetPath;

        var candidates = new List<string>();
        var externalFilesDir = context.GetExternalFilesDir(null)?.AbsolutePath;
        if (!string.IsNullOrWhiteSpace(externalFilesDir))
            candidates.Add(Path.Combine(externalFilesDir, "Resource.bin"));
        candidates.Add(Path.Combine(workDir, "Resource.bin"));

        try
        {
#pragma warning disable CS0618
            var downloadsDir = Android.OS.Environment.GetExternalStoragePublicDirectory(
                Android.OS.Environment.DirectoryDownloads)?.AbsolutePath;
#pragma warning restore CS0618
            if (!string.IsNullOrWhiteSpace(downloadsDir))
            {
                candidates.Add(Path.Combine(downloadsDir, "Resource.bin"));
                candidates.Add(Path.Combine(downloadsDir, "March7thHoney", "Resource.bin"));
            }
        }
        catch
        {
            // Ignore public storage lookup failures under scoped storage.
        }

        foreach (var candidate in candidates.Distinct(StringComparer.Ordinal))
        {
            if (string.Equals(candidate, targetPath, StringComparison.Ordinal))
                continue;
            if (!HasValidGzipHeader(candidate))
                continue;

            onStatus?.Invoke($"Found local Resource.bin at {candidate}, importing...");
            await CopyStreamToResourceBinAsync(
                () => File.OpenRead(candidate),
                targetPath,
                null,
                cancellationToken);
            return candidate;
        }

        return null;
    }

    public static async Task<long> DownloadResourceBinAsync(
        string url,
        string workDir,
        Action<long, long?>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate((url ?? string.Empty).Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Resource.bin URL must start with http:// or https://");
        }

        using var response = await ResourceHttpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var totalLength = response.Content.Headers.ContentLength;
        var targetPath = GetResourceBinPath(workDir);
        return await CopyStreamToResourceBinAsync(
            async () => await response.Content.ReadAsStreamAsync(cancellationToken),
            targetPath,
            copied => onProgress?.Invoke(copied, totalLength),
            cancellationToken);
    }

    public static async Task<(bool Ready, string? Error)> TryAutoAcquireResourceBinAsync(
        Context context,
        string workDir,
        Action<string>? onStatus = null,
        CancellationToken cancellationToken = default)
    {
        var targetPath = GetResourceBinPath(workDir);
        if (File.Exists(targetPath))
        {
            if (HasValidGzipHeader(targetPath))
                return (true, null);

            onStatus?.Invoke("Existing Config/Resource.bin is corrupt; trying auto-recovery...");
            try { File.Delete(targetPath); }
            catch { /* ignore */ }
        }

        try
        {
            var foundPath = await TryAutoDetectLocalResourceBinAsync(context, workDir, onStatus, cancellationToken);
            if (!string.IsNullOrEmpty(foundPath))
                return (true, null);
        }
        catch (Exception ex)
        {
            onStatus?.Invoke($"Auto-import skipped: {ex.Message}");
        }

        var url = GetResourceDownloadUrl(workDir);
        if (string.IsNullOrWhiteSpace(url))
            return (false, null);

        try
        {
            onStatus?.Invoke("Downloading Resource.bin...");
            long lastReportedMb = -1;
            var totalBytes = await DownloadResourceBinAsync(
                url,
                workDir,
                (copied, total) =>
                {
                    var mb = copied / (1024 * 1024);
                    if (mb != lastReportedMb)
                    {
                        lastReportedMb = mb;
                        var status = total is > 0
                            ? $"Downloading Resource.bin ({mb} / {total.Value / (1024 * 1024)} MB)..."
                            : $"Downloading Resource.bin ({mb} MB)...";
                        onStatus?.Invoke(status);
                    }
                },
                cancellationToken);
            onStatus?.Invoke($"Downloaded Resource.bin ({totalBytes / (1024.0 * 1024.0):F1} MB).");
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static async Task<long> ImportResourceBinAsync(
        Context context,
        Android.Net.Uri uri,
        string workDir,
        Action<long>? onBytesCopied = null,
        CancellationToken cancellationToken = default)
    {
        var targetPath = GetResourceBinPath(workDir);
        return await CopyStreamToResourceBinAsync(
            () => Task.FromResult(context.ContentResolver?.OpenInputStream(uri)
                ?? throw new InvalidOperationException("Unable to open selected file stream.")),
            targetPath,
            onBytesCopied,
            cancellationToken);
    }

    private static Task<long> CopyStreamToResourceBinAsync(
        Func<Stream> openStream,
        string targetPath,
        Action<long>? onBytesCopied,
        CancellationToken cancellationToken) =>
        CopyStreamToResourceBinAsync(() => Task.FromResult(openStream()), targetPath, onBytesCopied, cancellationToken);

    private static async Task<long> CopyStreamToResourceBinAsync(
        Func<Task<Stream>> openStreamAsync,
        string targetPath,
        Action<long>? onBytesCopied,
        CancellationToken cancellationToken)
    {
        var parent = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        var tempPath = $"{targetPath}.tmp.{Guid.NewGuid():N}";
        long totalBytes = 0;

        try
        {
            await using var input = await openStreamAsync();
            await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true))
            {
                var buffer = new byte[1024 * 1024];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    totalBytes += read;
                    onBytesCopied?.Invoke(totalBytes);
                }
                await output.FlushAsync(cancellationToken);
            }

            if (totalBytes == 0)
                throw new InvalidDataException("Resource.bin is empty.");
            if (!HasValidGzipHeader(tempPath))
                throw new InvalidDataException("File is not a valid gzipped Resource.bin archive.");

            File.Move(tempPath, targetPath, overwrite: true);
            return totalBytes;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); }
                catch { /* ignore temp cleanup failure */ }
            }
        }
    }
}
