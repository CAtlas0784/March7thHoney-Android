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

    public static async Task<long> ImportResourceBinAsync(
        Context context,
        Android.Net.Uri uri,
        string workDir,
        Action<long>? onBytesCopied = null,
        CancellationToken cancellationToken = default)
    {
        var targetPath = GetResourceBinPath(workDir);
        var parent = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        var tempPath = $"{targetPath}.tmp.{Guid.NewGuid():N}";
        long totalBytes = 0;

        try
        {
            await using var input = context.ContentResolver?.OpenInputStream(uri)
                ?? throw new InvalidOperationException("Unable to open selected file stream.");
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
                throw new InvalidDataException("Selected Resource.bin file is empty.");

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
