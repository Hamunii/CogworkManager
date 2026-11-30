using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

namespace Cogwork.Core;

public enum RequestOperator
{
    GreaterOrEqual, // >=
    Exact, // =
}

public enum OperatorInheritance
{
    Explicit, // = or >=
    InheritFromDependant, // %
    InheritFromPlatform, // & (Thunderstore always uses >=)
}

public enum VersionInheritance
{
    Explicit, // concrete version or wildcard
    InheritFromDependant, // %
}

public readonly record struct WildcardVersion
{
    public readonly record struct NumberOrWildcard(long? Number)
    {
        public static NumberOrWildcard Wildcard() => new();

        [MemberNotNullWhen(false, nameof(Number))]
        public bool IsWildcard() => Number is null;

        public Range Expand() => Number is { } value ? new(value) : Range.Full();
    }

    public readonly record struct Range(long Min, long Max)
    {
        public Range(long value)
            : this(value, value) { }

        public static Range Full() => new(0, long.MaxValue);
    }

    public NumberOrWildcard Major { get; }
    public NumberOrWildcard Minor { get; }
    public NumberOrWildcard Patch { get; }
    public string? PreRelease { get; init; }
    public string? Metadata { get; init; }

    public WildcardVersion(
        NumberOrWildcard major,
        NumberOrWildcard minor,
        NumberOrWildcard patch,
        string? preRelease = null,
        string? metadata = null
    )
    {
        PreRelease = preRelease;
        Metadata = metadata;
        Major = major;
        if (major.IsWildcard())
        {
            Minor = NumberOrWildcard.Wildcard();
            Patch = NumberOrWildcard.Wildcard();
            return;
        }

        Minor = minor;
        if (minor.IsWildcard())
        {
            Patch = NumberOrWildcard.Wildcard();
            return;
        }

        Patch = patch;
    }

    public WildcardVersion(scoped ReadOnlySpan<char> version)
    {
        var buildSplit = version.Split('+');
        buildSplit.MoveNext();
        var withoutBuild = version[buildSplit.Current];
        if (buildSplit.MoveNext())
        {
            Metadata = version[buildSplit.Current.Start..].ToString();
        }

        var preReleaseSplit = withoutBuild.Split('-');
        preReleaseSplit.MoveNext();
        var versionSplit = withoutBuild[preReleaseSplit.Current].Split('.');

        if (preReleaseSplit.MoveNext())
        {
            PreRelease = withoutBuild[preReleaseSplit.Current.Start..].ToString();
        }

        if (
            versionSplit.MoveNext()
            && long.TryParse(
                withoutBuild[versionSplit.Current],
                CultureInfo.InvariantCulture,
                out var major
            )
        )
            Major = new(major);
        else
        {
            Major = NumberOrWildcard.Wildcard();
            Minor = NumberOrWildcard.Wildcard();
            Patch = NumberOrWildcard.Wildcard();
            return;
        }

        if (
            versionSplit.MoveNext()
            && long.TryParse(
                withoutBuild[versionSplit.Current],
                CultureInfo.InvariantCulture,
                out var minor
            )
        )
            Minor = new(minor);
        else
        {
            Minor = NumberOrWildcard.Wildcard();
            Patch = NumberOrWildcard.Wildcard();
            return;
        }

        if (
            versionSplit.MoveNext()
            && long.TryParse(
                withoutBuild[versionSplit.Current],
                CultureInfo.InvariantCulture,
                out var patch
            )
        )
            Patch = new(patch);
        else
        {
            Patch = NumberOrWildcard.Wildcard();
            return;
        }
    }

    public VersionRange ToVersionRange()
    {
        var major = Major.Expand();
        var minor = Minor.Expand();
        var patch = Patch.Expand();

        // NuGet-style pre-release wildcard: "-*" sets lowest SemVer pre-release ("0") on min and stable (null) on max
        string? minPre = PreRelease == "*" ? "0" : PreRelease;
        string? maxPre = PreRelease == "*" ? null : PreRelease;

        var min = new PackageVersionNumber(major.Min, minor.Min, patch.Min, minPre, Metadata);
        var max = new PackageVersionNumber(major.Max, minor.Max, patch.Max, maxPre, Metadata);
        return new(min, max, VersionRange.Kind.Default);
    }

    public VersionRange ToGreaterOrEqualRange()
    {
        var major = Major.Expand();
        var minor = Minor.Expand();
        var patch = Patch.Expand();

        string? minPre = PreRelease == "*" ? "0" : PreRelease;

        var min = new PackageVersionNumber(major.Min, minor.Min, patch.Min, minPre, Metadata);
        var max = new PackageVersionNumber(long.MaxValue, long.MaxValue, long.MaxValue, null, null);
        return new(min, max, VersionRange.Kind.Default);
    }
}

public readonly record struct VersionRequest(
    RequestOperator Operator,
    VersionRange Range,
    string? RawExpression = null,
    bool AllowPreRelease = false
)
{
    public VersionRequest(
        RequestOperator op,
        PackageVersionNumber exactOrMinVersion,
        string? rawExpression = null
    )
        : this(
            op,
            op == RequestOperator.Exact
                ? new VersionRange(exactOrMinVersion, exactOrMinVersion, VersionRange.Kind.Default)
                : new VersionRange(
                    exactOrMinVersion,
                    new PackageVersionNumber(
                        long.MaxValue,
                        long.MaxValue,
                        long.MaxValue,
                        null,
                        null
                    ),
                    VersionRange.Kind.Default
                ),
            rawExpression ?? $"{(op == RequestOperator.Exact ? "=" : ">=")}{exactOrMinVersion}",
            exactOrMinVersion.PreRelease is not null
        ) { }

    public static VersionRequest Wildcard(
        RequestOperator op = RequestOperator.GreaterOrEqual,
        bool allowPreRelease = false
    ) =>
        Parse(
            op == RequestOperator.Exact
                ? (allowPreRelease ? "=*-*" : "=*")
                : (allowPreRelease ? ">=*-*" : ">=*")
        );

    public static VersionRequest Parse(string rawRequest)
    {
        var span = rawRequest.AsSpan().Trim();
        if (span.StartsWith("=="))
            span = span[1..];

        RequestOperator op;
        ReadOnlySpan<char> verSpan;

        if (span.StartsWith("="))
        {
            op = RequestOperator.Exact;
            verSpan = span[1..].Trim();
        }
        else if (span.StartsWith(">="))
        {
            op = RequestOperator.GreaterOrEqual;
            verSpan = span[2..].Trim();
        }
        else
        {
            op = RequestOperator.GreaterOrEqual;
            verSpan = span;
        }

        var wildcard = new WildcardVersion(verSpan);
        bool allowPreRelease = wildcard.PreRelease is not null;

        var range =
            op == RequestOperator.Exact
                ? wildcard.ToVersionRange()
                : wildcard.ToGreaterOrEqualRange();

        string normalizedRaw = $"{(op == RequestOperator.Exact ? "=" : ">=")}{verSpan}";
        return new VersionRequest(op, range, normalizedRaw, allowPreRelease);
    }

    public override string ToString() => RawExpression ?? Range.ToString();
}

public readonly record struct ProfileEntryRequest(
    OperatorInheritance OperatorSource,
    RequestOperator ExplicitOperator,
    VersionInheritance VersionSource,
    VersionRequest? ExplicitRequest,
    string RawExpression
)
{
    public static ProfileEntryRequest Parse(string rawRequest)
    {
        var trimmed = rawRequest.Trim();
        var span = trimmed.AsSpan();

        if (span.StartsWith("=="))
            span = span[1..];

        if (span is "%")
        {
            return new ProfileEntryRequest(
                OperatorInheritance.InheritFromDependant,
                RequestOperator.GreaterOrEqual,
                VersionInheritance.InheritFromDependant,
                null,
                trimmed
            );
        }

        if (span is "=%")
        {
            return new ProfileEntryRequest(
                OperatorInheritance.Explicit,
                RequestOperator.Exact,
                VersionInheritance.InheritFromDependant,
                null,
                trimmed
            );
        }

        if (span is ">=%")
        {
            return new ProfileEntryRequest(
                OperatorInheritance.Explicit,
                RequestOperator.GreaterOrEqual,
                VersionInheritance.InheritFromDependant,
                null,
                trimmed
            );
        }

        if (span is "&%")
        {
            return new ProfileEntryRequest(
                OperatorInheritance.InheritFromPlatform,
                RequestOperator.GreaterOrEqual,
                VersionInheritance.InheritFromDependant,
                null,
                trimmed
            );
        }

        if (span.StartsWith("&"))
        {
            var verPart = span[1..].Trim().ToString();
            var parsed = VersionRequest.Parse($">={verPart}");
            return new ProfileEntryRequest(
                OperatorInheritance.InheritFromPlatform,
                RequestOperator.GreaterOrEqual,
                VersionInheritance.Explicit,
                parsed,
                trimmed
            );
        }

        var explicitReq = VersionRequest.Parse(trimmed);
        return new ProfileEntryRequest(
            OperatorInheritance.Explicit,
            explicitReq.Operator,
            VersionInheritance.Explicit,
            explicitReq,
            trimmed
        );
    }

    public VersionRequest ApplyToInherited(
        RequestOperator dependantOperator,
        PackageVersionNumber dependencyVersion
    )
    {
        var effectiveOp = OperatorSource switch
        {
            OperatorInheritance.Explicit => ExplicitOperator,
            OperatorInheritance.InheritFromPlatform => RequestOperator.GreaterOrEqual,
            OperatorInheritance.InheritFromDependant => dependantOperator,
            _ => dependantOperator,
        };

        if (VersionSource == VersionInheritance.Explicit && ExplicitRequest is { } exp)
        {
            return exp;
        }

        var opPrefix = effectiveOp == RequestOperator.Exact ? "=" : ">=";
        return new VersionRequest(effectiveOp, dependencyVersion, $"{opPrefix}{dependencyVersion}");
    }

    public VersionRequest ToFallbackRequest()
    {
        if (VersionSource == VersionInheritance.Explicit && ExplicitRequest is { } exp)
            return exp;

        var effectiveOp =
            OperatorSource == OperatorInheritance.Explicit
                ? ExplicitOperator
                : RequestOperator.GreaterOrEqual;

        return VersionRequest.Wildcard(effectiveOp);
    }

    public override string ToString() => RawExpression;
}

public readonly record struct SourcedVersionRequest(
    VersionRequest Request,
    string SourceDescription
);

public sealed class VersionPrecedenceComparer : IComparer<PackageVersionNumber>
{
    public static readonly VersionPrecedenceComparer Instance = new();

    public int Compare(PackageVersionNumber x, PackageVersionNumber y)
    {
        int cmp = x.Major.CompareTo(y.Major);
        if (cmp != 0)
            return cmp;
        cmp = x.Minor.CompareTo(y.Minor);
        if (cmp != 0)
            return cmp;
        cmp = x.Patch.CompareTo(y.Patch);
        if (cmp != 0)
            return cmp;

        return ComparePreRelease(x.PreRelease, y.PreRelease);
    }

    public static int ComparePreRelease(string? a, string? b)
    {
        bool aEmpty = string.IsNullOrEmpty(a);
        bool bEmpty = string.IsNullOrEmpty(b);

        // Normal version has higher precedence than pre-release
        if (aEmpty && bEmpty)
            return 0;
        if (aEmpty)
            return 1;
        if (bEmpty)
            return -1;

        var aParts = a!.Split('.');
        var bParts = b!.Split('.');
        int count = Math.Min(aParts.Length, bParts.Length);

        for (int i = 0; i < count; i++)
        {
            bool aIsNum = long.TryParse(
                aParts[i],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long aNum
            );
            bool bIsNum = long.TryParse(
                bParts[i],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long bNum
            );

            if (aIsNum && bIsNum)
            {
                int numCmp = aNum.CompareTo(bNum);
                if (numCmp != 0)
                    return numCmp;
            }
            else if (aIsNum != bIsNum)
            {
                // Numeric identifiers always have lower precedence than non-numeric
                return aIsNum ? -1 : 1;
            }
            else
            {
                int strCmp = string.CompareOrdinal(aParts[i], bParts[i]);
                if (strCmp != 0)
                    return strCmp;
            }
        }

        return aParts.Length.CompareTo(bParts.Length);
    }
}

public static class VersionRangeExtensions
{
    public static bool ContainsVersion(this VersionRange range, PackageVersionNumber version)
    {
        var cmp = VersionPrecedenceComparer.Instance;
        int minCmp = cmp.Compare(version, range.MinVersion);
        bool minOk = range.RangeKind.HasFlag(VersionRange.Kind.MinExclusive)
            ? minCmp > 0
            : minCmp >= 0;

        if (!minOk)
            return false;

        int maxCmp = cmp.Compare(version, range.MaxVersion);
        return range.RangeKind.HasFlag(VersionRange.Kind.MaxExclusive) ? maxCmp < 0 : maxCmp <= 0;
    }

    public static bool TryIntersect(
        this VersionRange a,
        VersionRange b,
        out VersionRange intersection
    )
    {
        var cmp = VersionPrecedenceComparer.Instance;

        PackageVersionNumber min;
        bool minExclusive;
        int minCmp = cmp.Compare(a.MinVersion, b.MinVersion);
        if (minCmp > 0)
        {
            min = a.MinVersion;
            minExclusive = a.RangeKind.HasFlag(VersionRange.Kind.MinExclusive);
        }
        else if (minCmp < 0)
        {
            min = b.MinVersion;
            minExclusive = b.RangeKind.HasFlag(VersionRange.Kind.MinExclusive);
        }
        else
        {
            min = a.MinVersion;
            minExclusive =
                a.RangeKind.HasFlag(VersionRange.Kind.MinExclusive)
                || b.RangeKind.HasFlag(VersionRange.Kind.MinExclusive);
        }

        PackageVersionNumber max;
        bool maxExclusive;
        int maxCmp = cmp.Compare(a.MaxVersion, b.MaxVersion);
        if (maxCmp < 0)
        {
            max = a.MaxVersion;
            maxExclusive = a.RangeKind.HasFlag(VersionRange.Kind.MaxExclusive);
        }
        else if (maxCmp > 0)
        {
            max = b.MaxVersion;
            maxExclusive = b.RangeKind.HasFlag(VersionRange.Kind.MaxExclusive);
        }
        else
        {
            max = a.MaxVersion;
            maxExclusive =
                a.RangeKind.HasFlag(VersionRange.Kind.MaxExclusive)
                || b.RangeKind.HasFlag(VersionRange.Kind.MaxExclusive);
        }

        int boundsCmp = cmp.Compare(min, max);
        if (boundsCmp > 0 || (boundsCmp == 0 && (minExclusive || maxExclusive)))
        {
            intersection = default;
            return false;
        }

        var kind = VersionRange.Kind.Default;
        if (minExclusive)
            kind |= VersionRange.Kind.MinExclusive;
        if (maxExclusive)
            kind |= VersionRange.Kind.MaxExclusive;

        intersection = new VersionRange(min, max, kind);
        return true;
    }
}

public class ResolutionResult
{
    public Dictionary<PackageReference, PackageVersion> ResolvedVersions { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<PackageVersion> LoadOrder { get; } = new();
}

public class DependencyResolver
{
    private readonly PackageSourceIndex _index;
    private readonly HashSet<PackageReference> _seenCandidates = new();
    private readonly Dictionary<string, Package> _dominantByFullName = new(
        StringComparer.OrdinalIgnoreCase
    );

    public DependencyResolver(PackageSourceIndex index)
    {
        _index = index;
    }

    private Package ResolveDominantPackage(
        Package candidatePackage,
        out bool dominanceShifted,
        out PackageReference previousRef
    )
    {
        dominanceShifted = false;
        previousRef = default;

        var candidateRef = new PackageReference(candidatePackage.FullName, candidatePackage.Source);
        bool isFirstTimeForCandidate = _seenCandidates.Add(candidateRef);

        var dominantPackage = _index.GetOrMakeDominantPackage(
            candidatePackage,
            isFirstTimeForCandidate
        );
        var dominantRef = new PackageReference(dominantPackage.FullName, dominantPackage.Source);

        if (_dominantByFullName.TryGetValue(candidatePackage.FullName, out var existingDominant))
        {
            var existingRef = new PackageReference(
                existingDominant.FullName,
                existingDominant.Source
            );
            if (existingRef != dominantRef)
            {
                dominanceShifted = true;
                previousRef = existingRef;
            }
        }

        _dominantByFullName[candidatePackage.FullName] = dominantPackage;
        return dominantPackage;
    }

    public ResolutionResult Resolve(
        IEnumerable<(Package Package, VersionRequest Request)> rootRequests
    )
    {
        var profileEntries = rootRequests.Select(r =>
            (
                r.Package,
                new ProfileEntryRequest(
                    OperatorInheritance.Explicit,
                    r.Request.Operator,
                    VersionInheritance.Explicit,
                    r.Request,
                    r.Request.ToString()
                )
            )
        );

        return Resolve(profileEntries);
    }

    public ResolutionResult Resolve(
        IEnumerable<(Package Package, ProfileEntryRequest Request)> profileEntries
    )
    {
        _seenCandidates.Clear();
        _dominantByFullName.Clear();

        var result = new ResolutionResult();
        var rawEntries = profileEntries.ToList();

        var resolvedEntries = rawEntries
            .Select(r => (Package: ResolveDominantPackage(r.Package, out _, out _), r.Request))
            .ToList();

        var constraintsByPackage =
            new Dictionary<PackageReference, Dictionary<string, SourcedVersionRequest>>();
        var activeOperatorByPackage = new Dictionary<PackageReference, RequestOperator>();
        var profileRulesByFullName = new Dictionary<string, ProfileEntryRequest>(
            StringComparer.OrdinalIgnoreCase
        );

        foreach (var (pkg, entry) in resolvedEntries)
        {
            if (
                entry.OperatorSource != OperatorInheritance.Explicit
                || entry.VersionSource == VersionInheritance.InheritFromDependant
            )
            {
                profileRulesByFullName[pkg.FullName] = entry;
            }
        }

        void RegisterConstraint(
            Package package,
            string sourceKey,
            VersionRequest request,
            string description
        )
        {
            var pkgRef = new PackageReference(package.FullName, package.Source);
            if (!constraintsByPackage.TryGetValue(pkgRef, out var map))
            {
                map = new Dictionary<string, SourcedVersionRequest>();
                constraintsByPackage[pkgRef] = map;
            }

            // If a real dependant constraint arrives, remove any temporary FALLBACK root entry
            if (!sourceKey.StartsWith("FALLBACK:", StringComparison.Ordinal))
            {
                var fallbackKeys = map
                    .Keys.Where(k => k.StartsWith("FALLBACK:", StringComparison.Ordinal))
                    .ToList();
                foreach (var fk in fallbackKeys)
                    map.Remove(fk);
            }

            map[sourceKey] = new SourcedVersionRequest(request, description);
        }

        void MigrateDominanceIfNeeded(Package oldOrCandidate)
        {
            var dominant = ResolveDominantPackage(
                oldOrCandidate,
                out bool shifted,
                out var previousRef
            );
            if (!shifted)
                return;

            var newRef = new PackageReference(dominant.FullName, dominant.Source);
            if (constraintsByPackage.Remove(previousRef, out var oldConstraints))
            {
                if (!constraintsByPackage.TryGetValue(newRef, out var targetMap))
                {
                    targetMap = new Dictionary<string, SourcedVersionRequest>();
                    constraintsByPackage[newRef] = targetMap;
                }

                foreach (var kvp in oldConstraints)
                    targetMap[kvp.Key] = kvp.Value;
            }

            result.ResolvedVersions.Remove(previousRef);
            activeOperatorByPackage.Remove(previousRef);
        }

        // 1. Seed root requests (or fallback requests for pure '%' entries)
        int rootIndex = 0;
        foreach (var (pkg, entry) in resolvedEntries)
        {
            var latestDominant = _dominantByFullName[pkg.FullName];
            if (entry.VersionSource == VersionInheritance.InheritFromDependant)
            {
                RegisterConstraint(
                    latestDominant,
                    $"FALLBACK:{rootIndex++}",
                    entry.ToFallbackRequest(),
                    $"Fallback ({entry.RawExpression})"
                );
            }
            else
            {
                RegisterConstraint(
                    latestDominant,
                    $"ROOT:{rootIndex++}",
                    entry.ExplicitRequest!.Value,
                    "User Profile"
                );
            }
        }

        // 2. Fixed-point iteration until dependency graph stabilizes
        bool changed;
        int safetyGuard = 0;
        do
        {
            changed = false;
            if (++safetyGuard > 100)
            {
                result.Warnings.Add(
                    "Resolution aborted: possible cyclic version oscillation detected."
                );
                break;
            }

            var currentRefs = constraintsByPackage.Keys.ToList();
            foreach (var pkgRef in currentRefs)
            {
                if (
                    !constraintsByPackage.TryGetValue(pkgRef, out var constraintMap)
                    || constraintMap.Count == 0
                )
                    continue;

                if (
                    !_dominantByFullName.TryGetValue(pkgRef.FullName, out var pkg)
                    || new PackageReference(pkg.FullName, pkg.Source) != pkgRef
                )
                {
                    continue;
                }

                if (pkg.Versions.Length == 0)
                {
                    var warn =
                        $"Package '{pkgRef.FullName}' (Source: {pkgRef.Source}) has no available versions.";
                    if (!result.Warnings.Contains(warn))
                        result.Warnings.Add(warn);
                    continue;
                }

                var constraints = constraintMap.Values.ToList();
                var (selectedVersion, effectiveOp, warnings) = EvaluateConstraints(
                    pkgRef,
                    pkg.Versions,
                    constraints
                );

                foreach (var w in warnings)
                    if (!result.Warnings.Contains(w))
                        result.Warnings.Add(w);

                if (selectedVersion == null)
                    continue;

                bool isNewOrUpdated =
                    !result.ResolvedVersions.TryGetValue(pkgRef, out var prev)
                    || VersionPrecedenceComparer.Instance.Compare(
                        prev.Version,
                        selectedVersion.Version
                    ) != 0
                    || activeOperatorByPackage[pkgRef] != effectiveOp;

                if (isNewOrUpdated)
                {
                    changed = true;
                    result.ResolvedVersions[pkgRef] = selectedVersion;
                    activeOperatorByPackage[pkgRef] = effectiveOp;

                    // Remove stale transitive constraints previously emitted by this package
                    var prefix = $"{pkgRef.Source}:{pkgRef.FullName}@";
                    foreach (var targetMap in constraintsByPackage.Values)
                    {
                        var staleKeys = targetMap
                            .Keys.Where(k =>
                                k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                            )
                            .ToList();

                        foreach (var k in staleKeys)
                            targetMap.Remove(k);
                    }

                    // Resolve dependencies and warn if MarkedDependencies dropped any unresolved strings
                    var markedDeps = selectedVersion.MarkedDependencies(_index);
                    if (markedDeps.Length < selectedVersion.DependencyStrings.Length)
                    {
                        var resolvedNames = markedDeps
                            .Select(d => $"{d.Package.FullName}-{d.VersionString}")
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);

                        var missing = selectedVersion
                            .DependencyStrings.Where(ds => !resolvedNames.Contains(ds))
                            .ToList();

                        var missingList =
                            missing.Count > 0
                                ? string.Join(", ", missing)
                                : $"{selectedVersion.DependencyStrings.Length - markedDeps.Length} unresolved entry/entries";

                        var missingWarn =
                            $"[{pkgRef.FullName}-{selectedVersion.VersionString}] Missing or unresolvable dependencies: {missingList}.";
                        if (!result.Warnings.Contains(missingWarn))
                            result.Warnings.Add(missingWarn);
                    }

                    // Propagate inherited constraints (%) to resolved Thunderstore dependencies
                    var opSymbol = effectiveOp == RequestOperator.Exact ? "=" : ">=";
                    var sourceTag =
                        $"{pkgRef.Source}:{pkgRef.FullName}@{opSymbol}{selectedVersion.VersionString}";

                    foreach (var depVersion in markedDeps)
                    {
                        MigrateDominanceIfNeeded(depVersion.Package);
                        var dominantDepPkg = _dominantByFullName[depVersion.Package.FullName];

                        VersionRequest inheritedRequest;
                        if (
                            profileRulesByFullName.TryGetValue(
                                dominantDepPkg.FullName,
                                out var targetRule
                            )
                        )
                        {
                            inheritedRequest = targetRule.ApplyToInherited(
                                effectiveOp,
                                depVersion.Version
                            );
                        }
                        else
                        {
                            inheritedRequest = new VersionRequest(effectiveOp, depVersion.Version);
                        }

                        RegisterConstraint(
                            dominantDepPkg,
                            sourceTag,
                            inheritedRequest,
                            $"{pkgRef.FullName}@{opSymbol}{selectedVersion.VersionString} dependency {dominantDepPkg.FullName}-{depVersion.VersionString}"
                        );
                    }
                }
            }

            // Re-seed FALLBACK for any inherited profile entry that lost all dependant constraints
            int fbIndex = 0;
            foreach (var (pkg, entry) in resolvedEntries)
            {
                if (entry.VersionSource != VersionInheritance.InheritFromDependant)
                    continue;
                var latestDominant = _dominantByFullName[pkg.FullName];
                var domRef = new PackageReference(latestDominant.FullName, latestDominant.Source);
                if (!constraintsByPackage.TryGetValue(domRef, out var map) || map.Count == 0)
                {
                    RegisterConstraint(
                        latestDominant,
                        $"FALLBACK:{fbIndex++}",
                        entry.ToFallbackRequest(),
                        $"Fallback ({entry.RawExpression})"
                    );
                    changed = true;
                }
            }

            // Prune orphaned transitive packages if a dependant switched versions
            var currentRootRefs = resolvedEntries
                .Select(r => _dominantByFullName[r.Package.FullName])
                .Select(p => new PackageReference(p.FullName, p.Source));

            var validRefs = GetReachablePackages(currentRootRefs, result.ResolvedVersions);
            var orphaned = result.ResolvedVersions.Keys.Where(k => !validRefs.Contains(k)).ToList();

            foreach (var orphan in orphaned)
            {
                result.ResolvedVersions.Remove(orphan);
                constraintsByPackage.Remove(orphan);
                activeOperatorByPackage.Remove(orphan);
                changed = true;
            }
        } while (changed);

        // 3. Topologically sort resolved PackageVersions for safe load order
        result.LoadOrder.AddRange(TopologicalSort(result.ResolvedVersions));
        return result;
    }

    private static string NormalizeForConflictCheck(VersionRequest request)
    {
        var raw = request.RawExpression ?? request.Range.ToString();
        int plusIdx = raw.IndexOf('+');
        return plusIdx >= 0 ? raw[..plusIdx] : raw;
    }

    private static (
        PackageVersion? Version,
        RequestOperator EffectiveOp,
        List<string> Warnings
    ) EvaluateConstraints(
        PackageReference pkgRef,
        IEnumerable<PackageVersion> availableVersions,
        List<SourcedVersionRequest> constraints
    )
    {
        var warnings = new List<string>();
        var cmp = VersionPrecedenceComparer.Instance;

        var orderedVersions = availableVersions.OrderByDescending(v => v.Version, cmp).ToList();

        var exactRequests = constraints
            .Where(c => c.Request.Operator == RequestOperator.Exact)
            .Select(c => c.Request)
            .ToList();

        var rangeRequests = constraints
            .Where(c => c.Request.Operator == RequestOperator.GreaterOrEqual)
            .Select(c => c.Request)
            .ToList();

        VersionRange? chosenExactRange = null;
        bool exactAllowsPreRelease = false;

        if (exactRequests.Count > 0)
        {
            var sortedExacts = exactRequests
                .OrderByDescending(r => r.Range.MinVersion, cmp)
                .ThenByDescending(r => r.Range.MaxVersion, cmp)
                .ToList();

            var intersectedExact = sortedExacts[0].Range;
            bool allIntersect = true;

            for (int i = 1; i < sortedExacts.Count; i++)
            {
                if (intersectedExact.TryIntersect(sortedExacts[i].Range, out var nextIntersection))
                {
                    intersectedExact = nextIntersection;
                }
                else
                {
                    allIntersect = false;
                }
            }

            if (allIntersect)
            {
                chosenExactRange = intersectedExact;
                exactAllowsPreRelease = sortedExacts.Any(r => r.AllowPreRelease);
            }
            else
            {
                chosenExactRange = sortedExacts[0].Range;
                exactAllowsPreRelease = sortedExacts[0].AllowPreRelease;
            }

            var distinctExpressions = sortedExacts
                .Select(NormalizeForConflictCheck)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!allIntersect || distinctExpressions.Count > 1)
            {
                var allLabels = string.Join(
                    " | ",
                    sortedExacts.Select(r => r.RawExpression ?? $"={r.Range.MinVersion}")
                );
                warnings.Add(
                    $"[{pkgRef.FullName}] Conflicting exact requests ({allLabels}). Selected {sortedExacts[0].RawExpression ?? $"={sortedExacts[0].Range.MinVersion}"}."
                );
            }
        }

        VersionRange? combinedRange = null;
        bool rangeAllowsPreRelease = false;

        if (rangeRequests.Count > 0)
        {
            var current = rangeRequests[0].Range;
            rangeAllowsPreRelease = rangeRequests[0].AllowPreRelease;

            for (int i = 1; i < rangeRequests.Count; i++)
            {
                rangeAllowsPreRelease |= rangeRequests[i].AllowPreRelease;
                if (current.TryIntersect(rangeRequests[i].Range, out var next))
                    current = next;
                else if (cmp.Compare(rangeRequests[i].Range.MinVersion, current.MinVersion) > 0)
                    current = rangeRequests[i].Range;
            }
            combinedRange = current;
        }

        // Decision Matrix: = vs >=
        if (chosenExactRange is { } exact && combinedRange is { } range)
        {
            if (exact.TryIntersect(range, out var overlap))
            {
                bool allowPre = exactAllowsPreRelease || rangeAllowsPreRelease;
                var match = orderedVersions.FirstOrDefault(v =>
                    overlap.ContainsVersion(v.Version) && (allowPre || v.Version.PreRelease is null)
                );

                if (match == null)
                    warnings.Add(
                        $"[{pkgRef.FullName}] Exact version ={exact.MinVersion} not found."
                    );

                return (match, RequestOperator.Exact, warnings);
            }
            else
            {
                warnings.Add(
                    $"[{pkgRef.FullName}] Exact version ={exact.MinVersion} does not satisfy >={range.MinVersion}. Falling back to highest >={range.MinVersion}."
                );
                var match = orderedVersions.FirstOrDefault(v =>
                    range.ContainsVersion(v.Version)
                    && (rangeAllowsPreRelease || v.Version.PreRelease is null)
                );

                return (match, RequestOperator.GreaterOrEqual, warnings);
            }
        }

        if (chosenExactRange is { } onlyExact)
        {
            var match = orderedVersions.FirstOrDefault(v =>
                onlyExact.ContainsVersion(v.Version)
                && (exactAllowsPreRelease || v.Version.PreRelease is null)
            );

            if (match == null)
                warnings.Add(
                    $"[{pkgRef.FullName}] Exact version ={onlyExact.MinVersion} not found."
                );

            return (match, RequestOperator.Exact, warnings);
        }

        var targetRange = combinedRange ?? VersionRequest.Wildcard().Range;
        var bestRangeMatch = orderedVersions.FirstOrDefault(v =>
            targetRange.ContainsVersion(v.Version)
            && (rangeAllowsPreRelease || v.Version.PreRelease is null)
        );

        if (bestRangeMatch == null)
            warnings.Add(
                $"[{pkgRef.FullName}] No available version satisfies >={targetRange.MinVersion}."
            );

        return (bestRangeMatch, RequestOperator.GreaterOrEqual, warnings);
    }

    private HashSet<PackageReference> GetReachablePackages(
        IEnumerable<PackageReference> roots,
        Dictionary<PackageReference, PackageVersion> resolved
    )
    {
        var reachable = new HashSet<PackageReference>();
        var queue = new Queue<PackageReference>(roots);

        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            if (!reachable.Add(curr))
                continue;

            if (resolved.TryGetValue(curr, out var pkgVersion))
            {
                foreach (var depVersion in pkgVersion.MarkedDependencies(_index))
                {
                    var dominantDepPkg = ResolveDominantPackage(depVersion.Package, out _, out _);
                    queue.Enqueue(
                        new PackageReference(dominantDepPkg.FullName, dominantDepPkg.Source)
                    );
                }
            }
        }
        return reachable;
    }

    private List<PackageVersion> TopologicalSort(
        Dictionary<PackageReference, PackageVersion> resolved
    )
    {
        var sorted = new List<PackageVersion>();
        var visiting = new HashSet<PackageReference>();
        var visited = new HashSet<PackageReference>();

        void Visit(PackageReference pkgRef)
        {
            if (visited.Contains(pkgRef) || !resolved.TryGetValue(pkgRef, out var value))
                return;
            if (!visiting.Add(pkgRef))
                return;

            foreach (var depVersion in value.MarkedDependencies(_index))
            {
                var dominantDepPkg = ResolveDominantPackage(depVersion.Package, out _, out _);
                Visit(new PackageReference(dominantDepPkg.FullName, dominantDepPkg.Source));
            }

            visiting.Remove(pkgRef);
            visited.Add(pkgRef);
            sorted.Add(value);
        }

        foreach (var pkgRef in resolved.Keys)
            Visit(pkgRef);

        return sorted;
    }
}
