using Cogwork.Core.Extensions;

namespace Cogwork.Core.Sources;

internal class TestPackageSource(string scenario) : PackageSource
{
    public string PackageInstallSubDirectory { get; } = "test";

    public override PackageSourceId Uri { get; } = new("test", scenario);

    public override string Id => field ??= Uri.ToString();

    public Game Game { get; private set; } = null!;

    public void AddPackage(Package package)
    {
        Packages.Add(package);
        nameToPackage[package.FullName] = package;
    }

    public void SetGame(Game game) => Game = game;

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
        zipExists = false;
        return false;
    }

    public override async Task<bool> DownloadPackageAsync(
        PackageVersion packageVersion,
        ProgressContext progress = default,
        CancellationToken cancellationToken = default
    )
    {
        return false;
    }

    public override async Task<string?> ExtractAsync(
        PackageVersionReference packageVersion,
        CancellationToken cancellationToken = default
    )
    {
        return null;
    }

    public override async Task<bool> FetchPackageIndexAsync(
        bool maybeRefetch,
        Func<PackageSource, ProgressContext>? progressFactory,
        CancellationToken cancellationToken = default
    )
    {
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
}
