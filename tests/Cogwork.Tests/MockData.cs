using System.Runtime.CompilerServices;
using Cogwork.Core.Installers;
using Cogwork.Core.Sources;
using Xunit.Internal;
using static Cogwork.Core.Sources.PackageSource;

namespace Cogwork.Tests;

static class Test
{
    internal static TestPackageSource CreateSource([CallerMemberName] string memberName = "")
    {
        var source = new TestPackageSource(memberName);
        var game = new Game(
            "Test",
            memberName,
            BepInExInstallers.Default,
            new UserSource(
                source,
                SourceDominanceEntry.Always,
                SourceDominanceStrategy.ByHighestAvailableVersion,
                Visible: true
            )
        )
        {
            Platforms = new() { Steam = new() { Id = 0 } },
        };
        source.SetGame(game);
        return source;
    }

    internal static Package AddPackage(
        this TestPackageSource self,
        string fullName,
        params (string version, string[] dependencies)[] versions
    )
    {
        var split = fullName.Split('-');
        var package = new Package(
            split[0],
            split[1],
            [
                .. versions.Select(x => new PackageVersion(
                    split[0],
                    split[1],
                    null,
                    x.version,
                    x.dependencies
                )),
            ]
        )
        {
            Source = self,
        };
        self.AddPackage(package);
        return package;
    }

    internal static PackageSourceIndex MakeSourceIndex(this TestPackageSource self)
    {
        var index = PackageSourceIndex.CreateForTest(self);
        var lazy = new LazyModList(Guid.NewGuid().ToString(), "test", self.Game, null, default)
        {
            TestObject = true,
            SourceIndex = index,
            OverrideGamePath = null,
            IsOverrideGamePathEnabled = false,
        };
        _ = lazy.LoadAsync().Result;
        return index;
    }
}

static class MockData
{
#pragma warning disable CS0414 // The field 'MockData.data' is assigned but its value is never used
    static readonly string data = """
[{
    "full_name": "MonoDetour-MonoDetour",
    "versions": [
        {
            "description": "Easy and convenient .NET detouring library, powered by MonoMod.RuntimeDetour.",
            "version_number": "0.7.9",
            "dependencies": [],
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
            ],
        }
    ],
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
            ],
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
            ],
        },
        {
            "description": "PEAKLib.Core.",
            "version_number": "1.0.0",
            "dependencies": [
                "Hamunii-AutoHookGenPatcher-1.0.9"
            ],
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
            ],
        },
        {
            "description": "PEAKLib.Items.",
            "version_number": "1.0.0",
            "dependencies": [
                "PEAKModding-PEAKLib.Core-1.0.0"
            ],
        }
    ]
}]
""";
#pragma warning restore

    /* public static PackageSourceIndex Test
    {
        get
        {
            var index = new PackageSourceIndex([
                new PackageSource(
                    new ThunderstoreCommunity(
                        new Game()
                        {
                            Name = "test",
                            Slug = "test",
                            Platforms = new(),
                        }
                    )
                ),
            ]);

            return index;
        }
    } */
}
