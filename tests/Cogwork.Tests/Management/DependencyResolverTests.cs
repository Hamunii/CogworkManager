namespace Cogwork.Tests.Management;

#pragma warning disable CA1707 // Remove underscores from member names

public class DependencyResolverTests
{
    private static (Package, VersionRequest) Req(Package pkg, string rawRequest) =>
        (pkg, VersionRequest.Parse(rawRequest));

    private static (Package, ProfileEntryRequest) ProfileReq(Package pkg, string rawRequest) =>
        (pkg, ProfileEntryRequest.Parse(rawRequest));

    // =========================================================================
    // 1. Simple & Advanced Examples from Specification
    // =========================================================================

    [Fact]
    public void SimpleExample_Wildcard_ResolvesHighestAndPropagatesGreaterOrEqual()
    {
        var source = Test.CreateSource();
        var bar = source.AddPackage(
            "Author-Bar",
            ("1.0.0", []),
            ("1.2.0", []),
            ("3.0.0", []),
            ("4.0.0", [])
        );
        var foo = source.AddPackage(
            "Author-Foo",
            ("1.0.0", ["Author-Bar-1.0.0"]),
            ("1.1.0", ["Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Bar-3.0.0"])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(foo, "*")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "2.0.0",
            result.ResolvedVersions[new PackageReference("Author-Foo", source)].VersionString
        );
        Assert.Equal(
            "4.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
        Assert.Equal(
            ["Author-Bar", "Author-Foo"],
            result.LoadOrder.Select(v => v.Package.FullName)
        );
    }

    [Fact]
    public void SimpleExample_Exact_PropagatesExactToDependencies()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-Bar", ("1.0.0", []), ("1.2.0", []), ("3.0.0", []), ("4.0.0", []));
        var foo = source.AddPackage(
            "Author-Foo",
            ("1.0.0", ["Author-Bar-1.0.0"]),
            ("1.1.0", ["Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Bar-3.0.0"])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(foo, "=1.1.0")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "1.1.0",
            result.ResolvedVersions[new PackageReference("Author-Foo", source)].VersionString
        );
        Assert.Equal(
            "1.2.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    [Fact]
    public void AdvancedExample_ExactWildcard_ResolvesHighestAndPinsAllTransitives()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-Bar", ("1.0.0", []), ("1.2.0", []), ("3.0.0", []), ("4.0.0", []));
        source.AddPackage(
            "Author-Foo",
            ("1.0.0", ["Author-Bar-1.0.0"]),
            ("1.1.0", ["Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Bar-3.0.0"])
        );
        var alpha = source.AddPackage(
            "Author-ModPackAlpha",
            ("1.0.0", ["Author-Foo-1.1.0", "Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Foo-2.0.0", "Author-Bar-3.0.0"])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(alpha, "=*")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "2.0.0",
            result
                .ResolvedVersions[new PackageReference("Author-ModPackAlpha", source)]
                .VersionString
        );
        Assert.Equal(
            "2.0.0",
            result.ResolvedVersions[new PackageReference("Author-Foo", source)].VersionString
        );
        Assert.Equal(
            "3.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    [Fact]
    public void AdvancedExample_ConflictResolution1_MultipleExacts_PrefersHigherExactAndWarns()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-Bar", ("1.0.0", []), ("1.2.0", []), ("3.0.0", []), ("4.0.0", []));
        source.AddPackage(
            "Author-Foo",
            ("1.0.0", ["Author-Bar-1.0.0"]),
            ("1.1.0", ["Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Bar-3.0.0"])
        );
        var alpha = source.AddPackage(
            "Author-ModPackAlpha",
            ("1.0.0", ["Author-Foo-1.1.0", "Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Foo-2.0.0", "Author-Bar-3.0.0"])
        );
        var beta = source.AddPackage(
            "Author-ModPackBeta",
            ("1.0.0", ["Author-Foo-1.0.0", "Author-Bar-1.0.0"]),
            ("2.0.0", ["Author-Foo-1.1.0", "Author-Bar-4.0.0"])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(beta, "=1.0.0"), Req(alpha, "=*")]);

        Assert.Equal(
            "2.0.0",
            result.ResolvedVersions[new PackageReference("Author-Foo", source)].VersionString
        );
        Assert.Equal(
            "3.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
        Assert.Equal(2, result.Warnings.Count);
    }

    [Fact]
    public void AdvancedExample_ConflictResolution2_ExactVsGreaterOrEqual_MediatesPerRule()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-Bar", ("1.0.0", []), ("1.2.0", []), ("3.0.0", []), ("4.0.0", []));
        source.AddPackage(
            "Author-Foo",
            ("1.0.0", ["Author-Bar-1.0.0"]),
            ("1.1.0", ["Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Bar-3.0.0"])
        );
        var alpha = source.AddPackage(
            "Author-ModPackAlpha",
            ("1.0.0", ["Author-Foo-1.1.0", "Author-Bar-1.2.0"]),
            ("2.0.0", ["Author-Foo-2.0.0", "Author-Bar-3.0.0"])
        );
        var beta = source.AddPackage(
            "Author-ModPackBeta",
            ("1.0.0", ["Author-Foo-1.0.0", "Author-Bar-1.0.0"]),
            ("2.0.0", ["Author-Foo-1.1.0", "Author-Bar-4.0.0"])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(beta, "*"), Req(alpha, "=*")]);

        Assert.Equal(
            "2.0.0",
            result.ResolvedVersions[new PackageReference("Author-Foo", source)].VersionString
        );
        Assert.Equal(
            "4.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
        Assert.Single(result.Warnings);
        Assert.Contains(result.Warnings, w => w.Contains("Author-Bar"));
    }

    // =========================================================================
    // 2. Wildcard & Pre-Release Opt-In Behavior
    // =========================================================================

    [Fact]
    public void PartialWildcard_MinorAndPatchWildcards_SelectHighestInRange()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage(
            "Author-Lib",
            ("1.0.0", []),
            ("1.2.0", []),
            ("1.2.9", []),
            ("1.3.0", []),
            ("2.0.0", [])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        var minorResult = resolver.Resolve([Req(pkg, "=1.2.*")]);
        Assert.Empty(minorResult.Warnings);
        Assert.Equal(
            "1.2.9",
            minorResult.ResolvedVersions[new PackageReference("Author-Lib", source)].VersionString
        );

        var majorResult = resolver.Resolve([Req(pkg, "=1.*")]);
        Assert.Empty(majorResult.Warnings);
        Assert.Equal(
            "1.3.0",
            majorResult.ResolvedVersions[new PackageReference("Author-Lib", source)].VersionString
        );

        var allResult = resolver.Resolve([Req(pkg, "=*")]);
        Assert.Empty(allResult.Warnings);
        Assert.Equal(
            "2.0.0",
            allResult.ResolvedVersions[new PackageReference("Author-Lib", source)].VersionString
        );
    }

    [Fact]
    public void PartialWildcard_NonOverlappingExactWildcards_SelectsHigherRangeAndWarns()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-Lib", ("1.5.0", []), ("2.1.0", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, "=1.*"), Req(pkg, "=2.*")]);

        Assert.Equal(
            "2.1.0",
            result.ResolvedVersions[new PackageReference("Author-Lib", source)].VersionString
        );
        Assert.Contains(result.Warnings, w => w.Contains("Conflicting exact requests"));
    }

    [Fact]
    public void DefaultWildcard_IgnoresPreReleasesWhenStableExists()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-Mod", ("1.0.0", []), ("1.0.1-beta.1", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        var starResult = resolver.Resolve([Req(pkg, "*")]);
        Assert.Empty(starResult.Warnings);
        Assert.Equal(
            "1.0.0",
            starResult.ResolvedVersions[new PackageReference("Author-Mod", source)].VersionString
        );

        var partialResult = resolver.Resolve([Req(pkg, "=1.0.*")]);
        Assert.Empty(partialResult.Warnings);
        Assert.Equal(
            "1.0.0",
            partialResult.ResolvedVersions[new PackageReference("Author-Mod", source)].VersionString
        );
    }

    [Fact]
    public void PreReleaseWildcardStar_OptsIntoPreReleases()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-Mod", ("1.0.0", []), ("1.0.1-beta.1", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        var starPreResult = resolver.Resolve([Req(pkg, "*-*")]);
        Assert.Empty(starPreResult.Warnings);
        Assert.Equal(
            "1.0.1-beta.1",
            starPreResult.ResolvedVersions[new PackageReference("Author-Mod", source)].VersionString
        );

        var exactStarPreResult = resolver.Resolve([Req(pkg, "=*-*")]);
        Assert.Empty(exactStarPreResult.Warnings);
        Assert.Equal(
            "1.0.1-beta.1",
            exactStarPreResult
                .ResolvedVersions[new PackageReference("Author-Mod", source)]
                .VersionString
        );
    }

    [Fact]
    public void SemVerPreRelease_WildcardWithPreRelease_MatchesPreReleaseVersions()
    {
        var source = Test.CreateSource();
        var preOnlyPkg = source.AddPackage(
            "Author-BetaMod",
            ("1.0.0-alpha.1", []),
            ("1.0.0-beta.1", []),
            ("1.0.1-beta.2", [])
        );
        var mixedPkg = source.AddPackage(
            "Author-MixedMod",
            ("1.0.0-alpha.1", []),
            ("1.0.1-beta.2", []),
            ("1.0.2", [])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        var preOnlyResult = resolver.Resolve([Req(preOnlyPkg, "=1.0.*-*")]);
        Assert.Empty(preOnlyResult.Warnings);
        Assert.Equal(
            "1.0.1-beta.2",
            preOnlyResult
                .ResolvedVersions[new PackageReference("Author-BetaMod", source)]
                .VersionString
        );

        var mixedResult = resolver.Resolve([Req(mixedPkg, "=1.0.*-*")]);
        Assert.Empty(mixedResult.Warnings);
        Assert.Equal(
            "1.0.2",
            mixedResult
                .ResolvedVersions[new PackageReference("Author-MixedMod", source)]
                .VersionString
        );
    }

    [Fact]
    public void TransitivePreReleaseDependency_AllowedEvenWhenRootIsStableWildcard()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-PreLib", ("1.0.0-beta.1", []));
        var app = source.AddPackage("Author-App", ("1.0.0", ["Author-PreLib-1.0.0-beta.1"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(app, "*")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "1.0.0-beta.1",
            result.ResolvedVersions[new PackageReference("Author-PreLib", source)].VersionString
        );
    }

    // =========================================================================
    // 3. SemVer 2.0.0 Precedence & Metadata Rules
    // =========================================================================

    [Fact]
    public void SemVerPreRelease_NumericVsAlphaPrecedence_FollowsSemVer2()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage(
            "Author-PreMod",
            ("1.0.0-alpha.2", []),
            ("1.0.0-alpha.10", []),
            ("1.0.0-beta.1", []),
            ("1.0.0-rc.1", [])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, ">=1.0.0-alpha.1")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "1.0.0-rc.1",
            result.ResolvedVersions[new PackageReference("Author-PreMod", source)].VersionString
        );
    }

    [Fact]
    public void SemVerPreRelease_NormalReleaseBeatsPreRelease()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-ReleaseMod", ("1.0.0-rc.5", []), ("1.0.0", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, ">=1.0.0-rc.1")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "1.0.0",
            result.ResolvedVersions[new PackageReference("Author-ReleaseMod", source)].VersionString
        );
    }

    [Fact]
    public void SemVerPreRelease_ConflictingPreReleaseExacts_PrefersHigherSemVerPrecedence()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage(
            "Author-PreConflict",
            ("1.0.0-alpha.2", []),
            ("1.0.0-alpha.10", [])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, "=1.0.0-alpha.2"), Req(pkg, "=1.0.0-alpha.10")]);

        Assert.Equal(
            "1.0.0-alpha.10",
            result
                .ResolvedVersions[new PackageReference("Author-PreConflict", source)]
                .VersionString
        );
        Assert.Contains(result.Warnings, w => w.Contains("Conflicting exact requests"));
    }

    [Fact]
    public void SemVerMetadata_IgnoredInPrecedenceAndConflictDetection()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-MetaMod", ("1.0.0+build.1", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, "=1.0.0+build.1"), Req(pkg, "=1.0.0+build.2")]);

        Assert.Empty(result.Warnings);
        Assert.Single(result.ResolvedVersions);
    }

    // =========================================================================
    // 4. Inheritance Syntax (%, =%, >=%, &%)
    // =========================================================================

    [Fact]
    public void InheritanceSyntax_SinglePercent_InheritsOperatorAndVersionFromDependant()
    {
        var source = Test.CreateSource();
        var bar = source.AddPackage("Author-Bar", ("1.0.0", []), ("1.2.0", []), ("3.0.0", []));
        var foo = source.AddPackage("Author-Foo", ("1.1.0", ["Author-Bar-1.2.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        // Exact dependant (=1.1.0) + Bar@% -> Bar resolves to =1.2.0
        var exactResult = resolver.Resolve([ProfileReq(foo, "=1.1.0"), ProfileReq(bar, "%")]);
        Assert.Empty(exactResult.Warnings);
        Assert.Equal(
            "1.2.0",
            exactResult.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );

        // Range dependant (*) + Bar@% -> Bar resolves to >=1.2.0 -> 3.0.0
        var rangeResult = resolver.Resolve([ProfileReq(foo, "*"), ProfileReq(bar, "%")]);
        Assert.Empty(rangeResult.Warnings);
        Assert.Equal(
            "3.0.0",
            rangeResult.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    [Fact]
    public void InheritanceSyntax_ExactPercent_ForcesExactOperatorWithInheritedVersion()
    {
        var source = Test.CreateSource();
        var bar = source.AddPackage("Author-Bar", ("1.2.0", []), ("3.0.0", []));
        var foo = source.AddPackage("Author-Foo", ("1.1.0", ["Author-Bar-1.2.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        // Foo@* normally propagates >=1.2.0, but Bar@=% forces exact =1.2.0
        var result = resolver.Resolve([ProfileReq(foo, "*"), ProfileReq(bar, "=%")]);
        Assert.Empty(result.Warnings);
        Assert.Equal(
            "1.2.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    [Fact]
    public void InheritanceSyntax_PlatformPercent_ForcesGreaterOrEqualOperatorWithInheritedVersion()
    {
        var source = Test.CreateSource();
        var bar = source.AddPackage("Author-Bar", ("1.2.0", []), ("3.0.0", []));
        var foo = source.AddPackage("Author-Foo", ("1.1.0", ["Author-Bar-1.2.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        // Foo@=1.1.0 normally propagates =1.2.0, but Bar@&% inherits platform >= operator -> >=1.2.0 -> 3.0.0
        var result = resolver.Resolve([ProfileReq(foo, "=1.1.0"), ProfileReq(bar, "&%")]);
        Assert.Empty(result.Warnings);
        Assert.Equal(
            "3.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    [Fact]
    public void InheritanceSyntax_GreaterOrEqualPercent_ForcesGreaterOrEqualWithInheritedVersion()
    {
        var source = Test.CreateSource();
        var bar = source.AddPackage("Author-Bar", ("1.2.0", []), ("3.0.0", []));
        var foo = source.AddPackage("Author-Foo", ("1.1.0", ["Author-Bar-1.2.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([ProfileReq(foo, "=1.1.0"), ProfileReq(bar, ">=%")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "3.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    [Fact]
    public void InheritanceSyntax_OrphanedPercentEntry_FallsBackToWildcard()
    {
        var source = Test.CreateSource();
        var bar = source.AddPackage("Author-Bar", ("1.0.0", []), ("3.0.0", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([ProfileReq(bar, "%")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "3.0.0",
            result.ResolvedVersions[new PackageReference("Author-Bar", source)].VersionString
        );
    }

    // =========================================================================
    // 5. Missing Versions, Missing Dependencies & Graph Topology
    // =========================================================================

    [Fact]
    public void NonExistentExactVersion_EmitsWarningAndDoesNotCrash()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-Mod", ("1.0.0", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, "=9.9.9")]);

        Assert.Contains(result.Warnings, w => w.Contains("=9.9.9"));
        Assert.Empty(result.ResolvedVersions);
    }

    [Fact]
    public void EmptyVersionsPackage_EmitsWarningAndSkipsGracefully()
    {
        var source = Test.CreateSource();
        var pkg = source.AddPackage("Author-EmptyMod");

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(pkg, "*")]);

        Assert.Contains(result.Warnings, w => w.Contains("no available versions"));
        Assert.Empty(result.ResolvedVersions);
    }

    [Fact]
    public void MissingTransitiveDependency_EmitsWarningWithMissingString()
    {
        var source = Test.CreateSource();
        var mod = source.AddPackage("Author-Mod", ("1.0.0", ["Author-DoesNotExist-1.0.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(mod, "*")]);

        Assert.Contains(result.Warnings, w => w.Contains("Author-DoesNotExist-1.0.0"));
        Assert.Single(result.ResolvedVersions);
    }

    [Fact]
    public void DiamondDependency_ConvergesAcrossMultiplePaths()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-Core", ("1.0.0", []), ("1.5.0", []), ("2.0.0", []));
        source.AddPackage("Author-Left", ("1.0.0", ["Author-Core-1.0.0"]));
        source.AddPackage("Author-Right", ("1.0.0", ["Author-Core-1.5.0"]));
        var top = source.AddPackage(
            "Author-Top",
            ("1.0.0", ["Author-Left-1.0.0", "Author-Right-1.0.0"])
        );

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(top, "*")]);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            "2.0.0",
            result.ResolvedVersions[new PackageReference("Author-Core", source)].VersionString
        );
        Assert.Equal("Author-Core", result.LoadOrder[0].Package.FullName);
        Assert.Equal("Author-Top", result.LoadOrder[^1].Package.FullName);
    }

    [Fact]
    public void CyclicDependencies_ThreeNodeCycle_BreaksGracefullyWithoutInfiniteLoop()
    {
        var source = Test.CreateSource();
        var a = source.AddPackage("Author-A", ("1.0.0", ["Author-B-1.0.0"]));
        source.AddPackage("Author-B", ("1.0.0", ["Author-C-1.0.0"]));
        source.AddPackage("Author-C", ("1.0.0", ["Author-A-1.0.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(a, "*")]);

        Assert.Equal(3, result.ResolvedVersions.Count);
        Assert.Equal(3, result.LoadOrder.Count);
    }

    [Fact]
    public void OrphanPruning_VersionShiftDropsTransitiveDependency_RemovesOrphan()
    {
        var source = Test.CreateSource();
        source.AddPackage("Author-OldDep", ("1.0.0", []));
        source.AddPackage("Author-NewDep", ("1.0.0", []));
        var app = source.AddPackage(
            "Author-App",
            ("1.0.0", ["Author-OldDep-1.0.0"]),
            ("2.0.0", ["Author-NewDep-1.0.0"])
        );
        var pin = source.AddPackage("Author-Pin", ("1.0.0", ["Author-App-1.0.0"]));

        var resolver = new DependencyResolver(source.MakeSourceIndex());
        var result = resolver.Resolve([Req(app, "*"), Req(pin, "=1.0.0")]);

        Assert.True(
            result.ResolvedVersions.ContainsKey(new PackageReference("Author-OldDep", source))
        );
        Assert.False(
            result.ResolvedVersions.ContainsKey(new PackageReference("Author-NewDep", source))
        );
    }

    [Fact]
    public void ResolverReuse_MultipleCallsOnSameInstance_IsolatesState()
    {
        var source = Test.CreateSource();
        var modA = source.AddPackage("Author-A", ("1.0.0", []));
        var modB = source.AddPackage("Author-B", ("2.0.0", []));

        var resolver = new DependencyResolver(source.MakeSourceIndex());

        var first = resolver.Resolve([Req(modA, "*")]);
        Assert.Single(first.ResolvedVersions);
        Assert.True(first.ResolvedVersions.ContainsKey(new PackageReference("Author-A", source)));

        var second = resolver.Resolve([Req(modB, "*")]);
        Assert.Single(second.ResolvedVersions);
        Assert.True(second.ResolvedVersions.ContainsKey(new PackageReference("Author-B", source)));
        Assert.False(second.ResolvedVersions.ContainsKey(new PackageReference("Author-A", source)));
    }
}
