/* using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Text;
using Cogwork.Core.Extensions;
using Cogwork.Core.Sources;

namespace Cogwork.Core;

internal class TestPackageSource : PackageSource
{
    public string PackageIndexBaseDirectory =>
        field ??= CogworkPaths.GetCacheIndexSubDirectory(Game.Slug, "test");

    public string PackageInstallSubDirectory { get; } = "test";

    public static Game Game => Game.Test;

    public override PackageSourceId Uri { get; } = new("test", "test");

    public override string Id => field ??= Uri.ToString();

    bool _isImported;

    public string PackageIndexLocation =>
        field ??= CogworkPaths.CombineAndCreate(
            PackageIndexBaseDirectory,
            "index",
            $"index.json.zip"
        );

    public async Task<bool> FetchIndexToCacheAsync(
        ProgressContext progress = default,
        CancellationToken cancellationToken = default
    )
    {
        Cog.Information("[Test] Fetching: " + Uri);

        var totalBytes = 1024 * 1024;
        await SimulateDownloadAsync(totalBytes, progress, cancellationToken);

        using var fileStream = new FileStream(
            PackageIndexLocation,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None
        );

        // This is broken, doesn't write file but empty directory?
        using GZipStream gZip = new(fileStream, CompressionMode.Compress);
        using var memoryStream = new MemoryStream(Encoding.UTF8.GetBytes(jsonTestData));
        await memoryStream.CopyToAsync(gZip, cancellationToken);

        Cog.Information("[Test] Fetched successfully.");
        return true;
    }

    public override bool IsPackageDownloaded(
        PackageVersionReference packageVersion,
        out string zipFileLocation,
        out string directoryPath,
        out bool zipExists
    )
    {
        var version = packageVersion.Version.ToString();
        var installPathRoot = CogworkPaths.GetPackagesSubDirectory(
            PackageInstallSubDirectory,
            packageVersion.FullName
        );

        zipFileLocation = Path.Combine(installPathRoot, $"{version}.zip");
        directoryPath = Path.Combine(installPathRoot, version, "files");

        var dirExists = Directory.Exists(directoryPath);
        zipExists = File.Exists(zipFileLocation);
        return dirExists || zipExists;
    }

    public override async Task<bool> DownloadPackageAsync(
        PackageVersion packageVersion,
        ProgressContext progress = default,
        CancellationToken cancellationToken = default
    )
    {
        if (
            IsPackageDownloaded(
                (PackageVersionReference)packageVersion,
                out var zipFileLocation,
                out _,
                out _
            )
        )
        {
            Cog.Debug($"[Test] Package is already downloaded for '{packageVersion}'");
            return true;
        }

        var random = new Random(packageVersion.ToString().GetHashCode());
        var totalBytes = random.NextInt64(10_000, 100_000_000);
        await SimulateDownloadAsync(totalBytes, progress, cancellationToken);

        using var fileStream = new FileStream(
            zipFileLocation,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None
        );

        using ZipArchive zip = new(fileStream, ZipArchiveMode.Create);
        {
            var entry = zip.CreateEntry("file.txt");
            using StreamWriter writer = new(entry.Open(), Encoding.UTF8);
            writer.Write(packageVersion.ToString());
        }

        Cog.Debug($"[Test] Download complete for: {packageVersion}");
        return true;
    }

    private static async Task SimulateDownloadAsync(
        long totalBytes,
        ProgressContext progress,
        CancellationToken cancellationToken = default
    )
    {
        progress.OnContentLengthKnown?.Invoke(progress.Progress!, totalBytes);

        long readBytes = 0;
        while (readBytes < totalBytes)
        {
            await Task.Delay(16, cancellationToken);

            readBytes += 100_000;

            if (readBytes > totalBytes)
                readBytes = totalBytes;

            progress.Progress?.Report(readBytes);
        }
    }

    public override async Task<string?> ExtractAsync(
        PackageVersionReference packageVersion,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !IsPackageDownloaded(
                packageVersion,
                out var zipPath,
                out var directoryPath,
                out var zipExists
            )
        )
        {
            Cog.Error($"Cannot extract package which is not downloaded: '{packageVersion}'");
            return null;
        }

        if (zipExists is false)
        {
            // already extracted
            return directoryPath;
        }

        var tempDirPath = directoryPath + ".temp";

        if (Directory.Exists(directoryPath))
            Directory.Delete(directoryPath, recursive: true);

        if (Directory.Exists(tempDirPath))
            Directory.Delete(tempDirPath, recursive: true);
        {
            using FileStream fileStream = File.Open(zipPath, FileMode.Open);
            await ZipFile.ExtractToDirectoryAsync(fileStream, directoryPath, cancellationToken);
        }

        File.Delete(zipPath);
        return directoryPath;
    }

    public override async Task<bool> FetchPackageIndexAsync(
        bool maybeRefetch,
        Func<PackageSource, ProgressContext>? progressFactory,
        CancellationToken cancellationToken = default
    )
    {
        if (_isImported)
            return true;

        await FetchIndexToCacheAsync(progressFactory?.Invoke(this) ?? default, cancellationToken);
        var packages = await ParsePackageIndexAsync(PackageIndexBaseDirectory);
        if (packages is null)
        {
            Cog.Error("Package index parsing failed");
            return false;
        }
        Packages = packages;
        _isImported = true;
        return true;
    }

    public override Task<string> GetReadmeAsync(
        PackageVersionReference packageVersion,
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult("readme text here");
    }

    public override Task<string?> GetChangelogAsync(
        PackageVersionReference packageVersion,
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult<string?>("changelog text here");
    }

    public override bool TryGetIcon(PackageVersionReference packageVersion, out string iconPath)
    {
        iconPath = null!;
        return true;
    }

    public override Task<string?> GetIconAsync(
        PackageVersionReference packageVersion,
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult<string?>(null);
    }

    static readonly string jsonTestData = """
        [{
            "full_name": "MonoDetour-MonoDetour",
            "versions": [
                {
                    "description": "Easy and convenient .NET detouring library, powered by MonoMod.RuntimeDetour.",
                    "version_number": "0.7.9",
                    "dependencies": []
                }
            ]
        },
        {
            "full_name": "MonoDetour-MonoDetour_BepInEx_5",
            "versions": [
                {
                    "description": "HarmonyX interop & BepInEx 5 logger integration for MonoDetour. Initializes MonoDetour early as a side effect.",
                    "version_number": "0.7.9",
                    "dependencies": [
                        "BepInEx-BepInExPack-5.4.2100",
                        "MonoDetour-MonoDetour-0.7.9"
                    ]
                }
            ]
        },
        {
            "full_name": "Hamunii-AutoHookGenPatcher",
            "versions": [
                {
                    "description": "Automatically generates MonoMod.RuntimeDetour.HookGen's MMHOOK files during the BepInEx preloader phase.",
                    "version_number": "1.0.9",
                    "dependencies": [
                        "BepInEx-BepInExPack-5.4.2100",
                        "Hamunii-DetourContext_Dispose_Fix-1.0.5"
                    ]
                }
            ]
        },
        {
            "full_name": "PEAKModding-PEAKLib.Core",
            "versions": [
                {
                    "description": "PEAKLib.Core.",
                    "version_number": "1.0.1",
                    "dependencies": [
                        "MonoDetour-MonoDetour_BepInEx_5-0.7.9"
                    ]
                },
                {
                    "description": "PEAKLib.Core.",
                    "version_number": "1.0.0",
                    "dependencies": [
                        "Hamunii-AutoHookGenPatcher-1.0.9"
                    ]
                }
            ]
        },
        {
            "full_name": "PEAKModding-PEAKLib.Items",
            "versions": [
                {
                    "description": "PEAKLib.Items.",
                    "version_number": "1.0.1",
                    "dependencies": [
                        "PEAKModding-PEAKLib.Core-1.0.1"
                    ]
                },
                {
                    "description": "PEAKLib.Items.",
                    "version_number": "1.0.0",
                    "dependencies": [
                        "PEAKModding-PEAKLib.Core-1.0.0"
                    ]
                }
            ]
        }]
        """;
}
 */